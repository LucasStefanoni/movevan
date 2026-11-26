namespace RotaVan.Api.Modules.SchoolTransport.Domain;

/// <summary>
/// Spec 5.6 + adendo 26.2. CANCELADO foi acrescentado para a solicitação desistida pelo responsável,
/// separando-a da rejeição administrativa.
/// </summary>
public enum StatusVinculo
{
    PENDENTE,
    APROVADO,
    REJEITADO,
    CANCELADO,
    ENCERRADO
}

/// <summary>
/// Vínculo entre passageiro e motorista. RN-04: no máximo um APROVADO por passageiro;
/// RN-06: só o administrador aprova ou rejeita; RN-07: troca preserva o histórico.
/// </summary>
public class VinculoMotoristaPassageiro
{
    public const int MotivoMinimo = 5;
    public const int MotivoMaximo = 500;

    private VinculoMotoristaPassageiro() { }

    public VinculoMotoristaPassageiro(long motoristaId, long passageiroId, long solicitadoPorUsuarioId, DateTime agoraUtc)
    {
        MotoristaId = motoristaId;
        PassageiroId = passageiroId;
        SolicitadoPorUsuarioId = solicitadoPorUsuarioId;
        Status = StatusVinculo.PENDENTE;
        DataSolicitacao = agoraUtc;
    }

    public long Id { get; private set; }
    public long MotoristaId { get; private set; }
    public long PassageiroId { get; private set; }
    public long SolicitadoPorUsuarioId { get; private set; }
    public StatusVinculo Status { get; private set; }
    public DateTime DataSolicitacao { get; private set; }

    public DateTime? DataAprovacao { get; private set; }
    public long? AprovadoPorUsuarioId { get; private set; }
    /// <summary>Em uma troca de motorista, o vínculo que este substituiu.</summary>
    public long? VinculoSubstituidoId { get; private set; }

    public DateTime? DataRejeicao { get; private set; }
    public long? RejeitadoPorUsuarioId { get; private set; }
    public string? MotivoRejeicao { get; private set; }

    public DateTime? DataCancelamento { get; private set; }

    public DateTime? DataEncerramento { get; private set; }
    public long? EncerradoPorUsuarioId { get; private set; }
    public string? MotivoEncerramento { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public void Aprovar(long administradorId, long? vinculoSubstituidoId, DateTime agoraUtc)
    {
        Garantir(StatusVinculo.PENDENTE, "aprovada");
        Status = StatusVinculo.APROVADO;
        AprovadoPorUsuarioId = administradorId;
        DataAprovacao = agoraUtc;
        VinculoSubstituidoId = vinculoSubstituidoId;
    }

    public void Rejeitar(long administradorId, string motivo, DateTime agoraUtc)
    {
        Garantir(StatusVinculo.PENDENTE, "rejeitada");
        Status = StatusVinculo.REJEITADO;
        RejeitadoPorUsuarioId = administradorId;
        DataRejeicao = agoraUtc;
        MotivoRejeicao = ValidarMotivo(motivo);
    }

    /// <summary>O próprio responsável desiste da solicitação pendente.</summary>
    public void Cancelar(DateTime agoraUtc)
    {
        Garantir(StatusVinculo.PENDENTE, "cancelada");
        Status = StatusVinculo.CANCELADO;
        DataCancelamento = agoraUtc;
    }

    /// <summary>Encerramento administrativo, por troca de motorista ou por desativação do passageiro.</summary>
    public void Encerrar(long usuarioId, string motivo, DateTime agoraUtc)
    {
        if (Status != StatusVinculo.APROVADO)
            throw new InvalidOperationException($"Somente vínculo aprovado pode ser encerrado (status atual: {Status}).");
        Status = StatusVinculo.ENCERRADO;
        EncerradoPorUsuarioId = usuarioId;
        DataEncerramento = agoraUtc;
        MotivoEncerramento = ValidarMotivo(motivo);
    }

    private void Garantir(StatusVinculo esperado, string acao)
    {
        if (Status != esperado)
            throw new InvalidOperationException($"Solicitação com status {Status} não pode ser {acao}.");
    }

    private static string ValidarMotivo(string motivo)
    {
        var limpo = motivo?.Trim() ?? "";
        if (limpo.Length is < MotivoMinimo or > MotivoMaximo)
            throw new ArgumentException($"O motivo deve ter entre {MotivoMinimo} e {MotivoMaximo} caracteres.", nameof(motivo));
        return limpo;
    }
}
