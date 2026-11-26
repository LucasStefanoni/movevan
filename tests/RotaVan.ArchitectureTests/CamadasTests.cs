using NetArchTest.Rules;
using RotaVan.Api.Infrastructure.Persistence;

namespace RotaVan.ArchitectureTests;

public class CamadasTests
{
    private static readonly System.Reflection.Assembly Api = typeof(AppDbContext).Assembly;

    [Fact]
    public void Domain_nao_depende_de_EF_Core_nem_ASP_NET()
    {
        var resultado = Types.InAssembly(Api)
            .That().ResideInNamespaceMatching(@"RotaVan\.Api\.Modules\.\w+\.Domain")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                "RotaVan.Api.Infrastructure")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    public void Controllers_nao_acessam_o_banco_diretamente()
    {
        var resultado = Types.InAssembly(Api)
            .That().ResideInNamespaceMatching(@"RotaVan\.Api\.Modules\.\w+\.Presentation")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "RotaVan.Api.Infrastructure.Persistence")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    public void Application_nao_depende_de_Presentation()
    {
        var resultado = Types.InAssembly(Api)
            .That().ResideInNamespaceMatching(@"RotaVan\.Api\.Modules\.\w+\.Application")
            .ShouldNot().HaveDependencyOnAny("RotaVan.Api.Modules.Identity.Presentation",
                "RotaVan.Api.Modules.Administration.Presentation", "RotaVan.Api.Modules.Legal.Presentation")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    private static string Falhas(TestResult resultado) =>
        "Tipos fora da regra: " + string.Join(", ", resultado.FailingTypeNames ?? []);
}
