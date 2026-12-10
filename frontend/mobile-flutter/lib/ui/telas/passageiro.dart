import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../../mapa/mapa.dart';
import '../comum.dart';
import '../servicos.dart';
import 'endereco_form.dart';

Future<DateTime?> _escolherNascimento(BuildContext context, DateTime? atual) {
  final hoje = DateTime.now();
  return showDatePicker(
    context: context,
    initialDate: atual ?? DateTime(hoje.year - 8, hoje.month, hoje.day),
    // Passageiro menor de 18 anos (regra do backend).
    firstDate: DateTime(hoje.year - 18, hoje.month, hoje.day + 1),
    lastDate: hoje,
    helpText: 'Data de nascimento',
  );
}

// ============================================================ novo passageiro (RF-05)

class TelaNovoPassageiro extends StatefulWidget {
  const TelaNovoPassageiro({super.key});

  @override
  State<TelaNovoPassageiro> createState() => _TelaNovoPassageiroState();
}

class _TelaNovoPassageiroState extends State<TelaNovoPassageiro> {
  final _nome = TextEditingController();
  final _endereco = GlobalKey<EnderecoFormState>();
  DateTime? _nascimento;

  Future<void> _salvar() async {
    if (_nome.text.trim().length < 3) return mostrarMensagem(context, 'Informe o nome completo.');
    if (_nascimento == null) return mostrarMensagem(context, 'Informe a data de nascimento.');
    final endereco = _endereco.currentState!.valor();
    if (endereco == null) return;
    await context.servicos.api.criarPassageiro(_nome.text.trim(), _nascimento!, endereco);
    if (mounted) context.pop();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Novo passageiro')),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          TextField(controller: _nome, decoration: const InputDecoration(labelText: 'Nome da criança', border: OutlineInputBorder())),
          const SizedBox(height: 12),
          OutlinedButton.icon(
            icon: const Icon(Icons.cake_outlined),
            label: Text(_nascimento == null ? 'Data de nascimento' : 'Nascimento: ${Fmt.data(_nascimento!)}'),
            onPressed: () async {
              final d = await _escolherNascimento(context, _nascimento);
              if (d != null) setState(() => _nascimento = d);
            },
          ),
          const SizedBox(height: 16),
          Text('Endereço de embarque', style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 8),
          EnderecoForm(key: _endereco),
          const SizedBox(height: 16),
          BotaoAcao(texto: 'Salvar passageiro', aoPressionar: _salvar),
        ]),
      );
}

// ============================================================ detalhe do passageiro

class _Detalhe {
  _Detalhe(this.passageiro, this.vinculos, this.acompanhamento);

  final Passageiro passageiro;
  final List<Vinculo> vinculos;
  final Acompanhamento? acompanhamento;

  Vinculo? get aprovado => vinculos.where((v) => v.status == StatusVinculo.APROVADO).firstOrNull;
  Vinculo? get pendente => vinculos.where((v) => v.status == StatusVinculo.PENDENTE).firstOrNull;
}

class TelaPassageiro extends StatefulWidget {
  const TelaPassageiro({super.key, required this.id});

  final int id;

  @override
  State<TelaPassageiro> createState() => _TelaPassageiroState();
}

class _TelaPassageiroState extends State<TelaPassageiro> {
  Key _chave = UniqueKey();

  Future<_Detalhe> _carregar() async {
    final api = context.servicos.api;
    final r = await Future.wait([api.passageiro(widget.id), api.vinculos(), api.acompanhamentosAbertos()]);
    final vinculos = (r[1] as List<Vinculo>).where((v) => v.passageiroId == widget.id).toList();
    final acomp = (r[2] as List<Acompanhamento>).where((a) => a.passageiroId == widget.id).firstOrNull;
    return _Detalhe(r[0] as Passageiro, vinculos, acomp);
  }

