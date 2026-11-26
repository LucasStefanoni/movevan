namespace RotaVan.Api.Modules.Legal.Domain;

/// <summary>Direitos do titular (LGPD art. 18) que exigem análise humana. Acesso/portabilidade é self-service (exportação).</summary>
public enum TipoSolicitacaoTitular
{
    EXCLUSAO,
    CORRECAO,
    REVOGACAO_CONSENTIMENTO,
    INFORMACAO
}

public enum StatusSolicitacaoTitular
{
    ABERTA,
    ATENDIDA,
    RECUSADA
}

/// <summary>
/// Pedido do titular, tratado pelo administrador. A execução (ex.: anonimização na exclusão) segue o procedimento
/// definido pela revisão jurídica — aqui fica o registro rastreável do pedido e da resposta.
/// </summary>
public class SolicitacaoTitular
{
    public const int TextoMaximo = 1000;
    public const int RespostaMinima = 5;

    private SolicitacaoTitular() { }

    public SolicitacaoTitular(long usuarioId, TipoSolicitacaoTitular tipo, string? detalhes, DateTime agoraUtc)
    {
        UsuarioId = usuarioId;
        Tipo = tipo;
        Detalhes = string.IsNullOrWhiteSpace(detalhes) ? null : detalhes.Trim();
        Status = StatusSolicitacaoTitular.ABERTA;
        DataSolicitacao = agoraUtc;
    }

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    public TipoSolicitacaoTitular Tipo { get; private set; }
    public string? Detalhes { get; private set; }
    public StatusSolicitacaoTitular Status { get; private set; }
    public DateTime DataSolicitacao { get; private set; }
    public DateTime? DataConclusao { get; private set; }
    public long? ConcluidaPorUsuarioId { get; private set; }
    public string? Resposta { get; private set; }

    public void Concluir(bool atendida, string resposta, long administradorId, DateTime agoraUtc)
    {
        if (Status != StatusSolicitacaoTitular.ABERTA)
            throw new InvalidOperationException($"Solicitação já concluída ({Status}).");
        var texto = resposta?.Trim() ?? "";
        if (texto.Length is < RespostaMinima or > TextoMaximo)
            throw new ArgumentException($"A resposta deve ter entre {RespostaMinima} e {TextoMaximo} caracteres.", nameof(resposta));

        Status = atendida ? StatusSolicitacaoTitular.ATENDIDA : StatusSolicitacaoTitular.RECUSADA;
        Resposta = texto;
        ConcluidaPorUsuarioId = administradorId;
        DataConclusao = agoraUtc;
    }
}
