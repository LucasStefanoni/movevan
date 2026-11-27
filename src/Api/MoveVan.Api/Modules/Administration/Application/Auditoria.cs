using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.BuildingBlocks.Common;
using AuditoriaEntidade = MoveVan.Api.Modules.Administration.Domain.Auditoria;

namespace MoveVan.Api.Modules.Administration.Application;

/// <summary>
/// Registra auditoria no contexto atual, sem chamar SaveChanges: o registro é gravado
/// na mesma transação da operação auditada (adendo seção 21).
/// </summary>
public interface IAuditoria
{
    void Registrar(long? usuarioId, string acao, string entidade, string entidadeId,
        object? valoresAnteriores = null, object? valoresNovos = null, string? motivo = null);
}

internal sealed class AuditoriaService(AppDbContext db, IRelogio relogio, IHttpContextAccessor http) : IAuditoria
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public void Registrar(long? usuarioId, string acao, string entidade, string entidadeId,
        object? valoresAnteriores = null, object? valoresNovos = null, string? motivo = null)
    {
        db.Auditorias.Add(new AuditoriaEntidade(
            usuarioId, acao, entidade, entidadeId, relogio.AgoraUtc,
            valoresAnteriores is null ? null : JsonSerializer.Serialize(valoresAnteriores, Json),
            valoresNovos is null ? null : JsonSerializer.Serialize(valoresNovos, Json),
            motivo,
            http.HttpContext?.TraceIdentifier));
    }
}

public sealed record FiltroAuditoria(
    string? Entidade, string? EntidadeId, long? UsuarioId, string? Acao, DateTime? De, DateTime? Ate,
    int Pagina = 1, int TamanhoPagina = 20);

public sealed record AuditoriaDto(long Id, long? UsuarioId, string Acao, string Entidade, string EntidadeId,
    DateTime DataHora, string? ValoresAnteriores, string? ValoresNovos, string? Motivo, string? CorrelationId);

public interface IAuditoriaConsultaService
{
    Task<PaginaResultado<AuditoriaDto>> ListarAsync(FiltroAuditoria filtro, CancellationToken ct);
}

internal sealed class AuditoriaConsultaService(AppDbContext db) : IAuditoriaConsultaService
{
    public async Task<PaginaResultado<AuditoriaDto>> ListarAsync(FiltroAuditoria filtro, CancellationToken ct)
    {
        var pagina = new PaginaRequest(filtro.Pagina, filtro.TamanhoPagina);
        var query = db.Auditorias.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filtro.Entidade)) query = query.Where(a => a.Entidade == filtro.Entidade);
        if (!string.IsNullOrWhiteSpace(filtro.EntidadeId)) query = query.Where(a => a.EntidadeId == filtro.EntidadeId);
        if (!string.IsNullOrWhiteSpace(filtro.Acao)) query = query.Where(a => a.Acao == filtro.Acao);
        if (filtro.UsuarioId is { } usuarioId) query = query.Where(a => a.UsuarioId == usuarioId);
        if (filtro.De is { } de) query = query.Where(a => a.DataHora >= de.ToUniversalTime());
        if (filtro.Ate is { } ate) query = query.Where(a => a.DataHora <= ate.ToUniversalTime());

        var total = await query.CountAsync(ct);
        var itens = await query
            .OrderByDescending(a => a.DataHora).ThenByDescending(a => a.Id)
            .Skip(pagina.Skip).Take(pagina.TamanhoNormalizado)
            .Select(a => new AuditoriaDto(a.Id, a.UsuarioId, a.Acao, a.Entidade, a.EntidadeId, a.DataHora,
                a.ValoresAnteriores, a.ValoresNovos, a.Motivo, a.CorrelationId))
            .ToListAsync(ct);

        return new PaginaResultado<AuditoriaDto>(itens, pagina.PaginaNormalizada, pagina.TamanhoNormalizado, total);
    }
}
