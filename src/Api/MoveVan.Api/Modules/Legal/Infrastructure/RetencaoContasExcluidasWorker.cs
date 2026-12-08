using MoveVan.Api.Modules.Legal.Application;

namespace MoveVan.Api.Modules.Legal.Infrastructure;

/// <summary>Executa diariamente o fim da retenção legal das contas excluídas.</summary>
internal sealed class RetencaoContasExcluidasWorker(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<RetencaoContasExcluidasWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Legal:RetencaoContasExcluidas:Habilitada", true))
        {
            logger.LogInformation("Retenção de contas excluídas desabilitada por configuração.");
            return;
        }

        using var timer = new PeriodicTimer(
            TimeSpan.FromHours(config.GetValue("Legal:RetencaoContasExcluidas:IntervaloHoras", 24)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var r = await scope.ServiceProvider.GetRequiredService<IRetencaoContasExcluidasService>()
                    .ExecutarAsync(stoppingToken);
                if (r.Contas > 0)
                    logger.LogInformation(
                        "Retenção de contas excluídas antes de {Limite:o}: {Contas} contas, {Sessoes} sessões, {Aceites} aceites e {Notificacoes} notificações limpos.",
                        r.Limite, r.Contas, r.SessoesAnonimizadas, r.AceitesAnonimizados, r.NotificacoesExcluidas);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Falha na limpeza de retenção de contas excluídas.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
