using System.Security.Cryptography;
using System.Text;
using MoveVan.Api.Modules.Identity.Domain;

namespace MoveVan.Api.Modules.Identity.Application;

/// <summary>Tokens opacos de alta entropia; o banco só guarda o SHA-256.</summary>
public static class TokenSeguro
{
    public static string Gerar() =>
        Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string valor) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(valor)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class PoliticaSenha
{
    public const int Minimo = 8;
    public const int Maximo = 128;

    public static string? Validar(string? senha)
    {
        if (string.IsNullOrEmpty(senha)) return "Senha obrigatória.";
        if (senha.Length is < Minimo or > Maximo) return $"A senha deve ter entre {Minimo} e {Maximo} caracteres.";
        if (!senha.Any(char.IsLetter) || !senha.Any(char.IsDigit))
            return "A senha deve conter letras e números.";
        return null;
    }
}

public interface IHasherSenha
{
    string Gerar(string senha);
    ResultadoVerificacaoSenha Verificar(string hash, string senha);
}

public enum ResultadoVerificacaoSenha
{
    Invalida,
    Valida,
    ValidaPrecisaRehash
}

public interface IGeradorTokenAcesso
{
    (string Token, DateTime ExpiraEm) Gerar(Usuario usuario, long sessaoId, int minutos);
}

public interface IEnvioEmail
{
    Task EnviarAsync(string destinatario, string assunto, string corpo, CancellationToken ct);
}
