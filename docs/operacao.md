# Operação — MoveVan

Roteiro de implantação e operação no VPS (spec 12; adendo 26.3/26.4). **Os artefatos de container
(`src/Api/Dockerfile`, `frontend/admin-angular/Dockerfile`, `deploy/docker-compose.yml`, `deploy/nginx/`) foram
escritos, mas ainda não foram construídos nem executados** — o ambiente de desenvolvimento não tem Docker.
Valide tudo em homologação antes de produção.

## 1. Preparar o VPS (Ubuntu LTS)

- Usuário sem root com sudo; `PermitRootLogin no` e `PasswordAuthentication no` no SSH (só chave).
- Firewall: `ufw default deny incoming; ufw allow 22/tcp; ufw allow 80/tcp; ufw allow 443/tcp; ufw enable`.
  A porta 1433 do SQL Server **nunca** é aberta (o compose não a publica).
- Atualizações automáticas de segurança: `unattended-upgrades`.
- Docker Engine + plugin compose (repositório oficial da Docker); `fail2ban` para SSH.
- Relógio em UTC com NTP (o backend grava tudo em UTC).

## 2. Primeira implantação

```bash
git clone <repositório> /opt/movevan && cd /opt/movevan/deploy
cp .env.example .env && chmod 600 .env        # preencher segredos fortes
mkdir -p secrets backups certbot-www
echo '{}' > secrets/firebase.json              # substituir pela conta de serviço se PUSH_PROVEDOR=Firebase
# DOMINIO no .env alimenta o Nginx (nginx/movevan.conf.template) e o AllowedHosts da API
```

1. Certificado TLS (uma vez): `certbot certonly --standalone -d <domínio>` com o Nginx parado; depois a renovação
   usa `--webroot -w deploy/certbot-www` (cron do certbot + `docker compose exec web nginx -s reload`).
2. `docker compose build && docker compose up -d sqlserver migrador` — cria o banco e aplica as migrations.
3. Usuário da aplicação com privilégio mínimo (nega alteração/exclusão de auditoria e DDL):
   `docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$SQL_SA_PASSWORD" -v BANCO=MoveVan SENHA_APP="$SQL_APP_PASSWORD" < sql/usuario-aplicacao.sql`
4. `docker compose up -d` — sobe API e Nginx.
5. Administrador inicial (senha digitada no terminal, nunca em arquivo):
   `docker compose run --rm -e MOVEVAN_ADMIN_NOME=... -e MOVEVAN_ADMIN_EMAIL=... -e MOVEVAN_ADMIN_CPF=... migrador dotnet MoveVan.Api.dll provisionar-admin`
6. Publicar os textos finais de Termos de Uso e Política de Privacidade (após revisão jurídica) em `DocumentoLegal`.

## 3. Deploy de nova versão

```bash
cd /opt/movevan && git pull
.\deploy\scripts\verificar.ps1      # antes, na máquina de desenvolvimento
cd deploy && VERSAO=$(git rev-parse --short HEAD) docker compose build
VERSAO=$(git rev-parse --short HEAD) docker compose up -d   # migrador roda antes da API
```

Migrations são sempre aditivas no MVP; se uma for destrutiva, faça backup manual antes (seção 4).
Rollback: `VERSAO=<anterior> docker compose up -d api web` (a migração não é desfeita automaticamente).

## 4. Backup e restauração (RPO 24 h — **[confirmar]** RPO/RTO com o negócio)

- Diário, 03:30 UTC: `deploy/scripts/backup.sh` (cron do root). Faz `BACKUP DATABASE` com CHECKSUM, verifica,
  compacta, criptografa com AES-256 (senha em `BACKUP_SENHA_ARQUIVO`, `chmod 400`), envia com `rclone` para fora
  do VPS e apaga cópias remotas com mais de `BACKUP_RETENCAO_DIAS`.
- **Guarde a senha do backup fora do VPS** (cofre de senhas). Sem ela os backups são irrecuperáveis.
- Teste de restauração **mensal**: `deploy/scripts/restaurar.sh <arquivo>` restaura em `MoveVan_RestoreTest`
  e mostra contagens; depois `DROP DATABASE`. Registre data e resultado.
- O mesmo procedimento foi validado localmente com `deploy/scripts/teste-restauracao.ps1` (SQL Server Express no
  Windows): backup, restauração, contagem igual nas 21 tabelas e permissões do usuário da aplicação.
- Recuperação da produção: `docker compose stop api`, `restaurar.sh <arquivo> MoveVan`, `docker compose start api`.

## 5. Monitoramento

| O quê | Como |
|---|---|
| API no ar | `GET /health/live` (só rede interna) e `docker compose ps`; monitor externo pode chamar `GET /api/v1/legal/documentos-vigentes` |
| Banco acessível | `GET /health/ready` |
| Métricas e traces | OpenTelemetry/OTLP: preencher `OTEL_EXPORTER_OTLP_ENDPOINT` (e `OTEL_EXPORTER_OTLP_HEADERS`, se o backend exigir) |
| Logs | JSON no stdout (`docker compose logs api`), com `CorrelationId`; sem senhas, tokens ou mensagens com nomes de crianças |
| Filas | Painel → Painel: eventos e notificações pendentes/com falha (`GET /admin/monitoramento`) |

Métricas de negócio (meter `MoveVan`): `movevan.gps.pontos{resultado}`, `movevan.eta.calculos{resultado}`,
`movevan.alertas_chegada{limiar}`, `movevan.notificacoes.entregas{resultado}`, `movevan.outbox.falhas{definitiva}`,
`movevan.limpeza_gps.execucoes{resultado}`, `movevan.limpeza_gps.excluidas`, `movevan.signalr.conexoes`.
Alertas sugeridos: `outbox.falhas{definitiva=true} > 0`; `limpeza_gps.execucoes{resultado=falha}`; taxa de
`gps.pontos` descartados > 20%; `eta.calculos{resultado=indisponivel}` alto com GPS ativo (cota/chave do Google);
5xx > 1%; disco > 80%.

## 6. Incidentes (resumo — **[confirmar]** política completa e SLO)

1. Registrar início, impacto e `CorrelationId` dos erros.
2. Vazamento suspeito de segredo: trocar `JWT_SIGNING_KEY` (derruba todas as sessões), senhas do SQL, chaves
   Google/Firebase; revisar auditoria (`/admin/auditoria`) e logs.
3. Incidente com dados pessoais: avaliar comunicação à ANPD e aos titulares (LGPD art. 48) com o jurídico.

## 7. Endurecimento já implementado na API

- IP real atrás do Nginx (`X-Forwarded-*` só da rede do Docker) — base do rate limit e do IP dos aceites legais.
- Rate limit: login/recuperação 10/min por IP; global 300/min por usuário (ou IP) — mais `limit_req` no Nginx.
- Corpo máximo de 1 MB; cabeçalhos `nosniff`, `DENY`, `no-referrer`, CSP da API e `Cache-Control: no-store`.
- HSTS e CSP do painel no Nginx; sem cabeçalho `Server`.
- Health checks, logs JSON, métricas e traces opcionais.
