using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Administration.Domain;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.SchoolTransport.Application;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Administration.Application;

public sealed record FiltroCadastrosPendentes(TipoUsuario? TipoUsuario, int Pagina = 1, int TamanhoPagina = 20);

public sealed record CadastroResumoDto(long Id, string NomeCompleto, string Email, string Cpf,
    TipoUsuario TipoUsuario, StatusCadastro StatusCadastro, DateTime DataCadastro);

public sealed record CadastroDetalheDto(
    long Id, string NomeCompleto, string Email, string Cpf, TipoUsuario TipoUsuario, StatusCadastro StatusCadastro,
    DateTime DataCadastro, DateTime? DataAprovacao, long? AprovadoPorUsuarioId, DateTime? DataRejeicao,
    long? RejeitadoPorUsuarioId, string? MotivoReprovacao, string? CodigoMotorista);

public sealed record RejeitarCadastroRequest(string? Motivo);

public sealed record DecisaoCadastroResponse(long Id, StatusCadastro StatusCadastro, string? CodigoMotorista);

public interface IAprovacaoCadastroService
{
    Task<PaginaResultado<CadastroResumoDto>> ListarPendentesAsync(FiltroCadastrosPendentes filtro, CancellationToken ct);
    Task<CadastroDetalheDto> ObterAsync(long usuarioId, CancellationToken ct);
    Task<DecisaoCadastroResponse> AprovarAsync(long usuarioId, CancellationToken ct);
    Task<DecisaoCadastroResponse> RejeitarAsync(long usuarioId, RejeitarCadastroRequest request, CancellationToken ct);
}

/// <summary>RF-02, RF-03, RF-04: decisão administrativa sobre cadastros de responsáveis e motoristas.</summary>
internal sealed class AprovacaoCadastroService(
    AppDbContext db,
    IUsuarioAtual administrador,
    IGeradorCodigoMotorista geradorCodigo,
    IAuditoria auditoria,
    IOutbox outbox,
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
            .Select(u => new CadastroResumoDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.TipoUsuario, u.StatusCadastro,
                u.DataCadastro))
            .ToListAsync(ct);

        return new PaginaResultado<CadastroResumoDto>(itens, pagina.PaginaNormalizada, pagina.TamanhoNormalizado,
            total);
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
                select new CadastroDetalheDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.TipoUsuario, u.StatusCadastro,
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

    private async Task<Usuario> CarregarPendenteAsync(long usuarioId, CancellationToken ct)
    {
        var usuario = await db.Usuarios.SingleOrDefaultAsync(
                          u => u.Id == usuarioId && u.TipoUsuario != TipoUsuario.ADMINISTRADOR, ct)
                      ?? throw new NaoEncontradoException("Cadastro não encontrado.");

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
