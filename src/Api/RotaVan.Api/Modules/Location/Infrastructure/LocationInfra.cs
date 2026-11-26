using Microsoft.AspNetCore.SignalR;
using RotaVan.Api.Modules.Location.Application;
using RotaVan.Api.Modules.Location.Presentation;
using RotaVan.BuildingBlocks.Authentication;

namespace RotaVan.Api.Modules.Location.Infrastructure;

/// <summary>Identifica o usuário do SignalR pela claim <c>sub</c> do JWT.</summary>
internal sealed class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirst(ClaimsRotaVan.Sub)?.Value;
}

/// <summary>
/// Calcula os destinatários a cada evento (nunca grupos escolhidos pelo cliente) e envia a cada responsável
/// só os passageiros dele.
/// </summary>
internal sealed class PublicadorRastreamentoSignalR(IHubContext<RastreamentoHub> hub, IAutorizacaoLocalizacao autorizacao)
    : IPublicadorRastreamento
{
    public async Task PosicaoAtualizadaAsync(long motoristaId, PontoGps ponto, CancellationToken ct)
    {
        foreach (var (responsavelId, passageiros) in await autorizacao.DestinatariosAsync(motoristaId, ct))
            await hub.Clients.User(responsavelId.ToString()).SendAsync(EventosRastreamento.LocationUpdated,
                new PosicaoAtualizadaEvento(motoristaId, passageiros, ponto.Latitude, ponto.Longitude,
                    ponto.PrecisaoMetros, ponto.CapturaUtc), ct);
    }

    public Task AcompanhamentoAlteradoAsync(long responsavelUsuarioId, AcompanhamentoEvento evento, CancellationToken ct) =>
        hub.Clients.User(responsavelUsuarioId.ToString()).SendAsync(EventosRastreamento.TrackingStatusChanged, evento, ct);

    public Task CompartilhamentoIniciadoAsync(long motoristaId, DateTime data, CancellationToken ct) =>
        EnviarCompartilhamento(EventosRastreamento.SharingStarted, motoristaId, data, ct);

    public Task CompartilhamentoEncerradoAsync(long motoristaId, DateTime data, CancellationToken ct) =>
        EnviarCompartilhamento(EventosRastreamento.SharingStopped, motoristaId, data, ct);

    private async Task EnviarCompartilhamento(string evento, long motoristaId, DateTime data, CancellationToken ct)
    {
        foreach (var (responsavelId, passageiros) in await autorizacao.DestinatariosAsync(motoristaId, ct))
            await hub.Clients.User(responsavelId.ToString())
                .SendAsync(evento, new CompartilhamentoEvento(motoristaId, passageiros, data), ct);
    }
}

/// <summary>
/// Job diário de retenção GPS (spec 7, "Retenção"). Registra duração e quantidade; falhas são logadas e a
/// próxima execução tenta de novo. Desligável por configuração (Location:LimpezaGps:Habilitada).
/// </summary>
internal sealed class LimpezaGpsWorker(IServiceScopeFactory scopes, IConfiguration config,
    Api.Infrastructure.Observabilidade.MetricasRotaVan metricas, ILogger<LimpezaGpsWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Location:LimpezaGps:Habilitada", true))
        {
            logger.LogInformation("Limpeza de GPS desabilitada por configuração.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(config.GetValue("Location:LimpezaGps:IntervaloHoras", 24)));
        do
        {
            var inicio = DateTime.UtcNow;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var resultado = await scope.ServiceProvider.GetRequiredService<ILimpezaGpsService>().ExecutarAsync(stoppingToken);
                logger.LogInformation(
                    "Limpeza de GPS concluída: {Excluidas} localizações e {Ultimas} últimas posições anteriores a {Limite:o} em {Duracao} ms.",
                    resultado.LocalizacoesExcluidas, resultado.UltimasPosicoesApagadas, resultado.Limite,
                    (DateTime.UtcNow - inicio).TotalMilliseconds);
                metricas.LocalizacoesExcluidas.Add(resultado.LocalizacoesExcluidas);
                metricas.ExecucoesLimpeza.Add(1, new KeyValuePair<string, object?>("resultado", "ok"));
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Falha na limpeza diária de GPS.");
                metricas.ExecucoesLimpeza.Add(1, new KeyValuePair<string, object?>("resultado", "falha"));
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
