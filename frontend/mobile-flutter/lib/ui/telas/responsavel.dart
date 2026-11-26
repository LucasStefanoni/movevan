import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/modelos.dart';
import '../app.dart';
import '../comum.dart';
import '../servicos.dart';

class _Painel {
  _Painel(this.passageiros, this.vinculos, this.acompanhamentos);

  final List<Passageiro> passageiros;
  final List<Vinculo> vinculos;
  final List<Acompanhamento> acompanhamentos;

  /// Vínculo mais relevante: o aprovado; senão a solicitação pendente.
  Vinculo? vinculoDe(int passageiroId) {
    final doPassageiro = vinculos.where((v) => v.passageiroId == passageiroId);
    return doPassageiro.where((v) => v.status == StatusVinculo.APROVADO).firstOrNull ??
        doPassageiro.where((v) => v.status == StatusVinculo.PENDENTE).firstOrNull;
  }

  Acompanhamento? acompanhamentoDe(int passageiroId) =>
      acompanhamentos.where((a) => a.passageiroId == passageiroId).firstOrNull;
}

/// Início do responsável: um cartão por passageiro, cada um com estado independente (spec 11).
class TelaInicioResponsavel extends StatefulWidget {
  const TelaInicioResponsavel({super.key});

  @override
  State<TelaInicioResponsavel> createState() => _TelaInicioResponsavelState();
}

class _TelaInicioResponsavelState extends State<TelaInicioResponsavel> {
  Key _chave = UniqueKey();

  Future<_Painel> _carregar() async {
    final api = context.servicos.api;
    final r = await Future.wait([api.passageiros(), api.vinculos(), api.acompanhamentosAbertos()]);
    return _Painel(r[0] as List<Passageiro>, r[1] as List<Vinculo>, r[2] as List<Acompanhamento>);
  }

  void _atualizar() => setState(() => _chave = UniqueKey());

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Meus passageiros'), actions: acoesBarra(context)),
        floatingActionButton: FloatingActionButton.extended(
          onPressed: () async {
            await context.push('/responsavel/passageiro/novo');
            _atualizar();
          },
          icon: const Icon(Icons.person_add_alt_1),
          label: const Text('Passageiro'),
        ),
        body: Carregavel<_Painel>(
          key: _chave,
          carregar: _carregar,
          construir: (context, painel, recarregar) {
            if (painel.passageiros.isEmpty) {
              return ListView(padding: const EdgeInsets.all(32), children: const [
                Icon(Icons.child_care, size: 56),
                SizedBox(height: 12),
                Text('Cadastre o passageiro e o ponto de embarque para solicitar o vínculo com o motorista.', textAlign: TextAlign.center),
              ]);
            }
            return ListView(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 96),
              children: [
                for (final p in painel.passageiros)
                  _CartaoPassageiro(
                    passageiro: p,
                    vinculo: painel.vinculoDe(p.id),
                    acompanhamento: painel.acompanhamentoDe(p.id),
                    aoVoltar: _atualizar,
                  ),
              ],
            );
          },
        ),
      );
}

class _CartaoPassageiro extends StatelessWidget {
  const _CartaoPassageiro({required this.passageiro, this.vinculo, this.acompanhamento, required this.aoVoltar});

  final Passageiro passageiro;
  final Vinculo? vinculo;
  final Acompanhamento? acompanhamento;
  final VoidCallback aoVoltar;

  @override
  Widget build(BuildContext context) {
    final esquema = Theme.of(context).colorScheme;
    final (texto, cor) = switch (vinculo?.status) {
      StatusVinculo.APROVADO => ('Motorista: ${vinculo!.motorista?.nomeCompleto ?? vinculo!.codigoMotorista}', esquema.primaryContainer),
      StatusVinculo.PENDENTE => ('Vínculo aguardando aprovação', esquema.tertiaryContainer),
      _ => (passageiro.endereco == null ? 'Falta o ponto de embarque' : 'Sem motorista vinculado', esquema.surfaceContainerHighest),
    };

    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: () async {
          await context.push('/responsavel/passageiro/${passageiro.id}');
          aoVoltar();
        },
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              const CircleAvatar(child: Icon(Icons.face)),
              const SizedBox(width: 12),
              Expanded(child: Text(passageiro.nomeCompleto, style: Theme.of(context).textTheme.titleMedium)),
              const Icon(Icons.chevron_right),
            ]),
            const SizedBox(height: 12),
            Etiqueta(texto, cor: cor),
            if (acompanhamento != null) ...[
              const SizedBox(height: 12),
              FilledButton.icon(
                onPressed: () async {
                  await context.push('/responsavel/acompanhamento/${acompanhamento!.id}');
                  aoVoltar();
                },
                icon: const Icon(Icons.near_me),
                label: Text(acompanhamento!.status == StatusAcompanhamento.ACOMPANHANDO
                    ? (acompanhamento!.etaConfiavel ? 'Chega em ~${acompanhamento!.etaMinutos} min' : 'Acompanhando a van')
                    : 'Aguardando motorista'),
              ),
            ],
          ]),
        ),
      ),
    );
  }
}
