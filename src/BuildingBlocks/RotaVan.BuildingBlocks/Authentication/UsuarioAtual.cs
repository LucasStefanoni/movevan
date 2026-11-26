using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.BuildingBlocks.Authentication;

public static class Perfis
{
    public const string Responsavel = "RESPONSAVEL";
    public const string Motorista = "MOTORISTA";
    public const string Administrador = "ADMINISTRADOR";
}

public static class ClaimsRotaVan
{
    public const string Sub = "sub";
    public const string Role = "role";
    public const string SessaoId = "sid";
    /// <summary>Status do cadastro, lido do banco a cada requisição (não vem do token).</summary>
    public const string StatusCadastro = "rv_status";
}

public static class Politicas
{
    /// <summary>Usuário com cadastro APROVADO (RN-01).</summary>
    public const string Aprovado = "Aprovado";
    public const string Administrador = "Administrador";
    public const string ResponsavelAprovado = "ResponsavelAprovado";
    public const string MotoristaAprovado = "MotoristaAprovado";
}

/// <summary>Identidade do usuário autenticado, sempre derivada do JWT validado.</summary>
public interface IUsuarioAtual
{
    long Id { get; }
    string Perfil { get; }
    long SessaoId { get; }
}

public sealed class UsuarioAtualHttp(IHttpContextAccessor accessor) : IUsuarioAtual
{
    private ClaimsPrincipal Principal =>
        accessor.HttpContext?.User ?? throw new NaoAutenticadoException("Usuário não autenticado.");

    public long Id => LerLong(ClaimsRotaVan.Sub);
    public string Perfil => Principal.FindFirstValue(ClaimsRotaVan.Role)
                            ?? throw new NaoAutenticadoException("Usuário não autenticado.");
    public long SessaoId => LerLong(ClaimsRotaVan.SessaoId);

    private long LerLong(string claim) =>
        long.TryParse(Principal.FindFirstValue(claim), out var valor)
            ? valor
            : throw new NaoAutenticadoException("Usuário não autenticado.");
}
