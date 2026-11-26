using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Infrastructure.Persistence;

/// <summary>
/// Protocolo de bloqueio (adendo 26.2). Bloqueios exclusivos via sp_getapplock, presos à transação atual.
/// Para evitar deadlock, toda operação adquire na ordem: <b>Passageiro</b> → <b>Motorista</b>.
/// O recurso é montado em C# (o script v1 usava CONCAT dentro de EXEC, que não é T-SQL válido).
/// </summary>
public static class TravaAplicacao
{
    public static Task PassageiroAsync(AppDbContext db, long passageiroId, CancellationToken ct) =>
        AdquirirAsync(db, $"rotavan:passageiro:{passageiroId}", ct);

    public static Task MotoristaAsync(AppDbContext db, long motoristaId, CancellationToken ct) =>
        AdquirirAsync(db, $"rotavan:motorista:{motoristaId}", ct);

    private static async Task AdquirirAsync(AppDbContext db, string recurso, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Bloqueio de aplicação exige transação aberta.");

        var resultado = new SqlParameter("@Resultado", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            """
            DECLARE @r INT;
            EXEC @r = sys.sp_getapplock @Resource = @Recurso, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 10000;
            SET @Resultado = @r;
            """,
            [new SqlParameter("@Recurso", SqlDbType.NVarChar, 255) { Value = recurso }, resultado], ct);

        if ((int)resultado.Value < 0)
            throw new ConflitoException("Operação concorrente em andamento. Tente novamente em instantes.");
    }
}
