# MoveVan — Como criar a sua chave Google para a previsão de chegada

Manual para **motoristas**. Tempo estimado: 15 minutos. Faça de preferência pelo **computador**.

## Para que serve a chave

Com a chave cadastrada, os responsáveis que estão aguardando veem **em quantos minutos a sua van chega**
(ex.: "chega em 8 min") e recebem os avisos de 10, 5 e 2 minutos.

- O cálculo é feito pelo Google (Routes API), considerando o trânsito do momento.
- As consultas são **cobradas na sua conta Google**, não na do MoveVan.
- **Sem a chave**, a van continua aparecendo no mapa normalmente — só não aparece a previsão de chegada.

## O que você precisa

- Uma conta Google (Gmail).
- Um cartão de crédito para ativar o faturamento no Google Cloud (o Google oferece uma cota gratuita mensal).

---

## Passo 1 — Criar um projeto no Google Cloud

1. Acesse **https://console.cloud.google.com** e entre com a sua conta Google.
2. Se for o primeiro acesso, aceite os termos de serviço do Google Cloud.
3. No topo da tela, clique no **seletor de projetos** (ao lado do logo "Google Cloud") → **Novo projeto**.
4. Nome do projeto: `MoveVan` (ou outro que preferir) → **Criar**.
5. Confira no topo da tela que o projeto novo está selecionado.

## Passo 2 — Ativar o faturamento

1. No menu (☰), abra **Faturamento**.
2. Clique em **Vincular uma conta de faturamento** → **Criar conta de faturamento**.
3. Preencha os dados e o cartão. O Google pode fazer uma cobrança de verificação, que é estornada.
4. Ao final, confirme que o projeto `MoveVan` está **vinculado** a essa conta de faturamento.

> Sem faturamento ativo, a chave não funciona — o app avisa "a chave existe, mas não pode calcular rotas".

## Passo 3 — Ativar a Routes API

1. No menu (☰), abra **APIs e serviços → Biblioteca**.
2. Na busca, digite **Routes API** e abra o resultado.
3. Clique em **Ativar**. Ao terminar, a página mostra **"API ativada"**.

> Atenção: é a **Routes API**. Não confunda com "Directions API" ou "Distance Matrix API".

## Passo 4 — Criar a chave

1. No menu (☰), abra **APIs e serviços → Credenciais**.
2. Clique em **+ Criar credenciais → Chave de API**.
3. **Nome:** `MoveVan Rotas`.
4. **Restrições da API** (em "Selecionar restrições da API"): digite `Routes` no filtro, marque **Routes API**
   e clique em **OK**. Deve aparecer "APIs selecionadas: Routes API".
5. **Restrições do aplicativo:** escolha **Endereços IP** e adicione os dois endereços do servidor do
   MoveVan (clique em **Add** para cada um e depois em **Concluído**):
   - `179.236.235.142`
   - `2a02:4780:95:e88e::1`

   Com isso, a chave só funciona quando quem chama o Google é o servidor do MoveVan. Se alguém copiar a
   sua chave, ela não funciona em outro lugar.
6. Clique em **Criar**.
7. Na janela **"Chave de API criada"**, clique no ícone de **copiar**. A chave começa com `AIza` e tem 39
   caracteres.

> **Não** escolha "Apps Android" na restrição do aplicativo: quem usa a chave é o servidor, não o celular.

## Passo 5 — Cadastrar a chave no app

1. Abra o MoveVan no celular, entre como **motorista**.
2. Role até o cartão **Previsão de chegada** (abaixo de **Veículo**) → **Cadastrar chave**.
3. Cole a chave no campo e toque em **Salvar chave**.
4. O MoveVan faz **um teste com o Google** (1 consulta na sua conta). Se der certo, o cartão mostra
   "Chave Google cadastrada (final XXXX)".

Dica: para levar a chave do computador para o celular, use um meio só seu (por exemplo, o app de notas
sincronizado com a sua conta). Apague a mensagem/nota depois de cadastrar.

## Passo 6 — Criar um alerta de gastos (recomendado)

1. No menu (☰), abra **Faturamento → Orçamentos e alertas → Criar orçamento**.
2. Escolha o projeto `MoveVan`, defina um valor mensal (ex.: R$ 30) e mantenha os alertas de 50%, 90% e
   100%.
3. O Google manda e-mail quando o gasto se aproximar desse valor.

> O orçamento **avisa**, mas não bloqueia. Para limitar de fato, em **APIs e serviços → Routes API → Cotas**
> é possível reduzir o limite diário de consultas.

---

## Quanto custa

- Cada previsão de chegada é **1 consulta** por responsável aguardando, repetida a cada **30 segundos**
  enquanto ele espera com a sua rota ativa. Exemplo: 1 responsável aguardando por 15 minutos ≈ 30 consultas.
- O Google dá uma **cota gratuita mensal** e cobra o que passar dela. Os valores atuais estão na aba
  **Preços** da página da Routes API (o MoveVan usa a "matriz de rotas" com trânsito).
- Só há consultas quando você está **compartilhando a localização** e alguém está **aguardando**.

## Problemas comuns

| Mensagem no app | O que fazer |
|---|---|
| "Chave inválida. Ela começa com "AIza" e tem 39 caracteres." | A chave foi copiada incompleta ou com texto a mais. Copie de novo pelo ícone de copiar. |
| "O Google recusou esta chave." | A chave foi excluída ou é de outro serviço. Confira em **Credenciais** e, se preciso, crie outra. |
| "A chave existe, mas não pode calcular rotas." | Confira: (1) **Routes API ativada** no mesmo projeto da chave; (2) **faturamento vinculado** ao projeto; (3) restrição de API com **Routes API** marcada; (4) restrição de aplicativo **Endereços IP** com os dois endereços acima (ou "Nenhum"). |
| "Não foi possível verificar a chave com o Google agora." | Falha momentânea. Tente de novo em alguns minutos. |

Mudanças no Google Cloud podem levar **até 5 minutos** para valer.

## Segurança

- A chave é **pessoal**: não envie em grupos nem a publique.
- O MoveVan guarda a chave **criptografada** e nunca a mostra de volta — o app exibe só os 4 últimos caracteres.
- Se achar que a chave vazou: em **Credenciais**, abra a chave → **Alternar chave** (gera uma nova) ou
  **Excluir**, e cadastre a nova no app.
- Para parar de usar: no app, **Previsão de chegada → Remover chave**. A van continua no mapa, sem previsão.
- Ao excluir a sua conta do MoveVan, a chave é apagada junto.

Dúvidas: no app, **Ajuda e suporte** (WhatsApp da equipe MoveVan).
