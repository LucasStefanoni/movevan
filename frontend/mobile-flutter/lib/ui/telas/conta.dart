import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../comum.dart';
import '../servicos.dart';

// ============================================================ notificações (RF-15)

class TelaNotificacoes extends StatelessWidget {
  const TelaNotificacoes({super.key});

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Notificações')),
        body: Carregavel<List<Notificacao>>(
          carregar: () => context.servicos.api.notificacoes(),
          construir: (context, lista, recarregar) => lista.isEmpty
              ? ListView(children: const [Padding(padding: EdgeInsets.all(32), child: Text('Nenhuma notificação.', textAlign: TextAlign.center))])
              : ListView.separated(
                  itemCount: lista.length,
                  separatorBuilder: (_, _) => const Divider(height: 1),
                  itemBuilder: (context, i) {
                    final n = lista[i];
                    final nova = n.dataLeitura == null;
                    return ListTile(
                      leading: Icon(nova ? Icons.circle : Icons.circle_outlined, size: 12,
                          color: nova ? Theme.of(context).colorScheme.primary : Theme.of(context).disabledColor),
                      title: Text(n.titulo, style: TextStyle(fontWeight: nova ? FontWeight.w600 : FontWeight.normal)),
                      subtitle: Text('${n.mensagem}\n${Fmt.dataHora(n.dataCriacao)}'),
                      isThreeLine: true,
                      onTap: nova
                          ? () async {
                              await context.servicos.api.marcarLida(n.id);
                              await recarregar();
                            }
                          : null,
                    );
                  },
                ),
        ),
      );
}

// ============================================================ conta

class TelaConta extends StatelessWidget {
  const TelaConta({super.key});

  @override
  Widget build(BuildContext context) {
    final sessao = context.servicos.sessao;
    return Scaffold(
      appBar: AppBar(title: const Text('Minha conta')),
      body: ListenableBuilder(
        listenable: sessao,
        builder: (context, _) {
          final p = sessao.perfil;
          if (p == null) return const SizedBox.shrink();
          return ListView(padding: const EdgeInsets.all(16), children: [
            Secao(
              titulo: p.nomeCompleto,
              acao: TextButton(onPressed: () => _editar(context, p), child: const Text('Editar')),
              filhos: [
                Text(p.email),
                Text('CPF ${Fmt.cpf(p.cpf)}'),
                Text('Celular ${Fmt.telefone(p.telefone)}'),
                Text(p.tipoUsuario == TipoUsuario.MOTORISTA ? 'Perfil: motorista' : 'Perfil: responsável'),
              ],
            ),
            ListTile(
              leading: const Icon(Icons.privacy_tip_outlined),
              title: const Text('Privacidade e meus dados'),
              subtitle: const Text('Baixar seus dados, pedir correção ou exclusão'),
              onTap: () => context.push('/privacidade'),
            ),
            ListTile(
              leading: const Icon(Icons.support_agent),
              title: const Text('Ajuda e suporte'),
              subtitle: const Text('Fale com a equipe RotaVan pelo WhatsApp'),
              onTap: () => context.push('/suporte'),
            ),
            const SizedBox(height: 16),
            BotaoAcao(texto: 'Sair', secundario: true, icone: Icons.logout, aoPressionar: sessao.sair),
          ]);
        },
      ),
    );
  }

  Future<void> _editar(BuildContext context, Perfil p) async {
    final nome = TextEditingController(text: p.nomeCompleto);
    final telefone = TextEditingController(text: Fmt.telefone(p.telefone));
    await showDialog<void>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text('Editar dados'),
        content: Column(mainAxisSize: MainAxisSize.min, children: [
          TextField(controller: nome, decoration: const InputDecoration(labelText: 'Nome completo')),
          TextField(controller: telefone, decoration: const InputDecoration(labelText: 'Celular'), keyboardType: TextInputType.phone),
          const SizedBox(height: 8),
          const Text('E-mail e CPF só podem ser alterados pelo suporte.', style: TextStyle(fontSize: 12)),
        ]),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c), child: const Text('Cancelar')),
          BotaoAcao(
            texto: 'Salvar',
            aoPressionar: () async {
              final sessao = c.servicos.sessao;
              final perfil = await c.servicos.api.atualizarPerfil(nome: nome.text.trim(), telefone: Fmt.somenteDigitos(telefone.text));
              sessao.atualizarPerfil(perfil);
              if (c.mounted) Navigator.pop(c);
            },
          ),
        ],
      ),
    );
  }
}

