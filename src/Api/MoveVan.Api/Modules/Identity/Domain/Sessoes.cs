namespace MoveVan.Api.Modules.Identity.Domain;

/// <summary>Sessão de autenticação ligada a um refresh token (somente o hash é armazenado).</summary>
public class SessaoAutenticacao
{
    private SessaoAutenticacao() { }

    public SessaoAutenticacao(long usuarioId, string refreshTokenHash, DateTime agoraUtc, DateTime expiraEm,
        string? dispositivo, string? ip)
    {
        UsuarioId = usuarioId;
        RefreshTokenHash = refreshTokenHash;
        CriadoEm = agoraUtc;
        ExpiraEm = expiraEm;
        UltimoUsoEm = agoraUtc;
        Dispositivo = dispositivo?.Length > 200 ? dispositivo[..200] : dispositivo;
        Ip = ip?.Length > 45 ? ip[..45] : ip;
    }

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    public string RefreshTokenHash { get; private set; } = null!;
    public DateTime CriadoEm { get; private set; }
    public DateTime ExpiraEm { get; private set; }
    public DateTime? RevogadoEm { get; private set; }
    public string? MotivoRevogacao { get; private set; }
    public long? SubstituidoPorId { get; private set; }
    public string? Dispositivo { get; private set; }
    public string? Ip { get; private set; }
    public DateTime UltimoUsoEm { get; private set; }

    public bool EstaAtiva(DateTime agoraUtc) => RevogadoEm is null && ExpiraEm > agoraUtc;
}

public static class MotivosRevogacao
{
    public const string Rotacao = "ROTACAO";
    public const string Logout = "LOGOUT";
    public const string TrocaSenha = "TROCA_SENHA";
    public const string ReusoDetectado = "REUSO_REFRESH_TOKEN";
    public const string Administrativo = "ADMINISTRATIVO";
}

/// <summary>RF-17: token de uso único para recuperação de senha.</summary>
public class TokenRecuperacaoSenha
{
    private TokenRecuperacaoSenha() { }

    public TokenRecuperacaoSenha(long usuarioId, string tokenHash, DateTime agoraUtc, DateTime expiraEm)
    {
        UsuarioId = usuarioId;
        TokenHash = tokenHash;
        DataCriacao = agoraUtc;
        DataExpiracao = expiraEm;
    }

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTime DataCriacao { get; private set; }
    public DateTime DataExpiracao { get; private set; }
    public DateTime? DataUtilizacao { get; private set; }
    /// <summary>Preenchida quando um novo token é emitido e este deixa de valer.</summary>
    public DateTime? DataInvalidacao { get; private set; }

    public bool EhUtilizavel(DateTime agoraUtc) =>
        DataUtilizacao is null && DataInvalidacao is null && DataExpiracao > agoraUtc;

    public void MarcarUtilizado(DateTime agoraUtc) => DataUtilizacao = agoraUtc;
}
