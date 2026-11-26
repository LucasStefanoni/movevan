using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Administration.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.SchoolTransport.Domain;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.SchoolTransport.Application;

public interface IVinculoService
{
    Task<VinculoDto> SolicitarAsync(SolicitarVinculoRequest request, CancellationToken ct);
    Task<IReadOnlyList<VinculoDto>> ListarAsync(CancellationToken ct);
    Task<IReadOnlyList<VinculoDto>> ListarDoPassageiroAsync(long passageiroId, CancellationToken ct);
    Task<VinculoDto> ObterAsync(long id, CancellationToken ct);
    Task<VinculoDto> CancelarAsync(long id, CancellationToken ct);
}

/// <summary>Vínculos vistos e solicitados pelo responsável autenticado (adendo 19.3).</summary>
internal sealed class VinculoService(
    AppDbContext db,
    PassageirosDoResponsavel passageiros,
    IUsuarioAtual usuario,
    IParametrosSistema parametros,
    IOutbox outbox,
    IRelogio relogio) : IVinculoService
{
    public async Task<VinculoDto> SolicitarAsync(SolicitarVinculoRequest request, CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        if (request.PassageiroId is null) erros["passageiroId"] = ["Passageiro obrigatório."];
        var codigo = request.CodigoMotorista?.Trim();
        if (codigo is null || codigo.Length != 4 || !codigo.All(char.IsAsciiDigit) || codigo == "0000")
            erros["codigoMotorista"] = ["Código do motorista deve ter 4 dígitos."];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Valida que o passageiro pertence ao responsável do JWT (nunca a um ID enviado pelo app).
        var passageiro = await passageiros.CarregarAsync(request.PassageiroId!.Value, ct);
        await TravaAplicacao.PassageiroAsync(db, passageiro.Id, ct);

        if (!passageiro.Ativo) throw new ConflitoException("Passageiro inativo. Reative antes de solicitar vínculo.");
        if (passageiro.Endereco is null)
            throw new ConflitoException("Cadastre o endereço e o ponto de embarque do passageiro antes de solicitar vínculo.");

        // Mesma resposta para código inexistente ou motorista indisponível: não revela a situação do motorista.
        var motoristaId = await (
                from c in db.CodigosMotorista
                join m in db.Motoristas on c.MotoristaId equals m.Id
                join u in db.Usuarios on m.UsuarioId equals u.Id
                where c.Codigo == codigo && u.StatusCadastro == StatusCadastro.APROVADO
                select (long?)m.Id)
            .SingleOrDefaultAsync(ct)
            ?? throw new NaoEncontradoException("Código de motorista não encontrado ou motorista indisponível.");

        var abertos = await db.Vinculos.AsNoTracking()
            .Where(v => v.PassageiroId == passageiro.Id &&
                        (v.Status == StatusVinculo.PENDENTE || v.Status == StatusVinculo.APROVADO))
            .Select(v => new { v.Status, v.MotoristaId })
            .ToListAsync(ct);

        if (abertos.Any(v => v.Status == StatusVinculo.PENDENTE))
            throw new ConflitoException("Já existe solicitação pendente para este passageiro. Cancele-a antes de pedir outra.");
        if (abertos.Any(v => v.Status == StatusVinculo.APROVADO && v.MotoristaId == motoristaId))
            throw new ConflitoException("O passageiro já está vinculado a este motorista.");

        // RN-05: checagem antecipada; a aprovação revalida sob bloqueio.
        var capacidade = await parametros.ObterInteiroAsync(CatalogoParametros.MaxPassageirosPorMotorista, ct);
        var ocupacao = await db.Vinculos.CountAsync(v => v.MotoristaId == motoristaId && v.Status == StatusVinculo.APROVADO, ct);
        if (ocupacao >= capacidade) throw new ConflitoException("O motorista não possui vagas disponíveis.");

        var vinculo = new VinculoMotoristaPassageiro(motoristaId, passageiro.Id, usuario.Id, relogio.AgoraUtc);
        db.Vinculos.Add(vinculo);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflitoException("Já existe solicitação pendente para este passageiro.");
        }

        outbox.Adicionar(TiposEvento.VinculoSolicitado,
            new { VinculoId = vinculo.Id, vinculo.PassageiroId, vinculo.MotoristaId, EhTroca = abertos.Count > 0 },
            $"{TiposEvento.VinculoSolicitado}:{vinculo.Id}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await ObterAsync(vinculo.Id, ct);
    }

    public async Task<IReadOnlyList<VinculoDto>> ListarAsync(CancellationToken ct) =>
        await Projetar(DoResponsavel()).ToListAsync(ct);

    public async Task<IReadOnlyList<VinculoDto>> ListarDoPassageiroAsync(long passageiroId, CancellationToken ct)
    {
        await passageiros.CarregarAsync(passageiroId, ct); // 404 se não for do responsável
        return await Projetar(DoResponsavel().Where(v => v.PassageiroId == passageiroId)).ToListAsync(ct);
    }

    public async Task<VinculoDto> ObterAsync(long id, CancellationToken ct) =>
        await Projetar(DoResponsavel().Where(v => v.Id == id)).SingleOrDefaultAsync(ct)
        ?? throw new NaoEncontradoException("Vínculo não encontrado.");

    public async Task<VinculoDto> CancelarAsync(long id, CancellationToken ct)
    {
        var vinculo = await DoResponsavel().SingleOrDefaultAsync(v => v.Id == id, ct)
                      ?? throw new NaoEncontradoException("Vínculo não encontrado.");
        try
        {
            vinculo.Cancelar(relogio.AgoraUtc);
            await db.SaveChangesAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            throw new ConflitoException(ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Cancelamento durante uma aprovação (adendo 25.3): quem gravou primeiro vence.
            throw new ConflitoException("A solicitação já foi decidida pelo administrador.");
        }
        return await ObterAsync(id, ct);
    }

    /// <summary>Vínculos de passageiros do responsável autenticado.</summary>
    private IQueryable<VinculoMotoristaPassageiro> DoResponsavel() =>
        from v in db.Vinculos
        join p in db.Passageiros on v.PassageiroId equals p.Id
        where p.ResponsavelUsuarioId == usuario.Id
        select v;

    private IQueryable<VinculoDto> Projetar(IQueryable<VinculoMotoristaPassageiro> query) =>
        from v in query.AsNoTracking()
        join p in db.Passageiros on v.PassageiroId equals p.Id
        join m in db.Motoristas on v.MotoristaId equals m.Id
        join u in db.Usuarios on m.UsuarioId equals u.Id
        join c in db.CodigosMotorista on m.Id equals c.MotoristaId
        join ve in db.Veiculos on m.Id equals ve.MotoristaId into veiculos
        from ve in veiculos.DefaultIfEmpty()
        orderby v.DataSolicitacao descending, v.Id descending
        select new VinculoDto(
            v.Id, p.Id, p.NomeCompleto, c.Codigo, v.Status, v.DataSolicitacao, v.DataAprovacao, v.DataRejeicao,
            v.MotivoRejeicao, v.DataCancelamento, v.DataEncerramento, v.MotivoEncerramento,
            v.Status == StatusVinculo.APROVADO
                ? new MotoristaParaResponsavelDto(u.NomeCompleto, u.Telefone,
                    ve == null ? null : new VeiculoResumoDto(ve.Modelo, ve.Cor, ve.Placa))
                : null);
}
