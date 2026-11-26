/*
    Plataforma de Transporte Escolar
    Módulo: Motorista
    Banco: Microsoft SQL Server
    Versão: 1.0

    Escopo deste script:
      - Usuário (estrutura mínima compartilhada de identidade)
      - Motorista
      - Veículo (modelo, placa e ano)
      - Histórico permanente de códigos de motorista (4 dígitos)
      - Sessões de compartilhamento GPS
      - Histórico de localizações
      - Procedures para gerar código, iniciar/parar compartilhamento e limpar GPS

    IMPORTANTE:
      1. Execute em um banco de desenvolvimento vazio.
      2. Este script é um primeiro bloco físico, ainda precisa ser executado e testado
         na versão exata do SQL Server escolhida.
      3. A API também deve validar autorização, propriedade e regras de negócio.
      4. Todos os horários são armazenados em UTC.
      5. O administrador inicial deve ser provisionado por mecanismo seguro de deploy;
         nunca coloque senha ou credencial fixa neste script.
*/

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =========================================================
   1. USUARIO
   Tabela compartilhada pelos perfis RESPONSAVEL e MOTORISTA.
   ADMINISTRADOR é usado pelo painel administrativo.
   ========================================================= */

CREATE TABLE dbo.Usuario
(
    Id BIGINT IDENTITY(1,1) NOT NULL,
    NomeCompleto NVARCHAR(150) NOT NULL,
    Email NVARCHAR(254) NOT NULL,
    EmailNormalizado NVARCHAR(254) NOT NULL,
    CPF CHAR(11) NOT NULL,
    SenhaHash NVARCHAR(500) NOT NULL,
    TipoUsuario VARCHAR(20) NOT NULL,
    StatusCadastro VARCHAR(20) NOT NULL
        CONSTRAINT DF_Usuario_StatusCadastro DEFAULT ('PENDENTE'),
    DataCadastro DATETIME2(0) NOT NULL
        CONSTRAINT DF_Usuario_DataCadastro DEFAULT (SYSUTCDATETIME()),
    DataAprovacao DATETIME2(0) NULL,
    AprovadoPorUsuarioId BIGINT NULL,
    DataRejeicao DATETIME2(0) NULL,
    MotivoReprovacao NVARCHAR(500) NULL,
    DataUltimaAlteracaoSenha DATETIME2(0) NULL,

    CONSTRAINT PK_Usuario PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_Usuario_AprovadoPor
        FOREIGN KEY (AprovadoPorUsuarioId) REFERENCES dbo.Usuario(Id),
    CONSTRAINT CK_Usuario_Tipo
        CHECK (TipoUsuario IN ('RESPONSAVEL', 'MOTORISTA', 'ADMINISTRADOR')),
    CONSTRAINT CK_Usuario_Status
        CHECK (StatusCadastro IN
            ('PENDENTE', 'APROVADO', 'REJEITADO', 'BLOQUEADO', 'DESATIVADO')),
    CONSTRAINT CK_Usuario_CPF
        CHECK (CPF NOT LIKE '%[^0-9]%')
);
GO

CREATE UNIQUE INDEX UX_Usuario_EmailNormalizado
    ON dbo.Usuario(EmailNormalizado);
GO

CREATE UNIQUE INDEX UX_Usuario_CPF
    ON dbo.Usuario(CPF);
GO

CREATE INDEX IX_Usuario_Status_Tipo
    ON dbo.Usuario(StatusCadastro, TipoUsuario);
GO

/* =========================================================
   2. MOTORISTA
   Um registro de motorista para cada usuário MOTORISTA.
   ========================================================= */

CREATE TABLE dbo.Motorista
(
    Id BIGINT IDENTITY(1,1) NOT NULL,
    UsuarioId BIGINT NOT NULL,
    DataLiberacao DATETIME2(0) NULL,

    CONSTRAINT PK_Motorista PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_Motorista_Usuario
        FOREIGN KEY (UsuarioId) REFERENCES dbo.Usuario(Id),
    CONSTRAINT UQ_Motorista_Usuario UNIQUE (UsuarioId)
);
GO

/* =========================================================
   3. VEICULO
   No MVP: um veículo por motorista.
   Placa armazenada normalizada: 7 caracteres, sem hífen/espaço.
   ========================================================= */

