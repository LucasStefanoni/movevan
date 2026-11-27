using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.BuildingBlocks.Authentication;

namespace MoveVan.Api.Infrastructure.Web;

/// <summary>
/// Fase 7 — endurecimento HTTP (spec 9 e 12): IP real atrás do Nginx, cabeçalhos de segurança, limites de
/// tamanho e de requisições por usuário/IP, e health checks para o orquestrador.
/// </summary>
public static class Endurecimento
{
    public const string PoliticaCors = "origens-configuradas";
    public const long TamanhoMaximoCorpoBytes = 1_048_576; // 1 MB: maior payload legítimo é um lote de 30 pontos GPS

    public static IServiceCollection AddMoveVanEndurecimento(this IServiceCollection services, IConfiguration config)
    {
        // Atrás do Nginx: confiar em X-Forwarded-For/Proto só vindos das redes configuradas (rede do Docker).
        // Sem isso, rate limit e IP dos aceites legais usariam o IP do proxy.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            foreach (var rede in config.GetSection("Proxy:RedesConfiaveis").Get<string[]>() ?? [])
                o.KnownNetworks.Add(Microsoft.AspNetCore.HttpOverrides.IPNetwork.Parse(rede));
        });

        services.Configure<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>(o =>
        {
            o.AddServerHeader = false;
            o.Limits.MaxRequestBodySize = TamanhoMaximoCorpoBytes;
        });

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("sqlserver", tags: ["ready"]);

        // CORS só para origens explicitamente configuradas (ex.: app Flutter web em desenvolvimento).
        // Produção não precisa: o painel é servido no mesmo domínio e os apps nativos não usam CORS.
        var origens = config.GetSection("Cors:OrigensPermitidas").Get<string[]>() ?? [];
        services.AddCors(o => o.AddPolicy(PoliticaCors, p =>
        {
            if (origens.Length > 0)
                p.WithOrigins(origens).WithHeaders("Authorization", "Content-Type", "X-Correlation-Id", "X-Requested-With",
                        "x-signalr-user-agent")
                    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                    .WithExposedHeaders("X-Correlation-Id", "Content-Disposition")
                    .AllowCredentials();
        }));
        return services;
    }

    /// <summary>
    /// Limite global por usuário autenticado (ou por IP, se anônimo). Folgado o bastante para o GPS a cada 10 s e o
    /// painel, mas corta abuso e varredura. Health checks ficam de fora.
    /// </summary>
    public static PartitionedRateLimiter<HttpContext> LimiteGlobal() =>
        PartitionedRateLimiter.Create<HttpContext, string>(http =>
        {
            if (http.Request.Path.StartsWithSegments("/health")) return RateLimitPartition.GetNoLimiter("health");

            var config = http.RequestServices.GetRequiredService<IConfiguration>();
            var limite = config.GetValue("RateLimiting:GlobalPermitLimit", 300);
            var chave = http.User.FindFirstValue(ClaimsMoveVan.Sub) is { } sub
                ? $"u:{sub}"
                : $"ip:{http.Connection.RemoteIpAddress}";
            return RateLimitPartition.GetFixedWindowLimiter(chave,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limite, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
        });

    public static WebApplication UseMoveVanCabecalhosSeguranca(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            // Corpo declarado acima do limite: recusa antes de ler (o Kestrel também limita corpos chunked).
            if (http.Request.ContentLength > TamanhoMaximoCorpoBytes)
            {
                http.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                await http.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = 413, Title = "Requisição muito grande", Detail = "O corpo da requisição excede 1 MB."
                }, options: null, contentType: "application/problem+json");
                return;
            }

            http.Response.OnStarting(() =>
            {
                var h = http.Response.Headers;
                h["X-Content-Type-Options"] = "nosniff";
                h["X-Frame-Options"] = "DENY";
                h["Referrer-Policy"] = "no-referrer";
                h["Permissions-Policy"] = "geolocation=(), camera=(), microphone=()";
                // A API só devolve JSON: nada pode ser carregado ou embutido a partir dela.
                h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
                // Dados pessoais e localização não devem ficar em cache de proxy/navegador.
                if (http.Request.Path.StartsWithSegments("/api")) h["Cache-Control"] = "no-store";
                return Task.CompletedTask;
            });
            await next(http);
        });
        return app;
    }

    /// <summary>
    /// /health/live: processo no ar (sem dependências). /health/ready: consegue falar com o SQL Server.
    /// Respostas só com o status, sem detalhes internos.
    /// </summary>
    public static WebApplication MapMoveVanHealth(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
        return app;
    }

    /// <summary>Comando de implantação: aplica as migrations pendentes e sai (usado pelo container de migração).</summary>
    public static async Task<int> MigrarBancoAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pendentes = (await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetPendingMigrationsAsync(db.Database)).ToList();
        Console.WriteLine(pendentes.Count == 0 ? "Banco já atualizado." : $"Aplicando {pendentes.Count} migration(s): {string.Join(", ", pendentes)}");
        await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.MigrateAsync(db.Database);
        return 0;
    }
}
