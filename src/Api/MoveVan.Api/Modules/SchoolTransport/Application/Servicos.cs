using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Authentication;
using MoveVan.BuildingBlocks.Common;
using static MoveVan.Api.Modules.SchoolTransport.Application.ValidacoesSchoolTransport;

namespace MoveVan.Api.Modules.SchoolTransport.Application;

public interface IPassageiroService
{
    Task<IReadOnlyList<PassageiroDto>> ListarAsync(bool incluirInativos, CancellationToken ct);
    Task<PassageiroDto> ObterAsync(long id, CancellationToken ct);
    Task<PassageiroDto> CriarAsync(CriarPassageiroRequest request, CancellationToken ct);
    Task<PassageiroDto> AtualizarAsync(long id, AtualizarPassageiroRequest request, CancellationToken ct);
    Task<PassageiroDto> AtivarAsync(long id, CancellationToken ct);
    Task<PassageiroDto> DesativarAsync(long id, CancellationToken ct);
}

public interface IEnderecoService
{
    Task<EnderecoDto> ObterAsync(long passageiroId, CancellationToken ct);
    Task<EnderecoDto> CriarAsync(long passageiroId, EnderecoRequest request, CancellationToken ct);
    Task<EnderecoDto> AtualizarAsync(long passageiroId, EnderecoRequest request, CancellationToken ct);
}

public interface IVeiculoService
{
    Task<VeiculoDto> ObterAsync(CancellationToken ct);
    Task<(VeiculoDto Veiculo, bool Criado)> SalvarAsync(SalvarVeiculoRequest request, CancellationToken ct);
}

/// <summary>
/// Acesso a passageiros sempre filtrado pelo responsável do JWT (spec seção 2). Passageiro de outro
/// responsável é tratado como inexistente (404), sem revelar que existe.
/// </summary>
internal sealed class PassageirosDoResponsavel(AppDbContext db, IUsuarioAtual usuario)
{
    public IQueryable<Passageiro> Query() =>
        db.Passageiros.Include(p => p.Endereco).Where(p => p.ResponsavelUsuarioId == usuario.Id);

    public async Task<Passageiro> CarregarAsync(long id, CancellationToken ct) =>
        await Query().SingleOrDefaultAsync(p => p.Id == id, ct)
        ?? throw new NaoEncontradoException("Passageiro não encontrado.");
}

