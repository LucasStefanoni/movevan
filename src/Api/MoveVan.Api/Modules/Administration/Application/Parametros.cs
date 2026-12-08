using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.BuildingBlocks.Authentication;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Administration.Application;

public sealed record DefinicaoParametro(string Chave, string ValorInicial, string Descricao, int Minimo, int Maximo,
    bool Lista = false)
{
    /// <summary>Valida o valor contra os limites técnicos. Listas aceitam inteiros separados por vírgula.</summary>
    public string? Validar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return "Valor obrigatório.";
        var partes = Lista ? valor.Split(',', StringSplitOptions.TrimEntries) : [valor.Trim()];
        if (partes.Length == 0) return "Valor obrigatório.";

        foreach (var parte in partes)
        {
            if (!int.TryParse(parte, out var numero)) return "Valor deve ser numérico inteiro.";
            if (numero < Minimo || numero > Maximo) return $"Valor deve estar entre {Minimo} e {Maximo}.";
        }

        if (Lista && partes.Distinct().Count() != partes.Length) return "A lista não pode conter valores repetidos.";
        return null;
    }

    public string Normalizar(string valor) =>
        Lista
            ? string.Join(",", valor.Split(',', StringSplitOptions.TrimEntries).Select(int.Parse)
                .OrderDescending())
            : int.Parse(valor.Trim()).ToString();
}

/// <summary>Parâmetros do Apêndice A com limites técnicos para alteração administrativa (adendo seção 24).</summary>
public static class CatalogoParametros
{
    public const string MaxPassageirosPorMotorista = "MAX_PASSAGEIROS_POR_MOTORISTA";
    public const string GpsIntervalSeconds = "GPS_INTERVAL_SECONDS";
    public const string EtaRecalcSeconds = "ETA_RECALC_SECONDS";
    public const string GpsRetentionDays = "GPS_RETENTION_DAYS";
    public const string WaitConfirmationMinutes = "WAIT_CONFIRMATION_MINUTES";
    public const string EtaAlertThresholdsMinutes = "ETA_ALERT_THRESHOLDS_MINUTES";
    public const string AccessTokenMinutes = "ACCESS_TOKEN_MINUTES";
    public const string RefreshTokenDays = "REFRESH_TOKEN_DAYS";
    public const string PasswordResetMinutes = "PASSWORD_RESET_MINUTES";
    public const string GpsPrecisaoMaximaMetros = "GPS_MAX_ACCURACY_METERS";
    public const string GpsVelocidadeMaximaKmh = "GPS_MAX_SPEED_KMH";
    public const string GpsDesatualizadoSegundos = "GPS_STALE_SECONDS";
    public const string RetencaoContaExcluidaDias = "RETENCAO_CONTA_EXCLUIDA_DIAS";

    public static readonly IReadOnlyList<DefinicaoParametro> Todos =
    [
        new(MaxPassageirosPorMotorista, "20", "Capacidade máxima de passageiros vinculados ativos por motorista.", 1, 60),
        new(GpsIntervalSeconds, "10", "Intervalo de envio de GPS pelo app do motorista, em segundos.", 3, 120),
        new(EtaRecalcSeconds, "30", "Intervalo de recálculo do ETA, em segundos.", 10, 600),
        new(GpsRetentionDays, "7", "Retenção do histórico de GPS, em dias.", 1, 7),
        new(WaitConfirmationMinutes, "60", "Tempo de espera até perguntar se o responsável deseja continuar, em minutos.", 10, 240),
        new(EtaAlertThresholdsMinutes, "10,5,2", "Limiares de alerta de chegada, em minutos (lista).", 1, 60, Lista: true),
        new(AccessTokenMinutes, "15", "Validade do access token JWT, em minutos.", 5, 60),
        new(RefreshTokenDays, "30", "Validade do refresh token, em dias.", 1, 90),
        new(PasswordResetMinutes, "15", "Validade do token de recuperação de senha, em minutos.", 5, 60),
        // Spec seção 17: limites de qualidade do GPS (valores iniciais a confirmar no piloto).
        new(GpsPrecisaoMaximaMetros, "100", "Precisão máxima aceita para um ponto GPS, em metros.", 10, 500),
        new(GpsVelocidadeMaximaKmh, "150", "Velocidade acima da qual um ponto é considerado impossível, em km/h.", 60, 300),
        new(GpsDesatualizadoSegundos, "60", "Tempo sem posição nova para considerar a localização desatualizada, em segundos.", 20, 600),
        // LGPD / CDC art. 27: registros mínimos de conta excluída ficam guardados por 5 anos e depois são eliminados.
        new(RetencaoContaExcluidaDias, "1825", "Retenção dos registros mínimos (IPs de acesso e aceites) de conta excluída, em dias.", 1825, 3650)
    ];

