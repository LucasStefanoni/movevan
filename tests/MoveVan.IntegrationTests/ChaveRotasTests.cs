using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Location.Application;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

/// <summary>Chave Google própria do motorista para o ETA (decisoes.md 2026-12-08).</summary>
[Collection(ApiCollection.Nome)]
public class ChaveRotasTests(ApiFactory api)
{
    private const string Rota = "/api/v1/motorista/chave-rotas";
    private const string Chave = "AIzaSyA1234567890abcdefghijklmnopqrstuv";

    [Fact]
    public async Task Motorista_cadastra_troca_e_remove_a_chave_sem_que_ela_volte_na_api()
    {
        var (conta, _, motorista) = await api.MotoristaAprovadoAsync();

        var inicial = await motorista.GetFromJsonAsync<ChaveRotasDto>(Rota, ApiFactory.Json);
        Assert.False(inicial!.Configurada);
        Assert.Null(inicial.Final);

        var salvar = await motorista.PutAsJsonAsync(Rota, new { chave = "  " + Chave + " " });
        await ApiFactory.Garantir(salvar, HttpStatusCode.OK);
        var corpo = await salvar.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Chave, corpo);
        var salva = await salvar.Content.ReadFromJsonAsync<ChaveRotasDto>(ApiFactory.Json);
        Assert.True(salva!.Configurada);
        Assert.Equal("stuv", salva.Final);
        Assert.NotNull(salva.DataAtualizacao);

        // No banco só a forma cifrada.
        var motoristaId = await api.ComBancoAsync(db => db.Motoristas.Where(m => m.UsuarioId == conta.Id).Select(m => m.Id).SingleAsync());
        var gravada = await api.ComBancoAsync(db => db.ChavesRotasMotorista.AsNoTracking().SingleAsync(c => c.MotoristaId == motoristaId));
        Assert.StartsWith("v1.", gravada.ChaveCifrada);
        Assert.DoesNotContain(Chave, gravada.ChaveCifrada);

        // Trocar substitui (uma linha por motorista).
        await ApiFactory.Garantir(await motorista.PutAsJsonAsync(Rota, new { chave = "AIzaSyB000000000abcdefghijklmnopqrswxyz" }), HttpStatusCode.OK);
        Assert.Equal(1, await api.ComBancoAsync(db => db.ChavesRotasMotorista.CountAsync(c => c.MotoristaId == motoristaId)));
        Assert.Equal("wxyz", (await motorista.GetFromJsonAsync<ChaveRotasDto>(Rota, ApiFactory.Json))!.Final);

