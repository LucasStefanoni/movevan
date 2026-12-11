# Registro de decisões — MoveVan

Decisões tomadas durante a implementação que não estavam fechadas na especificação, ou que
divergem do script SQL de referência. Itens marcados **[confirmar]** precisam de validação do
dono do produto; **[aprovado]** já foram validados.

## 2026-12-08 — Exclusão de conta (LGPD art. 18 VI) e retenção pós-exclusão

- Antes, atender uma solicitação de `EXCLUSAO` só mudava o status da solicitação; a exclusão era manual. Agora
  `SolicitacoesTitularAdminService.ConcluirAsync` chama `IExclusaoContaService` **na mesma transação** quando a
  solicitação é atendida. Recusar não altera a conta.
- **Anonimizar, não apagar a linha de `Usuario`**: auditoria (imutável), aceites, vínculos e sessões têm FK para o
  usuário. `Usuario.Anonimizar` troca nome por "Conta excluída", e-mail por `excluido-{id}@movevan.invalid`, CPF por um
  valor de 11 dígitos derivado do Id com **dígito verificador inválido** (único e nunca colide com CPF real), telefone
  por zeros e a senha por hash de valor aleatório; status `DESATIVADO` e `DataExclusao` preenchida (migration
  `Fase8_ExclusaoConta`). E-mail e CPF originais ficam livres para um novo cadastro. Conta excluída **não pode ser
  reativada nem suspensa** (409); conta de administrador não é excluída por este fluxo.
- Responsável: vínculos pendentes cancelados e aprovados encerrados (auditados, com `VinculoEncerrado` na outbox),
  acompanhamentos encerrados, passageiros desativados e anonimizados ("Passageiro removido", nascimento 1900-01-01),
  endereços apagados e snapshot/ponto de destino das sessões de acompanhamento anonimizados.
- Motorista: compartilhamento encerrado (motivo `CONTA_SUSPENSA`, reaproveitado), vínculos encerrados, histórico GPS e
  última posição apagados, veículo apagado. A linha de `Motorista` e o código **ficam** (código nunca é reutilizado).
- Ambos: sessões revogadas, tokens de recuperação, notificações e dispositivos apagados, `Detalhes` das solicitações
  limpo. Notificações geradas depois para a conta excluída são descartadas pelo `TradutorEventos`. Auditoria
  `CONTA_EXCLUIDA_TITULAR` com contagens.
- **Retenção**: aceites (versão, data, IP) e sessões (IP, aparelho) ficam ligados à conta anônima por
  `RETENCAO_CONTA_EXCLUIDA_DIAS` (padrão 1825 = 5 anos, CDC art. 27; mínimo 1825, máximo 3650). Depois disso o
  `RetencaoContasExcluidasWorker` (diário; desligado no migrador e nos testes) apaga IPs/aparelhos e notificações
  remanescentes. Idempotente.
- **Auditoria não é apagada** (regra do projeto). Ela pode conter dados de identificação informados em reenvio de
  cadastro (`PerfilService`). A política de privacidade foi ajustada para dizer que a auditoria é imutável e mantida
  pelo tempo necessário à segurança e defesa de direitos (LGPD art. 16). **[confirmar]** prazo final da auditoria, se
  o produto quiser um.
- Consequência aceita: o motorista é avisado do encerramento com o nome já anonimizado ("Passageiro removido").

## 2026-12-08 — Documentos legais e páginas públicas (Google Play)

- Produção não tinha documentos legais, e sem eles `CriarAceitesAsync` recusa todo cadastro. Faltava como
  publicá-los fora do seed de Development.
- `POST /api/v1/admin/documentos-legais` (só administrador, auditado como `DOCUMENTO_LEGAL_PUBLICADO`): cada
  publicação é uma **nova versão**; a vigente do mesmo tipo sai de vigência na mesma transação. Nada é editado
  nem apagado, porque `AceiteDocumento` aponta para a versão aceita. Versão repetida → 409. `GET` lista o histórico.
  Painel: tela "Documentos legais".
- Texto em formato simples (quebras de linha preservadas, sem HTML), exibido com `pre-wrap`: evita injeção e não
  exige sanitização.
- Páginas públicas sem login no painel: `/privacidade`, `/termos` (versão vigente) e `/excluir-conta`
  (instruções), exigidas pela Google Play.
- Rascunhos técnicos dos textos em `docs/legal/` — **[confirmar]** revisão jurídica antes de publicar em produção.
- Usuários já cadastrados **não** são obrigados a aceitar uma versão nova; só novos cadastros. **[confirmar]**
- A página de exclusão promete exclusão/anonimização ao atender o pedido, mas a execução continua manual
  (ver Fase 7: "Concluir uma exclusão NÃO apaga nem anonimiza dados automaticamente"). **[confirmar]** o
  procedimento antes da publicação na Play.
- Conta Google Play criada como **pessoa física** pelo dono do produto: exige teste fechado (12 testadores,
  14 dias) antes da produção.

## 2026-11-27 — Novo nome: MoveVan

O produto passou a se chamar **MoveVan** (antes RotaVan), por decisão do dono do produto, antes da primeira
publicação. A troca foi completa: textos, solução, projetos, namespaces, pacote Dart, IDs do app
(`br.com.movevan.app` no Android, `br.com.movevan.movevan` no iOS), banco (`MoveVan`, `MoveVan_Dev`), login
`movevan_app`, métricas `movevan.*`, variáveis `MOVEVAN_*` e arquivos de deploy. Consequências:
- Instalações antigas do app em teste são outro aplicativo (ID diferente): desinstalar o RotaVan do aparelho.
- Chaves de armazenamento mudaram (`movevan.refresh`, `movevan.tema`, `movevan.admin.refresh`): sessões
  abertas pedem login de novo.
