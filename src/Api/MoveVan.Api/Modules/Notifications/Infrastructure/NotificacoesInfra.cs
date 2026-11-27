using System.Collections.Concurrent;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.SignalR;
using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.Api.Modules.Location.Presentation;
using MoveVan.Api.Modules.Notifications.Application;

namespace MoveVan.Api.Modules.Notifications.Infrastructure;

/// <summary>
/// SOMENTE desenvolvimento e testes. Guarda as mensagens em memória e no log. Convenções para testes:
/// token iniciado por "invalido" → TokenInvalido; por "falha" → FalhaTemporaria.
/// </summary>
public sealed class EnvioPushSimulado(ILogger<EnvioPushSimulado> logger) : IEnvioPush
{
    public string Nome => "Simulador";

    public ConcurrentQueue<(string Token, string Titulo, string Mensagem, IReadOnlyDictionary<string, string> Dados)> Enviadas { get; } = new();

    public Task<ResultadoPush> EnviarAsync(string token, string titulo, string mensagem,
        IReadOnlyDictionary<string, string> dados, CancellationToken ct)
    {
        if (token.StartsWith("invalido", StringComparison.Ordinal)) return Task.FromResult(ResultadoPush.TokenInvalido);
        if (token.StartsWith("falha", StringComparison.Ordinal)) return Task.FromResult(ResultadoPush.FalhaTemporaria);

        Enviadas.Enqueue((token, titulo, mensagem, dados));
        // Só o título: a mensagem pode conter nome de criança (spec 9: logs sem dados sensíveis).
        logger.LogInformation("[push simulado] {Titulo}", titulo);
        return Task.FromResult(ResultadoPush.Sucesso);
    }
}

/// <summary>Produção sem Firebase configurado: notificações ficam no histórico e no SignalR, sem push.</summary>
internal sealed class EnvioPushDesligado : IEnvioPush
{
    public string Nome => "Desligado";

    public Task<ResultadoPush> EnviarAsync(string token, string titulo, string mensagem,
        IReadOnlyDictionary<string, string> dados, CancellationToken ct) => Task.FromResult(ResultadoPush.Sucesso);
}

public sealed class FirebaseOptions
{
    public const string Secao = "Notificacoes:Firebase";
    /// <summary>Caminho do JSON da conta de serviço, fora do repositório (ex.: montado como segredo no container).</summary>
    public string CredenciaisArquivo { get; set; } = "";
}

/// <summary>Firebase Cloud Messaging (HTTP v1) via Firebase Admin SDK.</summary>
internal sealed class EnvioPushFirebase : IEnvioPush
{
    private readonly FirebaseMessaging _messaging;

    public EnvioPushFirebase(Microsoft.Extensions.Options.IOptions<FirebaseOptions> options)
    {
        var app = FirebaseApp.GetInstance("movevan") ?? FirebaseApp.Create(new AppOptions
        {
            Credential = GoogleCredential.FromFile(options.Value.CredenciaisArquivo)
        }, "movevan");
        _messaging = FirebaseMessaging.GetMessaging(app);
    }

    public string Nome => "Firebase";

    public async Task<ResultadoPush> EnviarAsync(string token, string titulo, string mensagem,
        IReadOnlyDictionary<string, string> dados, CancellationToken ct)
    {
        try
        {
            await _messaging.SendAsync(new Message
            {
                Token = token,
                Notification = new Notification { Title = titulo, Body = mensagem },
                Data = dados
            }, ct);
            return ResultadoPush.Sucesso;
        }
        catch (FirebaseMessagingException ex) when (ex.MessagingErrorCode is MessagingErrorCode.Unregistered
                                                        or MessagingErrorCode.InvalidArgument
                                                        or MessagingErrorCode.SenderIdMismatch)
        {
            return ResultadoPush.TokenInvalido;
        }
        catch (FirebaseMessagingException)
        {
            return ResultadoPush.FalhaTemporaria;
        }
    }
}

/// <summary>Eventos NotificationCreated e EtaUpdated, enviados só ao usuário dono (Clients.User(sub)).</summary>
internal sealed class PublicadorSignalRNotificacoes(IHubContext<RastreamentoHub> hub) : INotificadorTempoReal, IPublicadorEta
{
    public const string NotificationCreated = "NotificationCreated";
    public const string EtaUpdated = "EtaUpdated";

    public Task NotificacaoCriadaAsync(long usuarioId, NotificacaoDto notificacao, CancellationToken ct) =>
        hub.Clients.User(usuarioId.ToString()).SendAsync(NotificationCreated, notificacao, ct);

    public Task EtaAtualizadoAsync(long responsavelUsuarioId, EtaAtualizadoEvento evento, CancellationToken ct) =>
        hub.Clients.User(responsavelUsuarioId.ToString()).SendAsync(EtaUpdated, evento, ct);
}

/// <summary>Processa a outbox e entrega notificações a cada poucos segundos (Notificacoes:Worker).</summary>
internal sealed class NotificacoesWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<NotificacoesWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Notificacoes:Worker:Habilitado", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(config.GetValue("Notificacoes:Worker:IntervaloSegundos", 2)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IProcessadorOutbox>().ProcessarAsync(100, stoppingToken);
                await scope.ServiceProvider.GetRequiredService<IEntregaNotificacoes>().EntregarAsync(200, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Falha no ciclo de notificações.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>Recalcula ETA (a cada poucos segundos; cada sessão respeita ETA_RECALC_SECONDS) e verifica espera de 1 h.</summary>
internal sealed class AcompanhamentoWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<AcompanhamentoWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Acompanhamento:Worker:Habilitado", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(config.GetValue("Acompanhamento:Worker:IntervaloSegundos", 5)));
        var ultimaEspera = DateTime.MinValue;
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IEtaService>().RecalcularAsync(false, stoppingToken);
                if (DateTime.UtcNow - ultimaEspera >= TimeSpan.FromSeconds(30))
                {
                    await scope.ServiceProvider.GetRequiredService<IEsperaProlongadaService>().VerificarAsync(stoppingToken);
                    ultimaEspera = DateTime.UtcNow;
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Falha no ciclo de ETA/espera.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
