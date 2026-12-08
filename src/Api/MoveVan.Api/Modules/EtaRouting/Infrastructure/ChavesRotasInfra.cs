using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;
using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.Api.Modules.EtaRouting.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;

namespace MoveVan.Api.Modules.EtaRouting.Infrastructure;

internal sealed class ChaveRotasMotoristaConfiguration : IEntityTypeConfiguration<ChaveRotasMotorista>
{
    public void Configure(EntityTypeBuilder<ChaveRotasMotorista> b)
    {
        b.ToTable("ChaveRotasMotorista");
        b.HasKey(c => c.Id).HasName("PK_ChaveRotasMotorista");
        b.Property(c => c.ChaveCifrada).HasColumnType("varchar(200)").IsRequired();
        b.Property(c => c.Final).HasColumnType("varchar(4)").IsRequired();
        b.Property(c => c.DataCadastro).HasDefaultValueSql("SYSUTCDATETIME()");

        b.HasOne<Motorista>().WithOne().HasForeignKey<ChaveRotasMotorista>(c => c.MotoristaId)
            .HasConstraintName("FK_ChaveRotasMotorista_Motorista").OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(c => c.MotoristaId).IsUnique().HasDatabaseName("UQ_ChaveRotasMotorista_Motorista");
    }
}

public sealed class ChavesRotasOptions
{
    public const string Secao = "Eta:ChavesMotorista";
    /// <summary>
    /// 32 bytes em Base64 (AES-256-GCM). Nunca versionar: user-secrets ou Eta__ChavesMotorista__ChaveMestra.
    /// Trocar este valor torna as chaves gravadas ilegíveis (os motoristas precisam cadastrá-las de novo).
    /// </summary>
    public string ChaveMestra { get; set; } = "";

    public static bool Valida(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return false;
        Span<byte> destino = stackalloc byte[64];
        return Convert.TryFromBase64String(base64, destino, out var n) && n == 32;
    }
}

/// <summary>
/// AES-256-GCM. Formato: "v1." + Base64(nonce[12] | tag[16] | cifrado). O id do motorista entra como dado
/// associado: copiar o texto cifrado para outro motorista faz a decifragem falhar.
/// </summary>
internal sealed class CifraChaveRotasAesGcm : ICifraChaveRotas
{
    private const string Prefixo = "v1.";
    private readonly byte[] _chave;
    private readonly ILogger<CifraChaveRotasAesGcm> _logger;

    public CifraChaveRotasAesGcm(IOptions<ChavesRotasOptions> options, IHostEnvironment env, ILogger<CifraChaveRotasAesGcm> logger)
    {
        _logger = logger;
        var configurada = options.Value.ChaveMestra;
        if (ChavesRotasOptions.Valida(configurada))
        {
            _chave = Convert.FromBase64String(configurada);
        }
        else if (env.IsProduction())
        {
            throw new InvalidOperationException($"{ChavesRotasOptions.Secao}:ChaveMestra obrigatória em produção (32 bytes em Base64).");
        }
        else
        {
            // Desenvolvimento/testes: chave efêmera; as chaves gravadas deixam de valer quando o processo reinicia.
            _chave = RandomNumberGenerator.GetBytes(32);
        }
    }

    public string Cifrar(string chave, long motoristaId)
    {
        var texto = Encoding.UTF8.GetBytes(chave);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cifrado = new byte[texto.Length];
        using (var aes = new AesGcm(_chave, tag.Length))
            aes.Encrypt(nonce, texto, cifrado, tag, Associado(motoristaId));
        return Prefixo + Convert.ToBase64String([.. nonce, .. tag, .. cifrado]);
    }

    public string? Decifrar(string chaveCifrada, long motoristaId)
    {
        try
        {
            if (!chaveCifrada.StartsWith(Prefixo, StringComparison.Ordinal)) return null;
            var bytes = Convert.FromBase64String(chaveCifrada[Prefixo.Length..]);
            if (bytes.Length <= 28) return null;
            var texto = new byte[bytes.Length - 28];
            using var aes = new AesGcm(_chave, 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), texto, Associado(motoristaId));
            return Encoding.UTF8.GetString(texto);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            _logger.LogWarning("Chave de rotas do motorista {MotoristaId} não pôde ser decifrada.", motoristaId);
            return null;
        }
    }

    private static byte[] Associado(long motoristaId)
    {
        var dado = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(dado, motoristaId);
        return dado;
    }
}

/// <summary>Desenvolvimento/testes sem Google: só confere o formato.</summary>
internal sealed class ValidadorChaveSomenteFormato : IValidadorChaveRotas
{
    public Task<ResultadoValidacaoChave> ValidarAsync(string chave, CancellationToken ct) =>
        Task.FromResult(FormatoChaveGoogle.Valido(chave) ? ResultadoValidacaoChave.Valida : ResultadoValidacaoChave.Invalida);
}

/// <summary>
/// Faz uma matriz 1×1 de verdade com a chave (1 elemento cobrado na conta do próprio motorista) para garantir
/// que ela calcula rotas antes de ser gravada.
/// </summary>
internal sealed class ValidadorChaveGoogle(HttpClient http, IOptions<GoogleRoutesOptions> options,
    ILogger<ValidadorChaveGoogle> logger) : IValidadorChaveRotas
{
    public async Task<ResultadoValidacaoChave> ValidarAsync(string chave, CancellationToken ct)
    {
        object Ponto(double lat, double lng) => new { waypoint = new { location = new { latLng = new { latitude = lat, longitude = lng } } } };
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Endpoint)
        {
            Content = JsonContent.Create(new
            {
                origins = new[] { Ponto(-23.5614, -46.6559) },
                destinations = new[] { Ponto(-23.5629, -46.6544) },
                travelMode = "DRIVE",
                routingPreference = "TRAFFIC_AWARE"
            })
        };
        request.Headers.Add("X-Goog-Api-Key", chave);
        request.Headers.Add("X-Goog-FieldMask", "originIndex,destinationIndex,status");
        try
        {
            using var resposta = await http.SendAsync(request, ct);
            var corpo = await resposta.Content.ReadAsStringAsync(ct);
            var resultado = Interpretar(resposta.StatusCode, corpo);
            if (resultado != ResultadoValidacaoChave.Valida)
                logger.LogInformation("Validação de chave de rotas: {Resultado} (HTTP {Status}).", resultado, (int)resposta.StatusCode);
            return resultado;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Falha ao validar chave de rotas no Google.");
            return ResultadoValidacaoChave.Indisponivel;
        }
    }

    /// <summary>Mapeia a resposta do Google (google.rpc.Status) para o resultado da validação. Função pura.</summary>
    internal static ResultadoValidacaoChave Interpretar(HttpStatusCode status, string corpo) => status switch
    {
        HttpStatusCode.OK => ResultadoValidacaoChave.Valida,
        HttpStatusCode.BadRequest when corpo.Contains("API_KEY_INVALID", StringComparison.Ordinal) =>
            ResultadoValidacaoChave.Invalida,
        HttpStatusCode.Unauthorized => ResultadoValidacaoChave.Invalida,
        HttpStatusCode.Forbidden => ResultadoValidacaoChave.SemPermissao,
        _ => ResultadoValidacaoChave.Indisponivel
    };
}
