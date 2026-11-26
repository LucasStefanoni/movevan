using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using RotaVan.Api.Modules.Identity.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Identity.Infrastructure;

public sealed class JwtOptions
{
    public const string Secao = "Jwt";

    public string Issuer { get; set; } = "rotavan-api";
    public string Audience { get; set; } = "rotavan-clients";

    /// <summary>Chave HMAC com no mínimo 32 bytes. Nunca versionar: use user-secrets ou variável de ambiente.</summary>
    public string SigningKey { get; set; } = "";

    public SymmetricSecurityKey ObterChave()
    {
        var bytes = Encoding.UTF8.GetBytes(SigningKey);
        if (bytes.Length < 32)
            throw new InvalidOperationException(
                "Jwt:SigningKey ausente ou curta (mínimo 32 bytes). Configure via user-secrets ou variável de ambiente Jwt__SigningKey.");
        return new SymmetricSecurityKey(bytes);
    }
}

internal sealed class GeradorTokenAcessoJwt(IOptions<JwtOptions> options, IRelogio relogio) : IGeradorTokenAcesso
{
    private static readonly JsonWebTokenHandler Handler = new() { SetDefaultTimesOnTokenCreation = false };

    public (string Token, DateTime ExpiraEm) Gerar(Usuario usuario, long sessaoId, int minutos)
    {
        var config = options.Value;
        var agora = relogio.AgoraUtc;
        var expira = agora.AddMinutes(minutos);

        var claims = new[]
        {
            new Claim(ClaimsRotaVan.Sub, usuario.Id.ToString()),
            new Claim(ClaimsRotaVan.Role, usuario.TipoUsuario.ToString()),
            new Claim(ClaimsRotaVan.SessaoId, sessaoId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = config.Issuer,
            Audience = config.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = agora,
            IssuedAt = agora,
            Expires = expira,
            SigningCredentials = new SigningCredentials(config.ObterChave(), SecurityAlgorithms.HmacSha256)
        });

        return (token, expira);
    }
}

/// <summary>PBKDF2 (HMAC-SHA512, 100 mil iterações) do ASP.NET Core Identity.</summary>
internal sealed class HasherSenhaPbkdf2 : IHasherSenha
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Usuario = new();

    public string Gerar(string senha) => Hasher.HashPassword(Usuario, senha);

    public ResultadoVerificacaoSenha Verificar(string hash, string senha) =>
        Hasher.VerifyHashedPassword(Usuario, hash, senha) switch
        {
            PasswordVerificationResult.Success => ResultadoVerificacaoSenha.Valida,
            PasswordVerificationResult.SuccessRehashNeeded => ResultadoVerificacaoSenha.ValidaPrecisaRehash,
            _ => ResultadoVerificacaoSenha.Invalida
        };
}

/// <summary>Somente desenvolvimento: grava e-mails em App_Data/emails para inspeção manual.</summary>
internal sealed class EnvioEmailArquivoDev(IWebHostEnvironment env, ILogger<EnvioEmailArquivoDev> logger) : IEnvioEmail
{
    public async Task EnviarAsync(string destinatario, string assunto, string corpo, CancellationToken ct)
    {
        var pasta = Path.Combine(env.ContentRootPath, "App_Data", "emails");
        Directory.CreateDirectory(pasta);
        var arquivo = Path.Combine(pasta, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(arquivo, $"Para: {destinatario}\nAssunto: {assunto}\n\n{corpo}", ct);
        logger.LogInformation("E-mail de desenvolvimento gravado em {Arquivo}", arquivo);
    }
}

/// <summary>Provedor de e-mail transacional ainda não definido (adendo 26.3). Não envia nada.</summary>
internal sealed class EnvioEmailNaoConfigurado(ILogger<EnvioEmailNaoConfigurado> logger) : IEnvioEmail
{
    public Task EnviarAsync(string destinatario, string assunto, string corpo, CancellationToken ct)
    {
        logger.LogError("Provedor de e-mail não configurado. Mensagem '{Assunto}' não enviada.", assunto);
        return Task.CompletedTask;
    }
}
