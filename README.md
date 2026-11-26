# RotaVan — Plataforma de Acompanhamento de Transporte Escolar

Monorepo do MVP: API ASP.NET Core (monólito modular), painel Angular (admin) e app Flutter
(responsável e motorista).

- Especificação: [`docs/especificacao/`](docs/especificacao/)
- Decisões de implementação: [`docs/decisoes.md`](docs/decisoes.md)
- Regras para quem desenvolve (pessoas e IA): [`AGENTS.md`](AGENTS.md)

## Estado atual

| Fase | Situação |
|---|---|
| 0 — Fundação | Estrutura, solution .NET, testes. CI, Docker, Angular e Flutter ainda não criados. |
| 1 — Identidade | Backend pronto: cadastro (com celular), login, refresh rotativo, logout, recuperação de senha, aceite legal, aprovação/rejeição com código de motorista, reenvio de cadastro rejeitado, bloqueio/desativação/reativação, parâmetros e auditoria. |
| 2 — Cadastros | Backend pronto: passageiros, endereço com ponto de embarque, veículo do motorista. A tela de mapa fica no app Flutter. |
| 3 — Vínculos | Backend pronto: solicitação por código, aprovação/rejeição, troca de motorista, encerramento, capacidade configurável e protocolo de bloqueio testado sob concorrência. |
| 4 — GPS | Backend pronto: sessão de compartilhamento, ingestão em lote com filtro de qualidade, leitura autorizada, SignalR e limpeza diária. Rastreamento em segundo plano fica no app Flutter. |
| 5 — Acompanhamento | Backend pronto: sessão por passageiro com snapshot do destino, estados com GPS, embarque, cancelamento, espera prolongada (resposta) e encerramento pelos demais fluxos. |
| 6 — ETA/Notificações | Backend pronto com simuladores: ETA por rota (matriz por motorista), alertas 10/5/2 idempotentes, espera de 1 h, outbox com retry, push FCM, histórico e monitoramento. Integrações Google/Firebase escritas, a validar com chaves reais. |
| Painel Angular | Pronto: filas de cadastros e vínculos, gestão de contas, parâmetros, auditoria e monitoramento. Ver [`frontend/admin-angular/README.md`](frontend/admin-angular/README.md). |
| App Flutter | Pronto para responsável e motorista: cadastro/login, passageiros com ponto de embarque no mapa, vínculo por código, acompanhamento em tempo real com ETA, GPS do motorista em segundo plano com fila offline, notificações no app e privacidade. Verificado no navegador; build Android/iOS e push FCM pendentes. Ver [`frontend/mobile-flutter/README.md`](frontend/mobile-flutter/README.md). |
| 7 — Hardening | Feito no código: dependências sem vulnerabilidades, cabeçalhos/limites/IP real, health checks, OpenTelemetry, LGPD (exportação e solicitações), testes de segurança, backup/restauração testados localmente. Containers e Nginx escritos, ainda não executados. Ver [`docs/operacao.md`](docs/operacao.md). |
| 8 — Piloto | Não iniciada. |

## Estrutura

```
src/
  Api/RotaVan.Api/
    Modules/
      Identity/        usuários, sessões, JWT, recuperação de senha
      SchoolTransport/ motorista e código de 4 dígitos (passageiros, vínculos… nas próximas fases)
      Administration/  aprovação de cadastros, parâmetros, auditoria
      Legal/           documentos legais versionados e aceites
      Notifications/   outbox
    Infrastructure/    DbContext, migrations, wiring HTTP
  BuildingBlocks/RotaVan.BuildingBlocks/  erros, CPF/e-mail, usuário atual, correlation ID
tests/
  RotaVan.UnitTests/          regras de domínio e validações
  RotaVan.IntegrationTests/   API + SQL Server real (banco temporário por execução)
  RotaVan.ArchitectureTests/  dependências entre camadas
frontend/admin-angular     painel administrativo (Angular 21)
frontend/mobile-flutter    app do responsável e do motorista (Flutter 3.50)
docs/, deploy/
```

## Rodando localmente

Pré-requisitos: .NET SDK 9, SQL Server (Express serve) acessível em `.\SQLEXPRESS` com autenticação do Windows.

```powershell
dotnet tool restore
```

```powershell
dotnet user-secrets set "Jwt:SigningKey" "<chave aleatória com 32+ caracteres>" --project src/Api/RotaVan.Api
```

```powershell
dotnet run --project src/Api/RotaVan.Api --launch-profile http
```

Em Development a API aplica as migrations no banco `RotaVan_Dev` e publica documentos legais de rascunho.
OpenAPI: `http://localhost:5053/openapi/v1.json`.

### Administrador inicial

Nunca por cadastro público nem com credencial versionada:

```powershell
$env:ROTAVAN_ADMIN_NOME="Nome"; $env:ROTAVAN_ADMIN_EMAIL="admin@exemplo.com"; $env:ROTAVAN_ADMIN_CPF="<cpf>"; dotnet run --project src/Api/RotaVan.Api -- provisionar-admin
```

A senha é pedida no console (ou lida de `ROTAVAN_ADMIN_SENHA`).

### Migrations

```powershell
dotnet ef migrations add <Nome> -p src/Api/RotaVan.Api -o Infrastructure/Persistence/Migrations
```

## Testes

Verificação completa (build sem avisos, vulnerabilidades, testes .NET e Angular, build do painel):

```powershell
.\deploy\scripts\verificar.ps1
```

Só os testes do backend:

