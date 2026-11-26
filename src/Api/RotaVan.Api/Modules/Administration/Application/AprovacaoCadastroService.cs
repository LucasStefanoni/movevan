using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Administration.Domain;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Location.Application;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.SchoolTransport.Application;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Administration.Application;

public sealed record FiltroCadastrosPendentes(TipoUsuario? TipoUsuario, int Pagina = 1, int TamanhoPagina = 20);

public sealed record CadastroResumoDto(long Id, string NomeCompleto, string Email, string Cpf, string? Telefone,
    TipoUsuario TipoUsuario, StatusCadastro StatusCadastro, DateTime DataCadastro);

public sealed record CadastroDetalheDto(
    long Id, string NomeCompleto, string Email, string Cpf, string? Telefone, TipoUsuario TipoUsuario,
    StatusCadastro StatusCadastro,
    DateTime DataCadastro, DateTime? DataAprovacao, long? AprovadoPorUsuarioId, DateTime? DataRejeicao,
    long? RejeitadoPorUsuarioId, string? MotivoReprovacao, string? CodigoMotorista);

public sealed record RejeitarCadastroRequest(string? Motivo);

public sealed record DecisaoCadastroResponse(long Id, StatusCadastro StatusCadastro, string? CodigoMotorista);

public sealed record AlterarSituacaoContaRequest(string? Motivo);

public enum OrdemUsuarios
{
    RECENTES,
    ANTIGOS,
    NOME
}

/// <summary>Busca por nome, e-mail ou CPF (só dígitos). Administradores não aparecem.</summary>
public sealed record FiltroUsuarios(StatusCadastro? Status, TipoUsuario? TipoUsuario, string? Busca,
    OrdemUsuarios Ordem = OrdemUsuarios.RECENTES, int Pagina = 1, int TamanhoPagina = 20);

public interface IAprovacaoCadastroService
{
    Task<PaginaResultado<CadastroResumoDto>> ListarPendentesAsync(FiltroCadastrosPendentes filtro, CancellationToken ct);
    /// <summary>Gestão de contas (spec 11): todos os responsáveis e motoristas, com filtros e ordenação.</summary>
    Task<PaginaResultado<CadastroResumoDto>> ListarUsuariosAsync(FiltroUsuarios filtro, CancellationToken ct);
    Task<CadastroDetalheDto> ObterAsync(long usuarioId, CancellationToken ct);
    Task<DecisaoCadastroResponse> AprovarAsync(long usuarioId, CancellationToken ct);
    Task<DecisaoCadastroResponse> RejeitarAsync(long usuarioId, RejeitarCadastroRequest request, CancellationToken ct);

    /// <summary>Bloqueia ou desativa: revoga sessões e tokens de recuperação; vínculos são mantidos.</summary>
    Task<DecisaoCadastroResponse> SuspenderAsync(long usuarioId, StatusCadastro novoStatus,
        AlterarSituacaoContaRequest request, CancellationToken ct);

    Task<DecisaoCadastroResponse> ReativarAsync(long usuarioId, AlterarSituacaoContaRequest request,
        CancellationToken ct);
}

