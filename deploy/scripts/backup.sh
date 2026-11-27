#!/usr/bin/env bash
# Backup diário do MoveVan (spec 12: "backup diário criptografado fora do VPS; retenção definida").
# Agendar no VPS (root): 30 3 * * * /opt/movevan/deploy/scripts/backup.sh >> /var/log/movevan-backup.log 2>&1
#
# 1. BACKUP DATABASE dentro do container (com CHECKSUM; Express não suporta COMPRESSION).
# 2. Compacta e criptografa com AES-256 (openssl, senha em arquivo só-leitura do root).
# 3. Envia para fora do VPS com rclone e apaga cópias remotas mais antigas que a retenção.
set -euo pipefail
cd "$(dirname "$0")/.."
set -a; source .env; set +a

: "${BACKUP_SENHA_ARQUIVO:?}" "${BACKUP_DESTINO_RCLONE:?}" "${BACKUP_RETENCAO_DIAS:=30}"
data=$(date -u +%Y%m%dT%H%M%SZ)
nome="movevan-${data}.bak"

echo "[$(date -u +%FT%TZ)] iniciando backup ${nome}"
docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "${SQL_SA_PASSWORD}" -b -Q \
  "BACKUP DATABASE [MoveVan] TO DISK = N'/var/opt/mssql/backup/${nome}' WITH CHECKSUM, INIT, NAME = N'${nome}'; \
   RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/${nome}' WITH CHECKSUM;"

gzip -9 "backups/${nome}"
openssl enc -aes-256-cbc -pbkdf2 -iter 200000 -salt -pass "file:${BACKUP_SENHA_ARQUIVO}" \
  -in "backups/${nome}.gz" -out "backups/${nome}.gz.enc"
rm -f "backups/${nome}.gz"
sha256sum "backups/${nome}.gz.enc" > "backups/${nome}.gz.enc.sha256"

rclone copy "backups/${nome}.gz.enc" "${BACKUP_DESTINO_RCLONE}/"
rclone copy "backups/${nome}.gz.enc.sha256" "${BACKUP_DESTINO_RCLONE}/"
rclone delete --min-age "${BACKUP_RETENCAO_DIAS}d" "${BACKUP_DESTINO_RCLONE}/"

# Mantém só as 3 cópias locais mais recentes (a cópia de verdade é a remota).
ls -1t backups/movevan-*.gz.enc* 2>/dev/null | tail -n +7 | xargs -r rm -f
echo "[$(date -u +%FT%TZ)] backup concluído e enviado: ${nome}.gz.enc"
