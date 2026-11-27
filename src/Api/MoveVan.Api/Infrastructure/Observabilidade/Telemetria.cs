using System.Diagnostics.Metrics;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace MoveVan.Api.Infrastructure.Observabilidade;

/// <summary>
/// Métricas de negócio (spec 12: "monitorar ... conexões SignalR, falhas FCM e job de limpeza"). Nenhuma tag leva
/// dado pessoal: só resultados e motivos enumerados.
/// </summary>
public sealed class MetricasMoveVan : IDisposable
{
    public const string NomeMeter = "MoveVan";
    private readonly Meter _meter;

    public MetricasMoveVan(IMeterFactory fabrica)
    {
        _meter = fabrica.Create(NomeMeter);
        PontosGps = _meter.CreateCounter<long>("movevan.gps.pontos", description: "Pontos GPS recebidos, por resultado (aceito ou motivo do descarte).");
        CalculosEta = _meter.CreateCounter<long>("movevan.eta.calculos", description: "Cálculos de ETA por resultado (ok/indisponivel).");
        AlertasChegada = _meter.CreateCounter<long>("movevan.alertas_chegada", description: "Alertas de 10/5/2 minutos criados.");
        EntregasNotificacao = _meter.CreateCounter<long>("movevan.notificacoes.entregas", description: "Entregas de notificação por resultado.");
        FalhasOutbox = _meter.CreateCounter<long>("movevan.outbox.falhas", description: "Falhas ao processar eventos da outbox (tag definitiva).");
        LocalizacoesExcluidas = _meter.CreateCounter<long>("movevan.limpeza_gps.excluidas", description: "Localizações apagadas pela retenção.");
        ExecucoesLimpeza = _meter.CreateCounter<long>("movevan.limpeza_gps.execucoes", description: "Execuções do job de limpeza, por resultado.");
        ConexoesSignalR = _meter.CreateUpDownCounter<long>("movevan.signalr.conexoes", description: "Conexões SignalR abertas.");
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
    public static IServiceCollection AddMoveVanTelemetria(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<MetricasMoveVan>();

        var endpoint = config["OTEL_EXPORTER_OTLP_ENDPOINT"] ?? config["Observabilidade:Otlp:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint)) return services;

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService("movevan-api", serviceVersion: typeof(TelemetriaExtensions).Assembly.GetName().Version?.ToString()))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(MetricasMoveVan.NomeMeter)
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
