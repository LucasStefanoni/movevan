#!/usr/bin/env bash
# Restaura um backup do MoveVan (teste periódico ou recuperação de desastre).
#   ./restaurar.sh movevan-20261126T033000Z.bak.gz.enc [BancoDestino]
# Padrão: restaura em MoveVan_RestoreTest, SEM tocar no banco de produção. Para recuperar a produção,
# pare a API (docker compose stop api) e passe "MoveVan" como destino.
set -euo pipefail
cd "$(dirname "$0")/.."
set -a; source .env; set +a

arquivo="${1:?informe o arquivo .bak.gz.enc}"
destino="${2:-MoveVan_RestoreTest}"
bak="${arquivo%.gz.enc}"

[ -f "backups/${arquivo}" ] || rclone copy "${BACKUP_DESTINO_RCLONE}/${arquivo}" backups/
[ -f "backups/${arquivo}.sha256" ] || rclone copy "${BACKUP_DESTINO_RCLONE}/${arquivo}.sha256" backups/ || true
[ -f "backups/${arquivo}.sha256" ] && sha256sum -c "backups/${arquivo}.sha256"

openssl enc -d -aes-256-cbc -pbkdf2 -iter 200000 -pass "file:${BACKUP_SENHA_ARQUIVO}" \
  -in "backups/${arquivo}" | gunzip > "backups/${bak}"

# Nomes lógicos "MoveVan"/"MoveVan_log" são os criados pela migração no banco MoveVan.
docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "${SQL_SA_PASSWORD}" -b -Q "
  RESTORE DATABASE [${destino}] FROM DISK = N'/var/opt/mssql/backup/${bak}'
    WITH MOVE N'MoveVan' TO N'/var/opt/mssql/data/${destino}.mdf',
         MOVE N'MoveVan_log' TO N'/var/opt/mssql/data/${destino}_log.ldf',
         REPLACE, CHECKSUM, RECOVERY;
  SELECT 'Usuario' AS tabela, COUNT(*) AS linhas FROM [${destino}].dbo.Usuario
  UNION ALL SELECT 'Auditoria', COUNT(*) FROM [${destino}].dbo.Auditoria
  UNION ALL SELECT 'Migrations', COUNT(*) FROM [${destino}].dbo.__EFMigrationsHistory;"

rm -f "backups/${bak}"
echo "Restaurado em ${destino}. Confira as contagens acima e, num teste, remova o banco depois: DROP DATABASE [${destino}]."