CREATE TABLE dbo.Veiculo
(
    Id BIGINT IDENTITY(1,1) NOT NULL,
    MotoristaId BIGINT NOT NULL,
    Modelo NVARCHAR(100) NOT NULL,
    Placa VARCHAR(7) NOT NULL,
    Ano SMALLINT NOT NULL,
    DataCadastro DATETIME2(0) NOT NULL
        CONSTRAINT DF_Veiculo_DataCadastro DEFAULT (SYSUTCDATETIME()),
    DataAtualizacao DATETIME2(0) NULL,

    CONSTRAINT PK_Veiculo PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_Veiculo_Motorista
        FOREIGN KEY (MotoristaId) REFERENCES dbo.Motorista(Id),
    CONSTRAINT UQ_Veiculo_Motorista UNIQUE (MotoristaId),
    CONSTRAINT CK_Veiculo_Placa
        CHECK (
            LEN(Placa) = 7
            AND Placa NOT LIKE '%[^A-Z0-9]%'
        ),
    CONSTRAINT CK_Veiculo_Ano
        CHECK (Ano BETWEEN 1980 AND 2100)
);
GO

CREATE UNIQUE INDEX UX_Veiculo_Placa
    ON dbo.Veiculo(Placa);
GO

/* =========================================================
   4. CODIGO MOTORISTA
   Código de 0001 a 9999. A PK impede reutilização histórica.
   Cada motorista recebe um único código no MVP.
   ========================================================= */

CREATE TABLE dbo.CodigoMotoristaHistorico
(
    Codigo CHAR(4) NOT NULL,
    MotoristaId BIGINT NOT NULL,
    ReservadoEm DATETIME2(0) NOT NULL
        CONSTRAINT DF_CodigoMotorista_ReservadoEm DEFAULT (SYSUTCDATETIME()),

    CONSTRAINT PK_CodigoMotoristaHistorico PRIMARY KEY CLUSTERED (Codigo),
    CONSTRAINT FK_CodigoMotorista_Motorista
        FOREIGN KEY (MotoristaId) REFERENCES dbo.Motorista(Id),
    CONSTRAINT UQ_CodigoMotorista_Motorista UNIQUE (MotoristaId),
    CONSTRAINT CK_CodigoMotorista_Formato
        CHECK (
            Codigo NOT LIKE '%[^0-9]%'
            AND Codigo <> '0000'
        )
);
GO

/* =========================================================
   5. SESSAO COMPARTILHAMENTO
   No máximo uma sessão ativa por motorista.
   ========================================================= */

CREATE TABLE dbo.SessaoCompartilhamento
(
    Id BIGINT IDENTITY(1,1) NOT NULL,
    MotoristaId BIGINT NOT NULL,
    DataInicio DATETIME2(0) NOT NULL
        CONSTRAINT DF_SessaoCompartilhamento_DataInicio DEFAULT (SYSUTCDATETIME()),
    DataFim DATETIME2(0) NULL,
    Status VARCHAR(20) NOT NULL
        CONSTRAINT DF_SessaoCompartilhamento_Status DEFAULT ('ATIVA'),

    CONSTRAINT PK_SessaoCompartilhamento PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_SessaoCompartilhamento_Motorista
        FOREIGN KEY (MotoristaId) REFERENCES dbo.Motorista(Id),
    CONSTRAINT CK_SessaoCompartilhamento_Status
        CHECK (Status IN ('ATIVA', 'ENCERRADA')),
    CONSTRAINT CK_SessaoCompartilhamento_Datas
        CHECK (
            (Status = 'ATIVA' AND DataFim IS NULL)
            OR
            (Status = 'ENCERRADA' AND DataFim IS NOT NULL)
        )
);
GO

CREATE UNIQUE INDEX UX_SessaoCompartilhamento_Motorista_Ativa
    ON dbo.SessaoCompartilhamento(MotoristaId)
    WHERE Status = 'ATIVA' AND DataFim IS NULL;
GO

CREATE INDEX IX_SessaoCompartilhamento_Motorista_Inicio
    ON dbo.SessaoCompartilhamento(MotoristaId, DataInicio DESC);
GO

/* =========================================================
   6. LOCALIZACAO MOTORISTA
   Histórico retido por 7 dias.
   ========================================================= */