- A especificação em `docs/especificacao/` não foi alterada (documento de origem).

## 2026-11-26 — Revisão com o dono do produto

| Tema | Decisão | Onde |
|---|---|---|
| Veículo | Modelo, placa, ano e **cor** (sem "tipo"). **[aprovado]** | Fase 2 |
| Telefone | Celular **obrigatório** para responsável e motorista (11 dígitos, DDD + 9). Administrador não tem telefone. **[aprovado]** | Implementado |
| Senha | Mínimo 8 caracteres, com letras e números (mantida). **[aprovado]** | Implementado |
| Repositórios | Sem camada de repositórios; serviços usam o EF Core direto. **[aprovado]** | Implementado |
| Bloqueio/desativação | Os dois têm o mesmo efeito no MVP: revogam todas as sessões e códigos de recuperação, impedem login e **mantêm os vínculos**. Motivo obrigatório e auditoria. A reativação devolve a conta à situação anterior (aprovada, rejeitada ou pendente). Ao implementar as Fases 4/5: suspender motorista deve encerrar o compartilhamento GPS e os acompanhamentos ativos. **[aprovado]** | Implementado |
| Cadastro rejeitado | Pode corrigir nome, CPF e celular e reenviar pela mesma conta (`POST /me/reenviar-cadastro`); volta para PENDENTE. A rejeição anterior fica na auditoria. E-mail não muda. **[aprovado]** | Implementado |
| MFA do administrador | **Fora do MVP.** Compensações: senha forte, rate limit, sessões revogáveis e auditoria. **[aprovado]** | — |

## 2026-11-26 — App Flutter (responsável e motorista)
- Um único app (RESPONSAVEL e MOTORISTA); conta de ADMINISTRADOR é recusada no login do app.
- Flutter 3.50: Material vem do pacote `material_ui` (`package:flutter/material.dart` está obsoleto);
  textos e seletores do Material em pt-BR via `GlobalMaterialLocalizations.delegates` do `material_ui`.
- Configuração por `--dart-define-from-file=config/local.json` (fora do git): `API_BASE_URL` e `MAPS_API_KEY`.
  A chave do Maps no Android vem de `android/local.properties` e no iOS de `ios/Flutter/Local.xcconfig`
  (ambos fora do git). Sem chave, o app mostra as coordenadas em texto (só para desenvolvimento).
- Sessão: refresh token no armazenamento seguro do aparelho (`flutter_secure_storage`); access token só em
  memória. Renovação única para 401 simultâneos; refresh rejeitado leva ao login.
- Mapa validado com chave real (web). A van usa ícone próprio desenhado no app (o Maps web ignora a cor do
  marcador padrão). Ao editar o ponto, lojas/locais do Google ficam ocultos para o toque mover o marcador.
- Ponto de embarque: marcado no mapa (toque/arrastar) ou pela localização atual. A opção de digitar
  coordenadas foi retirada após o teste em aparelho (pedido do produto: confusa para o responsável). Busca de
  endereço (geocoding) fica para depois — exigiria a Geocoding API e custo por requisição.
- Campos de senha (login, cadastro, redefinição) têm o olho para mostrar/ocultar; começam ocultos.
- Modo escuro: botão lua/sol na barra superior (login, cadastro em análise, telas iniciais). Até o usuário
  escolher, segue o tema do sistema; a escolha fica gravada no aparelho (mesmo armazenamento seguro do token,
  sem pacote extra). No escuro o mapa usa estilo noturno.
- Ajuda e suporte: tela "Fale conosco" que abre o WhatsApp do suporte (`wa.me`), acessível do login, da
  situação do cadastro e de "Minha conta", inclusive sem estar logado. O número é configurável no build
  (`--dart-define=SUPORTE_WHATSAPP`); a mensagem inicial é genérica, sem dados do usuário na URL.
- GPS do motorista: explicação antes do pedido de permissão; Android com serviço em primeiro plano e notificação
  fixa; iOS com atualizações em segundo plano. Captura por tempo, no intervalo do servidor
  (`intervaloEnvioSegundos`, 10 s), sem filtro de distância: no teste em aparelho real o filtro de 10 m
  deixava a van parada (semáforo, porta da escola) sem pontos e os responsáveis viam "localização
  indisponível". iOS não tem intervalo de captura: o app guarda no máximo um ponto por intervalo.
  Fila offline de 180 pontos (descarta os mais antigos) em lotes de 30.
  Erro do sensor só vira aviso "Falha no GPS" se não chega posição há mais de 2 intervalos, e o aviso some
  quando o GPS volta (antes, um soluço isolado deixava o aviso vermelho preso na tela durante toda a rota).
  409/403 do servidor encerram o compartilhamento local.
- Se o app reabre com sessão ATIVA no servidor e o GPS local falha (permissão/GPS desligado), a tela oferece
  "Retomar rota" e "Encerrar rota" para a sessão não ficar presa como ATIVA.
- Tempo real por SignalR (reconexão automática) com atualização a cada 15 s como reserva.
- ETA só é exibido quando o servidor o marca como confiável; caso contrário, mostra só o estado (aguardando, localização indisponível).
- Push (FCM) não integrado no app ainda: depende do projeto Firebase (adendo 26). O endpoint de registro de
  dispositivo já existe e o app tem a chamada pronta.
- API: CORS passa a ler origens de `Cors:OrigensPermitidas` (em Development, o app web em `http://localhost:5100`).
  Android em debug permite HTTP só para a API local; release exige HTTPS.
- Script `deploy/scripts/dev-contas-app.ps1` (só desenvolvimento) cria responsável e motorista aprovados e grava
  as credenciais em `App_Data/contas-app-dev.txt` (fora do git).
## 2026-11-26 — Fase 7 (hardening)

