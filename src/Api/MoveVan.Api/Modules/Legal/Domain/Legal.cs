namespace MoveVan.Api.Modules.Legal.Domain;

public enum TipoDocumentoLegal
{
    TERMOS_USO,
    POLITICA_PRIVACIDADE
}

/// <summary>Documento legal versionado. No máximo um ativo por tipo.</summary>
public class DocumentoLegal
{
    public const int VersaoMaxima = 20;
    public const int ConteudoMinimo = 50;
    public const int ConteudoMaximo = 200_000;

    private DocumentoLegal() { }

    public DocumentoLegal(TipoDocumentoLegal tipo, string versao, string conteudo, DateTime agoraUtc)
    {
        TipoDocumento = tipo;
        Versao = versao;
        Conteudo = conteudo;
        DataPublicacao = agoraUtc;
        Ativo = true;
    }

    public long Id { get; private set; }
    public TipoDocumentoLegal TipoDocumento { get; private set; }
    public string Versao { get; private set; } = null!;
    public string Conteudo { get; private set; } = null!;
    public DateTime DataPublicacao { get; private set; }
    public bool Ativo { get; private set; }

    /// <summary>Sai de vigência quando uma nova versão do mesmo tipo é publicada. Nunca é apagado (aceites apontam para ele).</summary>
    public void Desativar() => Ativo = false;
}

/// <summary>Aceite versionado de um documento legal pelo usuário.</summary>
public class AceiteDocumento
{
    private AceiteDocumento() { }

    public AceiteDocumento(long usuarioId, long documentoLegalId, DateTime agoraUtc, string? ipOrigem,
        bool consentimentoExplicito)
    {
        UsuarioId = usuarioId;
        DocumentoLegalId = documentoLegalId;
        DataHoraAceite = agoraUtc;
        IpOrigem = ipOrigem?.Length > 45 ? ipOrigem[..45] : ipOrigem;
        ConsentimentoExplicito = consentimentoExplicito;
    }

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    public long DocumentoLegalId { get; private set; }
    /// <summary>Passageiro relacionado ao aceite, quando aplicável (spec seção 10). Fluxo depende da revisão jurídica.</summary>
    public long? PassageiroId { get; private set; }
    public DateTime DataHoraAceite { get; private set; }
    public string? IpOrigem { get; private set; }
    public bool ConsentimentoExplicito { get; private set; }
    public DateTime? RevogadoEm { get; private set; }
}