// ============================================================ privacidade (LGPD art. 18)

class TelaPrivacidade extends StatefulWidget {
  const TelaPrivacidade({super.key});

  @override
  State<TelaPrivacidade> createState() => _TelaPrivacidadeState();
}

class _TelaPrivacidadeState extends State<TelaPrivacidade> {
  Key _chave = UniqueKey();

  static const _tipos = {
    'CORRECAO': 'Corrigir dados',
    'EXCLUSAO': 'Excluir meus dados',
    'REVOGACAO_CONSENTIMENTO': 'Revogar consentimento',
    'INFORMACAO': 'Informações sobre o uso dos dados',
  };
  static const _situacoes = {'ABERTA': 'Em análise', 'ATENDIDA': 'Atendida', 'RECUSADA': 'Não atendida'};

  Future<void> _exportar() async {
    final dados = await context.servicos.api.exportarDados();
    if (!mounted) return;
    final json = const JsonEncoder.withIndent('  ').convert(dados);
    await showDialog<void>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text('Seus dados'),
        content: SizedBox(
          width: 520,
          child: SingleChildScrollView(child: SelectableText(json, style: const TextStyle(fontFamily: 'monospace', fontSize: 11))),
        ),
        actions: [
          TextButton(
            onPressed: () async {
              await Clipboard.setData(ClipboardData(text: json));
              if (c.mounted) mostrarMensagem(c, 'Copiado para a área de transferência.');
            },
            child: const Text('Copiar'),
          ),
          FilledButton(onPressed: () => Navigator.pop(c), child: const Text('Fechar')),
        ],
      ),
    );
  }

  Future<void> _solicitar() async {
    var tipo = 'CORRECAO';
    final detalhes = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => StatefulBuilder(
        builder: (c, set) => AlertDialog(
          title: const Text('Nova solicitação'),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            DropdownButtonFormField<String>(
              initialValue: tipo,
              items: [for (final e in _tipos.entries) DropdownMenuItem(value: e.key, child: Text(e.value))],
              onChanged: (v) => set(() => tipo = v!),
            ),
            const SizedBox(height: 12),
            TextField(controller: detalhes, maxLines: 3, maxLength: 1000, decoration: const InputDecoration(labelText: 'Detalhes (opcional)')),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Cancelar')),
            FilledButton(onPressed: () => Navigator.pop(c, true), child: const Text('Enviar')),
          ],
        ),
      ),
    );
    if (ok != true || !mounted) return;
    try {
      await context.servicos.api.solicitarDireito(tipo, detalhes.text.trim().isEmpty ? null : detalhes.text.trim());
      if (!mounted) return;
      mostrarMensagem(context, 'Solicitação enviada. A resposta chegará nas notificações.');
      setState(() => _chave = UniqueKey());
    } catch (e) {
      if (mounted) mostrarErro(context, e);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Privacidade e meus dados')),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          Secao(titulo: 'Seus dados', filhos: [
            const Text('Veja tudo o que o RotaVan guarda sobre você e seus passageiros.'),
            const SizedBox(height: 12),
            BotaoAcao(texto: 'Ver e copiar meus dados', icone: Icons.download, secundario: true, aoPressionar: _exportar),
          ]),
          Secao(
            titulo: 'Solicitações',
            acao: TextButton(onPressed: _solicitar, child: const Text('Nova')),
            filhos: [
              Carregavel<List<SolicitacaoTitular>>(
                key: _chave,
                carregar: () => context.servicos.api.solicitacoesTitular(),
                construir: (context, lista, _) => lista.isEmpty
                    ? const Text('Nenhuma solicitação.')
                    : Column(children: [
                        for (final s in lista)
                          ListTile(
                            contentPadding: EdgeInsets.zero,
                            title: Text(_tipos[s.tipo] ?? s.tipo),
                            subtitle: Text('${_situacoes[s.status] ?? s.status} · ${Fmt.data(s.dataSolicitacao)}'
                                '${s.resposta == null ? '' : '\n${s.resposta}'}'),
                          ),
                      ]),
              ),
            ],
          ),
        ]),
      );
}
