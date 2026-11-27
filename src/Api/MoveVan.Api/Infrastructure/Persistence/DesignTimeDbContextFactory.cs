using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MoveVan.Api.Infrastructure.Persistence;

/// <summary>
/// Usado apenas por <c>dotnet ef</c>. A connection string vem de MOVEVAN_DESIGN_CONNECTION
/// ou aponta para o banco local de desenvolvimento.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("MOVEVAN_DESIGN_CONNECTION")
                         ?? @"Server=.\SQLEXPRESS;Database=MoveVan_Dev;Trusted_Connection=True;TrustServerCertificate=True";
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
    }
}
