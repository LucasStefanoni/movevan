using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RotaVan.Api.Modules.EtaRouting.Application;
using RotaVan.Api.Modules.Location.Application;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.Notifications.Infrastructure;
using RotaVan.Api.Modules.SchoolTransport.Application;
using RotaVan.BuildingBlocks.Common;
using RotaVan.IntegrationTests.Infra;

namespace RotaVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class NotificacoesEtaTests(ApiFactory api)
{
    // Ponto de embarque usado por ApiFactory.PassageiroComEnderecoAsync.
    private const decimal DestinoLat = -23.56135m;
    private const decimal DestinoLon = -46.65634m;

    // ---------------------------------------------------------------- helpers

    private async Task<T> ComServicoAsync<TServico, T>(Func<TServico, Task<T>> acao) where TServico : notnull
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await acao(scope.ServiceProvider.GetRequiredService<TServico>());
    }

    /// <summary>Roda o pipeline como o worker faria: outbox → notificações → entrega.</summary>
    private async Task ProcessarNotificacoesAsync()
    {
        await ComServicoAsync<IProcessadorOutbox, int>(p => p.ProcessarAsync(1000, CancellationToken.None));
        await ComServicoAsync<IEntregaNotificacoes, int>(e => e.EntregarAsync(1000, CancellationToken.None));
    }

    private Task<ResultadoCicloEta> RecalcularEtaAsync() =>
        ComServicoAsync<IEtaService, ResultadoCicloEta>(s => s.RecalcularAsync(forcar: true, CancellationToken.None));

    private EnvioPushSimulado Push => api.Services.GetRequiredService<EnvioPushSimulado>();

    private async Task<List<Notificacao>> NotificacoesDoUsuarioAsync(long usuarioId) =>
        await api.ComBancoAsync(db => db.Notificacoes.Where(n => n.UsuarioId == usuarioId).OrderBy(n => n.Id).ToListAsync());

    private async Task ExecutarSqlAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = new SqlConnection(api.ConnectionString);
        await conexao.OpenAsync();
        await using var cmd = new SqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros) cmd.Parameters.AddWithValue(nome, valor);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed record Cenario(Conta Responsavel, HttpClient ResponsavelCliente, Conta Motorista, HttpClient MotoristaCliente,
        long PassageiroId, long CompartilhamentoId, long AcompanhamentoId);

    /// <summary>Motorista compartilhando a <paramref name="deltaLat"/> graus ao sul do ponto de embarque, com sessão aberta.</summary>
    private async Task<Cenario> CenarioEmRotaAsync(decimal deltaLat = 0.0400m)
    {
        var (motorista, codigo, motoristaCliente) = await api.MotoristaAprovadoAsync();
        var (responsavel, responsavelCliente) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavelCliente, "Clara Teste");
        var vinculo = await (await responsavelCliente.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo }))
            .Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json);
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/vinculos/{vinculo!.Id}/aprovar", null), HttpStatusCode.OK);

        var compartilhamento = await (await motoristaCliente.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null))
            .Content.ReadFromJsonAsync<CompartilhamentoDto>(ApiFactory.Json);
        await ApiFactory.Garantir(await motoristaCliente.PostAsJsonAsync($"/api/v1/motorista/compartilhamentos/{compartilhamento!.Id}/localizacoes",
            new { pontos = new[] { new { latitude = DestinoLat - deltaLat, longitude = DestinoLon, precisaoMetros = 5m, dataCaptura = DateTimeOffset.UtcNow } } }),
            HttpStatusCode.OK);

        var acompanhamento = await (await responsavelCliente.PostAsJsonAsync("/api/v1/acompanhamentos", new { passageiroId }))
            .Content.ReadFromJsonAsync<AcompanhamentoDto>(ApiFactory.Json);
        return new Cenario(responsavel, responsavelCliente, motorista, motoristaCliente, passageiroId, compartilhamento.Id, acompanhamento!.Id);
    }

    /// <summary>Move o motorista direto no banco (evita o filtro de velocidade, que tem testes próprios).</summary>
    private Task MoverMotoristaAsync(Cenario c, decimal deltaLat, int segundosAtras = 0) =>
        ExecutarSqlAsync("""
            UPDATE dbo.SessaoCompartilhamento
            SET UltimaLatitude = @lat, UltimaLongitude = @lon, DataUltimaCaptura = DATEADD(SECOND, -@atras, SYSUTCDATETIME())
            WHERE Id = @id
            """, ("@lat", DestinoLat - deltaLat), ("@lon", DestinoLon), ("@atras", segundosAtras), ("@id", c.CompartilhamentoId));

    private async Task<List<string>> AlertasAsync(Cenario c) =>
        await api.ComBancoAsync(db => db.Notificacoes
            .Where(n => n.SessaoAcompanhamentoId == c.AcompanhamentoId && n.Tipo == TiposNotificacao.AlertaChegada)
            .OrderBy(n => n.Id).Select(n => n.ChaveIdempotencia).ToListAsync());

    // ---------------------------------------------------------------- outbox → notificações (adendo 22)

    [Fact]
    public async Task Aprovacao_de_cadastro_vira_notificacao_e_push_sem_duplicar()
    {
        var conta = await api.RegistrarAsync(Api.Modules.Identity.Domain.TipoUsuario.MOTORISTA);
        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);
        var token = $"token-{Guid.NewGuid():N}";
        await ApiFactory.Garantir(await cliente.PostAsJsonAsync("/api/v1/dispositivos", new { token, plataforma = "ANDROID" }),
            HttpStatusCode.NoContent);

        var admin = await api.ClienteAdminAsync();
        var decisao = await (await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null))
            .Content.ReadFromJsonAsync<Api.Modules.Administration.Application.DecisaoCadastroResponse>(ApiFactory.Json);

        await ProcessarNotificacoesAsync();
        await ProcessarNotificacoesAsync(); // reprocessar não duplica

        var notificacoes = await NotificacoesDoUsuarioAsync(conta.Id);
        var aprovacao = Assert.Single(notificacoes);
        Assert.Equal("Cadastro aprovado", aprovacao.Titulo);
        Assert.Contains(decisao!.CodigoMotorista!, aprovacao.Mensagem);
        Assert.Equal(StatusEnvioNotificacao.ENVIADA, aprovacao.StatusEnvio);
        Assert.Single(Push.Enviadas, p => p.Token == token && p.Titulo == "Cadastro aprovado");

        var processado = await api.ComBancoAsync(db => db.Outbox.Where(o => o.ChaveIdempotencia == $"CadastroAprovado:{conta.Id}")
            .Select(o => o.DataProcessamento).SingleAsync());
        Assert.NotNull(processado);
    }

    [Fact]
    public async Task Fluxo_de_vinculo_notifica_administrador_responsavel_e_motorista()
    {
        var (motorista, codigo, _) = await api.MotoristaAprovadoAsync();
        var (responsavel, responsavelCliente) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavelCliente, "Davi Teste");
        var vinculo = await (await responsavelCliente.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo }))
            .Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json);

        await ProcessarNotificacoesAsync();
        var adminId = await api.ComBancoAsync(db => db.Usuarios.Where(u => u.Email == ApiFactory.AdminEmail).Select(u => u.Id).SingleAsync());
        Assert.Contains(await NotificacoesDoUsuarioAsync(adminId), n => n.ChaveIdempotencia == $"VinculoSolicitado:{vinculo!.Id}:{adminId}");

        var admin = await api.ClienteAdminAsync();
        await admin.PostAsync($"/api/v1/admin/vinculos/{vinculo!.Id}/aprovar", null);
        await ProcessarNotificacoesAsync();

        Assert.Contains(await NotificacoesDoUsuarioAsync(responsavel.Id), n => n.Titulo == "Vínculo aprovado" && n.Mensagem.Contains("Davi Teste"));
        Assert.Contains(await NotificacoesDoUsuarioAsync(motorista.Id), n => n.Titulo == "Novo passageiro" && n.Mensagem.Contains("Davi Teste"));
    }

    [Fact]
    public async Task RN19_parada_do_gps_avisa_so_quem_esta_em_espera()
    {
        var c = await CenarioEmRotaAsync();
        // Outro responsável vinculado ao mesmo motorista, mas sem sessão aberta.
        var codigo = await api.ComBancoAsync(db => (from m in db.Motoristas join cod in db.CodigosMotorista on m.Id equals cod.MotoristaId
                                                     where m.UsuarioId == c.Motorista.Id select cod.Codigo).SingleAsync());
        var (semEspera, semEsperaCliente) = await api.ResponsavelAprovadoAsync();
        var outroPassageiro = await ApiFactory.PassageiroComEnderecoAsync(semEsperaCliente);
        var v = await (await semEsperaCliente.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId = outroPassageiro, codigoMotorista = codigo }))
            .Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json);
        await (await api.ClienteAdminAsync()).PostAsync($"/api/v1/admin/vinculos/{v!.Id}/aprovar", null);

        await c.MotoristaCliente.PostAsync($"/api/v1/motorista/compartilhamentos/{c.CompartilhamentoId}/encerrar", null);
        await ProcessarNotificacoesAsync();

        Assert.Contains(await NotificacoesDoUsuarioAsync(c.Responsavel.Id), n => n.Titulo == "Localização do motorista interrompida");
        Assert.DoesNotContain(await NotificacoesDoUsuarioAsync(semEspera.Id), n => n.Tipo == TiposNotificacao.Compartilhamento);
    }

    [Fact]
    public async Task Evento_com_erro_e_tentado_de_novo_e_depois_vai_para_falha_monitorada()
    {
        var chave = $"VinculoAprovado:teste-{Guid.NewGuid():N}";
        await ExecutarSqlAsync("""
            INSERT INTO dbo.OutboxMensagem (Id, Tipo, Payload, ChaveIdempotencia, DataCriacao, Tentativas)
            VALUES (NEWID(), 'VinculoAprovado', '{}', @chave, SYSUTCDATETIME(), 0)
            """, ("@chave", chave));

        for (var i = 0; i < OutboxMensagem.MaximoTentativas; i++)
        {
            await ComServicoAsync<IProcessadorOutbox, int>(p => p.ProcessarAsync(1000, CancellationToken.None));
            await ExecutarSqlAsync("UPDATE dbo.OutboxMensagem SET ProximaTentativaEm = DATEADD(SECOND, -1, SYSUTCDATETIME()) WHERE ChaveIdempotencia = @chave",
                ("@chave", chave));
        }

        var mensagem = await api.ComBancoAsync(db => db.Outbox.SingleAsync(o => o.ChaveIdempotencia == chave));
        Assert.Equal(OutboxMensagem.MaximoTentativas, mensagem.Tentativas);
        Assert.NotNull(mensagem.DataFalha);
        Assert.Null(mensagem.DataProcessamento);
        Assert.Contains("vinculoId", mensagem.UltimoErro);

        var monitoramento = await (await api.ClienteAdminAsync()).GetFromJsonAsync<MonitoramentoDto>("/api/v1/admin/monitoramento", ApiFactory.Json);
        Assert.True(monitoramento!.OutboxComFalha >= 1);
        Assert.Equal("Simulador", monitoramento.ProvedorRotas);
        Assert.Equal("Simulador", monitoramento.ProvedorPush);
    }

    // ---------------------------------------------------------------- entrega e dispositivos

    [Fact]
    public async Task Token_invalido_desativa_o_dispositivo_e_falha_temporaria_gera_nova_tentativa()
    {
        var (conta, cliente) = await api.ResponsavelAprovadoAsync();
        await ProcessarNotificacoesAsync(); // consome a notificação de aprovação
        await cliente.PostAsJsonAsync("/api/v1/dispositivos", new { token = $"invalido-{Guid.NewGuid():N}", plataforma = "IOS" });
        await cliente.PostAsJsonAsync("/api/v1/dispositivos", new { token = $"falha-{Guid.NewGuid():N}", plataforma = "ANDROID" });

        var admin = await api.ClienteAdminAsync();
        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/bloquear", new { motivo = "Teste de entrega" });
        await ProcessarNotificacoesAsync();

        var suspensa = (await NotificacoesDoUsuarioAsync(conta.Id)).Single(n => n.Titulo == "Conta suspensa");
        Assert.Equal(StatusEnvioNotificacao.PENDENTE, suspensa.StatusEnvio);
        Assert.Equal(1, suspensa.Tentativas);
        Assert.NotNull(suspensa.ProximaTentativaEm);

        var ativos = await api.ComBancoAsync(db => db.Dispositivos.Where(d => d.UsuarioId == conta.Id && d.Ativo)
            .Select(d => d.TokenFcm).ToListAsync());
        Assert.Single(ativos);
        Assert.StartsWith("falha-", ativos[0]);
    }

    [Fact]
    public async Task Dispositivo_troca_de_conta_e_sai_no_logout()
    {
        var token = $"token-{Guid.NewGuid():N}";
        var (contaA, clienteA) = await api.ResponsavelAprovadoAsync();
        var (contaB, clienteB) = await api.ResponsavelAprovadoAsync();

        await clienteA.PostAsJsonAsync("/api/v1/dispositivos", new { token, plataforma = "ANDROID" });
        await clienteB.PostAsJsonAsync("/api/v1/dispositivos", new { token, plataforma = "ANDROID" });
        var dono = await api.ComBancoAsync(db => db.Dispositivos.Where(d => d.TokenFcm == token).Select(d => d.UsuarioId).SingleAsync());
        Assert.Equal(contaB.Id, dono);

        // A conta A não consegue remover um token que não é mais dela.
        await clienteA.PostAsJsonAsync("/api/v1/dispositivos/remover", new { token });
        Assert.True(await api.ComBancoAsync(db => db.Dispositivos.Where(d => d.TokenFcm == token).Select(d => d.Ativo).SingleAsync()));

        await ApiFactory.Garantir(await clienteB.PostAsJsonAsync("/api/v1/dispositivos/remover", new { token }), HttpStatusCode.NoContent);
        Assert.False(await api.ComBancoAsync(db => db.Dispositivos.Where(d => d.TokenFcm == token).Select(d => d.Ativo).SingleAsync()));
        Assert.Equal(HttpStatusCode.BadRequest, (await clienteA.PostAsJsonAsync("/api/v1/dispositivos", new { token = "" })).StatusCode);
        _ = contaA;
    }

    [Fact]
    public async Task RN23_historico_e_privado_e_pode_ser_marcado_como_lido()
    {
        var (contaA, clienteA) = await api.ResponsavelAprovadoAsync();
        var (_, clienteB) = await api.ResponsavelAprovadoAsync();
        await ProcessarNotificacoesAsync();

        var pagina = await clienteA.GetFromJsonAsync<PaginaResultado<NotificacaoDto>>("/api/v1/notificacoes", ApiFactory.Json);
        var aprovacao = Assert.Single(pagina!.Itens);
        Assert.Equal("Cadastro aprovado", aprovacao.Titulo);

        Assert.Equal(HttpStatusCode.NotFound, (await clienteB.PatchAsync($"/api/v1/notificacoes/{aprovacao.Id}/lida", null)).StatusCode);
        await ApiFactory.Garantir(await clienteA.PatchAsync($"/api/v1/notificacoes/{aprovacao.Id}/lida", null), HttpStatusCode.NoContent);

        var naoLidas = await clienteA.GetFromJsonAsync<PaginaResultado<NotificacaoDto>>("/api/v1/notificacoes?somenteNaoLidas=true", ApiFactory.Json);
        Assert.Empty(naoLidas!.Itens);
        Assert.Equal(HttpStatusCode.Forbidden, (await clienteA.GetAsync("/api/v1/admin/monitoramento")).StatusCode);

        // Histórico sobrevive a um novo login (outro aparelho).
        var outraSessao = api.ClienteAutenticado((await api.LoginAsync(contaA.Email, "Senha12345")).AccessToken);
        Assert.Single((await outraSessao.GetFromJsonAsync<PaginaResultado<NotificacaoDto>>("/api/v1/notificacoes", ApiFactory.Json))!.Itens);
    }

    // ---------------------------------------------------------------- ETA e alertas (RF-13, RF-14, RN-24)

    [Fact]
    public async Task RF13_eta_e_calculado_e_marcado_como_confiavel_com_gps_atualizado()
    {
        var c = await CenarioEmRotaAsync(0.0400m);

        var antes = await c.ResponsavelCliente.GetFromJsonAsync<AcompanhamentoDto>($"/api/v1/acompanhamentos/{c.AcompanhamentoId}", ApiFactory.Json);
        Assert.Null(antes!.EtaMinutos);
        Assert.False(antes.EtaConfiavel);

        await RecalcularEtaAsync();

        var depois = await c.ResponsavelCliente.GetFromJsonAsync<AcompanhamentoDto>($"/api/v1/acompanhamentos/{c.AcompanhamentoId}", ApiFactory.Json);
        Assert.Equal(15, depois!.EtaMinutos);
        Assert.True(depois.EtaConfiavel);
        Assert.Empty(await AlertasAsync(c)); // 15 min: nenhum limiar atingido
    }

    [Fact]
    public async Task RF14_alertas_de_10_5_e_2_minutos_saem_uma_vez_cada()
    {
        var c = await CenarioEmRotaAsync(0.0400m);
        await RecalcularEtaAsync();                       // 15 min

        await MoverMotoristaAsync(c, 0.0250m); await RecalcularEtaAsync(); // 10 min → alerta 10
        await RecalcularEtaAsync();                                        // repetido: nada novo
        await MoverMotoristaAsync(c, 0.0150m); await RecalcularEtaAsync(); // 6 min → nada
        await MoverMotoristaAsync(c, 0.0250m); await RecalcularEtaAsync(); // voltou a 10 → não repete
        await MoverMotoristaAsync(c, 0.0100m); await RecalcularEtaAsync(); // 4 min → alerta 5
        await MoverMotoristaAsync(c, 0.0010m); await RecalcularEtaAsync(); // 1 min → alerta 2
        await RecalcularEtaAsync();

        Assert.Equal([$"ETA:{c.AcompanhamentoId}:10", $"ETA:{c.AcompanhamentoId}:5", $"ETA:{c.AcompanhamentoId}:2"], await AlertasAsync(c));

        await ProcessarNotificacoesAsync();
        var alertas = (await NotificacoesDoUsuarioAsync(c.Responsavel.Id)).Where(n => n.Tipo == TiposNotificacao.AlertaChegada).ToList();
        Assert.All(alertas, n => Assert.Equal(StatusEnvioNotificacao.ENVIADA, n.StatusEnvio));
        Assert.Contains("Clara Teste", alertas[0].Mensagem);
    }

    [Fact]
    public async Task Salto_de_eta_alerta_so_o_menor_limiar_atingido()
    {
        var c = await CenarioEmRotaAsync(0.0400m);
        await RecalcularEtaAsync();
        await MoverMotoristaAsync(c, 0.0100m);
        await RecalcularEtaAsync(); // 15 → 4 min

        Assert.Equal([$"ETA:{c.AcompanhamentoId}:5"], await AlertasAsync(c));
    }

    [Fact]
    public async Task RN24_gps_desatualizado_interrompe_o_eta()
    {
        var c = await CenarioEmRotaAsync(0.0250m);
        await RecalcularEtaAsync();
        Assert.True((await c.ResponsavelCliente.GetFromJsonAsync<AcompanhamentoDto>($"/api/v1/acompanhamentos/{c.AcompanhamentoId}", ApiFactory.Json))!.EtaConfiavel);

        await MoverMotoristaAsync(c, 0.0100m, segundosAtras: 300); // última posição de 5 min atrás
        await RecalcularEtaAsync();

        var parado = await c.ResponsavelCliente.GetFromJsonAsync<AcompanhamentoDto>($"/api/v1/acompanhamentos/{c.AcompanhamentoId}", ApiFactory.Json);
        Assert.Null(parado!.EtaMinutos);
        Assert.False(parado.EtaConfiavel);
        Assert.False(parado.GpsDisponivel);
        Assert.Equal([$"ETA:{c.AcompanhamentoId}:10"], await AlertasAsync(c)); // nenhum alerta com GPS velho
    }

    [Fact]
    public async Task RN14_sessao_encerrada_nao_recebe_novos_alertas()
    {
        var c = await CenarioEmRotaAsync(0.0400m);
        await RecalcularEtaAsync();
        await MoverMotoristaAsync(c, 0.0250m);
        await RecalcularEtaAsync(); // alerta de 10 criado, ainda não entregue

        await c.ResponsavelCliente.PostAsync($"/api/v1/acompanhamentos/{c.AcompanhamentoId}/cancelar", null);
        await MoverMotoristaAsync(c, 0.0010m);
        await RecalcularEtaAsync(); // sessão fechada: nada novo
        await ProcessarNotificacoesAsync();

        var alerta = Assert.Single((await NotificacoesDoUsuarioAsync(c.Responsavel.Id)).Where(n => n.Tipo == TiposNotificacao.AlertaChegada));
        Assert.Equal(StatusEnvioNotificacao.DESCARTADA, alerta.StatusEnvio); // criado antes, descartado na entrega
        Assert.DoesNotContain(Push.Enviadas, p => p.Titulo == "Motorista chegando" && p.Dados.TryGetValue("acompanhamentoId", out var id)
                                                  && id == c.AcompanhamentoId.ToString());
    }

    // ---------------------------------------------------------------- espera prolongada (RN-21)

    [Fact]
    public async Task RN21_pergunta_uma_vez_apos_60_minutos_e_de_novo_apos_continuar()
    {
        var c = await CenarioEmRotaAsync();
        async Task<int> Verificar() => await ComServicoAsync<IEsperaProlongadaService, int>(s => s.VerificarAsync(CancellationToken.None));
        Task Envelhecer() => ExecutarSqlAsync(
            "UPDATE dbo.SessaoAcompanhamento SET DataReferenciaEspera = DATEADD(MINUTE, -61, SYSUTCDATETIME()) WHERE Id = @id",
            ("@id", c.AcompanhamentoId));

        await Verificar(); // antes de 60 min: nada
        Assert.Empty((await NotificacoesDoUsuarioAsync(c.Responsavel.Id)).Where(n => n.Tipo == TiposNotificacao.EsperaProlongada));

        await Envelhecer();
        await Verificar();
        await Verificar(); // não pergunta duas vezes
        var perguntas = (await NotificacoesDoUsuarioAsync(c.Responsavel.Id)).Where(n => n.Tipo == TiposNotificacao.EsperaProlongada).ToList();
        Assert.Single(perguntas);
        Assert.Contains("continuar aguardando", perguntas[0].Mensagem);

        // Sem resposta, a sessão continua aberta; com "continuar", o prazo recomeça.
        var aberta = await c.ResponsavelCliente.GetFromJsonAsync<AcompanhamentoDto>($"/api/v1/acompanhamentos/{c.AcompanhamentoId}", ApiFactory.Json);
        Assert.NotNull(aberta!.ConfirmacaoEsperaSolicitadaEm);
        Assert.Equal(Api.Modules.SchoolTransport.Domain.StatusAcompanhamento.ACOMPANHANDO, aberta.Status);

        await c.ResponsavelCliente.PostAsync($"/api/v1/acompanhamentos/{c.AcompanhamentoId}/continuar-espera", null);
        await Verificar();
        Assert.Single((await NotificacoesDoUsuarioAsync(c.Responsavel.Id)).Where(n => n.Tipo == TiposNotificacao.EsperaProlongada));

        await Task.Delay(1100); // nova referência de espera em outro segundo
        await Envelhecer();
        await Verificar();
        Assert.Equal(2, (await NotificacoesDoUsuarioAsync(c.Responsavel.Id)).Count(n => n.Tipo == TiposNotificacao.EsperaProlongada));
    }
}