### Decisões do dono do produto
- **Sem CI em nuvem por enquanto.** `deploy/scripts/verificar.ps1` roda build (avisos = erro), varredura de
  vulnerabilidades .NET/npm, todos os testes e o build do painel. **[aprovado]**
- **Painel mantém o refresh token em `sessionStorage`.** Mitigação: CSP estrita no Nginx (só scripts do próprio
  domínio). **[aprovado]**
- **Observabilidade via OpenTelemetry/OTLP**, desligada por padrão. **[aprovado]**
- **LGPD básico agora**: exportação self-service e solicitações do titular. **[aprovado]**

### Dependências
- Atualizados ASP.NET/EF de 9.0.11 para 9.0.23: o cliente SignalR 9.0.11 trazia vulnerabilidade **alta**
  (GHSA-334f-vvp4-7g6p). Runtime local é 9.0.18 — atualizar a máquina; a imagem Docker usa o patch mais recente.
- OpenTelemetry fixado na linha **1.20.x**: a 1.21 depende de Microsoft.Extensions 11 (só .NET 10+).

### API
- Forwarded headers só da rede do Docker (`Proxy:RedesConfiaveis`), cabeçalhos de segurança, `no-store`,
  corpo máximo 1 MB (413 em ProblemDetails), limite global por usuário/IP (300/min, configurável).
- `/health/live` e `/health/ready` (SQL Server); bloqueados no Nginx para acesso externo.
- Comando `migrar` (container de migração com login de DDL); a API roda com `movevan_app`, que **não** pode
  alterar/apagar auditoria nem fazer DDL (`deploy/sql/usuario-aplicacao.sql`, validado localmente).
- Logs JSON em produção; o simulador de push não registra mais o texto da mensagem (podia conter nome de criança).

### LGPD (art. 18)
- `GET /me/exportacao`: todos os dados do titular em JSON (perfil, aceites, passageiros e endereços, vínculos,
  acompanhamentos, veículo e histórico GPS do motorista, notificações, aparelhos, sessões, solicitações). Token FCM
  e hashes não são exportados. Nome do motorista só para vínculos que foram aprovados (mesma regra do app). Auditado.
- `POST /me/solicitacoes-titular` (EXCLUSAO, CORRECAO, REVOGACAO_CONSENTIMENTO, INFORMACAO), uma aberta por tipo;
  disponível também a cadastros pendentes. Administradores são notificados; a conclusão (atendida/recusada) exige
  resposta, é auditada e notificada ao titular.
- **Concluir uma exclusão NÃO apaga nem anonimiza dados automaticamente.** O procedimento (o que anonimizar, o que
  reter por obrigação legal, prazos) depende da revisão jurídica. **[confirmar]**
- Painel: tela "Solicitações LGPD".

### Ainda não feito (depende de infraestrutura/terceiros)
- Construir e subir os containers; certificado TLS real; teste de carga (`tests/carga`, k6) em homologação;
  testes em aparelhos reais; revisão jurídica; definição de SLO, RPO/RTO e política de incidentes.

## 2026-11-26 — Painel administrativo (Angular)

- Angular 21 (LTS até mai/2027), standalone, signals e zoneless; Angular Material 21; testes com Vitest.
  O Angular 22 já existia, mas o 21 foi escolhido pela janela de suporte e maturidade.
- **Sessão no navegador:** access token só em memória; refresh token em `sessionStorage` (vale para a aba e
  some ao fechá-la). É exposto a XSS, como qualquer armazenamento acessível por JavaScript; a alternativa mais
  forte é um cookie `httpOnly` + `SameSite=Strict` emitido pela API para o painel, o que exige mudança no backend.
  **[confirmar]** — recomendado tratar na Fase 7 junto com CSP no Nginx.
- Mesmo domínio para painel e API (proxy no dev, Nginx em produção): sem CORS.
- Backend: `GET /admin/usuarios` (busca por nome/e-mail/CPF, filtros de situação e perfil, ordenação) para a
  gestão de contas, e `ordem=ANTIGOS|RECENTES` em `GET /admin/vinculos`.
- Operador da decisão aparece como "usuário #id" (não há listagem de administradores; normalmente é um só).
- O ponto de embarque é mostrado em coordenadas, sem link para mapas externos, para não enviar a localização de
  uma criança a terceiros sem necessidade. Um mapa embutido pode vir depois. **[confirmar]**
- Bundle inicial ~148 kB transferidos (632 kB brutos); orçamento de aviso ajustado para 800 kB.

## 2026-11-26 — Fase 6 (ETA e notificações)

### Provedores externos (simuladores aprovados pelo dono do produto)
| Configuração | Valores | Padrão fora de produção | Padrão em produção |
|---|---|---|---|
| `Eta:Provedor` | `GoogleRoutes`, `Simulador`, `Indisponivel` | `Simulador` | `Indisponivel` |
| `Notificacoes:Push:Provedor` | `Firebase`, `Simulador`, `Desligado` | `Simulador` | `Desligado` |

- **Simulador em produção é recusado na inicialização** (spec 4: ETA nunca por linha reta). Sem provedor em
  produção, o ETA fica indisponível (RN-24) e o push fica desligado — nada é inventado.
- Google Routes: `Eta:GoogleRoutes:ApiKey` (user-secrets / `Eta__GoogleRoutes__ApiKey`). Firebase:
  `Notificacoes:Firebase:CredenciaisArquivo` (JSON da conta de serviço montado fora do repositório).
- A integração com o Google (computeRouteMatrix, TRAFFIC_AWARE, FieldMask mínimo) e com o Firebase (Admin SDK)
  está escrita, mas **não foi validada contra os serviços reais** (sem credenciais). **[validar com as chaves]**

