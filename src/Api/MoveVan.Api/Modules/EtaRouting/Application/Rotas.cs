namespace MoveVan.Api.Modules.EtaRouting.Application;

public sealed record Coordenada(decimal Latitude, decimal Longitude);

/// <summary>Resultado para o destino de índice <c>Indice</c>. Sem sucesso = ETA indisponível (RN-24).</summary>
public sealed record ResultadoRota(int Indice, bool Sucesso, int? DuracaoSegundos, int? DistanciaMetros);

/// <summary>
/// Provedor de rotas com tráfego (spec 4: nunca distância em linha reta como ETA). Uma chamada calcula um motorista
/// (origem) contra todos os destinos em espera — matriz 1×N, para limitar custo (spec 12, EtaRouting).
/// </summary>
public interface IProvedorRotas
{
    string Nome { get; }
    /// <param name="chaveApi">Chave própria do motorista; null usa a chave do servidor, se houver.</param>
    Task<IReadOnlyList<ResultadoRota>> CalcularAsync(Coordenada origem, IReadOnlyList<Coordenada> destinos, string? chaveApi,
        CancellationToken ct);
}

/// <summary>RF-14: escolhe o limiar de chegada a alertar. Função pura.</summary>
public static class LimiaresChegada
{
    /// <summary>
    /// Retorna o menor limiar já atingido pelo ETA, desde que ainda não alertado. Se o ETA pular vários limiares de
    /// uma vez (12 → 4), só o menor (5) é alertado — uma notificação por limiar, sem rajada.
    /// </summary>
    public static int? Avaliar(int etaMinutos, IReadOnlyList<int> limiares, int? menorJaAlertado)
    {
        var atingidos = limiares.Where(l => etaMinutos <= l).ToList();
        if (atingidos.Count == 0) return null;
        var limiar = atingidos.Min();
        return menorJaAlertado is { } menor && limiar >= menor ? null : limiar;
    }

    public static int EmMinutos(int duracaoSegundos) => (int)Math.Ceiling(duracaoSegundos / 60.0);
}