        Assert.Equal(HttpStatusCode.NoContent, (await motorista.DeleteAsync(Rota)).StatusCode);
        Assert.False((await motorista.GetFromJsonAsync<ChaveRotasDto>(Rota, ApiFactory.Json))!.Configurada);
        Assert.Equal(HttpStatusCode.NoContent, (await motorista.DeleteAsync(Rota)).StatusCode); // idempotente
    }

    [Theory]
    [InlineData("")]
    [InlineData("minha-chave")]
    [InlineData("AIzaSyA1234567890abcdefghijklmnopqrstu")]
    public async Task Chave_fora_do_formato_e_recusada_com_problem_details(string chave)
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();
        var resposta = await motorista.PutAsJsonAsync(Rota, new { chave });

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        Assert.False((await motorista.GetFromJsonAsync<ChaveRotasDto>(Rota, ApiFactory.Json))!.Configurada);
    }

    [Fact]
    public async Task Responsavel_e_anonimo_nao_acessam()
    {
        var responsavel = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.GetAsync(Rota)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.PutAsJsonAsync(Rota, new { chave = Chave })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(Rota)).StatusCode);
    }

    private static string RotaAdmin(long usuarioId) => $"/api/v1/admin/usuarios/{usuarioId}/chave-rotas";

    [Fact]
    public async Task Admin_cadastra_troca_e_remove_a_chave_do_motorista_com_auditoria_sem_a_chave()
    {
        var (conta, _, motorista) = await api.MotoristaAprovadoAsync();
        var admin = await api.ClienteAdminAsync();
        var rota = RotaAdmin(conta.Id);

        Assert.False((await admin.GetFromJsonAsync<ChaveRotasDto>(rota, ApiFactory.Json))!.Configurada);

        var salvar = await admin.PutAsJsonAsync(rota, new { chave = Chave });
        await ApiFactory.Garantir(salvar, HttpStatusCode.OK);
        Assert.DoesNotContain(Chave, await salvar.Content.ReadAsStringAsync());
        Assert.Equal("stuv", (await salvar.Content.ReadFromJsonAsync<ChaveRotasDto>(ApiFactory.Json))!.Final);

        // O motorista vê no app a chave que o admin cadastrou (é a mesma configuração).
        Assert.Equal("stuv", (await motorista.GetFromJsonAsync<ChaveRotasDto>(Rota, ApiFactory.Json))!.Final);

        // Troca pelo motorista no app; o admin vê a nova.
        await ApiFactory.Garantir(await motorista.PutAsJsonAsync(Rota, new { chave = "AIzaSyB000000000abcdefghijklmnopqrswxyz" }), HttpStatusCode.OK);
        Assert.Equal("wxyz", (await admin.GetFromJsonAsync<ChaveRotasDto>(rota, ApiFactory.Json))!.Final);

        // Troca pelo admin: auditoria com o final anterior e o novo, nunca a chave.
        await ApiFactory.Garantir(await admin.PutAsJsonAsync(rota, new { chave = Chave }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(rota)).StatusCode);
        Assert.False((await motorista.GetFromJsonAsync<ChaveRotasDto>(Rota, ApiFactory.Json))!.Configurada);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(rota)).StatusCode); // idempotente, sem nova auditoria

        var auditorias = await api.ComBancoAsync(db => db.Auditorias.AsNoTracking()
            .Where(a => a.EntidadeId == conta.Id.ToString() && a.Acao.StartsWith("CHAVE_ROTAS"))
            .OrderBy(a => a.Id).ToListAsync());
        Assert.Equal(["CHAVE_ROTAS_DEFINIDA_ADMIN", "CHAVE_ROTAS_DEFINIDA_ADMIN", "CHAVE_ROTAS_REMOVIDA_ADMIN"],
            auditorias.Select(a => a.Acao));
        Assert.All(auditorias, a => Assert.NotNull(a.UsuarioId));
        Assert.Null(auditorias[0].ValoresAnteriores);
        Assert.Contains("stuv", auditorias[0].ValoresNovos);
        Assert.Contains("wxyz", auditorias[1].ValoresAnteriores);
        Assert.Contains("stuv", auditorias[2].ValoresAnteriores);
        Assert.All(auditorias, a => Assert.DoesNotContain("AIza", (a.ValoresAnteriores ?? "") + a.ValoresNovos));
    }

    [Fact]
    public async Task Admin_recebe_erro_de_validacao_e_404_para_quem_nao_e_motorista()
    {
        var (conta, _, _) = await api.MotoristaAprovadoAsync();
        var admin = await api.ClienteAdminAsync();

        var invalida = await admin.PutAsJsonAsync(RotaAdmin(conta.Id), new { chave = "minha-chave" });
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        Assert.Equal("application/problem+json", invalida.Content.Headers.ContentType?.MediaType);

        var responsavelId = await api.ComBancoAsync(db => db.Usuarios.Where(u => u.TipoUsuario == TipoUsuario.RESPONSAVEL)
            .Select(u => u.Id).FirstAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(RotaAdmin(responsavelId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(RotaAdmin(responsavelId), new { chave = Chave })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(RotaAdmin(999_999_999))).StatusCode);
    }

    [Fact]
    public async Task Motorista_e_responsavel_nao_usam_a_rota_do_admin()
    {
        var (conta, _, motorista) = await api.MotoristaAprovadoAsync();
        var responsavel = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        Assert.Equal(HttpStatusCode.Forbidden, (await motorista.PutAsJsonAsync(RotaAdmin(conta.Id), new { chave = Chave })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.GetAsync(RotaAdmin(conta.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(RotaAdmin(conta.Id))).StatusCode);
    }
}

/// <summary>Provedor de rotas que grava a chave recebida em cada cálculo.</summary>
public sealed class ProvedorRotasGravador : IProvedorRotas
{
    public ConcurrentQueue<string?> Chaves { get; } = new();
    public string Nome => "Gravador";

    public Task<IReadOnlyList<ResultadoRota>> CalcularAsync(Coordenada origem, IReadOnlyList<Coordenada> destinos, string? chaveApi,
        CancellationToken ct)
    {
        Chaves.Enqueue(chaveApi);
        return Task.FromResult<IReadOnlyList<ResultadoRota>>(destinos.Select((_, i) => new ResultadoRota(i, true, 600, 3000)).ToList());
    }
}

public sealed class ApiFactoryRotasGravadas : ApiFactory
{
    public ProvedorRotasGravador Provedor { get; } = new();

    protected override void Ajustar(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IProvedorRotas>();
            services.AddSingleton<IProvedorRotas>(Provedor);
        });
}

[CollectionDefinition(Nome)]
public sealed class ApiRotasGravadasCollection : ICollectionFixture<ApiFactoryRotasGravadas>
{
    public const string Nome = "api-rotas-gravadas";
}

[Collection(ApiRotasGravadasCollection.Nome)]
public class EtaComChaveDoMotoristaTests(ApiFactoryRotasGravadas api)
{
    private const string Chave = "AIzaSyC999999999abcdefghijklmnopqrsmoto";

    private async Task<(HttpClient Motorista, long AcompanhamentoId)> CenarioAsync(bool comChave)
    {
        var (_, codigo, motorista) = await api.MotoristaAprovadoAsync();
        if (comChave)
            await ApiFactory.Garantir(await motorista.PutAsJsonAsync("/api/v1/motorista/chave-rotas", new { chave = Chave }), HttpStatusCode.OK);

        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Eva Rota");
        var vinculo = await (await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo }))
            .Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json);
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/vinculos/{vinculo!.Id}/aprovar", null), HttpStatusCode.OK);

        var sessao = await (await motorista.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null))
            .Content.ReadFromJsonAsync<CompartilhamentoDto>(ApiFactory.Json);
        await ApiFactory.Garantir(await motorista.PostAsJsonAsync($"/api/v1/motorista/compartilhamentos/{sessao!.Id}/localizacoes",
            new { pontos = new[] { new { latitude = -23.60m, longitude = -46.65634m, precisaoMetros = 5m, dataCaptura = DateTimeOffset.UtcNow } } }),
            HttpStatusCode.OK);
        var acompanhamento = await (await responsavel.PostAsJsonAsync("/api/v1/acompanhamentos", new { passageiroId }))
            .Content.ReadFromJsonAsync<AcompanhamentoDto>(ApiFactory.Json);
        return (motorista, acompanhamento!.Id);
    }

    private async Task RecalcularAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IEtaService>().RecalcularAsync(forcar: true, CancellationToken.None);
    }

    [Fact]
    public async Task Eta_usa_a_chave_do_motorista_e_sem_ela_usa_a_do_servidor()
    {
        await CenarioAsync(comChave: true);
        await CenarioAsync(comChave: false);

        api.Provedor.Chaves.Clear();
        await RecalcularAsync();

        var chaves = api.Provedor.Chaves.ToList();
        Assert.Equal(2, chaves.Count);          // uma matriz por motorista
        Assert.Contains(Chave, chaves);         // decifrada só para a chamada ao provedor
        Assert.Contains(null, chaves);          // sem chave própria: provedor decide (servidor ou indisponível)
    }
}
