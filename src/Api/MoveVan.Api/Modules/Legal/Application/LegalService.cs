using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Legal.Application;

public sealed record DocumentoLegalDto(long Id, TipoDocumentoLegal TipoDocumento, string Versao,
    DateTime DataPublicacao, string Conteudo);

public interface ILegalService
{
    Task<IReadOnlyList<DocumentoLegalDto>> ListarVigentesAsync(CancellationToken ct);

    /// <summary>Garante que os IDs aceitos cobrem todos os documentos ativos e retorna os aceites a gravar.</summary>
    Task<IReadOnlyList<AceiteDocumento>> CriarAceitesAsync(long usuarioId, IReadOnlyCollection<long>? documentosAceitos,
        string? ip, CancellationToken ct);
}

internal sealed class LegalService(AppDbContext db, IRelogio relogio) : ILegalService
{
    public async Task<IReadOnlyList<DocumentoLegalDto>> ListarVigentesAsync(CancellationToken ct) =>
        await db.DocumentosLegais.AsNoTracking()
            .Where(d => d.Ativo)
            .OrderBy(d => d.TipoDocumento)
            .Select(d => new DocumentoLegalDto(d.Id, d.TipoDocumento, d.Versao, d.DataPublicacao, d.Conteudo))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AceiteDocumento>> CriarAceitesAsync(long usuarioId,
        IReadOnlyCollection<long>? documentosAceitos, string? ip, CancellationToken ct)
    {
        var vigentes = await db.DocumentosLegais.AsNoTracking().Where(d => d.Ativo).Select(d => d.Id).ToListAsync(ct);
        if (vigentes.Count == 0)
            throw new ConflitoException("Não há documentos legais publicados. O cadastro está temporariamente indisponível.");

        var aceitos = documentosAceitos?.ToHashSet() ?? [];
        if (!vigentes.All(aceitos.Contains))
            throw new ValidacaoException("documentosAceitos",
                "É necessário aceitar a versão vigente dos Termos de Uso e da Política de Privacidade.");

        var agora = relogio.AgoraUtc;
        return vigentes.Select(id => new AceiteDocumento(usuarioId, id, agora, ip, consentimentoExplicito: true)).ToList();
    }
}
