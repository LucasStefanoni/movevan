using RotaVan.Api.Modules.SchoolTransport.Domain;

namespace RotaVan.UnitTests;

public class SessaoAcompanhamentoTests
{
    private static readonly DateTime Agora = new(2026, 11, 26, 11, 0, 0, DateTimeKind.Utc);

    private static SessaoAcompanhamento Nova(bool gps = false) =>
        new(vinculoId: 1, -23.56m, -46.65m, "Av. Paulista, 1000", gps, Agora);

    [Fact]
    public void Estado_inicial_depende_do_gps()
    {
        Assert.Equal(StatusAcompanhamento.AGUARDANDO_MOTORISTA, Nova(gps: false).Status);
        Assert.Equal(StatusAcompanhamento.ACOMPANHANDO, Nova(gps: true).Status);
        Assert.Equal(Agora, Nova().DataReferenciaEspera);
    }

    [Fact]
    public void Embarque_e_cancelamento_finalizam_com_motivos_distintos()
    {
        var embarque = Nova();
        embarque.RegistrarEmbarque(Agora.AddMinutes(5));
        Assert.Equal((StatusAcompanhamento.ENCERRADO, MotivoEncerramentoAcompanhamento.EMBARQUE),
            (embarque.Status, embarque.MotivoEncerramento!.Value));

        var cancelada = Nova();
        cancelada.Cancelar(Agora);
        Assert.Equal((StatusAcompanhamento.CANCELADO, MotivoEncerramentoAcompanhamento.CANCELADO_PELO_RESPONSAVEL),
            (cancelada.Status, cancelada.MotivoEncerramento!.Value));
    }

    [Fact]
    public void Sessao_finalizada_nao_aceita_novas_acoes()
    {
        var s = Nova();
        s.RegistrarEmbarque(Agora);
        Assert.Throws<InvalidOperationException>(() => s.Cancelar(Agora));
        Assert.Throws<InvalidOperationException>(() => s.ContinuarEspera(Agora));
        Assert.Throws<InvalidOperationException>(() => s.EncerrarPorSistema(MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO, Agora));
    }

    [Fact]
    public void Continuar_espera_reinicia_referencia()
    {
        var s = Nova();
        s.ContinuarEspera(Agora.AddMinutes(61));
        Assert.Equal(Agora.AddMinutes(61), s.DataReferenciaEspera);
        Assert.Null(s.DataConfirmacaoEsperaSolicitada);
        Assert.True(s.EstaAberta);
    }

    [Fact]
    public void Snapshot_inclui_condominio_e_referencia()
    {
        var passageiro = new Passageiro(1, "Ana", new DateOnly(2018, 1, 1), Agora);
        passageiro.DefinirEndereco(new DadosEndereco("01310100", "Av. Paulista", "1000", "Ap 5", "Bela Vista", "São Paulo",
            "SP", "BR", "Ed. Central", "B", "52", "Portaria lateral", -23.56m, -46.65m), Agora);

        var snapshot = SessaoAcompanhamento.MontarSnapshot(passageiro.Endereco!);

        Assert.Equal(
            "Av. Paulista, 1000 - Ap 5 | Bela Vista | São Paulo/SP | CEP 01310-100 | Ed. Central Bloco B Unidade 52 | Ref.: Portaria lateral",
            snapshot);
    }
}