### ETA (RF-13, RN-16, RN-24)
- Destino = coordenadas do snapshot da sessão. Uma chamada de matriz 1×N por motorista (todos os passageiros em
  espera dele), só para sessões ACOMPANHANDO com GPS atualizado e cálculo mais antigo que `ETA_RECALC_SECONDS`.
- GPS parado/desatualizado ou falha do provedor: ETA apagado (null) — nunca se mantém previsão antiga.
- `EtaConfiavel` = sessão aberta + GPS atualizado + ETA calculado há no máximo 3 ciclos.
- "Recalcular antes diante de mudança relevante de rota" (spec 4) **não** foi implementado: o ciclo fixo de 30 s
  atende o MVP e controla custo. **[confirmar]**
- SignalR `EtaUpdated` só para o responsável dono da sessão.

### Alertas 10/5/2 (RF-14)
- `SessaoAcompanhamento.MenorLimiarAlertado` + chave única `ETA:{sessão}:{limiar}`: uma notificação por limiar,
  mesmo com oscilação do ETA, retries ou dois workers.
- Se o ETA pular vários limiares (12 → 4), só o menor atingido (5) é alertado, para não disparar em rajada.
- Alerta de sessão encerrada antes da entrega vira **DESCARTADA** (estado acrescentado aos da spec 5.6): fica no
  histórico, sem push.

### Espera prolongada (RN-21)
- Após `WAIT_CONFIRMATION_MINUTES`, uma pergunta por período de espera (`DataConfirmacaoEsperaSolicitada`).
  Sem resposta, nada é encerrado. `continuar-espera` reinicia o prazo e permite nova pergunta depois.

### Outbox e entrega (adendo 22)
- `ProcessadorOutbox` transforma eventos em notificações por destinatário (chave = chave do evento + usuário),
  resolvendo destinatários no momento do processamento. Retry com backoff exponencial (5 s, 10 s, 20 s...);
  após 5 tentativas o evento vai para `DataFalha` e aparece em `GET /admin/monitoramento`.
- `EntregaNotificacoes` envia SignalR `NotificationCreated` + push para os aparelhos ativos. Token inválido desativa
  o aparelho; falha temporária reagenda (5 tentativas → FALHA). Sem aparelho, a notificação fica no histórico.
- Leitura de pendências com `UPDLOCK, READPAST`: mais de uma instância pode processar sem pegar o mesmo item.
- Workers: `Notificacoes:Worker` (2 s) e `Acompanhamento:Worker` (ETA a cada 5 s, espera a cada 30 s).
- Destinatários por evento: cadastro/conta → o usuário; vínculo solicitado → administradores; vínculo aprovado/
  encerrado → responsável e motorista; rejeitado → responsável; GPS iniciado/parado → responsáveis com sessão
  aberta (RN-18/RN-19); acompanhamento encerrado pelo sistema → responsável.

### Dispositivos
- `POST /dispositivos` registra o token FCM; o mesmo aparelho logado em outra conta passa a pertencer a ela.
- `POST /dispositivos/remover` (não estava no catálogo da spec) para o app chamar no logout, evitando push de
  dados de criança em aparelho deslogado.
- `/notificacoes` é acessível também a cadastros pendentes/rejeitados (recebem a decisão do cadastro).

## 2026-11-26 — Fase 5 (Acompanhamento)

### Sessão de acompanhamento
- Estados da spec 5.6: AGUARDANDO_MOTORISTA, ACOMPANHANDO, ENCERRADO, CANCELADO. "GPS indisponível" é derivado
  (campo `gpsDisponivel` na resposta), não um estado gravado.
- Começa ACOMPANHANDO se o motorista já envia GPS atualizado; senão AGUARDANDO_MOTORISTA (RN-18). Passa a
  ACOMPANHANDO no primeiro ponto válido e recente (spec 5.5 item 5). Com o GPS parado, continua aberta (RN-20).
- RN-11: índice único filtrado — uma sessão aberta por vínculo. RN-15: reiniciar cria nova sessão.
- RN-17 / adendo 23: copia latitude, longitude e um texto do endereço (`DestinoEnderecoSnapshot`) no início.
- Motivos de encerramento: EMBARQUE, CANCELADO_PELO_RESPONSAVEL, VINCULO_ENCERRADO, PASSAGEIRO_DESATIVADO,
  CONTA_SUSPENSA. Fecha os TODOs das Fases 1–3; encerramentos por sistema geram `AcompanhamentoEncerrado` na outbox.
- Campos para a Fase 6 já criados: `EtaAtualMinutos`, `EtaCalculadoEm`, `DataReferenciaEspera`,
  `DataConfirmacaoEsperaSolicitada`. `EtaConfiavel` só é verdadeiro com ETA calculado e GPS atualizado (RN-24).
- RN-21: `POST /acompanhamentos/{id}/continuar-espera` recebe a resposta "continuar"; não estava no catálogo da
  spec, mas a pergunta precisa de um caminho de volta. Sem resposta, nada é encerrado.
- RN-14: a confirmação do cancelamento é feita no app (spec 8); a API não exige um campo de confirmação.
- Ações do responsável sobre a sessão (embarque, cancelar, continuar) bloqueiam o passageiro, seguindo o
  protocolo Passageiro → Motorista. A atualização vinda do GPS é um UPDATE condicional que nunca reabre sessão.

### Autorização de localização (agora definitiva)
- `IAutorizacaoLocalizacao` passou a exigir **sessão de acompanhamento aberta** para o passageiro (spec 10).
  Sem sessão aberta, `GET /passageiros/{id}/localizacao-motorista` retorna 404 e o SignalR não envia nada.
- A posição do motorista também vem embutida em `GET /acompanhamentos/{id}` enquanto a sessão está aberta.
- SignalR ganhou o evento `TrackingStatusChanged` (AGUARDANDO → ACOMPANHANDO), enviado só ao responsável dono.