CREATE TABLE dbo.LocalizacaoMotorista
(
    Id BIGINT IDENTITY(1,1) NOT NULL,
    SessaoCompartilhamentoId BIGINT NOT NULL,
    Latitude DECIMAL(10,7) NOT NULL,
    Longitude DECIMAL(10,7) NOT NULL,
    PrecisaoMetros DECIMAL(8,2) NULL,
    DataRegistro DATETIME2(0) NOT NULL
        CONSTRAINT DF_LocalizacaoMotorista_DataRegistro DEFAULT (SYSUTCDATETIME()),

    CONSTRAINT PK_LocalizacaoMotorista PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_LocalizacaoMotorista_Sessao
        FOREIGN KEY (SessaoCompartilhamentoId)
        REFERENCES dbo.SessaoCompartilhamento(Id),
    CONSTRAINT CK_Localizacao_Latitude
        CHECK (Latitude BETWEEN -90 AND 90),
    CONSTRAINT CK_Localizacao_Longitude
        CHECK (Longitude BETWEEN -180 AND 180),
    CONSTRAINT CK_Localizacao_Precisao
        CHECK (PrecisaoMetros IS NULL OR PrecisaoMetros >= 0)
);
GO

CREATE INDEX IX_LocalizacaoMotorista_Sessao_Data
    ON dbo.LocalizacaoMotorista(SessaoCompartilhamentoId, DataRegistro DESC)
    INCLUDE (Latitude, Longitude, PrecisaoMetros);
GO

CREATE INDEX IX_LocalizacaoMotorista_DataRegistro
    ON dbo.LocalizacaoMotorista(DataRegistro);
GO

