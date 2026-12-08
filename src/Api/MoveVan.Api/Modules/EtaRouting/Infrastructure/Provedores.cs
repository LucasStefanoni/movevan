using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MoveVan.Api.Modules.EtaRouting.Application;

namespace MoveVan.Api.Modules.EtaRouting.Infrastructure;

/// <summary>
/// SOMENTE desenvolvimento e testes: estima por distância × fator de traçado ÷ velocidade média.
/// A API recusa subir com este provedor em produção (spec 4: proibido ETA por linha reta).
/// </summary>
internal sealed class ProvedorRotasSimulado : IProvedorRotas
{
    public const double FatorTracado = 1.4;
    public const double VelocidadeMediaKmh = 25;

    public string Nome => "Simulador";

    public Task<IReadOnlyList<ResultadoRota>> CalcularAsync(Coordenada origem, IReadOnlyList<Coordenada> destinos,
        string? chaveApi, CancellationToken ct)
    {
        IReadOnlyList<ResultadoRota> resultado = destinos.Select((d, i) =>
        {
            var metros = Haversine(origem, d) * FatorTracado;
            var segundos = metros / (VelocidadeMediaKmh / 3.6);
            return new ResultadoRota(i, true, (int)Math.Round(segundos), (int)Math.Round(metros));
        }).ToList();
        return Task.FromResult(resultado);
    }

    private static double Haversine(Coordenada a, Coordenada b)
    {
        static double Rad(decimal g) => (double)g * Math.PI / 180;
        var dLat = Rad(b.Latitude - a.Latitude);
        var dLon = Rad(b.Longitude - a.Longitude);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(a.Latitude)) * Math.Cos(Rad(b.Latitude)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * 6_371_000 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}

/// <summary>Produção sem provedor configurado: todo ETA fica indisponível (RN-24), nunca inventado.</summary>
internal sealed class ProvedorRotasIndisponivel : IProvedorRotas
{
    public string Nome => "Indisponivel";

    public Task<IReadOnlyList<ResultadoRota>> CalcularAsync(Coordenada origem, IReadOnlyList<Coordenada> destinos,
        string? chaveApi, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ResultadoRota>>(destinos.Select((_, i) => new ResultadoRota(i, false, null, null)).ToList());
}

public sealed class GoogleRoutesOptions
{
    public const string Secao = "Eta:GoogleRoutes";
    /// <summary>Chave da Google Maps Platform. Nunca versionar: user-secrets ou variável Eta__GoogleRoutes__ApiKey.</summary>
    public string ApiKey { get; set; } = "";
    public string Endpoint { get; set; } = "https://routes.googleapis.com/distanceMatrix/v2:computeRouteMatrix";
}

/// <summary>
/// Google Routes API — computeRouteMatrix com TRAFFIC_AWARE (rota e tráfego reais). Pede só os campos usados
/// (FieldMask), o que também reduz o custo por elemento.
/// </summary>
internal sealed class ProvedorGoogleRoutes(HttpClient http, Microsoft.Extensions.Options.IOptions<GoogleRoutesOptions> options,
    ILogger<ProvedorGoogleRoutes> logger) : IProvedorRotas
{
    public string Nome => "GoogleRoutes";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<IReadOnlyList<ResultadoRota>> CalcularAsync(Coordenada origem, IReadOnlyList<Coordenada> destinos,
        string? chaveApi, CancellationToken ct)
    {
        if (destinos.Count == 0) return [];
        // Chave do motorista primeiro (custo na conta dele); sem ela, a do servidor; sem nenhuma, ETA indisponível.
        var chave = !string.IsNullOrWhiteSpace(chaveApi) ? chaveApi : options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(chave)) return Indisponivel(destinos.Count);

        object Ponto(Coordenada c) => new { waypoint = new { location = new { latLng = new { latitude = c.Latitude, longitude = c.Longitude } } } };
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Endpoint)
        {
            Content = JsonContent.Create(new
            {
                origins = new[] { Ponto(origem) },
                destinations = destinos.Select(Ponto).ToArray(),
                travelMode = "DRIVE",
                routingPreference = "TRAFFIC_AWARE"
            }, options: Json)
        };
        request.Headers.Add("X-Goog-Api-Key", chave);
        request.Headers.Add("X-Goog-FieldMask", "originIndex,destinationIndex,duration,distanceMeters,status,condition");

        try
        {
            using var resposta = await http.SendAsync(request, ct);
            if (!resposta.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Routes respondeu {Status}.", (int)resposta.StatusCode);
                return Indisponivel(destinos.Count);
            }
            return Interpretar(await resposta.Content.ReadAsStringAsync(ct), destinos.Count);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Falha ao chamar Google Routes.");
            return Indisponivel(destinos.Count);
        }
    }

    /// <summary>A resposta é um array de elementos; índices zero e status OK podem vir omitidos (proto3).</summary>
    internal static IReadOnlyList<ResultadoRota> Interpretar(string corpo, int quantidade)
    {
        var resultados = Enumerable.Range(0, quantidade).Select(i => new ResultadoRota(i, false, null, null)).ToArray();
        using var doc = JsonDocument.Parse(corpo);
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var indice = e.TryGetProperty("destinationIndex", out var di) ? di.GetInt32() : 0;
            if (indice < 0 || indice >= quantidade) continue;

            var statusOk = !e.TryGetProperty("status", out var st) || !st.TryGetProperty("code", out var code) || code.GetInt32() == 0;
            var existe = !e.TryGetProperty("condition", out var cond) || cond.GetString() == "ROUTE_EXISTS";
            if (!statusOk || !existe || !e.TryGetProperty("duration", out var dur)) continue;

            var texto = dur.GetString();
            if (texto is null || !texto.EndsWith('s') ||
                !double.TryParse(texto[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var segundos)) continue;

            var metros = e.TryGetProperty("distanceMeters", out var dm) ? dm.GetInt32() : (int?)null;
            resultados[indice] = new ResultadoRota(indice, true, (int)Math.Round(segundos), metros);
        }
        return resultados;
    }

    private static IReadOnlyList<ResultadoRota> Indisponivel(int n) =>
        Enumerable.Range(0, n).Select(i => new ResultadoRota(i, false, null, null)).ToList();
}
