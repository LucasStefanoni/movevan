using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Infrastructure.Web;
using RotaVan.BuildingBlocks.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRotaVan(builder.Configuration, builder.Environment);

var app = builder.Build();

if (args.Contains("provisionar-admin"))
    return await app.ProvisionarAdminAsync();

app.UseMiddleware<CorrelationIdMiddleware>();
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
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapHub<RotaVan.Api.Modules.Location.Presentation.RastreamentoHub>(
    RotaVan.Api.Modules.Location.Presentation.RastreamentoHub.Rota);

await app.RunAsync();
return 0;

public partial class Program;
