#!/usr/bin/env bash
# Cria o administrador inicial no servidor (docs/operacao.md seção 2, passo 5).
# Pede nome, e-mail e CPF no terminal; a senha é pedida pela própria API, sem eco.
# Uso, a partir do computador de desenvolvimento:  ssh -t movevan /opt/movevan/deploy/scripts/provisionar-admin.sh
set -euo pipefail
cd "$(dirname "$0")/.."

read -rp "Nome do administrador: " NOME
read -rp "E-mail: " EMAIL
read -rp "CPF (só números): " CPF

docker compose run --rm \
  -e MOVEVAN_ADMIN_NOME="$NOME" \
  -e MOVEVAN_ADMIN_EMAIL="$EMAIL" \
  -e MOVEVAN_ADMIN_CPF="$CPF" \
  migrador dotnet MoveVan.Api.dll provisionar-admin