  void _atualizar() => setState(() => _chave = UniqueKey());

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Passageiro')),
        body: Carregavel<_Detalhe>(
          key: _chave,
          carregar: _carregar,
          construir: (context, d, recarregar) => ListView(padding: const EdgeInsets.all(16), children: [
            Text(d.passageiro.nomeCompleto, style: Theme.of(context).textTheme.headlineSmall),
            Text('Nascimento: ${Fmt.data(d.passageiro.dataNascimento)}'),
            const SizedBox(height: 16),
            _acompanhamento(context, d),
            _vinculo(context, d),
            _endereco(context, d),
            const SizedBox(height: 8),
            TextButton.icon(
              icon: const Icon(Icons.person_off_outlined),
              label: const Text('Desativar passageiro'),
              onPressed: () async {
                final ok = await confirmar(context,
                    titulo: 'Desativar passageiro',
                    mensagem: 'O vínculo com o motorista será encerrado e a vaga liberada. Para voltar, será preciso pedir novo vínculo.',
                    acao: 'Desativar');
                if (!ok || !context.mounted) return;
                try {
                  await context.servicos.api.desativarPassageiro(widget.id);
                  if (context.mounted) context.pop();
                } catch (e) {
                  if (context.mounted) mostrarErro(context, e);
                }
              },
            ),
          ]),
        ),
      );

  /// RF-12: "Aguardando motorista" por passageiro. Não liga o GPS do motorista (RN-12).
  Widget _acompanhamento(BuildContext context, _Detalhe d) {
    if (d.acompanhamento != null) {
      return Secao(titulo: 'Acompanhamento em andamento', filhos: [
        FilledButton.icon(
          icon: const Icon(Icons.near_me),
          label: const Text('Abrir acompanhamento'),
          onPressed: () async {
            await context.push('/responsavel/acompanhamento/${d.acompanhamento!.id}');
            _atualizar();
          },
        ),
      ]);
    }
    if (d.aprovado == null) return const SizedBox.shrink();
    return Secao(titulo: 'Esperando a van?', filhos: [
      const Text('Avise que está aguardando para ver a van no mapa e receber os alertas de chegada.'),
      const SizedBox(height: 12),
      BotaoAcao(
        texto: 'Aguardando motorista',
        icone: Icons.hail,
        aoPressionar: () async {
          final a = await context.servicos.api.iniciarAcompanhamento(widget.id);
          if (!context.mounted) return;
          await context.push('/responsavel/acompanhamento/${a.id}');
          _atualizar();
        },
      ),
    ]);
  }

  Widget _vinculo(BuildContext context, _Detalhe d) {
    final aprovado = d.aprovado;
    final pendente = d.pendente;
    return Secao(titulo: 'Motorista', filhos: [
      if (aprovado != null) ...[
        Text(aprovado.motorista?.nomeCompleto ?? 'Código ${aprovado.codigoMotorista}', style: Theme.of(context).textTheme.titleSmall),
        if (aprovado.motorista?.veiculo != null) Text(aprovado.motorista!.veiculo!),
        if (aprovado.motorista?.telefone != null) Text('Celular: ${Fmt.telefone(aprovado.motorista!.telefone)}'),
        const SizedBox(height: 8),
      ],
      if (pendente != null) ...[
        Etiqueta(aprovado == null
            ? 'Solicitação para o código ${pendente.codigoMotorista} aguardando aprovação'
            : 'Troca para o código ${pendente.codigoMotorista} aguardando aprovação'),
        const SizedBox(height: 8),
        BotaoAcao(
          texto: 'Cancelar solicitação',
          secundario: true,
          aoPressionar: () async {
            await context.servicos.api.cancelarSolicitacao(pendente.id);
            _atualizar();
          },
        ),
      ] else if (d.passageiro.endereco == null)
        const Text('Cadastre o ponto de embarque abaixo para poder pedir o vínculo.')
      else
        BotaoAcao(
          texto: aprovado == null ? 'Vincular motorista' : 'Trocar de motorista',
          secundario: aprovado != null,
          aoPressionar: () => _solicitarVinculo(context, troca: aprovado != null),
        ),
      for (final v in d.vinculos.where((v) => v.status == StatusVinculo.REJEITADO).take(1))
        Padding(
          padding: const EdgeInsets.only(top: 8),
          child: Text('Última solicitação não aprovada: ${v.motivoRejeicao ?? ''}',
              style: TextStyle(color: Theme.of(context).colorScheme.error)),
        ),
    ]);
  }

  /// RF-09: o vínculo é pedido pelo código de 4 dígitos que o motorista informa.
  Future<void> _solicitarVinculo(BuildContext context, {required bool troca}) async {
    final codigo = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(troca ? 'Trocar de motorista' : 'Vincular motorista'),
        content: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(troca
              ? 'O vínculo atual continua valendo até a equipe aprovar a troca.'
              : 'Peça ao motorista o código de 4 dígitos. A equipe MoveVan aprova a solicitação.'),
          const SizedBox(height: 12),
          TextField(
            controller: codigo,
            autofocus: true,
            maxLength: 4,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(labelText: 'Código do motorista', border: OutlineInputBorder()),
          ),
        ]),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Cancelar')),
          FilledButton(onPressed: () => Navigator.pop(c, true), child: const Text('Solicitar')),
        ],
      ),
    );
    if (ok != true || !context.mounted) return;
    try {
      await context.servicos.api.solicitarVinculo(widget.id, codigo.text.trim());
      if (!context.mounted) return;
      mostrarMensagem(context, 'Solicitação enviada. Você será avisado quando for analisada.');
      _atualizar();
    } catch (e) {
      if (context.mounted) mostrarErro(context, e);
    }
  }

  Widget _endereco(BuildContext context, _Detalhe d) {
    final e = d.passageiro.endereco;
    return Secao(
      titulo: 'Ponto de embarque',
      acao: TextButton(
        onPressed: () => _editarEndereco(context, d.passageiro),
        child: Text(e == null ? 'Cadastrar' : 'Alterar'),
      ),
      filhos: e == null
          ? [const Text('Nenhum ponto de embarque cadastrado.')]
          : [
              Text(e.resumo),
              if (e.referencia != null) Text('Referência: ${e.referencia}'),
              const SizedBox(height: 8),
              MapaMoveVan(destino: LatLng(e.latitude, e.longitude), altura: 180, interativo: true),
            ],
    );
  }

  Future<void> _editarEndereco(BuildContext context, Passageiro p) async {
    final form = GlobalKey<EnderecoFormState>();
    final salvo = await Navigator.of(context).push<bool>(MaterialPageRoute(
      builder: (c) => Scaffold(
        appBar: AppBar(title: const Text('Ponto de embarque')),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          const Text('Esperas já em andamento continuam com o endereço anterior; a mudança vale para as próximas.'),
          const SizedBox(height: 12),
          EnderecoForm(key: form, inicial: p.endereco),
          const SizedBox(height: 16),
          BotaoAcao(
            texto: 'Salvar',
            aoPressionar: () async {
              final endereco = form.currentState!.valor();
              if (endereco == null) return;
              await c.servicos.api.salvarEndereco(p.id, endereco, novo: p.endereco == null);
              if (c.mounted) Navigator.pop(c, true);
            },
          ),
        ]),
      ),
    ));
    if (salvo == true) _atualizar();
  }
}
