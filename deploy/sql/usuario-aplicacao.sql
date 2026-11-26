/*
  Login da aplicação com privilégio mínimo (rodar uma vez, como sa, depois da primeira migração).
  - Lê/grava dados e executa procedures, mas não altera schema (DDL fica com o container de migração).
  - Não consegue alterar nem apagar auditoria: além da trigger TR_Auditoria_Imutavel, as permissões são negadas
    (adendo 21: auditoria preservada contra operações comuns da aplicação).

  sqlcmd -S localhost -U sa -C -v BANCO=RotaVan SENHA_APP="..." -i usuario-aplicacao.sql
*/
USE master;
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'rotavan_app')
    CREATE LOGIN rotavan_app WITH PASSWORD = '$(SENHA_APP)', CHECK_POLICY = ON;
ELSE
    ALTER LOGIN rotavan_app WITH PASSWORD = '$(SENHA_APP)';
GO

USE [$(BANCO)];
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'rotavan_app')
    CREATE USER rotavan_app FOR LOGIN rotavan_app;
GO

ALTER ROLE db_datareader ADD MEMBER rotavan_app;
ALTER ROLE db_datawriter ADD MEMBER rotavan_app;
GRANT EXECUTE ON SCHEMA::dbo TO rotavan_app;
-- sp_getapplock (protocolo de bloqueio) é público; nada extra a conceder.

DENY UPDATE, DELETE ON dbo.Auditoria TO rotavan_app;
DENY ALTER ON SCHEMA::dbo TO rotavan_app;
DENY DELETE ON dbo.__EFMigrationsHistory TO rotavan_app;
GO