```powershell
dotnet test
```

Os testes de integração criam e apagam um banco `RotaVan_IT_<guid>` em `.\SQLEXPRESS`
(outro servidor: variável `ROTAVAN_TEST_SQLSERVER`).

## Endpoints da Fase 1 (`/api/v1`)

| Método | Rota | Acesso |
|---|---|---|
| GET | `/legal/documentos-vigentes` | público |
| POST | `/auth/register`, `/auth/login`, `/auth/refresh` | público (rate limit) |
| POST | `/auth/password/forgot`, `/auth/password/reset` | público (rate limit) |
| POST | `/auth/logout` | autenticado |
| GET/PATCH | `/me` | autenticado (inclusive pendente) |
| POST | `/me/reenviar-cadastro` | autenticado com cadastro REJEITADO |
| GET | `/admin/cadastros-pendentes`, `/admin/usuarios/{id}` | ADMINISTRADOR |
| POST | `/admin/usuarios/{id}/aprovar`, `/admin/usuarios/{id}/rejeitar` | ADMINISTRADOR |
| POST | `/admin/usuarios/{id}/bloquear`, `/desativar`, `/reativar` | ADMINISTRADOR |
| GET/PUT | `/admin/parametros` | ADMINISTRADOR |
| GET | `/admin/auditoria` | ADMINISTRADOR |

## Endpoints da Fase 2 (`/api/v1`)

| Método | Rota | Acesso |
|---|---|---|
| GET/POST | `/passageiros` (`?incluirInativos=true`) | RESPONSAVEL aprovado |
| GET/PUT | `/passageiros/{id}` | RESPONSAVEL aprovado, dono |
| PATCH | `/passageiros/{id}/ativar`, `/passageiros/{id}/desativar` | RESPONSAVEL aprovado, dono |
| GET/POST/PUT | `/passageiros/{id}/endereco` | RESPONSAVEL aprovado, dono |
| GET/PUT | `/motorista/veiculo` | MOTORISTA aprovado |

## Endpoints da Fase 3 (`/api/v1`)

| Método | Rota | Acesso |
|---|---|---|
| POST/GET | `/vinculos` | RESPONSAVEL aprovado |
| GET | `/vinculos/{id}`, `/vinculos/passageiro/{passageiroId}` | RESPONSAVEL aprovado, dono |
| PATCH | `/vinculos/{id}/cancelar` | RESPONSAVEL aprovado, dono |
| GET | `/admin/vinculos` (`?status=&motoristaId=&passageiroId=&codigoMotorista=`), `/admin/vinculos/{id}` | ADMINISTRADOR |
| POST | `/admin/vinculos/{id}/aprovar`, `/rejeitar`, `/encerrar` | ADMINISTRADOR |

## Endpoints da Fase 4

| Método | Rota | Acesso |
|---|---|---|
| POST | `/api/v1/motorista/compartilhamentos/iniciar` | MOTORISTA aprovado |
| GET | `/api/v1/motorista/compartilhamentos/atual` | MOTORISTA aprovado |
| POST | `/api/v1/motorista/compartilhamentos/{id}/localizacoes` (lote até 30 pontos) | MOTORISTA aprovado, dono |
| POST | `/api/v1/motorista/compartilhamentos/{id}/encerrar` | MOTORISTA aprovado, dono |
| GET | `/api/v1/passageiros/{id}/localizacao-motorista` | RESPONSAVEL aprovado com acompanhamento aberto |
| SignalR | `/hubs/rastreamento` — eventos `LocationUpdated`, `SharingStarted`, `SharingStopped`, `TrackingStatusChanged` | usuário aprovado |

## Endpoints da Fase 5 (`/api/v1`)

| Método | Rota | Acesso |
|---|---|---|
| POST/GET | `/acompanhamentos` (GET lista as abertas) | RESPONSAVEL aprovado |
| GET | `/acompanhamentos/{id}` | RESPONSAVEL aprovado, dono |
| POST | `/acompanhamentos/{id}/embarque`, `/cancelar`, `/continuar-espera` | RESPONSAVEL aprovado, dono |

## Endpoints da Fase 6 (`/api/v1`)

| Método | Rota | Acesso |
|---|---|---|
| GET | `/notificacoes` (`?somenteNaoLidas=true`) | autenticado (só as próprias) |
| PATCH | `/notificacoes/{id}/lida` | autenticado, dono |
| POST | `/dispositivos`, `/dispositivos/remover` | autenticado |
| GET | `/admin/monitoramento` | ADMINISTRADOR |
| SignalR | eventos `NotificationCreated`, `EtaUpdated` | usuário dono |

### Provedores externos

Em desenvolvimento, ETA e push usam simuladores. Para usar os serviços reais (nunca versione as chaves):

```powershell
dotnet user-secrets set "Eta:Provedor" "GoogleRoutes" --project src/Api/RotaVan.Api
```

```powershell
dotnet user-secrets set "Eta:GoogleRoutes:ApiKey" "<chave>" --project src/Api/RotaVan.Api
```

```powershell
dotnet user-secrets set "Notificacoes:Push:Provedor" "Firebase" --project src/Api/RotaVan.Api
```

```powershell
dotnet user-secrets set "Notificacoes:Firebase:CredenciaisArquivo" "C:\caminho\fora\do\repo\firebase.json" --project src/Api/RotaVan.Api
```

Em produção, o simulador é recusado na inicialização; sem provedor configurado, o ETA fica indisponível e o push desligado.
