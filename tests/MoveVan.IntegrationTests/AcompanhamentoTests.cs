using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Modules.Location.Application;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class AcompanhamentoTests(ApiFactory api)
{
    private sealed record Cenario(Conta Motorista, string Codigo, HttpClient MotoristaCliente, Conta Responsavel,
        HttpClient ResponsavelCliente, long PassageiroId, long VinculoId);

    private async Task<Cenario> CenarioAsync()
    {
        var (motorista, codigo, motoristaCliente) = await api.MotoristaAprovadoAsync();
        var (responsavel, responsavelCliente) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavelCliente, "Ana Acompanhada");
        var vinculoId = await VincularAsync(responsavelCliente, passageiroId, codigo);
        return new Cenario(motorista, codigo, motoristaCliente, responsavel, responsavelCliente, passageiroId, vinculoId);
    }

    private async Task<long> VincularAsync(HttpClient responsavel, long passageiroId, string codigo)
    {
        var solicitado = await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo });
        await ApiFactory.Garantir(solicitado, HttpStatusCode.Created);
        var id = (await solicitado.Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json))!.Id;
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/vinculos/{id}/aprovar", null), HttpStatusCode.OK);
        return id;
    }

    private static async Task<AcompanhamentoDto> IniciarAsync(HttpClient responsavel, long passageiroId)
    {
        var resposta = await responsavel.PostAsJsonAsync("/api/v1/acompanhamentos", new { passageiroId });
        await ApiFactory.Garantir(resposta, HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<AcompanhamentoDto>(ApiFactory.Json))!;
    }

    private static async Task<AcompanhamentoDto> AcaoAsync(HttpClient cliente, long id, string acao,
        HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var resposta = await cliente.PostAsync($"/api/v1/acompanhamentos/{id}/{acao}", null);
        await ApiFactory.Garantir(resposta, esperado);
        return esperado == HttpStatusCode.OK ? (await resposta.Content.ReadFromJsonAsync<AcompanhamentoDto>(ApiFactory.Json))! : null!;
    }

    private static Task<AcompanhamentoDto?> ObterAsync(HttpClient cliente, long id) =>
        cliente.GetFromJsonAsync<AcompanhamentoDto>($"/api/v1/acompanhamentos/{id}", ApiFactory.Json);

    private static async Task<long> CompartilharAsync(HttpClient motorista, decimal lat = -23.5700000m)
    {
        var resposta = await motorista.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null);
        var sessao = (await resposta.Content.ReadFromJsonAsync<CompartilhamentoDto>(ApiFactory.Json))!;
        await EnviarPontoAsync(motorista, sessao.Id, lat);
        return sessao.Id;
    }

    private static async Task EnviarPontoAsync(HttpClient motorista, long sessaoId, decimal lat)
    {
        var resposta = await motorista.PostAsJsonAsync($"/api/v1/motorista/compartilhamentos/{sessaoId}/localizacoes", new
        {
            pontos = new[] { new { latitude = lat, longitude = -46.6600000m, precisaoMetros = 5m, dataCaptura = DateTimeOffset.UtcNow } }
        });
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        Assert.Equal(1, (await resposta.Content.ReadFromJsonAsync<EnvioLocalizacoesResponse>(ApiFactory.Json))!.Aceitos);
    }

    // ---------------------------------------------------------------- início e snapshot (RN-17, RN-18)

    [Fact]
    public async Task Sem_gps_a_sessao_fica_aguardando_com_snapshot_do_destino()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);

        Assert.Equal(StatusAcompanhamento.AGUARDANDO_MOTORISTA, sessao.Status);
        Assert.False(sessao.GpsDisponivel); // RN-18: app avisa indisponibilidade
        Assert.False(sessao.EtaConfiavel);  // RN-24
        Assert.Equal(-23.56135m, sessao.Destino.Latitude);
        Assert.Contains("Av. Paulista, 1000", sessao.Destino.EnderecoSnapshot);
        Assert.Contains("CEP 01310-100", sessao.Destino.EnderecoSnapshot);

        // RN-17: alterar o endereço não muda a sessão em andamento.
        await ApiFactory.Garantir(await c.ResponsavelCliente.PutAsJsonAsync($"/api/v1/passageiros/{c.PassageiroId}/endereco", new
        {
            cep = "04538133", logradouro = "Rua Nova", numero = "50", bairro = "Itaim", cidade = "São Paulo", estado = "SP",
            latitude = -23.5868m, longitude = -46.6833m
        }), HttpStatusCode.OK);
        var depois = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.Equal(-23.56135m, depois!.Destino.Latitude);
        Assert.Contains("Av. Paulista", depois.Destino.EnderecoSnapshot);
    }

    [Fact]
    public async Task RN11_uma_sessao_aberta_por_passageiro_e_reinicio_cria_nova()
    {
        var c = await CenarioAsync();
        var primeira = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);

        Assert.Equal(HttpStatusCode.Conflict, (await c.ResponsavelCliente.PostAsJsonAsync("/api/v1/acompanhamentos",
            new { passageiroId = c.PassageiroId })).StatusCode);

        var cancelada = await AcaoAsync(c.ResponsavelCliente, primeira.Id, "cancelar");
        Assert.Equal(StatusAcompanhamento.CANCELADO, cancelada.Status);
        Assert.Null(cancelada.Motorista); // sessão fechada não expõe mais a posição

        var nova = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId); // RN-15
        Assert.NotEqual(primeira.Id, nova.Id);
    }

    [Fact]
    public async Task Concorrencia_inicios_simultaneos_criam_uma_unica_sessao()
    {
        var c = await CenarioAsync();
        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            c.ResponsavelCliente.PostAsJsonAsync("/api/v1/acompanhamentos", new { passageiroId = c.PassageiroId })));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Sem_vinculo_ativo_nao_inicia()
    {
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);

        Assert.Equal(HttpStatusCode.Conflict, (await responsavel.PostAsJsonAsync("/api/v1/acompanhamentos", new { passageiroId })).StatusCode);
    }

    // ---------------------------------------------------------------- GPS e estados (spec 5.5, RN-12, RN-20)

    [Fact]
    public async Task Gps_valido_muda_de_aguardando_para_acompanhando_e_parada_mantem_a_sessao()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        Assert.Equal(StatusAcompanhamento.AGUARDANDO_MOTORISTA, sessao.Status);

        var compartilhamentoId = await CompartilharAsync(c.MotoristaCliente);
        var acompanhando = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.Equal(StatusAcompanhamento.ACOMPANHANDO, acompanhando!.Status);
        Assert.True(acompanhando.GpsDisponivel);
        Assert.Equal(-23.57m, acompanhando.Motorista!.Latitude);
        Assert.False(acompanhando.EtaConfiavel); // sem ETA até a Fase 6

        // RN-20: GPS parado não encerra a sessão; o estado indisponível é derivado.
        await c.MotoristaCliente.PostAsync($"/api/v1/motorista/compartilhamentos/{compartilhamentoId}/encerrar", null);
        var parado = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.Equal(StatusAcompanhamento.ACOMPANHANDO, parado!.Status);
        Assert.False(parado.GpsDisponivel);
        Assert.True(parado.Motorista!.Desatualizada);

        // Retomada: novo compartilhamento volta a alimentar a mesma sessão.
        await CompartilharAsync(c.MotoristaCliente, -23.5710000m);
        var retomado = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.True(retomado!.GpsDisponivel);
        Assert.Equal(-23.571m, retomado.Motorista!.Latitude);
    }

    [Fact]
    public async Task Com_gps_ja_ativo_a_sessao_comeca_acompanhando()
    {
        var c = await CenarioAsync();
        await CompartilharAsync(c.MotoristaCliente);

        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        Assert.Equal(StatusAcompanhamento.ACOMPANHANDO, sessao.Status);
        Assert.True(sessao.GpsDisponivel);
    }

    [Fact]
    public async Task RN13_embarque_encerra_so_a_sessao_do_passageiro()
    {
        var c = await CenarioAsync();
        var irmaoId = await ApiFactory.PassageiroComEnderecoAsync(c.ResponsavelCliente, "Bruno Irmão");
        await VincularAsync(c.ResponsavelCliente, irmaoId, c.Codigo);
        var compartilhamentoId = await CompartilharAsync(c.MotoristaCliente);

        var ana = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        var bruno = await IniciarAsync(c.ResponsavelCliente, irmaoId);
        Assert.Equal(2, (await c.ResponsavelCliente.GetFromJsonAsync<List<AcompanhamentoDto>>("/api/v1/acompanhamentos", ApiFactory.Json))!.Count);

        var embarcou = await AcaoAsync(c.ResponsavelCliente, ana.Id, "embarque");
        Assert.Equal(StatusAcompanhamento.ENCERRADO, embarcou.Status);
        Assert.Equal(MotivoEncerramentoAcompanhamento.EMBARQUE, embarcou.MotivoEncerramento);

        Assert.Equal(StatusAcompanhamento.ACOMPANHANDO, (await ObterAsync(c.ResponsavelCliente, bruno.Id))!.Status);
        var statusGps = await api.ComBancoAsync(db => db.SessoesCompartilhamento.Where(s => s.Id == compartilhamentoId)
            .Select(s => s.Status).SingleAsync());
        Assert.Equal(StatusCompartilhamento.ATIVA, statusGps); // não interrompe o GPS

        await AcaoAsync(c.ResponsavelCliente, ana.Id, "cancelar", HttpStatusCode.Conflict);
        await AcaoAsync(c.ResponsavelCliente, ana.Id, "embarque", HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RN21_continuar_espera_reinicia_o_prazo()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        await Task.Delay(1100);

        var continuada = await AcaoAsync(c.ResponsavelCliente, sessao.Id, "continuar-espera");
        Assert.True(continuada.EsperandoDesde > sessao.EsperandoDesde);
        Assert.Equal(sessao.Status, continuada.Status);
    }

    // ---------------------------------------------------------------- autorização

    [Fact]
    public async Task Sessao_de_outro_responsavel_e_inacessivel()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        var (_, outro) = await api.ResponsavelAprovadoAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync($"/api/v1/acompanhamentos/{sessao.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PostAsync($"/api/v1/acompanhamentos/{sessao.Id}/embarque", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PostAsJsonAsync("/api/v1/acompanhamentos", new { passageiroId = c.PassageiroId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.MotoristaCliente.GetAsync($"/api/v1/acompanhamentos/{sessao.Id}")).StatusCode);
        Assert.Empty((await outro.GetFromJsonAsync<List<AcompanhamentoDto>>("/api/v1/acompanhamentos", ApiFactory.Json))!);
    }

    // ---------------------------------------------------------------- encerramentos por outros fluxos

    [Fact]
    public async Task Encerrar_vinculo_encerra_a_sessao_e_corta_a_localizacao()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        var admin = await api.ClienteAdminAsync();

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{c.VinculoId}/encerrar",
            new { motivo = "Contrato finalizado" }), HttpStatusCode.OK);

        var encerrada = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.Equal(StatusAcompanhamento.ENCERRADO, encerrada!.Status);
        Assert.Equal(MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO, encerrada.MotivoEncerramento);
        Assert.Equal(HttpStatusCode.NotFound,
            (await c.ResponsavelCliente.GetAsync($"/api/v1/passageiros/{c.PassageiroId}/localizacao-motorista")).StatusCode);
        Assert.True(await api.ComBancoAsync(db => db.Outbox.AnyAsync(o => o.ChaveIdempotencia == $"AcompanhamentoEncerrado:{sessao.Id}")));
    }

    [Fact]
    public async Task Troca_de_motorista_encerra_a_sessao_do_vinculo_anterior()
    {
        var c = await CenarioAsync();
        var (_, codigoNovo, _) = await api.MotoristaAprovadoAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);

        await VincularAsync(c.ResponsavelCliente, c.PassageiroId, codigoNovo);

        var anterior = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.Equal(StatusAcompanhamento.ENCERRADO, anterior!.Status);
        Assert.Equal(MotivoEncerramentoAcompanhamento.VINCULO_ENCERRADO, anterior.MotivoEncerramento);
        var nova = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId); // nova sessão com o novo motorista
        Assert.NotEqual(c.VinculoId, nova.VinculoId);
    }

    [Fact]
    public async Task Desativar_passageiro_encerra_a_sessao()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);

        await ApiFactory.Garantir(await c.ResponsavelCliente.PatchAsync($"/api/v1/passageiros/{c.PassageiroId}/desativar", null), HttpStatusCode.OK);

        var encerrada = await ObterAsync(c.ResponsavelCliente, sessao.Id);
        Assert.Equal(MotivoEncerramentoAcompanhamento.PASSAGEIRO_DESATIVADO, encerrada!.MotivoEncerramento);
    }

    [Fact]
    public async Task Suspender_responsavel_encerra_sessoes_e_suspender_motorista_as_mantem()
    {
        var c = await CenarioAsync();
        var sessao = await IniciarAsync(c.ResponsavelCliente, c.PassageiroId);
        var admin = await api.ClienteAdminAsync();

        // Motorista bloqueado: GPS para, mas a espera continua aberta (RN-20).
        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{c.Motorista.Id}/bloquear", new { motivo = "Teste de bloqueio" });
        var status = await api.ComBancoAsync(db => db.SessoesAcompanhamento.Where(s => s.Id == sessao.Id).Select(s => s.Status).SingleAsync());
        Assert.Equal(StatusAcompanhamento.AGUARDANDO_MOTORISTA, status);

        // Responsável bloqueado: sessões encerradas.
        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{c.Responsavel.Id}/bloquear", new { motivo = "Teste de bloqueio" });
        var (statusFinal, motivo) = await api.ComBancoAsync(async db =>
        {
            var s = await db.SessoesAcompanhamento.SingleAsync(x => x.Id == sessao.Id);
            return (s.Status, s.MotivoEncerramento);
        });
        Assert.Equal(StatusAcompanhamento.ENCERRADO, statusFinal);
        Assert.Equal(MotivoEncerramentoAcompanhamento.CONTA_SUSPENSA, motivo);
    }
}
