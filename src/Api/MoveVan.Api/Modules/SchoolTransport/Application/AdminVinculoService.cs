using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Authentication;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.SchoolTransport.Application;

public interface IAdminVinculoService
{
    Task<PaginaResultado<VinculoResumoAdminDto>> ListarAsync(FiltroVinculosAdmin filtro, CancellationToken ct);
    Task<VinculoDetalheAdminDto> ObterAsync(long id, CancellationToken ct);
    Task<VinculoDetalheAdminDto> AprovarAsync(long id, CancellationToken ct);
    Task<VinculoDetalheAdminDto> RejeitarAsync(long id, DecisaoVinculoRequest request, CancellationToken ct);
    Task<VinculoDetalheAdminDto> EncerrarAsync(long id, DecisaoVinculoRequest request, CancellationToken ct);
}

/// <summary>RF-10, RN-04 a RN-07: decisões administrativas sobre vínculos (adendo 19.4).</summary>
internal sealed class AdminVinculoService(
    AppDbContext db,
    IUsuarioAtual administrador,
    IParametrosSistema parametros,
    IAuditoria auditoria,
    IOutbox outbox,
    IEncerramentoAcompanhamento encerramentoAcompanhamento,
    IRelogio relogio) : IAdminVinculoService
{
    private const string Entidade = nameof(VinculoMotoristaPassageiro);

    public async Task<PaginaResultado<VinculoResumoAdminDto>> ListarAsync(FiltroVinculosAdmin filtro, CancellationToken ct)
    {
        var pagina = new PaginaRequest(filtro.Pagina, filtro.TamanhoPagina);
        var query =
            from v in db.Vinculos.AsNoTracking()
            join p in db.Passageiros on v.PassageiroId equals p.Id
            join r in db.Usuarios on p.ResponsavelUsuarioId equals r.Id
            join m in db.Motoristas on v.MotoristaId equals m.Id
            join mu in db.Usuarios on m.UsuarioId equals mu.Id
            join c in db.CodigosMotorista on m.Id equals c.MotoristaId
            select new { v, p, r, m, mu, c };

        if (filtro.Status is { } status) query = query.Where(x => x.v.Status == status);
        if (filtro.MotoristaId is { } motoristaId) query = query.Where(x => x.v.MotoristaId == motoristaId);
        if (filtro.PassageiroId is { } passageiroId) query = query.Where(x => x.v.PassageiroId == passageiroId);
        if (!string.IsNullOrWhiteSpace(filtro.CodigoMotorista))
            query = query.Where(x => x.c.Codigo == filtro.CodigoMotorista.Trim());

        var total = await query.CountAsync(ct);
        query = filtro.Ordem == OrdemVinculos.RECENTES
            ? query.OrderByDescending(x => x.v.DataSolicitacao).ThenByDescending(x => x.v.Id)
            : query.OrderBy(x => x.v.DataSolicitacao).ThenBy(x => x.v.Id);
        var itens = await query
            .Skip(pagina.Skip).Take(pagina.TamanhoNormalizado)
            .Select(x => new VinculoResumoAdminDto(
                x.v.Id, x.v.Status, x.v.DataSolicitacao, x.p.Id, x.p.NomeCompleto, x.r.Id, x.r.NomeCompleto,
                x.m.Id, x.mu.NomeCompleto, x.c.Codigo,
                x.v.Status == StatusVinculo.PENDENTE && db.Vinculos.Any(o =>
                    o.PassageiroId == x.v.PassageiroId && o.Status == StatusVinculo.APROVADO)))
            .ToListAsync(ct);

        return new PaginaResultado<VinculoResumoAdminDto>(itens, pagina.PaginaNormalizada, pagina.TamanhoNormalizado, total);
    }

    public async Task<VinculoDetalheAdminDto> ObterAsync(long id, CancellationToken ct)
    {
        var v = await db.Vinculos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException("Vínculo não encontrado.");

        var passageiro = await db.Passageiros.AsNoTracking().Include(p => p.Endereco).SingleAsync(p => p.Id == v.PassageiroId, ct);
        var responsavel = await Pessoa(passageiro.ResponsavelUsuarioId, ct);
        var motorista = await MotoristaAsync(v.MotoristaId, ct);

        var atual = await (
                from a in db.Vinculos.AsNoTracking()
                join m in db.Motoristas on a.MotoristaId equals m.Id
                join u in db.Usuarios on m.UsuarioId equals u.Id
                join c in db.CodigosMotorista on m.Id equals c.MotoristaId
                where a.PassageiroId == v.PassageiroId && a.Status == StatusVinculo.APROVADO && a.Id != v.Id
                select new VinculoAtualDto(a.Id, m.Id, u.NomeCompleto, c.Codigo, a.DataAprovacao))
            .SingleOrDefaultAsync(ct);

        return new VinculoDetalheAdminDto(
            v.Id, v.Status, v.DataSolicitacao,
            new PassageiroAdminDto(passageiro.Id, passageiro.NomeCompleto, passageiro.DataNascimento, passageiro.Ativo,
                ValidacoesSchoolTransport.ParaDto(passageiro.Endereco)),
            responsavel, motorista, atual,
            EhTroca: v.Status == StatusVinculo.PENDENTE && atual is not null,
            v.DataAprovacao, v.AprovadoPorUsuarioId, v.VinculoSubstituidoId,
            v.DataRejeicao, v.RejeitadoPorUsuarioId, v.MotivoRejeicao,
            v.DataCancelamento, v.DataEncerramento, v.EncerradoPorUsuarioId, v.MotivoEncerramento);
    }

    /// <summary>
    /// Aprovação com revalidação transacional (spec 5.2 item 6, adendo 26.2). Bloqueia passageiro e motorista
    /// (nessa ordem) para que capacidade e unicidade não sofram corrida entre administradores.
    /// Em uma troca (RN-07), o vínculo anterior é encerrado na mesma transação.
    /// </summary>
    public async Task<VinculoDetalheAdminDto> AprovarAsync(long id, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var vinculo = await db.Vinculos.SingleOrDefaultAsync(v => v.Id == id, ct)
                      ?? throw new NaoEncontradoException("Vínculo não encontrado.");
        await TravaAplicacao.PassageiroAsync(db, vinculo.PassageiroId, ct);
        await TravaAplicacao.MotoristaAsync(db, vinculo.MotoristaId, ct);

        // Relê depois dos bloqueios: o status pode ter mudado (cancelamento, outra decisão).
        await db.Entry(vinculo).ReloadAsync(ct);
        if (vinculo.Status != StatusVinculo.PENDENTE)
            throw new ConflitoException($"Solicitação já está {vinculo.Status}.");

        // Revalidações: propriedade, situação do passageiro, do responsável e do motorista.
        var passageiro = await db.Passageiros.Include(p => p.Endereco).SingleAsync(p => p.Id == vinculo.PassageiroId, ct);
        if (passageiro.ResponsavelUsuarioId != vinculo.SolicitadoPorUsuarioId)
            throw new ConflitoException("O passageiro não pertence mais ao responsável que fez a solicitação.");
        if (!passageiro.Ativo) throw new ConflitoException("Passageiro inativo.");
        if (passageiro.Endereco is null) throw new ConflitoException("Passageiro sem ponto de embarque.");

        var statusResponsavel = await db.Usuarios.Where(u => u.Id == passageiro.ResponsavelUsuarioId)
            .Select(u => u.StatusCadastro).SingleAsync(ct);
        if (statusResponsavel != StatusCadastro.APROVADO)
            throw new ConflitoException($"Responsável não está aprovado (status {statusResponsavel}).");

        var statusMotorista = await (
                from m in db.Motoristas
                join u in db.Usuarios on m.UsuarioId equals u.Id
                where m.Id == vinculo.MotoristaId
                select u.StatusCadastro)
            .SingleAsync(ct);
        if (statusMotorista != StatusCadastro.APROVADO)
            throw new ConflitoException($"Motorista não está aprovado (status {statusMotorista}).");

        var capacidade = await parametros.ObterInteiroAsync(CatalogoParametros.MaxPassageirosPorMotorista, ct);
        var ocupacao = await db.Vinculos.CountAsync(v => v.MotoristaId == vinculo.MotoristaId && v.Status == StatusVinculo.APROVADO, ct);
        if (ocupacao >= capacidade)
            throw new ConflitoException($"Capacidade do motorista esgotada ({ocupacao}/{capacidade}).");

        // RN-07: troca de motorista.
        var anterior = await db.Vinculos.SingleOrDefaultAsync(
            v => v.PassageiroId == vinculo.PassageiroId && v.Status == StatusVinculo.APROVADO, ct);
        if (anterior is not null)
        {
            if (anterior.MotoristaId == vinculo.MotoristaId)
                throw new ConflitoException("O passageiro já está vinculado a este motorista.");

            anterior.Encerrar(administrador.Id, $"Troca de motorista aprovada (nova solicitação {vinculo.Id}).", agora);
            auditoria.Registrar(administrador.Id, AcoesAuditoria.VinculoEncerrado, Entidade, anterior.Id.ToString(),
                new { Status = StatusVinculo.APROVADO }, new { anterior.Status, anterior.DataEncerramento },
                anterior.MotivoEncerramento);
            outbox.Adicionar(TiposEvento.VinculoEncerrado,
                new { VinculoId = anterior.Id, anterior.PassageiroId, anterior.MotoristaId, Motivo = "TROCA" },
                $"{TiposEvento.VinculoEncerrado}:{anterior.Id}");
            // Adendo 22, passo 2: encerra o acompanhamento do vínculo anterior na mesma transação.
            await encerramentoAcompanhamento.EncerrarDoVinculoAsync(anterior.Id,
                MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO, ct);
            // Grava o encerramento antes: o índice único de APROVADO por passageiro é checado por instrução.
            await SalvarAsync(ct);
        }

        vinculo.Aprovar(administrador.Id, anterior?.Id, agora);
        auditoria.Registrar(administrador.Id,
            anterior is null ? AcoesAuditoria.VinculoAprovado : AcoesAuditoria.TrocaMotoristaAprovada,
            Entidade, vinculo.Id.ToString(),
            new { Status = StatusVinculo.PENDENTE },
            new { vinculo.Status, vinculo.DataAprovacao, vinculo.MotoristaId, VinculoSubstituidoId = anterior?.Id });
        outbox.Adicionar(TiposEvento.VinculoAprovado,
            new { VinculoId = vinculo.Id, vinculo.PassageiroId, vinculo.MotoristaId, VinculoSubstituidoId = anterior?.Id },
            $"{TiposEvento.VinculoAprovado}:{vinculo.Id}");

        await SalvarAsync(ct);
        await tx.CommitAsync(ct);
        return await ObterAsync(id, ct);
    }

    public async Task<VinculoDetalheAdminDto> RejeitarAsync(long id, DecisaoVinculoRequest request, CancellationToken ct)
    {
        var motivo = ValidarMotivo(request.Motivo);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var vinculo = await db.Vinculos.SingleOrDefaultAsync(v => v.Id == id, ct)
                      ?? throw new NaoEncontradoException("Vínculo não encontrado.");
        Executar(() => vinculo.Rejeitar(administrador.Id, motivo, relogio.AgoraUtc));

        // Rejeição não altera o vínculo atual do passageiro (spec 5.3).
        auditoria.Registrar(administrador.Id, AcoesAuditoria.VinculoRejeitado, Entidade, vinculo.Id.ToString(),
            new { Status = StatusVinculo.PENDENTE }, new { vinculo.Status, vinculo.DataRejeicao }, motivo);
        outbox.Adicionar(TiposEvento.VinculoRejeitado,
            new { VinculoId = vinculo.Id, vinculo.PassageiroId, vinculo.MotoristaId, Motivo = motivo },
            $"{TiposEvento.VinculoRejeitado}:{vinculo.Id}");

        await SalvarAsync(ct);
        await tx.CommitAsync(ct);
        return await ObterAsync(id, ct);
    }

    /// <summary>Encerramento administrativo (spec 5.3): registra data, ator e motivo.</summary>
    public async Task<VinculoDetalheAdminDto> EncerrarAsync(long id, DecisaoVinculoRequest request, CancellationToken ct)
    {
        var motivo = ValidarMotivo(request.Motivo);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var vinculo = await db.Vinculos.SingleOrDefaultAsync(v => v.Id == id, ct)
                      ?? throw new NaoEncontradoException("Vínculo não encontrado.");
        await TravaAplicacao.PassageiroAsync(db, vinculo.PassageiroId, ct);
        Executar(() => vinculo.Encerrar(administrador.Id, motivo, relogio.AgoraUtc));

        auditoria.Registrar(administrador.Id, AcoesAuditoria.VinculoEncerrado, Entidade, vinculo.Id.ToString(),
            new { Status = StatusVinculo.APROVADO }, new { vinculo.Status, vinculo.DataEncerramento }, motivo);
        outbox.Adicionar(TiposEvento.VinculoEncerrado,
            new { VinculoId = vinculo.Id, vinculo.PassageiroId, vinculo.MotoristaId, Motivo = "ADMINISTRATIVO" },
            $"{TiposEvento.VinculoEncerrado}:{vinculo.Id}");
        // Spec 5.3: encerra os acompanhamentos; sem sessão aberta, a leitura de GPS fica bloqueada.
        await encerramentoAcompanhamento.EncerrarDoVinculoAsync(vinculo.Id,
            MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO, ct);

        await SalvarAsync(ct);
        await tx.CommitAsync(ct);
        return await ObterAsync(id, ct);
    }

    private async Task<PessoaAdminDto> Pessoa(long usuarioId, CancellationToken ct) =>
        await db.Usuarios.AsNoTracking().Where(u => u.Id == usuarioId)
            .Select(u => new PessoaAdminDto(u.Id, u.NomeCompleto, u.Email, u.Telefone, u.StatusCadastro))
            .SingleAsync(ct);

    private async Task<MotoristaAdminDto> MotoristaAsync(long motoristaId, CancellationToken ct)
    {
        var m = await db.Motoristas.AsNoTracking().SingleAsync(x => x.Id == motoristaId, ct);
        var codigo = await db.CodigosMotorista.Where(c => c.MotoristaId == motoristaId).Select(c => c.Codigo).SingleAsync(ct);
        var veiculo = await db.Veiculos.AsNoTracking().Where(v => v.MotoristaId == motoristaId)
            .Select(v => new VeiculoResumoDto(v.Modelo, v.Cor, v.Placa)).SingleOrDefaultAsync(ct);
        var ativos = await db.Vinculos.CountAsync(v => v.MotoristaId == motoristaId && v.Status == StatusVinculo.APROVADO, ct);
        var capacidade = await parametros.ObterInteiroAsync(CatalogoParametros.MaxPassageirosPorMotorista, ct);
        return new MotoristaAdminDto(m.Id, await Pessoa(m.UsuarioId, ct), codigo, veiculo, ativos, capacidade);
    }

    private static string ValidarMotivo(string? motivo)
    {
        var limpo = motivo?.Trim() ?? "";
        if (limpo.Length is < VinculoMotoristaPassageiro.MotivoMinimo or > VinculoMotoristaPassageiro.MotivoMaximo)
            throw new ValidacaoException("motivo",
                $"Motivo obrigatório, entre {VinculoMotoristaPassageiro.MotivoMinimo} e {VinculoMotoristaPassageiro.MotivoMaximo} caracteres.");
        return limpo;
    }

    private static void Executar(Action acao)
    {
        try { acao(); }
        catch (InvalidOperationException ex) { throw new ConflitoException(ex.Message); }
    }

    private async Task SalvarAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflitoException("A solicitação foi alterada por outra operação (cancelamento ou outra decisão).");
        }
    }
}