    public static DefinicaoParametro? Obter(string chave) =>
        Todos.FirstOrDefault(d => d.Chave.Equals(chave, StringComparison.OrdinalIgnoreCase));
}

public interface IParametrosSistema
{
    Task<int> ObterInteiroAsync(string chave, CancellationToken ct = default);
    /// <summary>Parâmetro em lista ("10,5,2"), em ordem decrescente.</summary>
    Task<IReadOnlyList<int>> ObterListaInteirosAsync(string chave, CancellationToken ct = default);
    void InvalidarCache();
}

internal sealed class ParametrosSistema(AppDbContext db, IMemoryCache cache) : IParametrosSistema
{
    private const string CacheKey = "movevan:parametros";

    public async Task<int> ObterInteiroAsync(string chave, CancellationToken ct = default)
    {
        var bruto = await ObterBrutoAsync(chave, ct);
        return int.TryParse(bruto, out var numero)
            ? numero
            : throw new InvalidOperationException($"Parâmetro {chave} ausente ou não numérico.");
    }

    public async Task<IReadOnlyList<int>> ObterListaInteirosAsync(string chave, CancellationToken ct = default)
    {
        var bruto = await ObterBrutoAsync(chave, ct)
                    ?? throw new InvalidOperationException($"Parâmetro {chave} ausente.");
        return bruto.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(int.Parse).OrderDescending().ToList();
    }

    private async Task<string?> ObterBrutoAsync(string chave, CancellationToken ct)
    {
        var valores = await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
            return await db.Parametros.AsNoTracking().ToDictionaryAsync(p => p.Chave, p => p.Valor, ct);
        }) ?? [];
        return valores.TryGetValue(chave, out var v) ? v : CatalogoParametros.Obter(chave)?.ValorInicial;
    }

    public void InvalidarCache() => cache.Remove(CacheKey);
}

public sealed record ParametroDto(string Chave, string Valor, string Descricao, DateTime? DataAtualizacao,
    long? AtualizadoPorUsuarioId);

public sealed record AtualizarParametroRequest(string Chave, string Valor, string? Motivo);

public interface IParametrosAdminService
{
    Task<IReadOnlyList<ParametroDto>> ListarAsync(CancellationToken ct);
    Task<IReadOnlyList<ParametroDto>> AtualizarAsync(IReadOnlyList<AtualizarParametroRequest> alteracoes,
        CancellationToken ct);
}

internal sealed class ParametrosAdminService(
    AppDbContext db,
    IUsuarioAtual usuarioAtual,
    IAuditoria auditoria,
    IParametrosSistema parametros,
    IRelogio relogio) : IParametrosAdminService
{
    public async Task<IReadOnlyList<ParametroDto>> ListarAsync(CancellationToken ct) =>
        await db.Parametros.AsNoTracking().OrderBy(p => p.Chave)
            .Select(p => new ParametroDto(p.Chave, p.Valor, p.Descricao, p.DataAtualizacao, p.AtualizadoPorUsuarioId))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ParametroDto>> AtualizarAsync(
        IReadOnlyList<AtualizarParametroRequest> alteracoes, CancellationToken ct)
    {
        if (alteracoes is null || alteracoes.Count == 0)
            throw new ValidacaoException("alteracoes", "Informe ao menos um parâmetro.");

        var erros = new Dictionary<string, string[]>();
        foreach (var alteracao in alteracoes)
        {
            var definicao = CatalogoParametros.Obter(alteracao.Chave ?? "");
            var erro = definicao is null ? "Parâmetro desconhecido." : definicao.Validar(alteracao.Valor);
            if (erro is not null) erros[alteracao.Chave ?? "chave"] = [erro];
        }
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var agora = relogio.AgoraUtc;
        foreach (var alteracao in alteracoes)
        {
            var definicao = CatalogoParametros.Obter(alteracao.Chave)!;
            var parametro = await db.Parametros.SingleAsync(p => p.Chave == definicao.Chave, ct);
            var novoValor = definicao.Normalizar(alteracao.Valor);
            if (parametro.Valor == novoValor) continue;

            var anterior = new { parametro.Valor };
            parametro.Alterar(novoValor, usuarioAtual.Id, agora);
            auditoria.Registrar(usuarioAtual.Id, AcoesAuditoria.ParametroAlterado, nameof(ParametroSistema),
                parametro.Chave, anterior, new { parametro.Valor }, alteracao.Motivo);
        }

        await db.SaveChangesAsync(ct);
        parametros.InvalidarCache();
        return await ListarAsync(ct);
    }
}
