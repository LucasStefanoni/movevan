namespace RotaVan.Api.Modules.Location.Domain;

/// <summary>Nomes do script SQL de referência (sessão é feminino: ATIVA/ENCERRADA).</summary>
public enum StatusCompartilhamento
{
    ATIVA,
    ENCERRADA
}

public enum MotivoEncerramentoCompartilhamento
{
    MOTORISTA,
    CONTA_SUSPENSA
}

/// <summary>
/// RN-10: no máximo uma sessão ATIVA por motorista. Guarda a última posição aceita para leitura rápida;
/// ela some depois da janela de retenção (spec 7, "Retenção").
/// </summary>
public class SessaoCompartilhamento
{
    private SessaoCompartilhamento() { }

    public SessaoCompartilhamento(long motoristaId, DateTime agoraUtc)
    {
        MotoristaId = motoristaId;
        DataInicio = agoraUtc;
        Status = StatusCompartilhamento.ATIVA;
    }

    public long Id { get; private set; }
    public long MotoristaId { get; private set; }
    public DateTime DataInicio { get; private set; }
    public DateTime? DataFim { get; private set; }
    public StatusCompartilhamento Status { get; private set; }
    public MotivoEncerramentoCompartilhamento? MotivoEncerramento { get; private set; }

    public decimal? UltimaLatitude { get; private set; }
    public decimal? UltimaLongitude { get; private set; }
    public decimal? UltimaPrecisaoMetros { get; private set; }
    /// <summary>Horário em que o aparelho capturou a última posição aceita.</summary>
    public DateTime? DataUltimaCaptura { get; private set; }
    /// <summary>Horário em que o servidor recebeu a última posição aceita (base da retenção).</summary>
    public DateTime? DataUltimoRecebimento { get; private set; }

    public bool EstaAtiva => Status == StatusCompartilhamento.ATIVA;

    public void RegistrarUltimaPosicao(decimal latitude, decimal longitude, decimal? precisao, DateTime capturaUtc,
        DateTime agoraUtc)
    {
        UltimaLatitude = latitude;
        UltimaLongitude = longitude;
        UltimaPrecisaoMetros = precisao;
        DataUltimaCaptura = capturaUtc;
        DataUltimoRecebimento = agoraUtc;
    }

    public void Encerrar(MotivoEncerramentoCompartilhamento motivo, DateTime agoraUtc)
    {
        if (!EstaAtiva) throw new InvalidOperationException("Compartilhamento já encerrado.");
        Status = StatusCompartilhamento.ENCERRADA;
        DataFim = agoraUtc;
        MotivoEncerramento = motivo;
    }
}

/// <summary>Histórico GPS retido por GPS_RETENTION_DAYS (RN-22).</summary>
public class LocalizacaoMotorista
{
    private LocalizacaoMotorista() { }

    public LocalizacaoMotorista(long sessaoId, decimal latitude, decimal longitude, decimal? precisaoMetros,
        DateTime capturaUtc, DateTime agoraUtc)
    {
        SessaoCompartilhamentoId = sessaoId;
        Latitude = latitude;
        Longitude = longitude;
        PrecisaoMetros = precisaoMetros;
        DataCaptura = capturaUtc;
        DataRegistro = agoraUtc;
    }

    public long Id { get; private set; }
    public long SessaoCompartilhamentoId { get; private set; }
    public decimal Latitude { get; private set; }
    public decimal Longitude { get; private set; }
    public decimal? PrecisaoMetros { get; private set; }
    public DateTime DataCaptura { get; private set; }
    public DateTime DataRegistro { get; private set; }
}
