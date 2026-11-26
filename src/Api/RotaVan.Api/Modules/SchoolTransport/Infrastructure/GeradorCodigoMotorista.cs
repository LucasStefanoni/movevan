using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.SchoolTransport.Application;

namespace RotaVan.Api.Modules.SchoolTransport.Infrastructure;

/// <summary>
/// Chama dbo.usp_GerarCodigoMotorista. A procedure exige transação aberta pelo chamador,
/// para que aprovação do usuário e reserva do código sejam atômicas.
/// </summary>
internal sealed class GeradorCodigoMotorista(AppDbContext db) : IGeradorCodigoMotorista
{
    public async Task<string> GerarAsync(long motoristaId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A geração de código exige transação aberta pelo chamador.");

        var codigo = new SqlParameter("@Codigo", SqlDbType.Char, 4) { Direction = ParameterDirection.Output };
        var motorista = new SqlParameter("@MotoristaId", SqlDbType.BigInt) { Value = motoristaId };

        try
        {
            await db.Database.ExecuteSqlRawAsync(
                "EXEC dbo.usp_GerarCodigoMotorista @MotoristaId = @MotoristaId, @Codigo = @Codigo OUTPUT",
                [motorista, codigo], ct);
        }
        catch (SqlException ex) when (ex.Number is 51003 or 51004 or 51005)
        {
            // 51003: motorista não aprovado; 51004: já possui código; 51005: faixa 0001–9999 esgotada.
            throw new BuildingBlocks.Common.ConflitoException(ex.Message);
        }

        return (string)codigo.Value;
    }
}