/* =========================================================
   7. GERAR CODIGO DE MOTORISTA
   - Só permite geração para usuário MOTORISTA aprovado.
   - Serializa a geração para evitar colisões concorrentes.
   - Não reutiliza códigos já registrados.
   - 0000 é reservado; faixa disponível: 0001 a 9999.
   ========================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_GerarCodigoMotorista
    @MotoristaId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Codigo CHAR(4);
    DECLARE @Tentativa INT = 0;
    DECLARE @Numero INT;
    DECLARE @StatusUsuario VARCHAR(20);
    DECLARE @TipoUsuario VARCHAR(20);
    DECLARE @LockResult INT;

    BEGIN TRY
        BEGIN TRANSACTION;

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

        IF EXISTS (
            SELECT 1
            FROM dbo.CodigoMotoristaHistorico
            WHERE MotoristaId = @MotoristaId
        )
            THROW 51004, 'Este motorista já possui código registrado.', 1;

        WHILE @Tentativa < 200
        BEGIN
            SET @Tentativa += 1;

            SET @Numero =
                (CONVERT(INT, CRYPT_GEN_RANDOM(4)) & 2147483647) % 9999 + 1;

            SET @Codigo = RIGHT('0000' + CONVERT(VARCHAR(4), @Numero), 4);

            IF NOT EXISTS (
                SELECT 1
                FROM dbo.CodigoMotoristaHistorico
                WHERE Codigo = @Codigo
            )
                BREAK;

            SET @Codigo = NULL;
        END;

        IF @Codigo IS NULL
            THROW 51005, 'Não foi possível encontrar código disponível. Verifique a disponibilidade da faixa.', 1;

        INSERT INTO dbo.CodigoMotoristaHistorico (Codigo, MotoristaId)
        VALUES (@Codigo, @MotoristaId);

        UPDATE dbo.Motorista
        SET DataLiberacao = SYSUTCDATETIME()
        WHERE Id = @MotoristaId;

        COMMIT TRANSACTION;

        SELECT @Codigo AS CodigoMotorista;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

/* =========================================================
   8. INICIAR COMPARTILHAMENTO
   A autorização do usuário autenticado deve ser garantida
   pela API; a procedure recebe MotoristaId já autorizado.
   ========================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_IniciarCompartilhamento
    @MotoristaId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @StatusUsuario VARCHAR(20);
    DECLARE @TipoUsuario VARCHAR(20);
    DECLARE @LockResult INT;
    DECLARE @SessaoId BIGINT;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXEC @LockResult = sys.sp_getapplock
            @Resource = CONCAT('CompartilhamentoMotorista:', @MotoristaId),
            @LockMode = 'Exclusive',
            @LockOwner = 'Transaction',
            @LockTimeout = 10000;

        IF @LockResult < 0
            THROW 51010, 'Não foi possível obter bloqueio para iniciar compartilhamento.', 1;

        SELECT
            @StatusUsuario = U.StatusCadastro,
            @TipoUsuario = U.TipoUsuario
        FROM dbo.Motorista M
        INNER JOIN dbo.Usuario U ON U.Id = M.UsuarioId
        WHERE M.Id = @MotoristaId;

        IF @TipoUsuario IS NULL
            THROW 51011, 'Motorista não encontrado.', 1;

        IF @TipoUsuario <> 'MOTORISTA' OR @StatusUsuario <> 'APROVADO'
            THROW 51012, 'Motorista não está aprovado e ativo.', 1;

        IF NOT EXISTS (
            SELECT 1
            FROM dbo.CodigoMotoristaHistorico
            WHERE MotoristaId = @MotoristaId
        )
            THROW 51013, 'Motorista ainda não possui código liberado.', 1;

        IF EXISTS (
            SELECT 1
            FROM dbo.SessaoCompartilhamento
            WHERE MotoristaId = @MotoristaId
              AND Status = 'ATIVA'
              AND DataFim IS NULL
        )
            THROW 51014, 'Já existe compartilhamento ativo para este motorista.', 1;

        INSERT INTO dbo.SessaoCompartilhamento (MotoristaId)
        VALUES (@MotoristaId);

        SET @SessaoId = SCOPE_IDENTITY();

        COMMIT TRANSACTION;

        SELECT @SessaoId AS SessaoCompartilhamentoId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

/* =========================================================
   9. ENCERRAR COMPARTILHAMENTO
   Encerra somente a sessão GPS do motorista.
   Não encerra sessões individuais de acompanhamento.
   ========================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_EncerrarCompartilhamento
    @MotoristaId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    UPDATE dbo.SessaoCompartilhamento
    SET
        Status = 'ENCERRADA',
        DataFim = SYSUTCDATETIME()
    WHERE MotoristaId = @MotoristaId
      AND Status = 'ATIVA'
      AND DataFim IS NULL;

    SELECT @@ROWCOUNT AS QuantidadeSessoesEncerradas;
END;
GO

/* =========================================================
   10. REGISTRAR POSICAO GPS
   A API deve validar que o motorista autenticado é dono da
   sessão. A procedure rejeita sessões encerradas.
   ========================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_RegistrarLocalizacaoMotorista
    @SessaoCompartilhamentoId BIGINT,
    @Latitude DECIMAL(10,7),
    @Longitude DECIMAL(10,7),
    @PrecisaoMetros DECIMAL(8,2) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
        FROM dbo.SessaoCompartilhamento
        WHERE Id = @SessaoCompartilhamentoId
          AND Status = 'ATIVA'
          AND DataFim IS NULL
    )
        THROW 51020, 'Sessão de compartilhamento inexistente ou encerrada.', 1;

    INSERT INTO dbo.LocalizacaoMotorista
    (
        SessaoCompartilhamentoId,
        Latitude,
        Longitude,
        PrecisaoMetros
    )
    VALUES
    (
        @SessaoCompartilhamentoId,
        @Latitude,
        @Longitude,
        @PrecisaoMetros
    );

    SELECT SCOPE_IDENTITY() AS LocalizacaoId;
END;
GO

/* =========================================================
   11. LIMPEZA DE GPS COM MAIS DE 7 DIAS
   Agendar diariamente por Worker/cron ou mecanismo externo.
   SQL Server Express não possui SQL Server Agent.
   ========================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_LimparLocalizacoesAntigas
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Limite DATETIME2(0) =
        DATEADD(DAY, -7, SYSUTCDATETIME());

    DELETE TOP (5000)
    FROM dbo.LocalizacaoMotorista
    WHERE DataRegistro < @Limite;

    SELECT @@ROWCOUNT AS RegistrosExcluidos;
END;
GO

/*
    NOTAS DE IMPLEMENTAÇÃO PARA A API:

    - Criar Usuario com TipoUsuario='MOTORISTA' e StatusCadastro='PENDENTE'.
    - Criar Motorista na mesma transação do cadastro do usuário.
    - Na aprovação administrativa, atualizar Usuario para APROVADO,
      registrar DataAprovacao e AprovadoPorUsuarioId e chamar
      dbo.usp_GerarCodigoMotorista na mesma transação lógica de aprovação.
    - Se aprovação e geração de código forem feitas em transações separadas,
      implementar compensação/retry e impedir que o motorista use o sistema
      antes de possuir código.
    - Placa deve ser normalizada na API: maiúscula, sem espaços e sem hífen.
    - Modelo, placa e ano são os campos obrigatórios do veículo no MVP.
    - O limite de 20 passageiros é regra de vínculo e não deve ser aplicado
      como capacidade física do veículo.
    - A API deve autenticar o usuário e conferir a propriedade do MotoristaId
      antes de chamar procedures de compartilhamento/localização.
    - O GPS deve ser recebido aproximadamente a cada 10 segundos.
    - ETA e notificações ficam em módulos próprios e não são criados aqui.
    - A retenção de 7 dias aplica-se apenas ao histórico GPS deste módulo.
*/
