using MoveVan.Api.Modules.Location.Application;

namespace MoveVan.UnitTests;

public class FiltroGpsTests
{
    private static readonly DateTime Inicio = new(2026, 11, 26, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Agora = Inicio.AddMinutes(10);
    private static readonly LimitesGps Limites = new(100, 150);

    // ~0,0001° de latitude ≈ 11 m
    private static PontoGps P(int indice, double segundos, decimal latDelta = 0, decimal? precisao = 10) =>
        new(indice, -23.5600000m + latDelta, -46.6500000m, precisao, Inicio.AddSeconds(segundos));

    [Fact]
    public void Aceita_sequencia_normal_a_cada_10_segundos()
    {
        var pontos = new[] { P(0, 10), P(1, 20, 0.0010m), P(2, 30, 0.0020m) }; // ~11 m/s ≈ 40 km/h
        Assert.All(FiltroGps.Avaliar(pontos, null, Inicio, Agora, Limites), a => Assert.True(a.Aceito));
    }

    [Fact]
    public void Descarta_precisao_ruim_sem_afetar_os_demais()
    {
        var r = FiltroGps.Avaliar([P(0, 10), P(1, 20, precisao: 250), P(2, 30)], null, Inicio, Agora, Limites);
        Assert.Equal([null, MotivoDescartePonto.PRECISAO_INSUFICIENTE, null], r.Select(a => a.Descarte));
    }

    [Fact]
    public void Precisao_ausente_e_aceita() =>
        Assert.True(FiltroGps.Avaliar([P(0, 10, precisao: null)], null, Inicio, Agora, Limites).Single().Aceito);

    [Fact]
    public void Ponto_mais_antigo_que_o_ultimo_aceito_e_fora_de_ordem()
    {
        var ultimo = P(-1, 60);
        var r = FiltroGps.Avaliar([P(0, 50), P(1, 60), P(2, 70)], ultimo, Inicio, Agora, Limites);
        Assert.Equal([MotivoDescartePonto.FORA_DE_ORDEM, MotivoDescartePonto.FORA_DE_ORDEM, null], r.Select(a => a.Descarte));
    }

    [Fact]
    public void Lote_embaralhado_e_avaliado_em_ordem_de_captura_e_devolvido_na_ordem_original()
    {
        var r = FiltroGps.Avaliar([P(0, 30, 0.0020m), P(1, 10), P(2, 20, 0.0010m)], null, Inicio, Agora, Limites);
        Assert.Equal([0, 1, 2], r.Select(a => a.Ponto.Indice));
        Assert.All(r, a => Assert.True(a.Aceito));
    }

    [Fact]
    public void Salto_impossivel_e_descartado_e_o_seguinte_e_comparado_com_o_ultimo_valido()
    {
        // 0,05° ≈ 5,5 km em 10 s ≈ 2000 km/h
        var r = FiltroGps.Avaliar([P(0, 10), P(1, 20, 0.0500m), P(2, 30, 0.0010m)], null, Inicio, Agora, Limites);
        Assert.Equal([null, MotivoDescartePonto.VELOCIDADE_IMPOSSIVEL, null], r.Select(a => a.Descarte));
    }

    [Fact]
    public void Apos_longo_intervalo_sem_sinal_a_velocidade_nao_e_checada()
    {
        var r = FiltroGps.Avaliar([P(0, 10), P(1, 10 + 180, 0.0500m)], null, Inicio, Agora, Limites);
        Assert.All(r, a => Assert.True(a.Aceito));
    }

    [Fact]
    public void Datas_futuras_e_anteriores_ao_inicio_sao_descartadas()
    {
        var futura = new PontoGps(0, -23.56m, -46.65m, 10, Agora.AddMinutes(2));
        var antiga = new PontoGps(1, -23.56m, -46.65m, 10, Inicio.AddMinutes(-5));
        var r = FiltroGps.Avaliar([futura, antiga], null, Inicio, Agora, Limites);
        Assert.Equal([MotivoDescartePonto.DATA_FUTURA, MotivoDescartePonto.ANTERIOR_AO_INICIO], r.Select(a => a.Descarte));
    }

    [Fact]
    public void Tolera_pequena_diferenca_de_relogio_do_aparelho()
    {
        var adiantado = new PontoGps(0, -23.56m, -46.65m, 10, Agora.AddSeconds(20));
        Assert.True(FiltroGps.Avaliar([adiantado], null, Inicio, Agora, Limites).Single().Aceito);
    }

    [Fact]
    public void Distancia_de_haversine_aproximada()
    {
        // 1 grau de latitude ≈ 111,2 km
        var d = FiltroGps.DistanciaMetros(new PontoGps(0, 0.5m, 10m, null, Inicio), new PontoGps(1, 1.5m, 10m, null, Inicio));
        Assert.InRange(d, 111_000, 111_400);
    }
}
