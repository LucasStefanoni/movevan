using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.Api.Modules.EtaRouting.Infrastructure;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.Notifications.Infrastructure;

namespace MoveVan.Api.Infrastructure.Web;

/// <summary>
/// Escolha de provedores externos por configuração. Regras de segurança:
/// - Simuladores só fora de Production (spec 4: ETA nunca por linha reta em produção).
/// - Sem configuração em Production: ETA indisponível e push desligado — nada é inventado.
/// - Chaves e credenciais vêm de user-secrets/variáveis de ambiente, nunca do repositório.
/// </summary>
public static class NotificacoesEtaExtensions
{
    public static IServiceCollection AddMoveVanNotificacoesEEta(this IServiceCollection services, IConfiguration config,
        IWebHostEnvironment env)
    {
        var producao = env.IsProduction();

        // ---- ETA
        var provedorEta = config["Eta:Provedor"] ?? (producao ? "Indisponivel" : "Simulador");
        switch (provedorEta)
        {
            case "GoogleRoutes":
                services.AddOptions<GoogleRoutesOptions>().BindConfiguration(GoogleRoutesOptions.Secao)
                    .Validate(o => !string.IsNullOrWhiteSpace(o.ApiKey), "Eta:GoogleRoutes:ApiKey obrigatória.")
                    .ValidateOnStart();
                services.AddHttpClient<IProvedorRotas, ProvedorGoogleRoutes>(c => c.Timeout = TimeSpan.FromSeconds(10));
                break;
            case "Simulador" when producao:
                throw new InvalidOperationException("Eta:Provedor=Simulador não é permitido em produção (ETA por linha reta).");
            case "Simulador":
                services.AddSingleton<IProvedorRotas, ProvedorRotasSimulado>();
                break;
            case "Indisponivel":
                services.AddSingleton<IProvedorRotas, ProvedorRotasIndisponivel>();
                break;
            default:
                throw new InvalidOperationException($"Eta:Provedor desconhecido: {provedorEta}.");
        }

        // ---- Push
        var provedorPush = config["Notificacoes:Push:Provedor"] ?? (producao ? "Desligado" : "Simulador");
        switch (provedorPush)
        {
            case "Firebase":
                services.AddOptions<FirebaseOptions>().BindConfiguration(FirebaseOptions.Secao)
                    .Validate(o => File.Exists(o.CredenciaisArquivo), "Notificacoes:Firebase:CredenciaisArquivo inexistente.")
                    .ValidateOnStart();
                services.AddSingleton<IEnvioPush, EnvioPushFirebase>();
                break;
            case "Simulador" when producao:
                throw new InvalidOperationException("Notificacoes:Push:Provedor=Simulador não é permitido em produção.");
            case "Simulador":
                services.AddSingleton<EnvioPushSimulado>();
                services.AddSingleton<IEnvioPush>(sp => sp.GetRequiredService<EnvioPushSimulado>());
                break;
            case "Desligado":
                services.AddSingleton<IEnvioPush, EnvioPushDesligado>();
                break;
            default:
                throw new InvalidOperationException($"Notificacoes:Push:Provedor desconhecido: {provedorPush}.");
        }

        services.AddScoped<INotificacaoService, NotificacaoService>();
        services.AddScoped<TradutorEventos>();
        services.AddScoped<IProcessadorOutbox, ProcessadorOutbox>();
        services.AddScoped<IEntregaNotificacoes, EntregaNotificacoes>();
        services.AddScoped<IMonitoramentoService, MonitoramentoService>();
        services.AddScoped<PublicadorSignalRNotificacoes>();
        services.AddScoped<INotificadorTempoReal>(sp => sp.GetRequiredService<PublicadorSignalRNotificacoes>());
        services.AddScoped<IPublicadorEta>(sp => sp.GetRequiredService<PublicadorSignalRNotificacoes>());
        services.AddScoped<IEtaService, EtaService>();
        services.AddScoped<IEsperaProlongadaService, EsperaProlongadaService>();
        services.AddHostedService<NotificacoesWorker>();
        services.AddHostedService<AcompanhamentoWorker>();
        return services;
    }
}