### Suspensões **[confirmar]**
- Motorista bloqueado/desativado: GPS encerrado, mas as esperas dos responsáveis **continuam abertas** e mostram GPS
  indisponível (RN-20); o responsável pode cancelar, e a pergunta de 1 h (RN-21) vale normalmente.
- Responsável bloqueado/desativado: as sessões dele são encerradas (`CONTA_SUSPENSA`).

## 2026-11-26 — Fase 4 (GPS e tempo real)

### Sessão de compartilhamento
- Estados do script SQL (ATIVA/ENCERRADA); índice único filtrado garante uma ATIVA por motorista (RN-10).
- `POST /motorista/compartilhamentos/iniciar` é **idempotente**: com sessão ativa, devolve a mesma (200) —
  permite retomar o compartilhamento após o app reiniciar (adendo 25.4). Nova sessão = 201.
- Encerrar só para o GPS (RN-13/RN-20); a última posição fica disponível como desatualizada (RN-19).
- Motorista bloqueado/desativado tem o compartilhamento encerrado (`CONTA_SUSPENSA`) — fecha a pendência da Fase 1.
- Não é exigido veículo cadastrado para compartilhar (a spec não exige). **[confirmar]**

### Ingestão de pontos
- Envio em **lote de até 30 pontos** (o app manda o que acumulou sem conexão). Cada ponto recebe
  aceito/descartado com motivo; formato inválido rejeita o lote inteiro (400).
- Filtro (spec 5.4 item 4, função pura `FiltroGps`): precisão acima de `GPS_MAX_ACCURACY_METERS`, captura
  futura (> 30 s), anterior ao início da sessão, fora de ordem/duplicada, velocidade acima de
  `GPS_MAX_SPEED_KMH` (só quando o intervalo para o ponto anterior é ≤ 2 min).
- Novos parâmetros (spec 17, limites de GPS): precisão 100 m, velocidade 150 km/h, posição desatualizada após
  60 s. **[confirmar]** no piloto.
- `DataCaptura` (aparelho) e `DataRegistro` (servidor) são gravadas com milissegundos; a retenção usa
  `DataRegistro`, como na spec.
- A sessão guarda a última posição aceita para leitura rápida, sem varrer o histórico.

### Quem vê a localização
- Regra única em `IAutorizacaoLocalizacao`: responsável **aprovado**, com vínculo **APROVADO** para passageiro
  **ativo**. Vale para a leitura REST e para o SignalR.
- **Atualizado na Fase 5:** a regra passou a exigir sessão de acompanhamento aberta.
- `GET /passageiros/{id}/localizacao-motorista` (não estava no catálogo da spec) dá o estado inicial ao app:
  compartilhando, desatualizada, última posição. RN-24: `desatualizada = true` quando o GPS está parado ou sem
  posição nova dentro de `GPS_STALE_SECONDS`.

### SignalR
- Hub `/hubs/rastreamento`, autenticado (cadastro aprovado). Token por query string só no caminho `/hubs`.
- **Sem grupos escolhidos pelo cliente:** a cada evento o servidor calcula os responsáveis autorizados e envia a
  cada um (`Clients.User(sub)`) apenas os IDs dos próprios passageiros. Vínculo encerrado para de receber na hora.
- Eventos: `LocationUpdated`, `SharingStarted`, `SharingStopped`. Entrega é best-effort: falha no envio não
  desfaz a gravação. Outbox recebe `CompartilhamentoIniciado/Encerrado` para as notificações da Fase 6.

### Retenção (RF-16 / RN-22)
- `LimpezaGpsWorker` roda na subida e a cada 24 h (`Location:LimpezaGps`), apaga em lotes de 5.000 com base em
  `GPS_RETENTION_DAYS` e também apaga a última posição guardada na sessão. Loga quantidade e duração.
- Com mais de uma instância da API, o job rodaria em cada uma (é seguro, só repetido). Para o MVP há uma instância.

### Fora do backend (Flutter)
- Permissões de localização, serviço em segundo plano, tela bloqueada, consumo de bateria e intervalo adaptativo
  (adendo 25.4) dependem do app e de testes em aparelhos reais.

## 2026-11-26 — Fase 3 (Vínculos)

### Decisões aprovadas pelo dono do produto
- **Desativar passageiro** cancela a solicitação pendente e encerra o vínculo ativo (libera a vaga), com
  auditoria. Reativar o passageiro exige nova solicitação. **[aprovado]**
- **Ponto de embarque obrigatório** para solicitar vínculo (e revalidado na aprovação). **[aprovado]**
- **Privacidade do motorista:** o responsável só vê nome, celular e veículo do motorista com vínculo APROVADO.
  Código inexistente e motorista indisponível (pendente/bloqueado) recebem a mesma resposta 404. **[aprovado]**

### Estados e campos
- Estados: PENDENTE, APROVADO, REJEITADO, **CANCELADO**, ENCERRADO. CANCELADO (desistência do responsável)
  foi acrescentado à spec 5.6 para não misturar com rejeição administrativa (adendo 26.2).
- Campos de decisão separados: aprovação (data/administrador), rejeição (data/administrador/motivo),
  cancelamento (data), encerramento (data/ator/motivo) e `VinculoSubstituidoId` na troca.
- Índices únicos filtrados: um APROVADO por passageiro (RN-04) e um PENDENTE por passageiro (adendo 19.3).
- Rotas seguem o adendo 2.0 (`PATCH /vinculos/{id}/cancelar`, `/admin/vinculos?status=`), que substitui os
  nomes da spec 1.0 (`cancelar-solicitacao`, `vinculos-pendentes`).

### Regras
- Solicitação: passageiro do responsável do JWT, ativo e com ponto de embarque; motorista aprovado; sem outra
  pendente; não pode ser o motorista do vínculo atual; checagem antecipada de capacidade.
