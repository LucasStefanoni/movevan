using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Infrastructure.Web;
using MoveVan.BuildingBlocks.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMoveVan(builder.Configuration, builder.Environment);

var app = builder.Build();

// Comandos de implantação (rodam e saem, sem subir o servidor HTTP).
if (args.Contains("provisionar-admin"))
    return await app.ProvisionarAdminAsync();
if (args.Contains("migrar"))
    return await app.MigrarBancoAsync();

// Atrás do Nginx: IP e esquema reais vêm de X-Forwarded-* (só de redes confiáveis).
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMoveVanCabecalhosSeguranca();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    await app.PrepararDesenvolvimentoAsync();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseCors(Endurecimento.PoliticaCors);
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapMoveVanHealth();
app.MapControllers();
app.MapHub<MoveVan.Api.Modules.Location.Presentation.RastreamentoHub>(
    MoveVan.Api.Modules.Location.Presentation.RastreamentoHub.Rota);

await app.RunAsync();
return 0;

public partial class Program;
