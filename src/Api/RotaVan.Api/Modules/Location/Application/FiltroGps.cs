namespace RotaVan.Api.Modules.Location.Application;

public enum MotivoDescartePonto
{
    PRECISAO_INSUFICIENTE,
    FORA_DE_ORDEM,
    DATA_FUTURA,
    ANTERIOR_AO_INICIO,
    VELOCIDADE_IMPOSSIVEL
}

public sealed record PontoGps(int Indice, decimal Latitude, decimal Longitude, decimal? PrecisaoMetros, DateTime CapturaUtc);

public sealed record LimitesGps(decimal PrecisaoMaximaMetros, double VelocidadeMaximaKmh);

public sealed record AvaliacaoPonto(PontoGps Ponto, MotivoDescartePonto? Descarte)
{
    public bool Aceito => Descarte is null;
}

/// <summary>
/// Spec 5.4 item 4: valida qualidade e ordem temporal dos pontos. Função pura: não acessa banco nem relógio.
/// </summary>
public static class FiltroGps
{
    /// <summary>Tolerância para relógio do aparelho adiantado em relação ao servidor.</summary>
    public static readonly TimeSpan ToleranciaRelogio = TimeSpan.FromSeconds(30);

    /// <summary>Acima deste intervalo entre pontos, a checagem de velocidade não se aplica (ex.: túnel, sem sinal).</summary>
    public static readonly TimeSpan JanelaChecagemVelocidade = TimeSpan.FromMinutes(2);

    public static IReadOnlyList<AvaliacaoPonto> Avaliar(
        IEnumerable<PontoGps> pontos, PontoGps? ultimoAceito, DateTime inicioSessaoUtc, DateTime agoraUtc, LimitesGps limites)
    {
        var resultado = new List<AvaliacaoPonto>();
        var referencia = ultimoAceito;

        // O lote pode chegar fora de ordem (reenvio após falta de conexão): avalia em ordem de captura.
        foreach (var ponto in pontos.OrderBy(p => p.CapturaUtc).ThenBy(p => p.Indice))
        {
            var descarte = Motivo(ponto, referencia, inicioSessaoUtc, agoraUtc, limites);
            resultado.Add(new AvaliacaoPonto(ponto, descarte));
            if (descarte is null) referencia = ponto;
        }

        return resultado.OrderBy(a => a.Ponto.Indice).ToList();
    }

    private static MotivoDescartePonto? Motivo(PontoGps p, PontoGps? anterior, DateTime inicio, DateTime agora,
        LimitesGps limites)
    {
        if (p.CapturaUtc > agora + ToleranciaRelogio) return MotivoDescartePonto.DATA_FUTURA;
        if (p.CapturaUtc < inicio - ToleranciaRelogio) return MotivoDescartePonto.ANTERIOR_AO_INICIO;
        if (p.PrecisaoMetros is { } precisao && precisao > limites.PrecisaoMaximaMetros)
            return MotivoDescartePonto.PRECISAO_INSUFICIENTE;
        if (anterior is null) return null;

        var intervalo = p.CapturaUtc - anterior.CapturaUtc;
        if (intervalo <= TimeSpan.Zero) return MotivoDescartePonto.FORA_DE_ORDEM;

        if (intervalo <= JanelaChecagemVelocidade)
        {
            var kmh = DistanciaMetros(anterior, p) / intervalo.TotalSeconds * 3.6;
            if (kmh > limites.VelocidadeMaximaKmh) return MotivoDescartePonto.VELOCIDADE_IMPOSSIVEL;
        }

        return null;
    }

    /// <summary>Distância de Haversine. Usada só para plausibilidade — nunca como ETA (spec seção 4).</summary>
    public static double DistanciaMetros(PontoGps a, PontoGps b)
    {
        const double raioTerra = 6_371_000;
        static double Rad(decimal graus) => (double)graus * Math.PI / 180;

        var dLat = Rad(b.Latitude - a.Latitude);
        var dLon = Rad(b.Longitude - a.Longitude);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(a.Latitude)) * Math.Cos(Rad(b.Latitude)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * raioTerra * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
