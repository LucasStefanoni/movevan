# Registro de decisões — RotaVan

Decisões tomadas durante a implementação que não estavam fechadas na especificação, ou que
divergem do script SQL de referência. Itens marcados **[confirmar]** precisam de validação do
dono do produto.

## 2026-11-26 — Fase 0 + Fase 1 (Identidade)

### Stack e organização
- .NET 9 (SDK instalado na máquina), EF Core 9, SQL Server 2025 Express local para desenvolvimento.
- Uma API (`src/Api/RotaVan.Api`) com módulos em pastas `Modules/<Modulo>/{Domain,Application,Infrastructure,Presentation}`,
  conforme seção 7 da especificação. `BuildingBlocks` é um projeto separado.
- Um único `AppDbContext`: permite gravar operação + auditoria + outbox na mesma transação (adendo 21/22).
- Os serviços de `Application` usam o `AppDbContext` diretamente, sem camada de repositórios. O adendo
  (seção 20) sugere repositórios; o EF Core já atua como repositório/unidade de trabalho e a camada extra
  não traria isolamento real. Testes de arquitetura garantem que `Domain` não depende de EF/ASP.NET e que
  controllers não acessam o banco. **[confirmar]**
- Schema por migrations EF Core. Procedures e triggers entram como SQL dentro da migration
  (`Infrastructure/Persistence/Migrations/Sql`).

### Divergências entre o script SQL de referência e a especificação
| Tema | Script v1 | Especificação | Decisão |
|---|---|---|---|
| Status do usuário | PENDENTE, APROVADO, REJEITADO, BLOQUEADO, DESATIVADO | "BLOQUEADO/INATIVO" | Usar os 5 status do script. |
| Código do motorista | Só em `CodigoMotoristaHistorico` | Coluna `Motorista.CodigoMotorista` | Seguir o script (fonte única, PK impede reuso). |
| Veículo | Modelo, Placa, Ano | Modelo, Placa, Cor, Tipo | Fica para a Fase 2. **[confirmar]** (adendo 26.1) |
| Decisão de cadastro | Só `AprovadoPorUsuarioId` | "registro de operador/data da decisão" | Adicionado `RejeitadoPorUsuarioId` (adendo 26.2 pede separar aprovação e rejeição). |

### Mudanças em `usp_GerarCodigoMotorista`
- Exige transação aberta pelo chamador (erro 51000 se não houver) — aprovação e reserva do código são atômicas.
- Retorna o código por parâmetro `OUTPUT`.
- Após 50 tentativas aleatórias, sorteia entre os códigos livres; só falha (51005) com a faixa 0001–9999 esgotada.
- O procedimento operacional para esgotamento da faixa continua pendente (adendo 26.1). **[confirmar]**

### Problemas encontrados no script de referência (para as próximas fases)
- `usp_IniciarCompartilhamento`: `@Resource = CONCAT(...)` dentro de `EXEC` não é T-SQL válido
  (parâmetros de `EXEC` aceitam só variáveis/constantes). Corrigir ao implementar a Fase 4.
- `usp_LimparLocalizacoesAntigas`: fixa 7 dias; deve ler `GPS_RETENTION_DAYS` (adendo 24) e o worker deve
  repetir a chamada enquanto apagar 5000 linhas.
- `usp_RegistrarLocalizacaoMotorista`: não valida ordem temporal nem precisão (spec 5.4, item 4).
- Procedures de início/encerramento recebem `@MotoristaId` e chamam `BEGIN TRANSACTION` próprio; ao integrar
  com auditoria/outbox, seguir o mesmo padrão adotado aqui (transação do chamador).

### Autenticação e sessão
- Access token JWT (HS256) com `sub`, `role`, `sid` (sessão) e `jti`; validade lida de `ACCESS_TOKEN_MINUTES`.
- A cada requisição autenticada o servidor confere no banco que a sessão (`sid`) não foi revogada e lê o
  status atual do cadastro. Logout, troca de senha e reuso de refresh token têm efeito imediato.
- Login é permitido para PENDENTE e REJEITADO, para o app exibir o status (`GET /me`). Funcionalidades
  protegidas exigem a política `Aprovado`. BLOQUEADO e DESATIVADO não autenticam.
- Refresh token: 32 bytes aleatórios, só o SHA-256 é gravado, rotação a cada uso. Reapresentar um token já
  rotacionado (inclusive dois refreshes simultâneos com o mesmo token) revoga todas as sessões do usuário e
  gera auditoria `REUSO_REFRESH_TOKEN_DETECTADO`.
- Senha: PBKDF2 (HMAC-SHA512, 100 mil iterações) do ASP.NET Core Identity.
- Política de senha: 8 a 128 caracteres, com letras e números. **[confirmar]**
- Rate limit nos endpoints `/auth`: 10 requisições/minuto por IP (configurável em `RateLimiting`).

### Recuperação de senha
- Código de uso único (base64url) enviado por e-mail, válido por `PASSWORD_RESET_MINUTES`; emitir um novo
  invalida os anteriores; a redefinição revoga todas as sessões.
- Provedor de e-mail ainda não definido (adendo 26.3): em Development as mensagens vão para
  `src/Api/RotaVan.Api/App_Data/emails`; fora de Development nada é enviado e um erro é registrado em log.

### Cadastro e aceite legal
- Campos do cadastro (adendo 26.1 ainda aberto): tipo, nome, e-mail, CPF, senha. Telefone não incluído. **[confirmar]**
- O cadastro exige aceitar todos os documentos legais ativos (`GET /api/v1/legal/documentos-vigentes`).
  Em Development são publicados documentos de RASCUNHO; os textos reais dependem de revisão jurídica.
- `AceiteDocumento.PassageiroId` será adicionado na Fase 2, junto com a tabela `Passageiro`.
- `PATCH /me` altera só o nome; troca de e-mail/CPF precisa de fluxo de verificação ainda não definido.

### Administração
- Administrador inicial: comando `provisionar-admin` (variáveis `ROTAVAN_ADMIN_*`; senha pode ser digitada no
  console). Só cria se não existir nenhum administrador.
- Aprovação/rejeição só a partir de PENDENTE; concorrência controlada por `RowVersion` (o segundo recebe 409).
- Auditoria: trigger `TR_Auditoria_Imutavel` bloqueia UPDATE/DELETE. Em produção, também negar essas
  permissões ao usuário de banco da aplicação.
- Outbox: eventos `CadastroAprovado`/`CadastroRejeitado` gravados na mesma transação. O processador em
  segundo plano (FCM/SignalR, retry, idempotência) é da Fase 6.
- Bloqueio, desativação e reativação de contas ainda não implementados: regras pendentes (spec seção 17). **[confirmar]**
- MFA de administrador (recomendado na seção 9) ainda não implementado.
