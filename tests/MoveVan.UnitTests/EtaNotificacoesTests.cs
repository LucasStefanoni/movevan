using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.Api.Modules.EtaRouting.Infrastructure;
using MoveVan.Api.Modules.Notifications.Domain;

namespace MoveVan.UnitTests;

public class LimiaresChegadaTests
{
    private static readonly int[] Limiares = [10, 5, 2];

    [Theory]
    [InlineData(15, null, null)]   // ainda longe
    [InlineData(10, null, 10)]     // atingiu 10
    [InlineData(7, 10, null)]      // 10 já alertado, 5 ainda não atingido
    [InlineData(5, 10, 5)]
    [InlineData(4, 10, 5)]
    [InlineData(4, null, 5)]       // salto de 12 para 4: só o menor limiar atingido
    [InlineData(1, null, 2)]
    [InlineData(1, 2, null)]       // nada a alertar depois do último
    [InlineData(8, 5, null)]       // ETA voltou a subir: não repete 10
    public void Avalia_um_alerta_por_limiar(int eta, int? menorJaAlertado, int? esperado) =>
        Assert.Equal(esperado, LimiaresChegada.Avaliar(eta, Limiares, menorJaAlertado));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(60, 1)]
    [InlineData(61, 2)]
    [InlineData(599, 10)]
    public void Duracao_arredonda_para_cima(int segundos, int minutos) =>
        Assert.Equal(minutos, LimiaresChegada.EmMinutos(segundos));
}

public class GoogleRoutesTests
{
    [Fact]
    public void Interpreta_matriz_com_indices_omitidos_e_destinos_sem_rota()
    {
        // destinationIndex 0 e status OK vêm omitidos (proto3); o destino 2 não tem rota.
        const string corpo = """
            [
              { "duration": "754s", "distanceMeters": 5200, "condition": "ROUTE_EXISTS" },
              { "destinationIndex": 2, "condition": "ROUTE_NOT_FOUND" },
              { "destinationIndex": 1, "status": {}, "duration": "61.5s", "distanceMeters": 300, "condition": "ROUTE_EXISTS" }
            ]
            """;

        var r = ProvedorGoogleRoutes.Interpretar(corpo, 3);

        Assert.Equal((true, 754, 5200), (r[0].Sucesso, r[0].DuracaoSegundos!.Value, r[0].DistanciaMetros!.Value));
        Assert.Equal((true, 62), (r[1].Sucesso, r[1].DuracaoSegundos!.Value));
        Assert.False(r[2].Sucesso);
    }

    [Fact]
    public void Elemento_com_erro_fica_indisponivel()
    {
        var r = ProvedorGoogleRoutes.Interpretar("""[{ "status": { "code": 5, "message": "NOT_FOUND" } }]""", 1);
        Assert.False(r[0].Sucesso);
    }

    [Fact]
    public async Task Simulador_aumenta_o_tempo_com_a_distancia()
    {
        var sim = new ProvedorRotasSimulado();
        var r = await sim.CalcularAsync(new Coordenada(-23.60m, -46.65m),
            [new Coordenada(-23.59m, -46.65m), new Coordenada(-23.55m, -46.65m)], null, CancellationToken.None);
        Assert.True(r[0].DuracaoSegundos < r[1].DuracaoSegundos);
    }
}

public class RetryTests
{
    [Fact]
    public void Outbox_faz_backoff_exponencial_e_falha_definitiva_na_quinta_tentativa()
    {
        var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
        var m = new OutboxMensagem("X", "{}", "x", agora);

        m.RegistrarFalha("erro", agora);
        Assert.Equal(agora.AddSeconds(5), m.ProximaTentativaEm);
        m.RegistrarFalha("erro", agora);
        Assert.Equal(agora.AddSeconds(10), m.ProximaTentativaEm);
        m.RegistrarFalha("erro", agora);
        m.RegistrarFalha("erro", agora);
        Assert.Null(m.DataFalha);
        m.RegistrarFalha("erro", agora);
        Assert.Equal(agora, m.DataFalha);
        Assert.Equal(5, m.Tentativas);
    }

    [Fact]
    public void Notificacao_vira_FALHA_apos_esgotar_tentativas()
    {
        var n = new Notificacao(1, TiposNotificacao.Conta, "t", "m", "k", DateTime.UtcNow);
        for (var i = 0; i < Notificacao.MaximoTentativas; i++) n.RegistrarFalha("erro", DateTime.UtcNow);
        Assert.Equal(StatusEnvioNotificacao.FALHA, n.StatusEnvio);
    }

    [Fact]
    public void Somente_alertas_dependem_de_sessao_aberta()
    {
        Assert.True(TiposNotificacao.DependeDeSessaoAberta(TiposNotificacao.AlertaChegada));
        Assert.True(TiposNotificacao.DependeDeSessaoAberta(TiposNotificacao.EsperaProlongada));
        Assert.False(TiposNotificacao.DependeDeSessaoAberta(TiposNotificacao.Acompanhamento));
    }
}
