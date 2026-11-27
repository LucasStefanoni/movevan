namespace MoveVan.Api.Modules.SchoolTransport.Domain;

/// <summary>Spec 5.6. "GPS indisponível" não é estado: é derivado do compartilhamento do motorista.</summary>
public enum StatusAcompanhamento
{
    AGUARDANDO_MOTORISTA,
    ACOMPANHANDO,
    ENCERRADO,
    CANCELADO
}

public enum MotivoEncerramentoAcompanhamento
{
    /// <summary>"Já estou a bordo".</summary>
    EMBARQUE,
    /// <summary>Cancelamento confirmado pelo responsável (RN-14).</summary>
    CANCELADO_PELO_RESPONSAVEL,
    /// <summary>Vínculo encerrado pelo administrador ou substituído por troca de motorista.</summary>
    VINCULO_ENCERRADO,
    PASSAGEIRO_DESATIVADO,
    CONTA_SUSPENSA
}

/// <summary>
/// RF-12 / spec 5.5: sessão individual de acompanhamento de um passageiro. RN-11: uma aberta por vínculo.
/// RN-17 / adendo 23: guarda snapshot do destino; mudanças no endereço cadastrado não a afetam.
/// </summary>
public class SessaoAcompanhamento
{
    public const int SnapshotMaximo = 600;

    private SessaoAcompanhamento() { }

    public SessaoAcompanhamento(long vinculoId, decimal destinoLatitude, decimal destinoLongitude,
        string destinoEnderecoSnapshot, bool gpsDisponivel, DateTime agoraUtc)
    {
        VinculoId = vinculoId;
        DestinoLatitude = destinoLatitude;
        DestinoLongitude = destinoLongitude;
        DestinoEnderecoSnapshot = destinoEnderecoSnapshot.Length > SnapshotMaximo
            ? destinoEnderecoSnapshot[..SnapshotMaximo]
            : destinoEnderecoSnapshot;
        DataInicio = agoraUtc;
        DataReferenciaEspera = agoraUtc;
        Status = gpsDisponivel ? StatusAcompanhamento.ACOMPANHANDO : StatusAcompanhamento.AGUARDANDO_MOTORISTA;
    }

    public long Id { get; private set; }
    public long VinculoId { get; private set; }
    public StatusAcompanhamento Status { get; private set; }
    public DateTime DataInicio { get; private set; }
    public DateTime? DataFim { get; private set; }
    public MotivoEncerramentoAcompanhamento? MotivoEncerramento { get; private set; }

    public decimal DestinoLatitude { get; private set; }
    public decimal DestinoLongitude { get; private set; }
    public string DestinoEnderecoSnapshot { get; private set; } = null!;

    /// <summary>Captura da última posição válida do motorista recebida durante esta sessão.</summary>
    public DateTime? DataUltimaLocalizacao { get; private set; }

    /// <summary>ETA por rota/tráfego (EtaRouting). Nulo quando indisponível (GPS parado/desatualizado ou falha do provedor).</summary>
    public int? EtaAtualMinutos { get; private set; }
    public DateTime? EtaCalculadoEm { get; private set; }

    /// <summary>
    /// RF-14 / adendo 23: menor limiar de chegada (10, 5, 2) já alertado nesta sessão. Um alerta só é emitido para
    /// limiar menor que este, garantindo uma notificação por limiar mesmo com oscilação do ETA.
    /// </summary>
    public int? MenorLimiarAlertado { get; private set; }

    /// <summary>RN-21: início da espera ou da última confirmação de "continuar esperando".</summary>
    public DateTime DataReferenciaEspera { get; private set; }
    /// <summary>RN-21: quando a pergunta de continuidade foi enviada (Fase 6). Sem resposta, a sessão segue aberta.</summary>
    public DateTime? DataConfirmacaoEsperaSolicitada { get; private set; }

    public bool EstaAberta => Status is StatusAcompanhamento.AGUARDANDO_MOTORISTA or StatusAcompanhamento.ACOMPANHANDO;

    public void RegistrarEmbarque(DateTime agoraUtc) =>
        Fechar(StatusAcompanhamento.ENCERRADO, MotivoEncerramentoAcompanhamento.EMBARQUE, agoraUtc);

    public void Cancelar(DateTime agoraUtc) =>
        Fechar(StatusAcompanhamento.CANCELADO, MotivoEncerramentoAcompanhamento.CANCELADO_PELO_RESPONSAVEL, agoraUtc);

    public void EncerrarPorSistema(MotivoEncerramentoAcompanhamento motivo, DateTime agoraUtc) =>
        Fechar(StatusAcompanhamento.ENCERRADO, motivo, agoraUtc);

    /// <summary>RN-21: o responsável confirma que quer continuar; o prazo de espera recomeça.</summary>
    public void ContinuarEspera(DateTime agoraUtc)
    {
        GarantirAberta();
        DataReferenciaEspera = agoraUtc;
        DataConfirmacaoEsperaSolicitada = null;
    }

    private void Fechar(StatusAcompanhamento status, MotivoEncerramentoAcompanhamento motivo, DateTime agoraUtc)
    {
        GarantirAberta();
        Status = status;
        MotivoEncerramento = motivo;
        DataFim = agoraUtc;
    }

    private void GarantirAberta()
    {
        if (!EstaAberta) throw new InvalidOperationException($"Acompanhamento já finalizado ({Status}).");
    }

    /// <summary>Texto do destino no momento da sessão (adendo 23, DestinoEnderecoSnapshot).</summary>
    public static string MontarSnapshot(Endereco e)
    {
        var partes = new List<string>
        {
            $"{e.Logradouro}, {e.Numero}" + (string.IsNullOrEmpty(e.Complemento) ? "" : $" - {e.Complemento}"),
            e.Bairro,
            $"{e.Cidade}/{e.Estado}",
            $"CEP {e.Cep[..5]}-{e.Cep[5..]}"
        };
        var condominio = string.Join(" ", new[]
        {
            e.Condominio,
            e.Bloco is null ? null : $"Bloco {e.Bloco}",
            e.Unidade is null ? null : $"Unidade {e.Unidade}"
        }.Where(s => !string.IsNullOrEmpty(s)));
        if (condominio.Length > 0) partes.Add(condominio);
        if (!string.IsNullOrEmpty(e.Referencia)) partes.Add($"Ref.: {e.Referencia}");
        return string.Join(" | ", partes);
    }
}