internal sealed class PassageiroService(
    AppDbContext db,
    PassageirosDoResponsavel passageiros,
    IUsuarioAtual usuario,
    IAuditoria auditoria,
    IOutbox outbox,
    IEncerramentoAcompanhamento encerramentoAcompanhamento,
    IRelogio relogio) : IPassageiroService
{
    public async Task<IReadOnlyList<PassageiroDto>> ListarAsync(bool incluirInativos, CancellationToken ct)
    {
        var lista = await passageiros.Query().AsNoTracking()
            .Where(p => incluirInativos || p.Ativo)
            .OrderBy(p => p.NomeCompleto).ThenBy(p => p.Id)
            .ToListAsync(ct);
        return lista.Select(ParaDto).ToList();
    }

    public async Task<PassageiroDto> ObterAsync(long id, CancellationToken ct) =>
        ParaDto(await passageiros.CarregarAsync(id, ct));

    public async Task<PassageiroDto> CriarAsync(CriarPassageiroRequest request, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var erros = new Dictionary<string, string[]>();
        ValidarPassageiro(request.NomeCompleto, request.DataNascimento, agora, erros);
        var endereco = request.Endereco is null ? null : ValidarEndereco(request.Endereco, erros);
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var passageiro = new Passageiro(usuario.Id, request.NomeCompleto!, request.DataNascimento!.Value, agora);
        if (endereco is not null) passageiro.DefinirEndereco(endereco, agora);

        db.Passageiros.Add(passageiro);
        await db.SaveChangesAsync(ct);
        return ParaDto(passageiro);
    }

    public async Task<PassageiroDto> AtualizarAsync(long id, AtualizarPassageiroRequest request, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var erros = new Dictionary<string, string[]>();
        ValidarPassageiro(request.NomeCompleto, request.DataNascimento, agora, erros);
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var passageiro = await passageiros.CarregarAsync(id, ct);
        Executar(() => passageiro.Atualizar(request.NomeCompleto!, request.DataNascimento!.Value, agora));
        await db.SaveChangesAsync(ct);
        return ParaDto(passageiro);
    }

    public async Task<PassageiroDto> AtivarAsync(long id, CancellationToken ct)
    {
        var passageiro = await passageiros.CarregarAsync(id, ct);
        Executar(() => passageiro.Ativar(relogio.AgoraUtc));
        await db.SaveChangesAsync(ct);
        return ParaDto(passageiro);
    }

    /// <summary>
    /// Decisão aprovada: desativar cancela a solicitação pendente e encerra o vínculo ativo, liberando a vaga.
    /// Reativar o passageiro exige nova solicitação. Bloqueia o passageiro para não correr com uma aprovação.
    /// </summary>
    public async Task<PassageiroDto> DesativarAsync(long id, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var passageiro = await passageiros.CarregarAsync(id, ct);
        await TravaAplicacao.PassageiroAsync(db, passageiro.Id, ct);
        Executar(() => passageiro.Desativar(agora));

        var abertos = await db.Vinculos
            .Where(v => v.PassageiroId == passageiro.Id &&
                        (v.Status == StatusVinculo.PENDENTE || v.Status == StatusVinculo.APROVADO))
            .ToListAsync(ct);

        foreach (var vinculo in abertos)
        {
            var anterior = new { vinculo.Status };
            if (vinculo.Status == StatusVinculo.PENDENTE)
            {
                vinculo.Cancelar(agora);
                auditoria.Registrar(usuario.Id, AcoesAuditoria.VinculoCanceladoPorDesativacao,
                    nameof(VinculoMotoristaPassageiro), vinculo.Id.ToString(), anterior, new { vinculo.Status },
                    "Passageiro desativado pelo responsável.");
            }
            else
            {
                vinculo.Encerrar(usuario.Id, "Passageiro desativado pelo responsável.", agora);
                auditoria.Registrar(usuario.Id, AcoesAuditoria.VinculoEncerrado,
                    nameof(VinculoMotoristaPassageiro), vinculo.Id.ToString(), anterior,
                    new { vinculo.Status, vinculo.DataEncerramento }, vinculo.MotivoEncerramento);
                outbox.Adicionar(TiposEvento.VinculoEncerrado,
                    new { VinculoId = vinculo.Id, vinculo.PassageiroId, vinculo.MotoristaId, Motivo = "PASSAGEIRO_DESATIVADO" },
                    $"{TiposEvento.VinculoEncerrado}:{vinculo.Id}");
                await encerramentoAcompanhamento.EncerrarDoVinculoAsync(vinculo.Id,
                    MotivoEncerramentoAcompanhamento.PASSAGEIRO_DESATIVADO, ct);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflitoException("Um vínculo do passageiro foi alterado por outra operação. Tente novamente.");
        }
        await tx.CommitAsync(ct);
        return ParaDto(passageiro);
    }

    internal static void Executar(Action acao)
    {
        try { acao(); }
        catch (InvalidOperationException ex) { throw new ConflitoException(ex.Message); }
    }
}

internal sealed class EnderecoService(AppDbContext db, PassageirosDoResponsavel passageiros, IRelogio relogio)
    : IEnderecoService
{
    public async Task<EnderecoDto> ObterAsync(long passageiroId, CancellationToken ct) =>
        ParaDto((await passageiros.CarregarAsync(passageiroId, ct)).Endereco)
        ?? throw new NaoEncontradoException("Passageiro sem endereço cadastrado.");

    public async Task<EnderecoDto> CriarAsync(long passageiroId, EnderecoRequest request, CancellationToken ct)
    {
        var dados = Validar(request);
        var passageiro = await passageiros.CarregarAsync(passageiroId, ct);
        if (passageiro.Endereco is not null)
            throw new ConflitoException("Passageiro já possui endereço. Use PUT para atualizar.");

        return await SalvarAsync(passageiro, dados, ct);
    }

    public async Task<EnderecoDto> AtualizarAsync(long passageiroId, EnderecoRequest request, CancellationToken ct)
    {
        var dados = Validar(request);
        var passageiro = await passageiros.CarregarAsync(passageiroId, ct);
        if (passageiro.Endereco is null)
            throw new NaoEncontradoException("Passageiro sem endereço cadastrado. Use POST para cadastrar.");

        // RN-17: sessões de acompanhamento já abertas usam o snapshot e não são afetadas.
        return await SalvarAsync(passageiro, dados, ct);
    }

    private static DadosEndereco Validar(EnderecoRequest request)
    {
        var erros = new Dictionary<string, string[]>();
        return ValidarEndereco(request, erros, prefixo: "") ?? throw new ValidacaoException(erros);
    }

    private async Task<EnderecoDto> SalvarAsync(Passageiro passageiro, DadosEndereco dados, CancellationToken ct)
    {
        PassageiroService.Executar(() => passageiro.DefinirEndereco(dados, relogio.AgoraUtc));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflitoException("Passageiro já possui endereço. Use PUT para atualizar.");
        }
        return ParaDto(passageiro.Endereco)!;
    }
}

