using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.BuildingBlocks.Authentication;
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

// ============================================================ administrador

public sealed record DocumentoLegalAdminDto(long Id, TipoDocumentoLegal TipoDocumento, string Versao, DateTime DataPublicacao,
    bool Ativo, string Conteudo);

public sealed record PublicarDocumentoLegalRequest(TipoDocumentoLegal? TipoDocumento, string? Versao, string? Conteudo);

public interface ILegalAdminService
{
    /// <summary>Todas as versões, mais recentes primeiro.</summary>
    Task<IReadOnlyList<DocumentoLegalAdminDto>> ListarAsync(CancellationToken ct);

    /// <summary>Publica uma nova versão: ela passa a ser a vigente do tipo e a anterior sai de vigência.</summary>
    Task<DocumentoLegalAdminDto> PublicarAsync(PublicarDocumentoLegalRequest request, CancellationToken ct);
}

internal sealed class LegalAdminService(
    AppDbContext db,
    IUsuarioAtual administrador,
    IAuditoria auditoria,
    IRelogio relogio) : ILegalAdminService
{
    public async Task<IReadOnlyList<DocumentoLegalAdminDto>> ListarAsync(CancellationToken ct) =>
        await db.DocumentosLegais.AsNoTracking()
            .OrderBy(d => d.TipoDocumento).ThenByDescending(d => d.DataPublicacao).ThenByDescending(d => d.Id)
            .Select(d => new DocumentoLegalAdminDto(d.Id, d.TipoDocumento, d.Versao, d.DataPublicacao, d.Ativo, d.Conteudo))
            .ToListAsync(ct);

    public async Task<DocumentoLegalAdminDto> PublicarAsync(PublicarDocumentoLegalRequest request, CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        if (request.TipoDocumento is null) erros["tipoDocumento"] = ["Tipo de documento obrigatório."];
        var versao = request.Versao?.Trim() ?? "";
        if (versao.Length is 0 or > DocumentoLegal.VersaoMaxima)
            erros["versao"] = [$"Versão obrigatória, com até {DocumentoLegal.VersaoMaxima} caracteres."];
        var conteudo = request.Conteudo?.Trim() ?? "";
        if (conteudo.Length is < DocumentoLegal.ConteudoMinimo or > DocumentoLegal.ConteudoMaximo)
            erros["conteudo"] = [$"Texto obrigatório, entre {DocumentoLegal.ConteudoMinimo} e {DocumentoLegal.ConteudoMaximo} caracteres."];
        if (erros.Count > 0) throw new ValidacaoException(erros);
        var tipo = request.TipoDocumento!.Value;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await db.DocumentosLegais.AnyAsync(d => d.TipoDocumento == tipo && d.Versao == versao, ct))
            throw new ConflitoException("Já existe um documento deste tipo com essa versão.");

        // Duas gravações: o índice único filtrado (um ativo por tipo) não admite o novo antes de o anterior sair.
        var anterior = await db.DocumentosLegais.SingleOrDefaultAsync(d => d.TipoDocumento == tipo && d.Ativo, ct);
        anterior?.Desativar();
        await db.SaveChangesAsync(ct);

        var novo = new DocumentoLegal(tipo, versao, conteudo, relogio.AgoraUtc);
        db.DocumentosLegais.Add(novo);
        await db.SaveChangesAsync(ct);

        auditoria.Registrar(administrador.Id, AcoesAuditoria.DocumentoLegalPublicado, nameof(DocumentoLegal), novo.Id.ToString(),
            valoresAnteriores: anterior is null ? null : new { anterior.Id, anterior.Versao },
            valoresNovos: new { Tipo = tipo, Versao = versao, Caracteres = conteudo.Length });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new DocumentoLegalAdminDto(novo.Id, novo.TipoDocumento, novo.Versao, novo.DataPublicacao, novo.Ativo, novo.Conteudo);
    }
}
