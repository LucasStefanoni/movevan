using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Legal.Domain;

namespace MoveVan.IntegrationTests.Infra;

/// <summary>
/// Sobe a API contra um banco SQL Server exclusivo da execução (criado e removido pelos testes).
/// Servidor padrão: .\SQLEXPRESS; sobrescreva com MOVEVAN_TEST_SQLSERVER.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@movevan.test";
    public const string AdminSenha = "Admin12345";
    public const string ChaveJwtTeste = "chave-de-teste-integracao-com-mais-de-32-bytes!!";

    private readonly string _connectionString;

    public ApiFactory()
    {
        var servidor = Environment.GetEnvironmentVariable("MOVEVAN_TEST_SQLSERVER") ?? @".\SQLEXPRESS";
        _connectionString =
            $"Server={servidor};Database=MoveVan_IT_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True";
    }

    public EmailCapturado Emails { get; } = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ConfigurarBase(builder);
        Ajustar(builder);
    }

    /// <summary>Permite a fábricas derivadas sobrescrever configurações (ex.: limites baixos de rate limit).</summary>
    protected virtual void Ajustar(IWebHostBuilder builder) { }

    private void ConfigurarBase(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:MoveVan", _connectionString);
        builder.UseSetting("Jwt:SigningKey", ChaveJwtTeste);
        builder.UseSetting("RateLimiting:AuthPermitLimit", "100000");
        builder.UseSetting("RateLimiting:GlobalPermitLimit", "100000");
        builder.UseSetting("Cors:OrigensPermitidas:0", "http://localhost:5100");
        // Os testes chamam limpeza, outbox, entrega, ETA e espera diretamente, de forma determinística.
        builder.UseSetting("Location:LimpezaGps:Habilitada", "false");
        builder.UseSetting("Legal:RetencaoContasExcluidas:Habilitada", "false");
        builder.UseSetting("Notificacoes:Worker:Habilitado", "false");
        builder.UseSetting("Acompanhamento:Worker:Habilitado", "false");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEnvioEmail>();
            services.AddSingleton<IEnvioEmail>(Emails);
        });
    }

    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        db.DocumentosLegais.AddRange(
            new DocumentoLegal(TipoDocumentoLegal.TERMOS_USO, "1.0", "Termos de teste", DateTime.UtcNow),
            new DocumentoLegal(TipoDocumentoLegal.POLITICA_PRIVACIDADE, "1.0", "Política de teste", DateTime.UtcNow));
        await db.SaveChangesAsync();

        await scope.ServiceProvider.GetRequiredService<IProvisionamentoAdmin>()
            .ProvisionarAsync("Administrador Teste", AdminEmail, GeradorCpf.Novo(), AdminSenha, CancellationToken.None);
    }

    public new async Task DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }
        await base.DisposeAsync();
    }

    public async Task<T> ComBancoAsync<T>(Func<AppDbContext, Task<T>> acao)
    {
        await using var scope = Services.CreateAsyncScope();
        return await acao(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public string ConnectionString => _connectionString;

    // ------------------------------------------------------------------ helpers de cenário

    public HttpClient ClienteAutenticado(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public async Task<IReadOnlyList<long>> DocumentosVigentesAsync()
    {
        var docs = await CreateClient().GetFromJsonAsync<List<DocumentoVigente>>("/api/v1/legal/documentos-vigentes", Json);
        return docs!.Select(d => d.Id).ToList();
    }

    public async Task<Conta> RegistrarAsync(TipoUsuario tipo, string senha = "Senha12345")
    {
        var email = $"{tipo.ToString().ToLowerInvariant()}.{Guid.NewGuid():N}@movevan.test";
        var resposta = await CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = tipo.ToString(),
            nomeCompleto = $"Teste {tipo}",
            email,
            cpf = GeradorCpf.Novo(),
            telefone = "(11) 98765-4321",
            senha,
            documentosAceitos = await DocumentosVigentesAsync()
        }, Json);
        await Garantir(resposta, System.Net.HttpStatusCode.Created);
        var registro = (await resposta.Content.ReadFromJsonAsync<RegistroResponse>(Json))!;
        return new Conta(registro.Id, email, senha);
    }

    public async Task<TokensResponse> LoginAsync(string email, string senha)
    {
        var resposta = await CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email, senha }, Json);
        await Garantir(resposta, System.Net.HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<TokensResponse>(Json))!;
    }

    public async Task<HttpClient> ClienteAdminAsync() =>
        ClienteAutenticado((await LoginAsync(AdminEmail, AdminSenha)).AccessToken);

    /// <summary>Motorista aprovado, com o código gerado e cliente autenticado.</summary>
    public async Task<(Conta Conta, string Codigo, HttpClient Cliente)> MotoristaAprovadoAsync()
    {
        var conta = await RegistrarAsync(TipoUsuario.MOTORISTA);
        var admin = await ClienteAdminAsync();
        var resposta = await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null);
        await Garantir(resposta, System.Net.HttpStatusCode.OK);
        var codigo = (await resposta.Content.ReadFromJsonAsync<MoveVan.Api.Modules.Administration.Application.DecisaoCadastroResponse>(Json))!
            .CodigoMotorista!;
        return (conta, codigo, ClienteAutenticado((await LoginAsync(conta.Email, conta.Senha)).AccessToken));
    }

    /// <summary>Responsável aprovado (conta + cliente).</summary>
    public async Task<(Conta Conta, HttpClient Cliente)> ResponsavelAprovadoAsync()
    {
        var conta = await RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var admin = await ClienteAdminAsync();
        await Garantir(await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null),
            System.Net.HttpStatusCode.OK);
        return (conta, ClienteAutenticado((await LoginAsync(conta.Email, conta.Senha)).AccessToken));
    }

    /// <summary>Cria um passageiro com ponto de embarque para o responsável do cliente.</summary>
    public static async Task<long> PassageiroComEnderecoAsync(HttpClient responsavel, string nome = "Passageiro Teste")
    {
        var resposta = await responsavel.PostAsJsonAsync("/api/v1/passageiros", new
        {
            nomeCompleto = nome,
            dataNascimento = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-9)),
            endereco = new
            {
                cep = "01310100", logradouro = "Av. Paulista", numero = "1000", bairro = "Bela Vista",
                cidade = "São Paulo", estado = "SP", latitude = -23.56135m, longitude = -46.65634m
            }
        }, Json);
        await Garantir(resposta, System.Net.HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<MoveVan.Api.Modules.SchoolTransport.Application.PassageiroDto>(Json))!.Id;
    }

    /// <summary>Cria a conta, aprova pelo administrador e devolve um cliente autenticado.</summary>
    public async Task<HttpClient> ClienteAprovadoAsync(TipoUsuario tipo)
    {
        var conta = await RegistrarAsync(tipo);
        var admin = await ClienteAdminAsync();
        await Garantir(await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null),
            System.Net.HttpStatusCode.OK);
        return ClienteAutenticado((await LoginAsync(conta.Email, conta.Senha)).AccessToken);
    }

    public static async Task Garantir(HttpResponseMessage resposta, System.Net.HttpStatusCode esperado)
    {
        if (resposta.StatusCode != esperado)
            Assert.Fail($"Esperado {(int)esperado}, recebido {(int)resposta.StatusCode}: " +
                        await resposta.Content.ReadAsStringAsync());
    }

    private sealed record DocumentoVigente(long Id);
}

