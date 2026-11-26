using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.BuildingBlocks.Observability;

public sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string Header = "X-Correlation-Id";

    [GeneratedRegex("^[A-Za-z0-9-]{1,64}$")]
    private static partial Regex FormatoValido();

    public async Task InvokeAsync(HttpContext context)
    {
        var recebido = context.Request.Headers[Header].ToString();
        var correlationId = FormatoValido().IsMatch(recebido) ? recebido : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        // OnStarting: o UseExceptionHandler limpa os headers antes de escrever o erro.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = correlationId;
            return Task.CompletedTask;
        });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
        {
            await next(context);
        }
    }
}

/// <summary>Converte exceções em ProblemDetails (RFC 9457) com correlation ID.</summary>
public sealed class ProblemDetailsExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ProblemDetailsExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails problem;

        switch (exception)
        {
            case ValidacaoException validacao:
                problem = new ValidationProblemDetails(validacao.Erros.ToDictionary(e => e.Key, e => e.Value))
                {
                    Status = validacao.StatusCode,
                    Title = validacao.Title,
                    Detail = validacao.Message
                };
                break;
            case AppException app:
                problem = new ProblemDetails { Status = app.StatusCode, Title = app.Title, Detail = app.Message };
                break;
            default:
                logger.LogError(exception, "Erro não tratado.");
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Erro inesperado",
                    Detail = "Ocorreu um erro inesperado. Informe o correlationId ao suporte."
                };
                break;
        }

        context.Response.StatusCode = problem.Status!.Value;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
            Exception = exception
        });
    }
}