/// <summary>RF-08: o motorista autenticado cadastra e edita o próprio (e único) veículo.</summary>
internal sealed class VeiculoService(AppDbContext db, IUsuarioAtual usuario, IRelogio relogio) : IVeiculoService
{
    public async Task<VeiculoDto> ObterAsync(CancellationToken ct)
    {
        var veiculo = await (
                from m in db.Motoristas
                join v in db.Veiculos on m.Id equals v.MotoristaId
                where m.UsuarioId == usuario.Id
                select v)
            .AsNoTracking().SingleOrDefaultAsync(ct);

        return veiculo is null ? throw new NaoEncontradoException("Veículo não cadastrado.") : ParaDto(veiculo);
    }

    public async Task<(VeiculoDto Veiculo, bool Criado)> SalvarAsync(SalvarVeiculoRequest request, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var erros = new Dictionary<string, string[]>();
        var dados = ValidarVeiculo(request, agora, erros);
        if (dados is null) throw new ValidacaoException(erros);
        var (modelo, placa, ano, cor) = dados.Value;

        var motoristaId = await db.Motoristas.Where(m => m.UsuarioId == usuario.Id).Select(m => m.Id)
            .SingleOrDefaultAsync(ct);
        if (motoristaId == 0) throw new NaoEncontradoException("Motorista não encontrado.");

        if (await db.Veiculos.AnyAsync(v => v.Placa == placa && v.MotoristaId != motoristaId, ct))
            throw new ConflitoException("Esta placa já está cadastrada para outro motorista.");

        var veiculo = await db.Veiculos.SingleOrDefaultAsync(v => v.MotoristaId == motoristaId, ct);
        var criado = veiculo is null;
        if (veiculo is null)
        {
            veiculo = new Veiculo(motoristaId, modelo, placa, ano, cor, agora);
            db.Veiculos.Add(veiculo);
        }
        else
        {
            veiculo.Atualizar(modelo, placa, ano, cor, agora);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflitoException("Esta placa já está cadastrada para outro motorista.");
        }

        return (ParaDto(veiculo), criado);
    }

    private static VeiculoDto ParaDto(Veiculo v) =>
        new(v.Id, v.Modelo, v.Placa, v.Ano, v.Cor, v.DataCadastro, v.DataAtualizacao);
}
