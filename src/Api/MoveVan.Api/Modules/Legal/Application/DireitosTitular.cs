using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Authentication;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Legal.Application;

// ============================================================ contratos

public sealed record AceiteExportadoDto(TipoDocumentoLegal TipoDocumento, string Versao, DateTime DataHoraAceite, string? IpOrigem,
    DateTime? RevogadoEm);

public sealed record VinculoExportadoDto(long Id, string Passageiro, StatusVinculo Status, DateTime DataSolicitacao,
    DateTime? DataAprovacao, DateTime? DataEncerramento, string? Motorista, string? CodigoMotorista);

public sealed record AcompanhamentoExportadoDto(long Id, string Passageiro, StatusAcompanhamento Status, DateTime DataInicio,
    DateTime? DataFim, string DestinoEnderecoSnapshot);

public sealed record CompartilhamentoExportadoDto(long Id, DateTime DataInicio, DateTime? DataFim,
    IReadOnlyList<PontoExportadoDto> Localizacoes);

public sealed record PontoExportadoDto(decimal Latitude, decimal Longitude, decimal? PrecisaoMetros, DateTime DataCaptura);

public sealed record NotificacaoExportadaDto(string Titulo, string Mensagem, DateTime DataCriacao, DateTime? DataLeitura);

public sealed record DispositivoExportadoDto(string Plataforma, DateTime DataRegistro, bool Ativo);

public sealed record SessaoExportadaDto(DateTime CriadoEm, DateTime ExpiraEm, DateTime? RevogadoEm, string? Dispositivo, string? Ip);

public sealed record SolicitacaoTitularDto(long Id, TipoSolicitacaoTitular Tipo, string? Detalhes, StatusSolicitacaoTitular Status,
    DateTime DataSolicitacao, DateTime? DataConclusao, string? Resposta);

/// <summary>LGPD art. 18, II e V: acesso e portabilidade, em formato estruturado (JSON).</summary>
public sealed record ExportacaoDadosDto(
    DateTime GeradoEm,
    string Observacao,
    PerfilDto Perfil,
    IReadOnlyList<AceiteExportadoDto> AceitesLegais,
    IReadOnlyList<PassageiroDto> Passageiros,
    IReadOnlyList<VinculoExportadoDto> Vinculos,
    IReadOnlyList<AcompanhamentoExportadoDto> Acompanhamentos,
    VeiculoDto? Veiculo,
    IReadOnlyList<CompartilhamentoExportadoDto> Compartilhamentos,
    IReadOnlyList<NotificacaoExportadaDto> Notificacoes,
    IReadOnlyList<DispositivoExportadoDto> Dispositivos,
    IReadOnlyList<SessaoExportadaDto> Sessoes,
    IReadOnlyList<SolicitacaoTitularDto> SolicitacoesTitular);

public sealed record CriarSolicitacaoTitularRequest(TipoSolicitacaoTitular? Tipo, string? Detalhes);

public sealed record ConcluirSolicitacaoTitularRequest(bool? Atendida, string? Resposta);

public sealed record SolicitacaoTitularAdminDto(long Id, long UsuarioId, string NomeCompleto, string Email,
    TipoSolicitacaoTitular Tipo, string? Detalhes, StatusSolicitacaoTitular Status, DateTime DataSolicitacao,
    DateTime? DataConclusao, long? ConcluidaPorUsuarioId, string? Resposta);

// ============================================================ titular

public interface IDireitosTitularService
{
    Task<ExportacaoDadosDto> ExportarAsync(CancellationToken ct);
    Task<IReadOnlyList<SolicitacaoTitularDto>> ListarSolicitacoesAsync(CancellationToken ct);
    Task<SolicitacaoTitularDto> SolicitarAsync(CriarSolicitacaoTitularRequest request, CancellationToken ct);
}