- Aprovação revalida tudo sob bloqueio: status ainda PENDENTE, passageiro do mesmo responsável, ativo e com
  endereço, responsável e motorista APROVADOS, capacidade (`MAX_PASSAGEIROS_POR_MOTORISTA`).
- Troca (RN-07): o vínculo atual continua ativo até a aprovação; na aprovação, encerra o anterior e aprova o
  novo na mesma transação. Rejeição não altera o vínculo atual.
- Encerramento só pelo administrador (com motivo) ou pela desativação do passageiro.
- Auditoria: aprovação, troca, rejeição, encerramento e cancelamento por desativação. Outbox: solicitado,
  aprovado, rejeitado, encerrado.
- Pendente para a Fase 5: encerrar sessões de acompanhamento quando o vínculo é encerrado (TODOs no código).

### Protocolo de bloqueio (adendo 26.2)
- `sp_getapplock` exclusivo, preso à transação, sempre na ordem **Passageiro → Motorista**
  (`Infrastructure/Persistence/TravaAplicacao.cs`). Solicitação e desativação bloqueiam o passageiro; aprovação
  bloqueia passageiro e motorista; cancelamento usa `RowVersion` (quem grava primeiro vence).
- Cobertos por testes: última vaga disputada por dois administradores, duas solicitações simultâneas,
  cancelamento durante aprovação, desativação durante aprovação e rollback no meio de uma troca.

## 2026-11-26 — Fase 2 (Cadastros)

### Passageiros
- Acesso só pelo responsável **aprovado** dono do registro. Passageiro de outro responsável retorna **404**
  (não revela que existe). O filtro por responsável está centralizado em `PassageirosDoResponsavel`.
- Data de nascimento obrigatória; o passageiro deve ser **menor de 18 anos** na data do cadastro/alteração
  (spec: "passageiros menores"), calculado no fuso America/Sao_Paulo. **[confirmar]** — alunos que completam 18
  durante o ano letivo continuam cadastrados, mas não podem ter os dados editados.
- Desativar tira o passageiro da listagem padrão (`?incluirInativos=true` mostra todos). Passageiro inativo
  não pode ser editado nem ter endereço alterado até ser reativado (409).
- Efeito da desativação sobre vínculos: ver Fase 3 (cancela pendente e encerra ativo).
- Não há auditoria para alterações do próprio responsável; a seção 21 do adendo exige auditoria para operações
  administrativas e críticas, e estas não estão na lista.

### Endereço e ponto de embarque
- Um endereço por passageiro: `POST` cria (409 se já existe), `PUT` altera (404 se não existe). Também pode
  vir junto no `POST /passageiros`.
- **Latitude/longitude obrigatórias** (o marcador do mapa); (0,0) é recusado como "não definido".
  Coordenadas arredondadas para 7 casas (`decimal(10,7)`).
- CEP com 8 dígitos, UF entre as 27 siglas, país só `BR` no MVP (CPF/CEP/UF são brasileiros). **[confirmar]**
- Geocodificação e busca de endereço ficam no app Flutter (Google Maps); a API só valida e grava.
- Alterar o endereço não afeta sessões de acompanhamento já abertas (RN-17, snapshot na Fase 5).

### Veículo
- Modelo, placa, ano e cor (decisão aprovada). Só motorista **aprovado** cadastra/edita (critério de aceite 18).
- `PUT /motorista/veiculo` cria (201) ou atualiza (200). Placa normalizada (ABC1234 ou Mercosul ABC1D23),
  única entre motoristas (409). Ano entre 1980 e o ano seguinte ao atual.

### Legal
- `AceiteDocumento.PassageiroId` (nullable) criado. Nenhum fluxo o preenche ainda: depende da revisão jurídica
  sobre consentimento para dados de crianças (adendo 26.3).

## 2026-11-26 — Fase 0 + Fase 1 (Identidade)

### Stack e organização
- .NET 9 (SDK instalado na máquina), EF Core 9, SQL Server 2025 Express local para desenvolvimento.
- Uma API (`src/Api/MoveVan.Api`) com módulos em pastas `Modules/<Modulo>/{Domain,Application,Infrastructure,Presentation}`,
  conforme seção 7 da especificação. `BuildingBlocks` é um projeto separado.
- Um único `AppDbContext`: permite gravar operação + auditoria + outbox na mesma transação (adendo 21/22).
- Os serviços de `Application` usam o `AppDbContext` diretamente, sem camada de repositórios. O adendo
  (seção 20) sugere repositórios; o EF Core já atua como repositório/unidade de trabalho e a camada extra
  não traria isolamento real. Testes de arquitetura garantem que `Domain` não depende de EF/ASP.NET e que
  controllers não acessam o banco. **[aprovado]**
- Schema por migrations EF Core. Procedures e triggers entram como SQL dentro da migration
  (`Infrastructure/Persistence/Migrations/Sql`).

### Divergências entre o script SQL de referência e a especificação
| Tema | Script v1 | Especificação | Decisão |
|---|---|---|---|
| Status do usuário | PENDENTE, APROVADO, REJEITADO, BLOQUEADO, DESATIVADO | "BLOQUEADO/INATIVO" | Usar os 5 status do script. |
| Código do motorista | Só em `CodigoMotoristaHistorico` | Coluna `Motorista.CodigoMotorista` | Seguir o script (fonte única, PK impede reuso). |
| Veículo | Modelo, Placa, Ano | Modelo, Placa, Cor, Tipo | Modelo, placa, ano e cor — Fase 2. **[aprovado]** |
| Decisão de cadastro | Só `AprovadoPorUsuarioId` | "registro de operador/data da decisão" | Adicionado `RejeitadoPorUsuarioId` (adendo 26.2 pede separar aprovação e rejeição). |

