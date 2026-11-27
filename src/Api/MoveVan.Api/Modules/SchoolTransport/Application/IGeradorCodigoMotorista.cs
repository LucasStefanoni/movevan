namespace MoveVan.Api.Modules.SchoolTransport.Application;

/// <summary>RF-04 / RN-09: código aleatório de 4 dígitos, único e nunca reutilizado.</summary>
public interface IGeradorCodigoMotorista
{
    Task<string> GerarAsync(long motoristaId, CancellationToken ct);
}