internal sealed class DireitosTitularService(
    AppDbContext db,
    IUsuarioAtual usuario,
    IPerfilService perfis,
    IAuditoria auditoria,
    IOutbox outbox,
    IRelogio relogio) : IDireitosTitularService
{
    private const string Observacao =
        "Dados pessoais mantidos pelo MoveVan sobre você na data da geração. O histórico de GPS é guardado por " +
        "poucos dias e apagado automaticamente; registros de auditoria seguem prazo próprio definido em lei e não " +
        "constam aqui. Para corrigir, excluir ou pedir informações, use as solicitações do titular no app.";

    public async Task<ExportacaoDadosDto> ExportarAsync(CancellationToken ct)
    {
        var id = usuario.Id;
        var perfil = await perfis.ObterAsync(id, ct);

        var aceites = await (
                from a in db.AceitesDocumento.AsNoTracking()
                join d in db.DocumentosLegais on a.DocumentoLegalId equals d.Id
                where a.UsuarioId == id
                orderby a.DataHoraAceite
                select new AceiteExportadoDto(d.TipoDocumento, d.Versao, a.DataHoraAceite, a.IpOrigem, a.RevogadoEm))
            .ToListAsync(ct);

        var passageiros = (await db.Passageiros.AsNoTracking().Include(p => p.Endereco)
                .Where(p => p.ResponsavelUsuarioId == id).OrderBy(p => p.Id).ToListAsync(ct))
            .Select(ValidacoesSchoolTransport.ParaDto).ToList();

        // Vínculos dos passageiros do responsável e vínculos em que o usuário é o motorista.
        var vinculos = await (
                from v in db.Vinculos.AsNoTracking()
                join p in db.Passageiros on v.PassageiroId equals p.Id
                join m in db.Motoristas on v.MotoristaId equals m.Id
                join mu in db.Usuarios on m.UsuarioId equals mu.Id
                join c in db.CodigosMotorista on m.Id equals c.MotoristaId
                where p.ResponsavelUsuarioId == id || m.UsuarioId == id
                orderby v.DataSolicitacao
                // Mesma regra de privacidade do app: dados do motorista só se o vínculo chegou a ser aprovado.
                select new VinculoExportadoDto(v.Id, p.NomeCompleto, v.Status, v.DataSolicitacao, v.DataAprovacao, v.DataEncerramento,
                    v.DataAprovacao != null || m.UsuarioId == id ? mu.NomeCompleto : null,
                    v.DataAprovacao != null || m.UsuarioId == id ? c.Codigo : null))
            .ToListAsync(ct);

        var acompanhamentos = await (
                from s in db.SessoesAcompanhamento.AsNoTracking()
                join v in db.Vinculos on s.VinculoId equals v.Id
                join p in db.Passageiros on v.PassageiroId equals p.Id
                where p.ResponsavelUsuarioId == id
                orderby s.DataInicio
                select new AcompanhamentoExportadoDto(s.Id, p.NomeCompleto, s.Status, s.DataInicio, s.DataFim, s.DestinoEnderecoSnapshot))
            .ToListAsync(ct);

        var motoristaId = await db.Motoristas.Where(m => m.UsuarioId == id).Select(m => (long?)m.Id).SingleOrDefaultAsync(ct);
        VeiculoDto? veiculo = null;
        var compartilhamentos = new List<CompartilhamentoExportadoDto>();
        if (motoristaId is { } mid)
        {
            veiculo = await db.Veiculos.AsNoTracking().Where(v => v.MotoristaId == mid)
                .Select(v => new VeiculoDto(v.Id, v.Modelo, v.Placa, v.Ano, v.Cor, v.DataCadastro, v.DataAtualizacao))
                .SingleOrDefaultAsync(ct);

            var sessoesGps = await db.SessoesCompartilhamento.AsNoTracking().Where(s => s.MotoristaId == mid)
                .OrderBy(s => s.DataInicio).ToListAsync(ct);
            var ids = sessoesGps.Select(s => s.Id).ToList();
            var pontos = (await db.Localizacoes.AsNoTracking().Where(l => ids.Contains(l.SessaoCompartilhamentoId))
                    .OrderBy(l => l.DataCaptura).ToListAsync(ct))
                .ToLookup(l => l.SessaoCompartilhamentoId);
            compartilhamentos = sessoesGps.Select(s => new CompartilhamentoExportadoDto(s.Id, s.DataInicio, s.DataFim,
                pontos[s.Id].Select(l => new PontoExportadoDto(l.Latitude, l.Longitude, l.PrecisaoMetros, l.DataCaptura)).ToList())).ToList();
        }

        var notificacoes = await db.Notificacoes.AsNoTracking().Where(n => n.UsuarioId == id).OrderBy(n => n.DataCriacao)
            .Select(n => new NotificacaoExportadaDto(n.Titulo, n.Mensagem, n.DataCriacao, n.DataLeitura)).ToListAsync(ct);
        // O token FCM não é exportado: é um identificador técnico do aparelho, sem utilidade para o titular.
        var dispositivos = (await db.Dispositivos.AsNoTracking().Where(d => d.UsuarioId == id)
                .Select(d => new { d.Plataforma, d.DataRegistro, d.Ativo }).ToListAsync(ct))
            .Select(d => new DispositivoExportadoDto(d.Plataforma.ToString(), d.DataRegistro, d.Ativo)).ToList();
        var sessoes = await db.SessoesAutenticacao.AsNoTracking().Where(s => s.UsuarioId == id).OrderBy(s => s.CriadoEm)
            .Select(s => new SessaoExportadaDto(s.CriadoEm, s.ExpiraEm, s.RevogadoEm, s.Dispositivo, s.Ip)).ToListAsync(ct);

        auditoria.Registrar(id, AcoesAuditoria.ExportacaoDados, "Usuario", id.ToString());
        await db.SaveChangesAsync(ct);

        return new ExportacaoDadosDto(relogio.AgoraUtc, Observacao, perfil, aceites, passageiros, vinculos, acompanhamentos, veiculo,
            compartilhamentos, notificacoes, dispositivos, sessoes, await ListarSolicitacoesAsync(ct));
    }

    public async Task<IReadOnlyList<SolicitacaoTitularDto>> ListarSolicitacoesAsync(CancellationToken ct) =>
        await db.SolicitacoesTitular.AsNoTracking().Where(s => s.UsuarioId == usuario.Id)
            .OrderByDescending(s => s.DataSolicitacao)
            .Select(s => new SolicitacaoTitularDto(s.Id, s.Tipo, s.Detalhes, s.Status, s.DataSolicitacao, s.DataConclusao, s.Resposta))
            .ToListAsync(ct);

    public async Task<SolicitacaoTitularDto> SolicitarAsync(CriarSolicitacaoTitularRequest request, CancellationToken ct)
    {
        if (request.Tipo is not { } tipo) throw new ValidacaoException("tipo", "Tipo de solicitação obrigatório.");
        if (request.Detalhes?.Trim().Length > SolicitacaoTitular.TextoMaximo)
            throw new ValidacaoException("detalhes", $"Máximo de {SolicitacaoTitular.TextoMaximo} caracteres.");

        var solicitacao = new SolicitacaoTitular(usuario.Id, tipo, request.Detalhes, relogio.AgoraUtc);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.SolicitacoesTitular.Add(solicitacao);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflitoException("Você já tem uma solicitação deste tipo em análise.");
        }

        auditoria.Registrar(usuario.Id, AcoesAuditoria.SolicitacaoTitularCriada, nameof(SolicitacaoTitular), solicitacao.Id.ToString(),
            valoresNovos: new { solicitacao.Tipo });
        outbox.Adicionar(TiposEvento.SolicitacaoTitularCriada, new { SolicitacaoId = solicitacao.Id, solicitacao.Tipo },
            $"{TiposEvento.SolicitacaoTitularCriada}:{solicitacao.Id}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new SolicitacaoTitularDto(solicitacao.Id, solicitacao.Tipo, solicitacao.Detalhes, solicitacao.Status,
            solicitacao.DataSolicitacao, null, null);
    }
}