### Mudanças em `usp_GerarCodigoMotorista`
- Exige transação aberta pelo chamador (erro 51000 se não houver) — aprovação e reserva do código são atômicas.
- Retorna o código por parâmetro `OUTPUT`.
- Após 50 tentativas aleatórias, sorteia entre os códigos livres; só falha (51005) com a faixa 0001–9999 esgotada.
- O procedimento operacional para esgotamento da faixa continua pendente (adendo 26.1). **[confirmar]**

### Problemas encontrados no script de referência (para as próximas fases)
- `usp_IniciarCompartilhamento`: `@Resource = CONCAT(...)` dentro de `EXEC` não é T-SQL válido
  (parâmetros de `EXEC` aceitam só variáveis/constantes). **Resolvido na Fase 4:** o recurso é montado em C#
  (`TravaAplicacao`) e a lógica ficou no serviço, não em procedure.
- `usp_LimparLocalizacoesAntigas`: fixa 7 dias. **Resolvido na Fase 4:** `LimpezaGpsService` lê
  `GPS_RETENTION_DAYS` e repete os lotes de 5.000.
- `usp_RegistrarLocalizacaoMotorista`: não valida ordem temporal nem precisão. **Resolvido na Fase 4** (`FiltroGps`).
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
- Política de senha: 8 a 128 caracteres, com letras e números. **[aprovado]**
- Rate limit nos endpoints `/auth`: 10 requisições/minuto por IP (configurável em `RateLimiting`).

### Recuperação de senha
- Código de uso único (base64url) enviado por e-mail, válido por `PASSWORD_RESET_MINUTES`; emitir um novo
  invalida os anteriores; a redefinição revoga todas as sessões.
- Provedor de e-mail ainda não definido (adendo 26.3): em Development as mensagens vão para
  `src/Api/MoveVan.Api/App_Data/emails`; fora de Development nada é enviado e um erro é registrado em log.

### Cadastro e aceite legal
- Campos do cadastro: tipo, nome, e-mail, CPF, celular e senha. **[aprovado]**
- O cadastro exige aceitar todos os documentos legais ativos (`GET /api/v1/legal/documentos-vigentes`).
  Em Development são publicados documentos de RASCUNHO; os textos reais dependem de revisão jurídica.
- `AceiteDocumento.PassageiroId` será adicionado na Fase 2, junto com a tabela `Passageiro`.
- `PATCH /me` altera nome e celular; troca de e-mail/CPF precisa de fluxo de verificação ainda não definido.

### Administração
- Administrador inicial: comando `provisionar-admin` (variáveis `MOVEVAN_ADMIN_*`; senha pode ser digitada no
  console). Só cria se não existir nenhum administrador.
- Aprovação/rejeição só a partir de PENDENTE; concorrência controlada por `RowVersion` (o segundo recebe 409).
- Auditoria: trigger `TR_Auditoria_Imutavel` bloqueia UPDATE/DELETE. Em produção, também negar essas
  permissões ao usuário de banco da aplicação.
- Outbox: eventos `CadastroAprovado`/`CadastroRejeitado` gravados na mesma transação. O processador em
  segundo plano (FCM/SignalR, retry, idempotência) é da Fase 6.
- Bloqueio, desativação e reativação: ver a revisão de 2026-11-26 no topo deste arquivo.
- MFA de administrador: fora do MVP (revisão de 2026-11-26).

## 2026-12-08 — Nome de pacote Android: `movevan.br`

O app foi registrado no Google Play Console com o nome de pacote `movevan.br`, que é permanente.
Por decisão do dono do produto, o `applicationId` Android passou de `br.com.movevan.app` para
`movevan.br`, em vez de recriar o app no Play Console. O `namespace` Kotlin (`br.com.movevan.movevan`)
e o bundle iOS não mudam. Consequências:
- A restrição da chave do Google Maps (Android) usa o pacote `movevan.br` + SHA-1 dos certificados
  (upload e, após o primeiro envio, a chave de assinatura do Play).
- Instalações de teste com o pacote antigo são outro aplicativo: desinstalar antes de instalar o novo.

## 2026-12-08 — Chave Google própria de cada motorista para o ETA

Por decisão do dono do produto, o custo da previsão de chegada (RF-13, Routes API `computeRouteMatrix` com
`TRAFFIC_AWARE`) fica na conta Google de cada motorista, e não na do MoveVan.
- Escopo: **só o ETA** (servidor). O mapa do app (Maps SDK for Android) continua com a chave única do app,
  gravada no APK: o Google não cobra carregamentos de mapa no SDK móvel e a chave não pode ser trocada por
  usuário em tempo de execução.
- O motorista cadastra, troca ou remove a chave em "Previsão de chegada", abaixo do veículo
  (`GET/PUT/DELETE /api/v1/motorista/chave-rotas`). Antes de gravar, o servidor confere o formato
  (`AIza` + 35) e faz uma matriz 1×1 real com a chave (1 elemento na conta do motorista); recusa chave inválida
  ou sem a Routes API/faturamento ativos, com mensagem orientando o motorista.
- Armazenamento: tabela `ChaveRotasMotorista` (uma por motorista), só a forma cifrada (AES-256-GCM, id do
  motorista como dado associado) e os 4 últimos caracteres. A chave nunca volta para nenhum cliente.
  Chave-mestra em `Eta:ChavesMotorista:ChaveMestra` (`ETA_CHAVE_MESTRA`), obrigatória em produção; trocá-la
  invalida as chaves gravadas (o ETA desses motoristas fica indisponível até recadastrarem).
- Ordem no cálculo: chave do motorista → `Eta:GoogleRoutes:ApiKey` do servidor (opcional) → ETA indisponível
  (RN-24). Em produção `ETA_PROVEDOR=GoogleRoutes` sem chave do servidor: só tem ETA quem cadastrou a própria.
