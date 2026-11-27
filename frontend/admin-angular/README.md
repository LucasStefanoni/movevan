# Painel administrativo (Angular)

Angular 21 (standalone, signals, zoneless) + Angular Material 21. Exclusivo para o perfil ADMINISTRADOR.

## Telas

| Rota | Função |
|---|---|
| `/painel` | Totais das filas e monitoramento da outbox/notificações |
| `/cadastros` | Fila de cadastros pendentes (ordem de chegada) |
| `/usuarios`, `/usuarios/:id` | Todas as contas, com busca e filtros; detalhe com aprovar, rejeitar, bloquear, desativar, reativar e histórico |
| `/vinculos`, `/vinculos/:id` | Fila de solicitações; detalhe com ponto de embarque, ocupação do motorista, troca, aprovar/rejeitar/encerrar e histórico |
| `/parametros` | Parâmetros do sistema (motivo obrigatório; validação no servidor) |
| `/auditoria` | Consulta da auditoria com filtros |

Toda ação que remove acesso ou dados pede confirmação; rejeição, encerramento, bloqueio, desativação,
reativação e alteração de parâmetros exigem motivo (mínimo 5 caracteres). Datas são exibidas no fuso
America/Sao_Paulo.

## Rodando

Com a API em `http://localhost:5053` (ver README da raiz):

```powershell
npm install
```

```powershell
npm start
```

Abra `http://localhost:4200`. O `proxy.conf.json` encaminha `/api` e `/hubs` para a API, então não há CORS
em desenvolvimento. Em produção, o Nginx deve servir o painel e fazer proxy de `/api` no mesmo domínio.

Para ter dados e um administrador locais, rode `deploy/scripts/dev-dados-exemplo.ps1` (com a API no ar). As
credenciais geradas ficam em `src/Api/MoveVan.Api/App_Data/admin-dev.txt`, fora do git.

## Testes

```powershell
npx ng test --watch=false
```

Vitest + jsdom: formatação, mensagens de erro (ProblemDetails) e sessão (login, renovação única em 401
concorrentes, expiração, restauração da sessão).

## Sessão

- Access token (15 min) só em memória.
- Refresh token em `sessionStorage`: sobrevive a recarregar a página e some ao fechar a aba.
- Num 401 o interceptor renova uma vez (chamadas simultâneas compartilham a renovação) e repete a chamada;
  se a renovação falhar, volta ao login.
- Login de quem não é ADMINISTRADOR é recusado e a sessão criada é encerrada no servidor.