// ============================================================ administrador

public interface ISolicitacoesTitularAdminService
{
    Task<PaginaResultado<SolicitacaoTitularAdminDto>> ListarAsync(StatusSolicitacaoTitular? status, int pagina, int tamanhoPagina,
        CancellationToken ct);
    Task<SolicitacaoTitularAdminDto> ConcluirAsync(long id, ConcluirSolicitacaoTitularRequest request, CancellationToken ct);
}

internal sealed class SolicitacoesTitularAdminService(
    AppDbContext db,
    IUsuarioAtual administrador,
    IAuditoria auditoria,
    IOutbox outbox,
    IExclusaoContaService exclusaoConta,
    IRelogio relogio) : ISolicitacoesTitularAdminService
{
    public async Task<PaginaResultado<SolicitacaoTitularAdminDto>> ListarAsync(StatusSolicitacaoTitular? status, int pagina,
        int tamanhoPagina, CancellationToken ct)
    {
        var p = new PaginaRequest(pagina, tamanhoPagina);
        // Filtra e ordena a entidade antes de projetar: o EF não traduz filtros sobre records criados por construtor.
        var query = db.SolicitacoesTitular.AsNoTracking();
        if (status is { } s) query = query.Where(x => x.Status == s);
        var total = await query.CountAsync(ct);
        var paginaAtual = query.OrderBy(x => x.DataSolicitacao).ThenBy(x => x.Id).Skip(p.Skip).Take(p.TamanhoNormalizado);
        var itens = await Projetar(paginaAtual).ToListAsync(ct);
        return new PaginaResultado<SolicitacaoTitularAdminDto>(itens, p.PaginaNormalizada, p.TamanhoNormalizado, total);
    }

    public async Task<SolicitacaoTitularAdminDto> ConcluirAsync(long id, ConcluirSolicitacaoTitularRequest request, CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        if (request.Atendida is null) erros["atendida"] = ["Informe se a solicitação foi atendida ou recusada."];
        var resposta = request.Resposta?.Trim() ?? "";
        if (resposta.Length is < SolicitacaoTitular.RespostaMinima or > SolicitacaoTitular.TextoMaximo)
            erros["resposta"] = [$"Resposta obrigatória, entre {SolicitacaoTitular.RespostaMinima} e {SolicitacaoTitular.TextoMaximo} caracteres."];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var solicitacao = await db.SolicitacoesTitular.SingleOrDefaultAsync(s => s.Id == id, ct)
                          ?? throw new NaoEncontradoException("Solicitação não encontrada.");
        try
        {
            solicitacao.Concluir(request.Atendida!.Value, resposta, administrador.Id, relogio.AgoraUtc);
        }
        catch (InvalidOperationException ex)
        {
            throw new ConflitoException(ex.Message);
        }

        // LGPD art. 18 VI: atender uma exclusão elimina/anonimiza a conta na mesma transação.
        if (solicitacao is { Tipo: TipoSolicitacaoTitular.EXCLUSAO, Status: StatusSolicitacaoTitular.ATENDIDA })
        {
            var r = await exclusaoConta.ExcluirAsync(solicitacao.UsuarioId, administrador.Id, ct);
            auditoria.Registrar(administrador.Id, AcoesAuditoria.ContaExcluidaTitular, "Usuario", r.UsuarioId.ToString(),
                valoresNovos: new { r.Tipo, r.VinculosEncerrados, r.PassageirosAnonimizados, r.CompartilhamentoEncerrado, SolicitacaoId = id });
        }

        auditoria.Registrar(administrador.Id, AcoesAuditoria.SolicitacaoTitularConcluida, nameof(SolicitacaoTitular), id.ToString(),
            new { Status = StatusSolicitacaoTitular.ABERTA }, new { solicitacao.Status, solicitacao.Tipo }, resposta);
        outbox.Adicionar(TiposEvento.SolicitacaoTitularConcluida,
            new { SolicitacaoId = id, solicitacao.UsuarioId, solicitacao.Tipo, solicitacao.Status, Resposta = resposta },
            $"{TiposEvento.SolicitacaoTitularConcluida}:{id}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await Projetar(db.SolicitacoesTitular.AsNoTracking().Where(s => s.Id == id)).SingleAsync(ct);
    }

    private IQueryable<SolicitacaoTitularAdminDto> Projetar(IQueryable<SolicitacaoTitular> origem) =>
        from s in origem
        join u in db.Usuarios on s.UsuarioId equals u.Id
        select new SolicitacaoTitularAdminDto(s.Id, u.Id, u.NomeCompleto, u.Email, s.Tipo, s.Detalhes, s.Status, s.DataSolicitacao,
            s.DataConclusao, s.ConcluidaPorUsuarioId, s.Resposta);
}
