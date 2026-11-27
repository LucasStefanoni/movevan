using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Location.Application;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class LocalizacaoTests(ApiFactory api)
{
    private sealed record Cenario(Conta Motorista, HttpClient MotoristaCliente, Conta Responsavel,
        HttpClient ResponsavelCliente, long PassageiroId);

    /// <summary>Motorista e responsável aprovados, com passageiro vinculado (vínculo APROVADO).</summary>
    private async Task<Cenario> CenarioVinculadoAsync()
    {
        var (motorista, codigo, motoristaCliente) = await api.MotoristaAprovadoAsync();
        var (responsavel, responsavelCliente) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavelCliente);
        var solicitado = await responsavelCliente.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo });
        var vinculo = (await solicitado.Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json))!;
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/vinculos/{vinculo.Id}/aprovar", null), HttpStatusCode.OK);
        return new Cenario(motorista, motoristaCliente, responsavel, responsavelCliente, passageiroId);
    }

    /// <summary>Fase 5: a localização só é visível com acompanhamento aberto para o passageiro.</summary>
    private static async Task IniciarAcompanhamentoAsync(Cenario c) =>
        await ApiFactory.Garantir(await c.ResponsavelCliente.PostAsJsonAsync("/api/v1/acompanhamentos",
            new { passageiroId = c.PassageiroId }), HttpStatusCode.Created);

    private static async Task<CompartilhamentoDto> IniciarAsync(HttpClient motorista, HttpStatusCode esperado = HttpStatusCode.Created)
    {
        var resposta = await motorista.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null);
        await ApiFactory.Garantir(resposta, esperado);
        return (await resposta.Content.ReadFromJsonAsync<CompartilhamentoDto>(ApiFactory.Json))!;
    }

    private static object Ponto(double segundosAtras, decimal lat = -23.5600000m, decimal lon = -46.6500000m, decimal? precisao = 8) =>
        new { latitude = lat, longitude = lon, precisaoMetros = precisao, dataCaptura = DateTimeOffset.UtcNow.AddSeconds(-segundosAtras) };

    private static async Task<EnvioLocalizacoesResponse> EnviarAsync(HttpClient motorista, long sessaoId, params object[] pontos)
    {
        var resposta = await motorista.PostAsJsonAsync($"/api/v1/motorista/compartilhamentos/{sessaoId}/localizacoes", new { pontos });
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<EnvioLocalizacoesResponse>(ApiFactory.Json))!;
    }

    // ---------------------------------------------------------------- sessão (RF-11, RN-10)

    [Fact]
    public async Task RN10_iniciar_e_idempotente_e_permite_retomar_a_sessao()
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();

        var primeira = await IniciarAsync(motorista);
        Assert.Equal(StatusCompartilhamento.ATIVA, primeira.Status);
        Assert.Equal(10, primeira.IntervaloEnvioSegundos);

        var retomada = await IniciarAsync(motorista, HttpStatusCode.OK);
        Assert.Equal(primeira.Id, retomada.Id);
        Assert.Equal(primeira.Id, (await motorista.GetFromJsonAsync<CompartilhamentoDto>("/api/v1/motorista/compartilhamentos/atual", ApiFactory.Json))!.Id);
    }

    [Fact]
    public async Task Concorrencia_inicios_simultaneos_criam_uma_unica_sessao()
    {
        var (conta, _, motorista) = await api.MotoristaAprovadoAsync();
        var respostas = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => motorista.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null)));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
        var ativas = await api.ComBancoAsync(db => (
            from s in db.SessoesCompartilhamento
            join m in db.Motoristas on s.MotoristaId equals m.Id
            where m.UsuarioId == conta.Id && s.Status == StatusCompartilhamento.ATIVA
            select s).CountAsync());
        Assert.Equal(1, ativas);
    }

    [Fact]
    public async Task Somente_motorista_aprovado_compartilha()
    {
        var pendente = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var pendenteCliente = api.ClienteAutenticado((await api.LoginAsync(pendente.Email, pendente.Senha)).AccessToken);
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await pendenteCliente.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null)).StatusCode);
    }

    // ---------------------------------------------------------------- ingestão (spec 5.4)

    [Fact]
    public async Task Pontos_validos_sao_gravados_e_ruins_descartados_com_motivo()
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();
        var sessao = await IniciarAsync(motorista);

        var resultado = await EnviarAsync(motorista, sessao.Id,
            Ponto(3, -23.5600000m),
            Ponto(2, -23.5601000m, precisao: 400),   // precisão ruim
            Ponto(1, -23.6200000m),                  // ~6,7 km em 2 s
            Ponto(0, -23.5602000m));

        Assert.Equal(2, resultado.Aceitos);
        Assert.Equal(
            [(1, MotivoDescartePonto.PRECISAO_INSUFICIENTE), (2, MotivoDescartePonto.VELOCIDADE_IMPOSSIVEL)],
            resultado.Descartados.Select(d => (d.Indice, d.Motivo)));

        // Reenvio do mesmo lote: tudo fora de ordem, nada duplicado.
        var reenvio = await EnviarAsync(motorista, sessao.Id, Ponto(3), Ponto(0.5));
        Assert.Equal(0, reenvio.Aceitos);
        Assert.Equal(2, await api.ComBancoAsync(db => db.Localizacoes.CountAsync(l => l.SessaoCompartilhamentoId == sessao.Id)));
    }

    [Fact]
    public async Task Formato_invalido_ou_lote_grande_retorna_400()
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();
        var sessao = await IniciarAsync(motorista);
        var url = $"/api/v1/motorista/compartilhamentos/{sessao.Id}/localizacoes";

        Assert.Equal(HttpStatusCode.BadRequest, (await motorista.PostAsJsonAsync(url, new { pontos = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await motorista.PostAsJsonAsync(url,
            new { pontos = new[] { new { latitude = 95m, longitude = -46m, dataCaptura = DateTimeOffset.UtcNow } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await motorista.PostAsJsonAsync(url,
            new { pontos = new[] { new { latitude = -23m, longitude = -46m } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await motorista.PostAsJsonAsync(url,
            new { pontos = Enumerable.Range(0, 31).Select(i => Ponto(31 - i)).ToArray() })).StatusCode);
    }

    [Fact]
    public async Task Motorista_nao_envia_para_sessao_de_outro_nem_para_sessao_encerrada()
    {
        var (_, _, motoristaA) = await api.MotoristaAprovadoAsync();
        var (_, _, motoristaB) = await api.MotoristaAprovadoAsync();
        var sessaoA = await IniciarAsync(motoristaA);

        Assert.Equal(HttpStatusCode.NotFound, (await motoristaB.PostAsJsonAsync(
            $"/api/v1/motorista/compartilhamentos/{sessaoA.Id}/localizacoes", new { pontos = new[] { Ponto(0) } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await motoristaB.PostAsync(
            $"/api/v1/motorista/compartilhamentos/{sessaoA.Id}/encerrar", null)).StatusCode);

        await ApiFactory.Garantir(await motoristaA.PostAsync($"/api/v1/motorista/compartilhamentos/{sessaoA.Id}/encerrar", null), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await motoristaA.PostAsJsonAsync(
            $"/api/v1/motorista/compartilhamentos/{sessaoA.Id}/localizacoes", new { pontos = new[] { Ponto(0) } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await motoristaA.PostAsync($"/api/v1/motorista/compartilhamentos/{sessaoA.Id}/encerrar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await motoristaA.GetAsync("/api/v1/motorista/compartilhamentos/atual")).StatusCode);
    }

    // ---------------------------------------------------------------- leitura pelo responsável

    [Fact]
    public async Task RN19_responsavel_vinculado_ve_posicao_e_apos_parada_ela_fica_desatualizada()
    {
        var c = await CenarioVinculadoAsync();
        var url = $"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista";
        await IniciarAcompanhamentoAsync(c);

        var antes = await c.ResponsavelCliente.GetFromJsonAsync<LocalizacaoMotoristaDto>(url, ApiFactory.Json);
        Assert.False(antes!.Compartilhando);
        Assert.True(antes.Desatualizada);
        Assert.Null(antes.Latitude);

        var sessao = await IniciarAsync(c.MotoristaCliente);
        await EnviarAsync(c.MotoristaCliente, sessao.Id, Ponto(0, -23.5611111m, -46.6522222m));

        var ao_vivo = await c.ResponsavelCliente.GetFromJsonAsync<LocalizacaoMotoristaDto>(url, ApiFactory.Json);
        Assert.True(ao_vivo!.Compartilhando);
        Assert.False(ao_vivo.Desatualizada);
        Assert.Equal(-23.5611111m, ao_vivo.Latitude);

        await c.MotoristaCliente.PostAsync($"/api/v1/motorista/compartilhamentos/{sessao.Id}/encerrar", null);
        var parado = await c.ResponsavelCliente.GetFromJsonAsync<LocalizacaoMotoristaDto>(url, ApiFactory.Json);
        Assert.False(parado!.Compartilhando);
        Assert.True(parado.Desatualizada); // RN-24: nunca apresentar como atual
        Assert.Equal(-23.5611111m, parado.Latitude); // última posição preservada
    }

    [Fact]
    public async Task Localizacao_e_negada_sem_vinculo_ativo_ou_para_passageiro_de_outro()
    {
        var c = await CenarioVinculadoAsync();
        var (_, outro) = await api.ResponsavelAprovadoAsync();
        var semVinculo = await ApiFactory.PassageiroComEnderecoAsync(c.ResponsavelCliente, "Sem Vinculo");

        // Vínculo ativo sem acompanhamento aberto: ainda não vê (spec 10, sessões autorizadas).
        Assert.Equal(HttpStatusCode.NotFound, (await c.ResponsavelCliente.GetAsync($"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista")).StatusCode);
        await IniciarAcompanhamentoAsync(c);
        Assert.Equal(HttpStatusCode.OK, (await c.ResponsavelCliente.GetAsync($"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync($"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ResponsavelCliente.GetAsync($"/api/v1/passageiros/{semVinculo}/localizacao-motorista")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.MotoristaCliente.GetAsync($"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista")).StatusCode);

        // Após encerrar o vínculo, o acesso some.
        var vinculoId = await api.ComBancoAsync(db => db.Vinculos.Where(v => v.PassageiroId == c.PassageiroId).Select(v => v.Id).SingleAsync());
        var admin = await api.ClienteAdminAsync();
        await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{vinculoId}/encerrar", new { motivo = "Fim do contrato" });
        Assert.Equal(HttpStatusCode.NotFound, (await c.ResponsavelCliente.GetAsync($"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista")).StatusCode);
    }

    // ---------------------------------------------------------------- tempo real (SignalR)

    private async Task<(HubConnection Conexao, ConcurrentQueue<(string Evento, object Dados)> Recebidos)> ConectarAsync(Conta conta)
    {
        var token = (await api.LoginAsync(conta.Email, conta.Senha)).AccessToken;
        _ = api.Server; // garante o servidor de teste criado
        var conexao = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, "hubs/rastreamento"), o =>
            {
                o.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

        var recebidos = new ConcurrentQueue<(string, object)>();
        conexao.On<PosicaoAtualizadaEvento>("LocationUpdated", e => recebidos.Enqueue(("LocationUpdated", e)));
        conexao.On<CompartilhamentoEvento>("SharingStarted", e => recebidos.Enqueue(("SharingStarted", e)));
        conexao.On<CompartilhamentoEvento>("SharingStopped", e => recebidos.Enqueue(("SharingStopped", e)));
        await conexao.StartAsync();
        return (conexao, recebidos);
    }

    private static async Task EsperarAsync(Func<bool> condicao, int ms = 5000)
    {
        var limite = DateTime.UtcNow.AddMilliseconds(ms);
        while (!condicao() && DateTime.UtcNow < limite) await Task.Delay(50);
    }

    [Fact]
    public async Task SignalR_entrega_eventos_so_ao_responsavel_vinculado()
    {
        var c = await CenarioVinculadoAsync();
        var (intruso, _) = await api.ResponsavelAprovadoAsync();
        await IniciarAcompanhamentoAsync(c);

        var (conexaoDono, recebidosDono) = await ConectarAsync(c.Responsavel);
        var (conexaoIntruso, recebidosIntruso) = await ConectarAsync(intruso);
        try
        {
            var sessao = await IniciarAsync(c.MotoristaCliente);
            await EnviarAsync(c.MotoristaCliente, sessao.Id, Ponto(0, -23.5655555m));
            await c.MotoristaCliente.PostAsync($"/api/v1/motorista/compartilhamentos/{sessao.Id}/encerrar", null);

            await EsperarAsync(() => recebidosDono.Count(r => r.Evento != "TrackingStatusChanged") >= 3);
            Assert.Equal(["SharingStarted", "LocationUpdated", "SharingStopped"],
                recebidosDono.Where(r => r.Evento != "TrackingStatusChanged").Select(r => r.Evento));
            var posicao = (PosicaoAtualizadaEvento)recebidosDono.Single(r => r.Evento == "LocationUpdated").Dados;
            Assert.Equal(-23.5655555m, posicao.Latitude);
            Assert.Equal([c.PassageiroId], posicao.PassageiroIds);

            await Task.Delay(300);
            Assert.Empty(recebidosIntruso);
        }
        finally
        {
            await conexaoDono.DisposeAsync();
            await conexaoIntruso.DisposeAsync();
        }
    }

    [Fact]
    public async Task SignalR_recusa_conexao_sem_token_e_de_cadastro_pendente()
    {
        _ = api.Server;
        var semToken = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, "hubs/rastreamento"), o =>
            {
                o.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            }).Build();
        await Assert.ThrowsAnyAsync<Exception>(() => semToken.StartAsync());

        var pendente = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        await Assert.ThrowsAnyAsync<Exception>(() => ConectarAsync(pendente));
    }

    // ---------------------------------------------------------------- suspensão e retenção

    [Fact]
    public async Task Bloquear_motorista_encerra_o_compartilhamento()
    {
        var (conta, _, motorista) = await api.MotoristaAprovadoAsync();
        var sessao = await IniciarAsync(motorista);
        var admin = await api.ClienteAdminAsync();

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/bloquear",
            new { motivo = "Documentação vencida." }), HttpStatusCode.OK);

        var (status, motivo) = await api.ComBancoAsync(async db =>
        {
            var s = await db.SessoesCompartilhamento.SingleAsync(x => x.Id == sessao.Id);
            return (s.Status, s.MotivoEncerramento);
        });
        Assert.Equal(StatusCompartilhamento.ENCERRADA, status);
        Assert.Equal(MotivoEncerramentoCompartilhamento.CONTA_SUSPENSA, motivo);
    }

    [Fact]
    public async Task RF16_limpeza_remove_historico_e_ultima_posicao_fora_da_retencao()
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();
        var sessao = await IniciarAsync(motorista);
        await EnviarAsync(motorista, sessao.Id, Ponto(0));

        // Simula registros antigos: 8 dias atrás (retenção padrão: 7).
        var (_, _, motoristaAntigo) = await api.MotoristaAprovadoAsync();
        var sessaoAntiga = await IniciarAsync(motoristaAntigo);
        await EnviarAsync(motoristaAntigo, sessaoAntiga.Id, Ponto(0), Ponto(-1, -23.5600500m));
        await using (var conexao = new SqlConnection(api.ConnectionString))
        {
            await conexao.OpenAsync();
            await using var cmd = new SqlCommand("""
                UPDATE dbo.LocalizacaoMotorista SET DataRegistro = DATEADD(DAY, -8, SYSUTCDATETIME()) WHERE SessaoCompartilhamentoId = @s;
                UPDATE dbo.SessaoCompartilhamento SET DataUltimoRecebimento = DATEADD(DAY, -8, SYSUTCDATETIME()) WHERE Id = @s;
                """, conexao);
            cmd.Parameters.AddWithValue("@s", sessaoAntiga.Id);
            await cmd.ExecuteNonQueryAsync();
        }

        await using var scope = api.Services.CreateAsyncScope();
        var resultado = await scope.ServiceProvider.GetRequiredService<ILimpezaGpsService>().ExecutarAsync(CancellationToken.None);

        Assert.True(resultado.LocalizacoesExcluidas >= 2);
        Assert.True(resultado.UltimasPosicoesApagadas >= 1);
        var (antigas, recentes, ultimaAntiga, ultimaRecente) = await api.ComBancoAsync(async db => (
            await db.Localizacoes.CountAsync(l => l.SessaoCompartilhamentoId == sessaoAntiga.Id),
            await db.Localizacoes.CountAsync(l => l.SessaoCompartilhamentoId == sessao.Id),
            await db.SessoesCompartilhamento.Where(s => s.Id == sessaoAntiga.Id).Select(s => s.UltimaLatitude).SingleAsync(),
            await db.SessoesCompartilhamento.Where(s => s.Id == sessao.Id).Select(s => s.UltimaLatitude).SingleAsync()));

        Assert.Equal(0, antigas);
        Assert.Equal(1, recentes);
        Assert.Null(ultimaAntiga);
        Assert.NotNull(ultimaRecente);
    }
}
