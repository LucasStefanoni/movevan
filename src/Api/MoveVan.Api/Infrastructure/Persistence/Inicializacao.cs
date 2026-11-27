using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Infrastructure.Persistence;

public static class Inicializacao
{
    /// <summary>
    /// Somente desenvolvimento: aplica migrations e publica documentos legais de RASCUNHO, para o
    /// cadastro funcionar localmente. Textos reais dependem de revisão jurídica (adendo 26.3).
    /// </summary>
    public static async Task PrepararDesenvolvimentoAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Desenvolvimento:MigrarEPopularBanco", false)) return;

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        if (!await db.DocumentosLegais.AnyAsync(d => d.Ativo))
        {
            var agora = DateTime.UtcNow;
            db.DocumentosLegais.AddRange(
                new DocumentoLegal(TipoDocumentoLegal.TERMOS_USO, "0.1-rascunho",
                    "RASCUNHO PARA DESENVOLVIMENTO — pendente de revisão jurídica.", agora),
                new DocumentoLegal(TipoDocumentoLegal.POLITICA_PRIVACIDADE, "0.1-rascunho",
                    "RASCUNHO PARA DESENVOLVIMENTO — pendente de revisão jurídica.", agora));
            await db.SaveChangesAsync();
        }
    }

    /// <summary>
    /// Comando de implantação: <c>dotnet MoveVan.Api.dll provisionar-admin</c>.
    /// Lê MOVEVAN_ADMIN_NOME, MOVEVAN_ADMIN_EMAIL, MOVEVAN_ADMIN_CPF e MOVEVAN_ADMIN_SENHA do ambiente;
    /// se a senha não estiver no ambiente, pede no console sem ecoar.
    /// </summary>
    public static async Task<int> ProvisionarAdminAsync(this WebApplication app)
    {
        string Ler(string variavel) => Environment.GetEnvironmentVariable(variavel)?.Trim() ?? "";

        var senha = Environment.GetEnvironmentVariable("MOVEVAN_ADMIN_SENHA");
        if (string.IsNullOrEmpty(senha) && !Console.IsInputRedirected)
        {
            Console.Write("Senha do administrador: ");
            senha = LerSenhaOculta();
        }

        await using var scope = app.Services.CreateAsyncScope();
        var servico = scope.ServiceProvider.GetRequiredService<IProvisionamentoAdmin>();
        try
        {
            var id = await servico.ProvisionarAsync(Ler("MOVEVAN_ADMIN_NOME"), Ler("MOVEVAN_ADMIN_EMAIL"),
                Ler("MOVEVAN_ADMIN_CPF"), senha ?? "", CancellationToken.None);
            Console.WriteLine($"Administrador provisionado. Id={id}");
            return 0;
        }
        catch (ValidacaoException ex)
        {
            foreach (var (campo, erros) in ex.Erros) Console.Error.WriteLine($"{campo}: {string.Join(" ", erros)}");
            return 1;
        }
        catch (AppException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string LerSenhaOculta()
    {
        var senha = new System.Text.StringBuilder();
        while (true)
        {
            var tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Enter) break;
            if (tecla.Key == ConsoleKey.Backspace) { if (senha.Length > 0) senha.Length--; }
            else if (!char.IsControl(tecla.KeyChar)) senha.Append(tecla.KeyChar);
        }
        Console.WriteLine();
        return senha.ToString();
    }
}
