# Regras do projeto RotaVan

Fonte de verdade do escopo: `docs/especificacao/especificacao_tecnica_transporte_escolar.pdf`
(v1.0) e `docs/especificacao/adendo_v2.txt` (seções 19–26). Decisões tomadas durante a
implementação ficam em `docs/decisoes.md`.

## Produto
- Produto exclusivo: transporte escolar. Não implementar marketplace, pagamentos ou escopo não aprovado.
- Crianças/passageiros não possuem conta.
- Mobile: um único app Flutter para RESPONSAVEL e MOTORISTA. Admin: painel Angular.
- Aprovação de usuários e vínculos é exclusiva do ADMINISTRADOR.

## Arquitetura
- Backend: ASP.NET Core 9 / C#, EF Core 9, SQL Server. Monólito modular, uma API REST + SignalR.
- Módulos em `src/Api/RotaVan.Api/Modules/<Modulo>/{Domain,Application,Infrastructure,Presentation}`.
- `Domain` não referencia EF Core nem ASP.NET Core (verificado por `tests/RotaVan.ArchitectureTests`).
- Controllers só fazem HTTP; regras de negócio ficam nos serviços de `Application`.
- Nunca retornar entidades pela API; usar DTOs. Erros sempre em ProblemDetails.

## Segurança
- Autorizações de passageiro, vínculo e GPS sempre no servidor.
- Não confiar em IDs de usuário, role ou grupo SignalR enviados pelo cliente; o usuário vem do JWT.
- Access JWT 15 min; refresh token rotativo 30 dias (só o hash é gravado); recuperação de senha 15 min.
- Não armazenar segredos no código ou arquivos versionados (use `dotnet user-secrets` ou variáveis de ambiente).

## Dados
- Toda mudança de schema via migration EF Core (procedures/triggers entram como SQL na migration).
- Horários no backend em UTC; o cliente converte para America/Sao_Paulo.
- Limites operacionais vêm de `ParametroSistema`, nunca fixos no código.
- Toda decisão administrativa relevante gera auditoria; auditoria não pode ser apagada.
- Eventos de notificação são gravados na Outbox na mesma transação da operação.

## Regras de negócio
- GPS: intervalo inicial 10s; ETA 30s; histórico 7 dias.
- ETA via rota/tráfego, destino = ponto exato de embarque.
- Sessão de acompanhamento copia latitude/longitude e snapshot do endereço ao iniciar.
- Código de motorista: 4 dígitos (0001–9999), nunca reutilizado.

## Processo
- Antes de implementar uma regra, localizar o RF/RN correspondente e escrever/atualizar testes.
- Toda regra deve possuir testes automatizados.
- Implementar em fatias verticais pequenas, sempre compilando e testando.
- Pendências da especificação (seção 17 e adendo 26) não são resolvidas por suposição silenciosa:
  registre a decisão em `docs/decisoes.md`.