/// <summary>RF-02, RF-03, RF-04: decisão administrativa sobre cadastros de responsáveis e motoristas.</summary>
internal sealed class AprovacaoCadastroService(
    AppDbContext db,
    IUsuarioAtual administrador,
    IGeradorCodigoMotorista geradorCodigo,
    IAuditoria auditoria,
    IOutbox outbox,
    IEncerramentoCompartilhamento encerramentoGps,
    IEncerramentoAcompanhamento encerramentoAcompanhamento,
    IPublicadorRastreamento publicador,
    IRelogio relogio) : IAprovacaoCadastroService
{
    public async Task<PaginaResultado<CadastroResumoDto>> ListarPendentesAsync(FiltroCadastrosPendentes filtro,
        CancellationToken ct)
    {
        var pagina = new PaginaRequest(filtro.Pagina, filtro.TamanhoPagina);
        var query = db.Usuarios.AsNoTracking()
            .Where(u => u.StatusCadastro == StatusCadastro.PENDENTE && u.TipoUsuario != TipoUsuario.ADMINISTRADOR);
        if (filtro.TipoUsuario is { } tipo) query = query.Where(u => u.TipoUsuario == tipo);

        var total = await query.CountAsync(ct);
        var itens = await query
            .OrderBy(u => u.DataCadastro).ThenBy(u => u.Id)
            .Skip(pagina.Skip).Take(pagina.TamanhoNormalizado)
            .Select(u => new CadastroResumoDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.Telefone, u.TipoUsuario,
                u.StatusCadastro, u.DataCadastro))
            .ToListAsync(ct);

        return new PaginaResultado<CadastroResumoDto>(itens, pagina.PaginaNormalizada, pagina.TamanhoNormalizado,
            total);
    }

    public async Task<PaginaResultado<CadastroResumoDto>> ListarUsuariosAsync(FiltroUsuarios filtro, CancellationToken ct)
    {
        var pagina = new PaginaRequest(filtro.Pagina, filtro.TamanhoPagina);
        var query = db.Usuarios.AsNoTracking().Where(u => u.TipoUsuario != TipoUsuario.ADMINISTRADOR);
        if (filtro.Status is { } status) query = query.Where(u => u.StatusCadastro == status);
        if (filtro.TipoUsuario is { } tipo) query = query.Where(u => u.TipoUsuario == tipo);

        var busca = filtro.Busca?.Trim();
        if (!string.IsNullOrEmpty(busca))
        {
            var emailBusca = busca.ToUpperInvariant();
            var digitos = new string(busca.Where(char.IsAsciiDigit).ToArray());
            query = query.Where(u => u.NomeCompleto.Contains(busca) || u.EmailNormalizado.Contains(emailBusca) ||
                                     (digitos.Length >= 3 && u.Cpf.Contains(digitos)));
        }

        query = filtro.Ordem switch
        {
            OrdemUsuarios.NOME => query.OrderBy(u => u.NomeCompleto).ThenBy(u => u.Id),
            OrdemUsuarios.ANTIGOS => query.OrderBy(u => u.DataCadastro).ThenBy(u => u.Id),
            _ => query.OrderByDescending(u => u.DataCadastro).ThenByDescending(u => u.Id)
        };

        var total = await query.CountAsync(ct);
        var itens = await query.Skip(pagina.Skip).Take(pagina.TamanhoNormalizado)
            .Select(u => new CadastroResumoDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.Telefone, u.TipoUsuario,
                u.StatusCadastro, u.DataCadastro))
            .ToListAsync(ct);
        return new PaginaResultado<CadastroResumoDto>(itens, pagina.PaginaNormalizada, pagina.TamanhoNormalizado, total);
    }

    public async Task<CadastroDetalheDto> ObterAsync(long usuarioId, CancellationToken ct)
    {
        var detalhe = await (
                from u in db.Usuarios.AsNoTracking()
                where u.Id == usuarioId && u.TipoUsuario != TipoUsuario.ADMINISTRADOR
                let codigo = (from m in db.Motoristas
                              join c in db.CodigosMotorista on m.Id equals c.MotoristaId
                              where m.UsuarioId == u.Id
                              select c.Codigo).FirstOrDefault()
                select new CadastroDetalheDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.Telefone, u.TipoUsuario,
                    u.StatusCadastro,
                    u.DataCadastro, u.DataAprovacao, u.AprovadoPorUsuarioId, u.DataRejeicao, u.RejeitadoPorUsuarioId,
                    u.MotivoReprovacao, codigo))
            .SingleOrDefaultAsync(ct);

        return detalhe ?? throw new NaoEncontradoException();
    }

    public async Task<DecisaoCadastroResponse> AprovarAsync(long usuarioId, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var usuario = await CarregarPendenteAsync(usuarioId, ct);
        var anterior = new { usuario.StatusCadastro };
        usuario.Aprovar(administrador.Id, agora);
        await SalvarComControleDeConcorrenciaAsync(ct);

        string? codigo = null;
        if (usuario.TipoUsuario == TipoUsuario.MOTORISTA)
        {
            var motoristaId = await db.Motoristas.Where(m => m.UsuarioId == usuario.Id).Select(m => m.Id)
                .SingleAsync(ct);
            codigo = await geradorCodigo.GerarAsync(motoristaId, ct);
        }

        auditoria.Registrar(administrador.Id, AcoesAuditoria.UsuarioAprovado, nameof(Usuario), usuario.Id.ToString(),
            anterior, new { usuario.StatusCadastro, usuario.DataAprovacao, CodigoMotorista = codigo });
        outbox.Adicionar(TiposEvento.CadastroAprovado,
            new { UsuarioId = usuario.Id, usuario.TipoUsuario, CodigoMotorista = codigo },
            $"{TiposEvento.CadastroAprovado}:{usuario.Id}");

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new DecisaoCadastroResponse(usuario.Id, usuario.StatusCadastro, codigo);
    }

    public async Task<DecisaoCadastroResponse> RejeitarAsync(long usuarioId, RejeitarCadastroRequest request,
        CancellationToken ct)
    {
        var motivo = request.Motivo?.Trim() ?? "";
        if (motivo.Length is < Usuario.MotivoMinimo or > Usuario.MotivoMaximo)
            throw new ValidacaoException("motivo",
                $"Motivo obrigatório, entre {Usuario.MotivoMinimo} e {Usuario.MotivoMaximo} caracteres.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var usuario = await CarregarPendenteAsync(usuarioId, ct);
        var anterior = new { usuario.StatusCadastro };
        usuario.Rejeitar(administrador.Id, motivo, relogio.AgoraUtc);
        await SalvarComControleDeConcorrenciaAsync(ct);

        auditoria.Registrar(administrador.Id, AcoesAuditoria.UsuarioRejeitado, nameof(Usuario), usuario.Id.ToString(),
            anterior, new { usuario.StatusCadastro, usuario.DataRejeicao }, motivo);
        outbox.Adicionar(TiposEvento.CadastroRejeitado,
            new { UsuarioId = usuario.Id, usuario.TipoUsuario, Motivo = motivo },
            $"{TiposEvento.CadastroRejeitado}:{usuario.Id}");

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new DecisaoCadastroResponse(usuario.Id, usuario.StatusCadastro, null);
    }

    public async Task<DecisaoCadastroResponse> SuspenderAsync(long usuarioId, StatusCadastro novoStatus,
        AlterarSituacaoContaRequest request, CancellationToken ct)
    {
        var motivo = ValidarMotivo(request.Motivo);
        var agora = relogio.AgoraUtc;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var usuario = await CarregarAsync(usuarioId, ct);
        var anterior = new { usuario.StatusCadastro };
        try
        {
            usuario.Suspender(novoStatus);
        }
        catch (InvalidOperationException ex)
        {
            throw new ConflitoException(ex.Message);
        }
        await SalvarComControleDeConcorrenciaAsync(ct);

        // A conta sai imediatamente: sessões e códigos de recuperação deixam de valer.
        await db.SessoesAutenticacao
            .Where(s => s.UsuarioId == usuario.Id && s.RevogadoEm == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.RevogadoEm, agora)
                .SetProperty(x => x.MotivoRevogacao, MotivosRevogacao.Administrativo), ct);
        await db.TokensRecuperacaoSenha
            .Where(t => t.UsuarioId == usuario.Id && t.DataUtilizacao == null && t.DataInvalidacao == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.DataInvalidacao, agora), ct);

        // Motorista suspenso para de compartilhar GPS imediatamente (vínculos são mantidos). As esperas dos
        // responsáveis continuam abertas e passam a mostrar GPS indisponível (RN-20).
        var gpsEncerrado = usuario.TipoUsuario == TipoUsuario.MOTORISTA &&
                           await encerramentoGps.EncerrarPorSuspensaoAsync(usuario.Id, ct);
        // Responsável suspenso não pode mais usar o app: suas sessões de acompanhamento são encerradas.
        if (usuario.TipoUsuario == TipoUsuario.RESPONSAVEL)
            await encerramentoAcompanhamento.EncerrarDoResponsavelAsync(usuario.Id,
                SchoolTransport.Domain.MotivoEncerramentoAcompanhamento.CONTA_SUSPENSA, ct);
        var acao = novoStatus == StatusCadastro.BLOQUEADO
            ? AcoesAuditoria.UsuarioBloqueado
            : AcoesAuditoria.UsuarioDesativado;
        auditoria.Registrar(administrador.Id, acao, nameof(Usuario), usuario.Id.ToString(), anterior,
            new { usuario.StatusCadastro }, motivo);
        outbox.Adicionar(TiposEvento.ContaSuspensa,
            new { UsuarioId = usuario.Id, usuario.TipoUsuario, usuario.StatusCadastro },
            $"{TiposEvento.ContaSuspensa}:{usuario.Id}:{Guid.NewGuid():N}");

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (gpsEncerrado)
        {
            var motoristaId = await db.Motoristas.Where(m => m.UsuarioId == usuario.Id).Select(m => m.Id).SingleAsync(ct);
            try { await publicador.CompartilhamentoEncerradoAsync(motoristaId, agora, ct); }
            catch (Exception) { /* entrega em tempo real é best-effort; o estado já está gravado */ }
        }
        return new DecisaoCadastroResponse(usuario.Id, usuario.StatusCadastro, null);
    }

    public async Task<DecisaoCadastroResponse> ReativarAsync(long usuarioId, AlterarSituacaoContaRequest request,
        CancellationToken ct)
    {
        var motivo = ValidarMotivo(request.Motivo);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var usuario = await CarregarAsync(usuarioId, ct);
        var anterior = new { usuario.StatusCadastro };
        try
        {
            usuario.Reativar();
        }
        catch (InvalidOperationException ex)
        {
            throw new ConflitoException(ex.Message);
        }
        await SalvarComControleDeConcorrenciaAsync(ct);

        auditoria.Registrar(administrador.Id, AcoesAuditoria.UsuarioReativado, nameof(Usuario), usuario.Id.ToString(),
            anterior, new { usuario.StatusCadastro }, motivo);
        outbox.Adicionar(TiposEvento.ContaReativada,
            new { UsuarioId = usuario.Id, usuario.TipoUsuario, usuario.StatusCadastro },
            $"{TiposEvento.ContaReativada}:{usuario.Id}:{Guid.NewGuid():N}");

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new DecisaoCadastroResponse(usuario.Id, usuario.StatusCadastro, null);
    }

    private static string ValidarMotivo(string? motivo)
    {
        var limpo = motivo?.Trim() ?? "";
        if (limpo.Length is < Usuario.MotivoMinimo or > Usuario.MotivoMaximo)
            throw new ValidacaoException("motivo",
                $"Motivo obrigatório, entre {Usuario.MotivoMinimo} e {Usuario.MotivoMaximo} caracteres.");
        return limpo;
    }

    private async Task<Usuario> CarregarAsync(long usuarioId, CancellationToken ct) =>
        await db.Usuarios.SingleOrDefaultAsync(u => u.Id == usuarioId && u.TipoUsuario != TipoUsuario.ADMINISTRADOR, ct)
        ?? throw new NaoEncontradoException("Cadastro não encontrado.");

    private async Task<Usuario> CarregarPendenteAsync(long usuarioId, CancellationToken ct)
    {
        var usuario = await CarregarAsync(usuarioId, ct);

        if (usuario.StatusCadastro != StatusCadastro.PENDENTE)
            throw new ConflitoException($"Cadastro já decidido (status {usuario.StatusCadastro}).");

        return usuario;
    }

    /// <summary>RowVersion garante que dois administradores não decidam o mesmo cadastro.</summary>
    private async Task SalvarComControleDeConcorrenciaAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflitoException("O cadastro foi decidido por outro administrador.");
        }
    }
}
