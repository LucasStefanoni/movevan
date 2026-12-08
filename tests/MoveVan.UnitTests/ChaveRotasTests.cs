using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.Api.Modules.EtaRouting.Domain;
using MoveVan.Api.Modules.EtaRouting.Infrastructure;

namespace MoveVan.UnitTests;

/// <summary>Chave Google própria do motorista para o ETA (decisoes.md 2026-12-08).</summary>
public class ChaveRotasTests
{
    private const string ChaveValida = "AIzaSyA1234567890abcdefghijklmnopqrstuv";

    private static CifraChaveRotasAesGcm Cifra(string? mestra = null, string ambiente = "Development") =>
        new(Options.Create(new ChavesRotasOptions { ChaveMestra = mestra ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }),
            new HostingEnvironment { EnvironmentName = ambiente }, NullLogger<CifraChaveRotasAesGcm>.Instance);

    [Theory]
    [InlineData(ChaveValida, true)]
    [InlineData("AIzaSyA1234567890abcdefghijklmnopqrst_-", true)]
    [InlineData("AIzaSyA1234567890abcdefghijklmnopqrstu", false)]   // 38 caracteres
    [InlineData("BIzaSyA1234567890abcdefghijklmnopqrstuv", false)]  // prefixo errado
    [InlineData("AIzaSyA1234567890abcdefghijklmnopqrs uv", false)]  // espaço
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Formato_da_chave_google(string? chave, bool valida) =>
        Assert.Equal(valida, FormatoChaveGoogle.Valido(chave));

    [Fact]
    public void Cifra_ida_e_volta_sem_guardar_o_texto_original()
    {
        var cifra = Cifra();
        var cifrada = cifra.Cifrar(ChaveValida, 42);

        Assert.StartsWith("v1.", cifrada);
        Assert.DoesNotContain(ChaveValida, cifrada);
        Assert.NotEqual(cifrada, cifra.Cifrar(ChaveValida, 42)); // nonce aleatório
        Assert.Equal(ChaveValida, cifra.Decifrar(cifrada, 42));
        Assert.True(cifrada.Length <= 200); // cabe na coluna varchar(200)
    }

    [Fact]
    public void Texto_cifrado_de_um_motorista_nao_serve_para_outro()
    {
        var cifra = Cifra();
        Assert.Null(cifra.Decifrar(cifra.Cifrar(ChaveValida, 42), 43));
    }

    [Fact]
    public void Texto_adulterado_ou_de_outra_chave_mestra_nao_decifra()
    {
        var cifra = Cifra();
        var cifrada = cifra.Cifrar(ChaveValida, 7);
        var bytes = Convert.FromBase64String(cifrada[3..]);
        bytes[^1] ^= 0x01;

        Assert.Null(cifra.Decifrar("v1." + Convert.ToBase64String(bytes), 7));
        Assert.Null(cifra.Decifrar("lixo", 7));
        Assert.Null(cifra.Decifrar("v1.!!!", 7));
        Assert.Null(Cifra().Decifrar(cifrada, 7)); // chave-mestra diferente
    }

    [Fact]
    public void Producao_exige_chave_mestra() =>
        Assert.Throws<InvalidOperationException>(() => Cifra(mestra: "", ambiente: "Production"));

    [Theory]
    [InlineData(HttpStatusCode.OK, "[]", ResultadoValidacaoChave.Valida)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"details":[{"reason":"API_KEY_INVALID"}]}}""", ResultadoValidacaoChave.Invalida)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"status":"PERMISSION_DENIED"}}""", ResultadoValidacaoChave.SemPermissao)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}""", ResultadoValidacaoChave.Indisponivel)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", ResultadoValidacaoChave.Indisponivel)]
    [InlineData(HttpStatusCode.InternalServerError, "{}", ResultadoValidacaoChave.Indisponivel)]
    public void Validacao_interpreta_a_resposta_do_google(HttpStatusCode status, string corpo, ResultadoValidacaoChave esperado) =>
        Assert.Equal(esperado, ValidadorChaveGoogle.Interpretar(status, corpo));

    [Fact]
    public void Entidade_guarda_so_o_final_de_quatro_caracteres()
    {
        var c = new ChaveRotasMotorista(1, "v1.abc", "stuv", DateTime.UtcNow);
        Assert.Equal("stuv", c.Final);
        Assert.Throws<ArgumentException>(() => c.Substituir("v1.abc", "uv", DateTime.UtcNow));
        Assert.Throws<ArgumentException>(() => new ChaveRotasMotorista(1, " ", "stuv", DateTime.UtcNow));
    }

    // ---------------------------------------------------------------- provedor Google: qual chave vai no header

    private sealed class HandlerGravador : HttpMessageHandler
    {
        public List<string?> Chaves { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chaves.Add(request.Headers.TryGetValues("X-Goog-Api-Key", out var v) ? v.Single() : null);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""[{"originIndex":0,"destinationIndex":0,"duration":"300s","distanceMeters":1000}]""")
            });
        }
    }

    private static (ProvedorGoogleRoutes Provedor, HandlerGravador Handler) Provedor(string chaveServidor)
    {
        var handler = new HandlerGravador();
        var provedor = new ProvedorGoogleRoutes(new HttpClient(handler),
            Options.Create(new GoogleRoutesOptions { ApiKey = chaveServidor }), NullLogger<ProvedorGoogleRoutes>.Instance);
        return (provedor, handler);
    }

    private static readonly Coordenada Origem = new(-23.57m, -46.65m);
    private static readonly IReadOnlyList<Coordenada> Destinos = [new(-23.56m, -46.65m)];

    [Fact]
    public async Task Provedor_usa_a_chave_do_motorista_antes_da_do_servidor()
    {
        var (provedor, handler) = Provedor("chave-servidor");
        var r = await provedor.CalcularAsync(Origem, Destinos, "chave-motorista", CancellationToken.None);

        Assert.Equal(["chave-motorista"], handler.Chaves);
        Assert.True(r[0].Sucesso);
    }

    [Fact]
    public async Task Provedor_sem_chave_do_motorista_usa_a_do_servidor()
    {
        var (provedor, handler) = Provedor("chave-servidor");
        await provedor.CalcularAsync(Origem, Destinos, null, CancellationToken.None);
        Assert.Equal(["chave-servidor"], handler.Chaves);
    }

    [Fact]
    public async Task Sem_nenhuma_chave_o_eta_fica_indisponivel_sem_chamar_o_google()
    {
        var (provedor, handler) = Provedor("");
        var r = await provedor.CalcularAsync(Origem, Destinos, null, CancellationToken.None);

        Assert.Empty(handler.Chaves);
        Assert.False(r[0].Sucesso);
    }
}
