using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using RotaVan.Api.Infrastructure.Observabilidade;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Administration.Application;
using RotaVan.Api.Modules.Identity.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using RotaVan.Api.Modules.Legal.Application;
using RotaVan.Api.Modules.Location.Application;
using RotaVan.Api.Modules.Location.Infrastructure;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.SchoolTransport.Application;
using RotaVan.Api.Modules.SchoolTransport.Infrastructure;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;
using RotaVan.BuildingBlocks.Observability;

namespace RotaVan.Api.Infrastructure.Web;

public static class PoliticasRateLimit
{
    public const string Auth = "auth";
}

public static class HttpContextExtensions
{
    public static ContextoCliente ContextoCliente(this HttpContext context) =>
        new(context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers.UserAgent.ToString());
}

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRotaVan(this IServiceCollection services, IConfiguration config,
        IWebHostEnvironment env)
    {
        // Sem EnableRetryOnFailure: a estratégia de retry é incompatível com transações explícitas.
        services.AddDbContext<AppDbContext>((sp, o) => o.UseSqlServer(
            sp.GetRequiredService<IConfiguration>().GetConnectionString("RotaVan")
            ?? throw new InvalidOperationException("ConnectionStrings:RotaVan não configurada."),
            sql => sql.CommandTimeout(30)));

        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddSingleton<IRelogio, RelogioSistema>();
        services.AddScoped<IUsuarioAtual, UsuarioAtualHttp>();

        // Identity
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPerfilService, PerfilService>();
        services.AddScoped<IProvisionamentoAdmin, ProvisionamentoAdmin>();
        services.AddSingleton<IHasherSenha, HasherSenhaPbkdf2>();
        services.AddSingleton<IGeradorTokenAcesso, GeradorTokenAcessoJwt>();
        if (env.IsDevelopment()) services.AddSingleton<IEnvioEmail, EnvioEmailArquivoDev>();
        else services.AddSingleton<IEnvioEmail, EnvioEmailNaoConfigurado>();

        // Administration
        services.AddScoped<IAuditoria, AuditoriaService>();
        services.AddScoped<IAuditoriaConsultaService, AuditoriaConsultaService>();
        services.AddScoped<IParametrosSistema, ParametrosSistema>();
        services.AddScoped<IParametrosAdminService, ParametrosAdminService>();
        services.AddScoped<IAprovacaoCadastroService, AprovacaoCadastroService>();

        // SchoolTransport, Legal, Notifications
        services.AddScoped<IGeradorCodigoMotorista, GeradorCodigoMotorista>();
        services.AddScoped<PassageirosDoResponsavel>();
        services.AddScoped<IPassageiroService, PassageiroService>();
        services.AddScoped<IEnderecoService, EnderecoService>();
        services.AddScoped<IVeiculoService, VeiculoService>();
        services.AddScoped<IVinculoService, VinculoService>();
        services.AddScoped<IAdminVinculoService, AdminVinculoService>();
        services.AddScoped<IAcompanhamentoService, AcompanhamentoService>();
        services.AddScoped<IEncerramentoAcompanhamento, EncerramentoAcompanhamento>();
        services.AddScoped<ILegalService, LegalService>();
        services.AddScoped<IDireitosTitularService, DireitosTitularService>();
        services.AddScoped<ISolicitacoesTitularAdminService, SolicitacoesTitularAdminService>();
        services.AddScoped<IOutbox, OutboxService>();

        // Location
        services.AddScoped<IAutorizacaoLocalizacao, AutorizacaoLocalizacao>();
        services.AddScoped<CompartilhamentoService>();
        services.AddScoped<ICompartilhamentoService>(sp => sp.GetRequiredService<CompartilhamentoService>());
        services.AddScoped<IEncerramentoCompartilhamento>(sp => sp.GetRequiredService<CompartilhamentoService>());
        services.AddScoped<ILocalizacaoConsultaService, LocalizacaoConsultaService>();
        services.AddScoped<IEstadoGpsMotorista, EstadoGpsMotorista>();
        services.AddScoped<ILimpezaGpsService, LimpezaGpsService>();
        services.AddScoped<IPublicadorRastreamento, PublicadorRastreamentoSignalR>();
        services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
        services.AddHostedService<LimpezaGpsWorker>();
        services.AddSignalR()
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddControllers()
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
            c.ProblemDetails.Extensions["correlationId"] = c.HttpContext.TraceIdentifier);
        services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
        services.AddOpenApi();

        services.AddRotaVanAutenticacao();
        services.AddRotaVanRateLimit();
        services.AddRotaVanNotificacoesEEta(config, env);
        services.AddRotaVanEndurecimento(config);
        services.AddRotaVanTelemetria(config);
        return services;
    }

    private static void AddRotaVanAutenticacao(this IServiceCollection services)
    {
        services.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.Secao);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configuração tardia: a chave é lida quando o handler é usado, não no registro dos serviços.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<Microsoft.Extensions.Options.IOptions<JwtOptions>>((o, opcoes) =>
            {
                var jwt = opcoes.Value;
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = jwt.ObterChave(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = ClaimsRotaVan.Sub,
                    RoleClaimType = ClaimsRotaVan.Role,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                o.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ValidarSessaoAsync,
                    // WebSocket/SSE não enviam cabeçalho Authorization: o SignalR manda o token na query string.
                    OnMessageReceived = ctx =>
                    {
                        var token = ctx.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                            ctx.Token = token;
                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Politicas.Aprovado, p => p
                .RequireAuthenticatedUser()
                .RequireClaim(ClaimsRotaVan.StatusCadastro, nameof(StatusCadastro.APROVADO)))
            .AddPolicy(Politicas.Administrador, p => p
                .RequireAuthenticatedUser()
                .RequireRole(Perfis.Administrador)
                .RequireClaim(ClaimsRotaVan.StatusCadastro, nameof(StatusCadastro.APROVADO)))
            .AddPolicy(Politicas.ResponsavelAprovado, p => p
                .RequireAuthenticatedUser()
                .RequireRole(Perfis.Responsavel)
                .RequireClaim(ClaimsRotaVan.StatusCadastro, nameof(StatusCadastro.APROVADO)))
            .AddPolicy(Politicas.MotoristaAprovado, p => p
                .RequireAuthenticatedUser()
                .RequireRole(Perfis.Motorista)
                .RequireClaim(ClaimsRotaVan.StatusCadastro, nameof(StatusCadastro.APROVADO)));
    }

    /// <summary>
    /// Confere no banco, a cada requisição, que a sessão do token não foi revogada (logout, troca de senha,
    /// reuso de refresh) e que a conta continua apta. O status atual vira a claim rv_status.
    /// </summary>
    private static async Task ValidarSessaoAsync(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        if (!long.TryParse(principal.FindFirstValue(ClaimsRotaVan.Sub), out var usuarioId) ||
            !long.TryParse(principal.FindFirstValue(ClaimsRotaVan.SessaoId), out var sessaoId))
        {
            context.Fail("Token sem identificação de sessão.");
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var agora = context.HttpContext.RequestServices.GetRequiredService<IRelogio>().AgoraUtc;

        var status = await (
                from s in db.SessoesAutenticacao.AsNoTracking()
                join u in db.Usuarios.AsNoTracking() on s.UsuarioId equals u.Id
                where s.Id == sessaoId && s.UsuarioId == usuarioId && s.RevogadoEm == null && s.ExpiraEm > agora
                select (StatusCadastro?)u.StatusCadastro)
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (status is null or StatusCadastro.BLOQUEADO or StatusCadastro.DESATIVADO)
        {
            context.Fail("Sessão revogada ou conta indisponível.");
            return;
        }

        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(ClaimsRotaVan.StatusCadastro, status.Value.ToString()));
    }

    /// <summary>Proteção contra força bruta nos endpoints de autenticação: janela fixa por IP.</summary>
    private static void AddRotaVanRateLimit(this IServiceCollection services)
    {
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = Endurecimento.LimiteGlobal();
            o.AddPolicy(PoliticasRateLimit.Auth, http =>
            {
                var config = http.RequestServices.GetRequiredService<IConfiguration>();
                var limite = config.GetValue("RateLimiting:AuthPermitLimit", 10);
                var janela = TimeSpan.FromSeconds(config.GetValue("RateLimiting:AuthWindowSeconds", 60));
                return RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limite, Window = janela, QueueLimit = 0 });
            });
        });
    }
}