public sealed record Conta(long Id, string Email, string Senha);

[CollectionDefinition(Nome)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Nome = "api";
}

public sealed class EmailCapturado : IEnvioEmail
{
    private readonly ConcurrentQueue<(string Para, string Assunto, string Corpo)> _mensagens = new();

    public Task EnviarAsync(string destinatario, string assunto, string corpo, CancellationToken ct)
    {
        _mensagens.Enqueue((destinatario, assunto, corpo));
        return Task.CompletedTask;
    }

    public IReadOnlyList<(string Para, string Assunto, string Corpo)> Para(string email) =>
        _mensagens.Where(m => m.Para.Equals(email, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>O token é a última linha do corpo da mensagem de recuperação.</summary>
    public string UltimoTokenRecuperacao(string email) =>
        Para(email).Last().Corpo.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last().Trim();
}

public static class GeradorCpf
{
    public static string Novo()
    {
        while (true)
        {
            var digitos = Enumerable.Range(0, 9).Select(_ => Random.Shared.Next(10)).ToList();
            if (digitos.Distinct().Count() == 1) continue;
            digitos.Add(Digito(digitos));
            digitos.Add(Digito(digitos));
            return string.Concat(digitos);
        }

        static int Digito(List<int> base_)
        {
            var soma = 0;
            for (var i = 0; i < base_.Count; i++) soma += base_[i] * (base_.Count + 1 - i);
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
    }
}
