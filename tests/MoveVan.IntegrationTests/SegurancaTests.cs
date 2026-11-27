using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

/// <summary>Spec 14 — Segurança: tokens forjados/expirados, escalada, mass assignment, vazamento, limites e cabeçalhos.</summary>
[Collection(ApiCollection.Nome)]
public class SegurancaTests(ApiFactory api)
{
    private static string Token(string chave, long usuarioId, string role, long sessaoId, DateTime expira, string? alg = null)
    {
        var descritor = new SecurityTokenDescriptor
        {
            Issuer = "movevan-api",
            Audience = "movevan-clients",
            Subject = new ClaimsIdentity([
                new Claim("sub", usuarioId.ToString()), new Claim("role", role), new Claim("sid", sessaoId.ToString()),
                new Claim("jti", Guid.NewGuid().ToString("N"))
            ]),
            NotBefore = expira.AddHours(-1),
            IssuedAt = expira.AddHours(-1),
            Expires = expira,
        };
        if (alg != "none")
            descritor.SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(chave)), SecurityAlgorithms.HmacSha256);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descritor);
    }

    private async Task<(Conta Conta, long SessaoId)> ResponsavelComSessaoAsync()
    {
        var (conta, _) = await api.ResponsavelAprovadoAsync();
        await api.LoginAsync(conta.Email, conta.Senha);
        var sessao = await api.ComBancoAsync(db => db.SessoesAutenticacao.Where(s => s.UsuarioId == conta.Id && s.RevogadoEm == null)
            .OrderByDescending(s => s.Id).Select(s => s.Id).FirstAsync());
        return (conta, sessao);
    }

    [Fact]
    public async Task Token_sem_assinatura_ou_com_chave_errada_e_recusado_mesmo_alegando_ser_administrador()
    {
        var (conta, sessao) = await ResponsavelComSessaoAsync();
        var futuro = DateTime.UtcNow.AddMinutes(10);

        foreach (var forjado in new[]
                 {
                     Token("outra-chave-qualquer-com-mais-de-32-bytes!!", conta.Id, "ADMINISTRADOR", sessao, futuro),
                     Token(ApiFactory.ChaveJwtTeste, conta.Id, "ADMINISTRADOR", sessao, futuro, alg: "none"),
                 })
        {
            var resposta = await api.ClienteAutenticado(forjado).GetAsync("/api/v1/admin/parametros");
            Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        }
    }

    [Fact]
    public async Task Token_expirado_e_recusado()
    {
        var (conta, sessao) = await ResponsavelComSessaoAsync();
        var expirado = Token(ApiFactory.ChaveJwtTeste, conta.Id, "RESPONSAVEL", sessao, DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.ClienteAutenticado(expirado).GetAsync("/api/v1/me")).StatusCode);

        var valido = Token(ApiFactory.ChaveJwtTeste, conta.Id, "RESPONSAVEL", sessao, DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(HttpStatusCode.OK, (await api.ClienteAutenticado(valido).GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Token_de_sessao_de_outro_usuario_e_recusado()
    {
        var (_, sessaoDeOutro) = await ResponsavelComSessaoAsync();
        var (conta, _) = await ResponsavelComSessaoAsync();
        var misturado = Token(ApiFactory.ChaveJwtTeste, conta.Id, "RESPONSAVEL", sessaoDeOutro, DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.ClienteAutenticado(misturado).GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Cadastro_ignora_campos_que_o_cliente_nao_pode_definir()
    {
        var email = $"massa.{Guid.NewGuid():N}@movevan.test";
        var resposta = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL", nomeCompleto = "Mass Assignment", email, cpf = GeradorCpf.Novo(),
            telefone = "11987654321", senha = "Senha12345", documentosAceitos = await api.DocumentosVigentesAsync(),
            statusCadastro = "APROVADO", id = 1, aprovadoPorUsuarioId = 1, senhaHash = "x"
        });
        await ApiFactory.Garantir(resposta, HttpStatusCode.Created);

        var usuario = await api.ComBancoAsync(db => db.Usuarios.SingleAsync(u => u.Email == email));
        Assert.Equal(StatusCadastro.PENDENTE, usuario.StatusCadastro);
        Assert.Null(usuario.AprovadoPorUsuarioId);
        Assert.NotEqual(1, usuario.Id);
        Assert.NotEqual("x", usuario.SenhaHash);
    }

    [Fact]
    public async Task Respostas_nao_vazam_hash_de_senha_nem_de_token()
    {
        var (conta, cliente) = await api.ResponsavelAprovadoAsync();
        var corpos = new[]
        {
            await cliente.GetStringAsync("/api/v1/me"),
            await cliente.GetStringAsync("/api/v1/me/exportacao"),
            await (await api.ClienteAdminAsync()).GetStringAsync($"/api/v1/admin/usuarios/{conta.Id}"),
        };
        foreach (var corpo in corpos)
        {
            Assert.DoesNotContain("senhaHash", corpo, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("tokenHash", corpo, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("tokenFcm", corpo, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Respostas_da_api_trazem_cabecalhos_de_seguranca_e_nao_vao_para_cache()
    {
        var (_, cliente) = await api.ResponsavelAprovadoAsync();
        var resposta = await cliente.GetAsync("/api/v1/me");

        Assert.Equal("nosniff", resposta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", resposta.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", resposta.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("frame-ancestors 'none'", resposta.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(resposta.Headers.CacheControl?.NoStore);
        Assert.False(resposta.Headers.Contains("Server"));

        // Também nas respostas de erro.
        var erro = await api.CreateClient().GetAsync("/api/v1/me");
        Assert.Equal("nosniff", erro.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Corpo_acima_de_1_MB_e_recusado_com_413()
    {
        var conteudo = new ByteArrayContent(new byte[1_100_000]);
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var resposta = await api.CreateClient().PostAsync("/api/v1/auth/register", conteudo);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Cors_so_libera_origens_configuradas()
    {
        async Task<HttpResponseMessage> Preflight(string origem)
        {
            var req = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login");
            req.Headers.Add("Origin", origem);
            req.Headers.Add("Access-Control-Request-Method", "POST");
            req.Headers.Add("Access-Control-Request-Headers", "content-type");
            return await api.CreateClient().SendAsync(req);
        }

        var permitida = await Preflight("http://localhost:5100");
        Assert.Equal("http://localhost:5100", permitida.Headers.GetValues("Access-Control-Allow-Origin").Single());

        var outra = await Preflight("https://site-malicioso.example");
        Assert.False(outra.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Health_checks_respondem_sem_autenticacao_e_sem_detalhes()
    {
        var cliente = api.CreateClient();
        var vivo = await cliente.GetAsync("/health/live");
        var pronto = await cliente.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, vivo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, pronto.StatusCode);
        Assert.Equal("Healthy", await pronto.Content.ReadAsStringAsync());
    }
}

/// <summary>API com limites baixos, em banco próprio, para testar força bruta (spec 9: "Abuso").</summary>
public sealed class ApiComLimitesBaixosFactory : ApiFactory
{
    protected override void Ajustar(IWebHostBuilder builder)
    {
        builder.UseSetting("RateLimiting:AuthPermitLimit", "3");
        builder.UseSetting("RateLimiting:GlobalPermitLimit", "8");
    }
}

public class LimitesDeRequisicaoTests(ApiComLimitesBaixosFactory api) : IClassFixture<ApiComLimitesBaixosFactory>
{
    [Fact]
    public async Task Forca_bruta_no_login_recebe_429_com_ProblemDetails()
    {
        var cliente = api.CreateClient();
        var status = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            status.Add((await cliente.PostAsJsonAsync("/api/v1/auth/login",
                new { email = ApiFactory.AdminEmail, senha = $"tentativa{i}" })).StatusCode);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized,
            HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], status);
    }

    [Fact]
    public async Task Limite_global_por_cliente_mas_health_check_fica_de_fora()
    {
        var cliente = api.CreateClient();
        var respostas = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) respostas.Add((await cliente.GetAsync("/api/v1/legal/documentos-vigentes")).StatusCode);

        Assert.Contains(HttpStatusCode.TooManyRequests, respostas);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/health/live")).StatusCode);
    }
}
