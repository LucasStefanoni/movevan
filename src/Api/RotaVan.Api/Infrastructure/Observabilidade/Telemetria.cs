using System.Diagnostics.Metrics;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace RotaVan.Api.Infrastructure.Observabilidade;

/// <summary>
/// Métricas de negócio (spec 12: "monitorar ... conexões SignalR, falhas FCM e job de limpeza"). Nenhuma tag leva
/// dado pessoal: só resultados e motivos enumerados.
/// </summary>
public sealed class MetricasRotaVan : IDisposable
{
    public const string NomeMeter = "RotaVan";
    private readonly Meter _meter;

    public MetricasRotaVan(IMeterFactory fabrica)
    {
        _meter = fabrica.Create(NomeMeter);
        PontosGps = _meter.CreateCounter<long>("rotavan.gps.pontos", description: "Pontos GPS recebidos, por resultado (aceito ou motivo do descarte).");
        CalculosEta = _meter.CreateCounter<long>("rotavan.eta.calculos", description: "Cálculos de ETA por resultado (ok/indisponivel).");
        AlertasChegada = _meter.CreateCounter<long>("rotavan.alertas_chegada", description: "Alertas de 10/5/2 minutos criados.");
        EntregasNotificacao = _meter.CreateCounter<long>("rotavan.notificacoes.entregas", description: "Entregas de notificação por resultado.");
        FalhasOutbox = _meter.CreateCounter<long>("rotavan.outbox.falhas", description: "Falhas ao processar eventos da outbox (tag definitiva).");
        LocalizacoesExcluidas = _meter.CreateCounter<long>("rotavan.limpeza_gps.excluidas", description: "Localizações apagadas pela retenção.");
        ExecucoesLimpeza = _meter.CreateCounter<long>("rotavan.limpeza_gps.execucoes", description: "Execuções do job de limpeza, por resultado.");
        ConexoesSignalR = _meter.CreateUpDownCounter<long>("rotavan.signalr.conexoes", description: "Conexões SignalR abertas.");
    }

    public Counter<long> PontosGps { get; }
    public Counter<long> CalculosEta { get; }
    public Counter<long> AlertasChegada { get; }
    public Counter<long> EntregasNotificacao { get; }
    public Counter<long> FalhasOutbox { get; }
    public Counter<long> LocalizacoesExcluidas { get; }
    public Counter<long> ExecucoesLimpeza { get; }
    public UpDownCounter<long> ConexoesSignalR { get; }

    public void Dispose() => _meter.Dispose();
}

public static class TelemetriaExtensions
{
    /// <summary>
    /// OpenTelemetry com exportação OTLP. Desligado por padrão: liga quando há endpoint configurado
    /// (OTEL_EXPORTER_OTLP_ENDPOINT ou Observabilidade:Otlp:Endpoint). Funciona com qualquer backend OTLP
    /// (Grafana Cloud, SigNoz, Azure Monitor via collector etc.).
    /// </summary>
    public static IServiceCollection AddRotaVanTelemetria(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<MetricasRotaVan>();

        var endpoint = config["OTEL_EXPORTER_OTLP_ENDPOINT"] ?? config["Observabilidade:Otlp:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint)) return services;

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService("rotavan-api", serviceVersion: typeof(TelemetriaExtensions).Assembly.GetName().Version?.ToString()))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(MetricasRotaVan.NomeMeter)
                .AddMeter("Microsoft.AspNetCore.Server.Kestrel", "Microsoft.AspNetCore.Http.Connections"))
            .WithTracing(t => t
                // Não rastreia health checks (ruído) e não grava query string (pode ter token do SignalR).
                .AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation())
            .UseOtlpExporter(OpenTelemetry.Exporter.OtlpExportProtocol.Grpc, new Uri(endpoint));
        return services;
    }
}
