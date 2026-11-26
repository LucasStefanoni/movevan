namespace RotaVan.Api.Infrastructure.Persistence.Migrations.Sql;

/// <summary>
/// Objetos SQL da migration Fase1_Identidade. Não editar depois de aplicada:
/// alterações entram em uma nova migration com CREATE OR ALTER.
/// </summary>
internal static class Fase1Sql
{
    /// <summary>
    /// Baseada em docs/especificacao/referencia_modulo_motorista_v1.sql, com as mudanças:
    /// - exige transação aberta pelo chamador (aprovação + código são atômicos, adendo seção 22);
    /// - devolve o código por parâmetro OUTPUT;
    /// - após 50 tentativas aleatórias, sorteia entre os códigos ainda livres, para não falhar
    ///   antes de a faixa 0001–9999 estar realmente esgotada.
    /// </summary>
    public const string ProcedureGerarCodigoMotorista = """
        CREATE OR ALTER PROCEDURE dbo.usp_GerarCodigoMotorista
            @MotoristaId BIGINT,
            @Codigo CHAR(4) OUTPUT
        AS
        BEGIN
            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            IF @@TRANCOUNT = 0
                THROW 51000, 'usp_GerarCodigoMotorista exige transação aberta pelo chamador.', 1;

            DECLARE @Tentativa INT = 0;
            DECLARE @Numero INT;
            DECLARE @Candidato CHAR(4);
            DECLARE @StatusUsuario VARCHAR(20);
            DECLARE @TipoUsuario VARCHAR(20);
            DECLARE @LockResult INT;

            SET @Codigo = NULL;

            EXEC @LockResult = sys.sp_getapplock
                @Resource = 'GeracaoCodigoMotorista',
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 10000;

            IF @LockResult < 0
                THROW 51001, 'Não foi possível obter bloqueio para gerar código.', 1;

            SELECT
                @StatusUsuario = U.StatusCadastro,
                @TipoUsuario = U.TipoUsuario
            FROM dbo.Motorista M
            INNER JOIN dbo.Usuario U ON U.Id = M.UsuarioId
            WHERE M.Id = @MotoristaId;

            IF @TipoUsuario IS NULL
                THROW 51002, 'Motorista não encontrado.', 1;

            IF @TipoUsuario <> 'MOTORISTA' OR @StatusUsuario <> 'APROVADO'
                THROW 51003, 'Somente motorista aprovado pode receber código.', 1;

            IF EXISTS (SELECT 1 FROM dbo.CodigoMotoristaHistorico WHERE MotoristaId = @MotoristaId)
                THROW 51004, 'Este motorista já possui código registrado.', 1;

            WHILE @Tentativa < 50 AND @Codigo IS NULL
            BEGIN
                SET @Tentativa += 1;
                SET @Numero = (CONVERT(INT, CRYPT_GEN_RANDOM(4)) & 2147483647) % 9999 + 1;
                SET @Candidato = RIGHT('0000' + CONVERT(VARCHAR(4), @Numero), 4);

                IF NOT EXISTS (SELECT 1 FROM dbo.CodigoMotoristaHistorico WHERE Codigo = @Candidato)
                    SET @Codigo = @Candidato;
            END;

            IF @Codigo IS NULL
            BEGIN
                ;WITH Faixa AS (
                    SELECT TOP (9999) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS Numero
                    FROM sys.all_objects A CROSS JOIN sys.all_objects B
                )
                SELECT TOP (1) @Codigo = RIGHT('0000' + CONVERT(VARCHAR(4), F.Numero), 4)
                FROM Faixa F
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.CodigoMotoristaHistorico H
                    WHERE H.Codigo = RIGHT('0000' + CONVERT(VARCHAR(4), F.Numero), 4))
                ORDER BY NEWID();
            END;

            IF @Codigo IS NULL
                THROW 51005, 'Faixa de códigos de motorista (0001-9999) esgotada.', 1;

            INSERT INTO dbo.CodigoMotoristaHistorico (Codigo, MotoristaId)
            VALUES (@Codigo, @MotoristaId);

            UPDATE dbo.Motorista
            SET DataLiberacao = SYSUTCDATETIME()
            WHERE Id = @MotoristaId;
        END;
        """;

    /// <summary>Adendo seção 21: auditoria não pode ser apagada nem alterada por operações da aplicação.</summary>
    public const string TriggerAuditoriaImutavel = """
        CREATE OR ALTER TRIGGER dbo.TR_Auditoria_Imutavel
        ON dbo.Auditoria
        INSTEAD OF UPDATE, DELETE
        AS
        BEGIN
            SET NOCOUNT ON;
            THROW 51100, 'Registros de auditoria não podem ser alterados ou excluídos.', 1;
        END;
        """;

    public const string Down = """
        DROP TRIGGER IF EXISTS dbo.TR_Auditoria_Imutavel;
        DROP PROCEDURE IF EXISTS dbo.usp_GerarCodigoMotorista;
        """;
}