- A exclusão de conta (LGPD) apaga a chave junto com o veículo. Não gera auditoria: não é decisão administrativa.

## 2026-12-08 — Busca por CEP e posição do marcador pelo endereço
Teste em aparelho: ao digitar o CEP no cadastro do passageiro nada era preenchido e o mapa não saía do centro de
São Paulo. A spec ("Ponto de embarque") pede que o responsável possa **pesquisar**, posicionar e arrastar o marcador.
- CEP → rua, bairro, cidade e UF pelo **ViaCEP** (`viacep.com.br`, gratuito, sem chave). A consulta parte do app e
  leva só o CEP (nenhum dado do usuário ou da criança). Campos que o CEP não informa (CEP geral de cidade pequena
  vem sem rua/bairro) mantêm o que o usuário digitou. Sem resposta ou CEP inexistente: aviso e preenchimento manual.
- Endereço → posição inicial do marcador pelo **geocodificador do próprio aparelho** (pacote `geocoding`: serviço
  do Android/iOS, sem chave nem custo por requisição — evita a Geocoding API citada na decisão da Fase 6).
  A posição é aproximada: o texto pede para conferir e arrastar até o ponto exato (portaria etc.). Dispara ao
  achar o CEP e, se o usuário ainda não mexeu no marcador, ao concluir o número; o botão "Localizar endereço"
  refaz a busca. Sem geocodificador (ex.: web) o marcador continua sendo posto à mão.
- O mapa passa a acompanhar o marcador quando ele muda (CEP, "Minha localização"); antes a câmera ficava parada.
- Fornecedores de mapas/geocoding entram na avaliação de fornecedores da LGPD (spec seção 10). **[confirmar]**

## 2026-12-08 — Mapa no Android em Hybrid Composition
No celular de teste o mapa do ponto de embarque ficou em branco (só o logo do Google e os botões +/−), com a
mesma chave e assinatura que funcionam no emulador. O modo padrão do plugin (Texture Layer Hybrid Composition)
tem histórico de mapa em branco em alguns aparelhos; o emulador usa o renderizador antigo do Maps e não reproduz.
O app passa a usar **Hybrid Composition** no Android (`useAndroidViewSurface = true`, em `carregar_mapa_stub.dart`):
um pouco menos eficiente, mas o modo mais compatível. Confirmado no celular de teste (mapa voltou a aparecer).
- Depois: a versão 1.0.3 instalada pela Play Store continuou com o mapa em branco, enquanto o APK funcionava. O
  certificado da Play (`D2:68:…:2D:2D`) já estava na restrição da chave "MoveVan Android". Tirar a restrição
  "Apps Android" fez o mapa aparecer; ao recolocá-la com os mesmos 3 SHA-1 ele continuou aparecendo. Causa
  provável: recusa de autorização guardada pelo Maps SDK no aparelho, desde a instalação anterior à liberação do
  certificado. Salvar a chave de novo forçou outra verificação. Se acontecer de novo: salvar a chave (ou limpar os
  dados do app) antes de suspeitar do código. O Hybrid Composition pode não ter sido necessário (o modo padrão nunca
  foi testado com a chave já liberada); fica mantido por ser o modo mais compatível.

## 2026-12-08 — Chave de rotas também pelo painel; versão do app na tela de suporte
- O administrador pode cadastrar, trocar ou remover a chave Google (Routes API) de um motorista no detalhe da conta
  (`/api/v1/admin/usuarios/{id}/chave-rotas`, `{id}` = usuário do motorista; 404 para quem não é motorista). É a
  mesma configuração do app: quem salvar por último vale, e cada lado vê o final da chave que o outro cadastrou.
- Mesma validação (formato + teste real no Google) e mesma cifra. A chave nunca volta na API nem no painel.
- Ação do administrador gera auditoria (`CHAVE_ROTAS_DEFINIDA_ADMIN` / `CHAVE_ROTAS_REMOVIDA_ADMIN`, entidade
  `Usuario`) só com os 4 últimos caracteres, anterior e novo; aparece no histórico da conta. Remover sem chave
  cadastrada não gera registro. Alterações do próprio motorista seguem sem auditoria (não são administrativas).
- Ajuda e suporte mostra "MoveVan versão X.Y.Z", lida do pacote instalado (`package_info_plus`), que vem do
  `version:` do `pubspec.yaml` no build. Não há número a atualizar à mão.

## 2026-12-10 — Mapa do passageiro arrastável e botão de centralizar no ponto de embarque
- Nos mapas das telas do passageiro (detalhe e cadastro/edição do endereço) o mapa fica dentro de uma lista com
  rolagem, que capturava o arrasto: só funcionavam +/− e toque duplo. `MapaMoveVan(interativo: true)` dá o gesto ao
  mapa (`EagerGestureRecognizer`) enquanto o dedo está sobre ele; fora do mapa a tela rola normalmente.
- Com `interativo`, um botão no canto superior direito volta a câmera ao ponto de embarque (zoom 16).
- O mapa de acompanhamento do responsável não mudou (pedido restrito ao passageiro).
- App 1.0.5 (código 6).

## 2026-12-10 — Mapa do acompanhamento também arrastável, com botão de centralizar
- O mapa de "Abrir acompanhamento" (responsável) usa `MapaMoveVan(interativo: true)`: arrasto com o dedo e botão
  que volta ao ponto de embarque.
- Esse mapa reenquadrava van + ponto a cada posição recebida, o que desfaria o arrasto. Depois que a pessoa toca no
  mapa, ele deixa de se reenquadrar sozinho (a van continua se movendo); ao reabrir a tela volta ao comportamento
  automático.
- App 1.0.6 (código 7).
