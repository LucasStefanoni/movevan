import 'dart:async';

import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api.dart';
import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../../mapa/mapa.dart';
import '../comum.dart';
import '../servicos.dart';

/// Acompanhamento individual de um passageiro (spec 5.5). Atualiza por SignalR e, como garantia, a cada 15 s.
/// RN-24: previsão só aparece quando o servidor marca como confiável; GPS parado ou antigo nunca vira ETA.
class TelaAcompanhamento extends StatefulWidget {
  const TelaAcompanhamento({super.key, required this.id});

  final int id;

  @override
  State<TelaAcompanhamento> createState() => _TelaAcompanhamentoState();
}

class _TelaAcompanhamentoState extends State<TelaAcompanhamento> {
  Acompanhamento? _dados;
  Object? _erro;
  StreamSubscription<Object>? _eventos;
  Timer? _periodico;
  bool _atualizando = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_eventos != null) return;
    _carregar();
    _periodico = Timer.periodic(const Duration(seconds: 15), (_) => _carregar());
    _eventos = context.servicos.tempoReal.eventos.listen((e) {
      final dados = e.dados;
      final meu =
          dados['acompanhamentoId'] == widget.id ||
          ((dados['passageiroIds'] as List?)?.contains(_dados?.passageiroId) ?? false) ||
          e.nome == 'SharingStopped' ||
          e.nome == 'SharingStarted';
      if (meu) _carregar();
    });
  }

  Future<void> _carregar() async {
    if (_atualizando) return;
    _atualizando = true;
    try {
      final a = await context.servicos.api.acompanhamento(widget.id);
      if (!mounted) return;
      setState(() {
        _dados = a;
        _erro = null;
      });
      if (!a.aberto) _parar();
    } catch (e) {
      if (mounted) setState(() => _erro = e);
    } finally {
      _atualizando = false;
    }
  }

  void _parar() {
    _periodico?.cancel();
    _eventos?.cancel();
  }

  @override
  void dispose() {
    _parar();
    super.dispose();
  }

  Future<void> _acao(String acao) async {
    final a = await context.servicos.api.acaoAcompanhamento(widget.id, acao);
    if (!mounted) return;
    setState(() => _dados = a);
    if (!a.aberto) {
      mostrarMensagem(context, acao == 'embarque' ? 'Bom trajeto!' : 'Espera cancelada.');
      context.pop();
    }
  }

  @override
  Widget build(BuildContext context) {
    final a = _dados;
    return Scaffold(
      appBar: AppBar(title: Text(a == null ? 'Acompanhamento' : a.passageiroNome)),
      body: a == null
          ? Center(
              child: _erro == null
                  ? const CircularProgressIndicator()
                  : Text(_erro is ApiException ? (_erro as ApiException).mensagem : 'Não foi possível carregar.'),
            )
          : RefreshIndicator(
              onRefresh: _carregar,
              child: ListView(
                padding: const EdgeInsets.all(16),
                children: [
                  if (a.confirmacaoEsperaSolicitadaEm != null && a.aberto) _perguntaEspera(context),
                  _situacao(context, a),
                  const SizedBox(height: 12),
                  MapaMoveVan(
                    destino: LatLng(a.destinoLatitude, a.destinoLongitude),
                    van: a.motorista?.latitude == null ? null : LatLng(a.motorista!.latitude!, a.motorista!.longitude!),
                    vanDesatualizada: a.motorista?.desatualizada ?? true,
                    altura: 320,
                    interativo: true,
                  ),
                  const SizedBox(height: 8),
                  Text('Embarque: ${a.destinoEndereco}', style: Theme.of(context).textTheme.bodySmall),
                  if (_erro != null)
                    Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: Text(
                        'Sem conexão: mostrando a última informação recebida.',
                        style: TextStyle(color: Theme.of(context).colorScheme.error),
                      ),
                    ),
                  const SizedBox(height: 16),
                  if (a.aberto) ...[
                    BotaoAcao(
                      texto: 'Já está a bordo',
                      icone: Icons.check_circle_outline,
                      aoPressionar: () async {
                        if (await confirmar(
                          context,
                          titulo: 'Já está a bordo?',
                          mensagem: 'O acompanhamento de ${a.passageiroNome} será encerrado.',
                          acao: 'Confirmar',
                        )) {
                          await _acao('embarque');
                        }
                      },
                    ),
                    const SizedBox(height: 8),
                    BotaoAcao(
                      texto: 'Cancelar espera',
                      secundario: true,
                      aoPressionar: () async {
                        // RN-14: cancelar exige confirmação; a sessão cancelada não recebe novos alertas.
                        if (await confirmar(
                          context,
                          titulo: 'Cancelar espera?',
                          mensagem:
                              'Você deixará de ver a van e de receber alertas de chegada para ${a.passageiroNome}.',
                          acao: 'Cancelar espera',
                        )) {
                          await _acao('cancelar');
                        }
                      },
                    ),
                  ],
                ],
              ),
            ),
    );
  }

  Widget _situacao(BuildContext context, Acompanhamento a) {
    final tema = Theme.of(context);
    final (IconData icone, String titulo, String detalhe) = switch (a) {
      _ when !a.aberto => (Icons.check, 'Acompanhamento encerrado', ''),
      _ when a.etaConfiavel && a.etaMinutos != null => (
        Icons.directions_bus,
        a.etaMinutos! <= 1 ? 'A van está chegando' : 'Chega em aproximadamente ${a.etaMinutos} min',
        'Previsão pelo trânsito atual. Avisaremos com 10, 5 e 2 minutos.',
      ),
      _ when a.gpsDisponivel => (Icons.directions_bus, 'Van a caminho', 'Calculando a previsão de chegada...'),
      _ when a.motorista?.dataCaptura != null => (
        Icons.location_off,
        'Localização da van indisponível',
        'Última posição às ${Fmt.hora(a.motorista!.dataCaptura!)}. Sem previsão até o motorista voltar a compartilhar.',
      ),
      _ => (
        Icons.hourglass_empty,
        'Aguardando o motorista',
        'O motorista ainda não começou a compartilhar a localização.',
      ),
    };
    return Card(
      color: a.etaConfiavel ? tema.colorScheme.primaryContainer : tema.colorScheme.surfaceContainerHighest,
      child: ListTile(
        leading: Icon(icone, size: 32),
        title: Text(titulo, style: tema.textTheme.titleMedium),
        subtitle: detalhe.isEmpty ? null : Text(detalhe),
      ),
    );
  }

  /// RN-21: depois de 1 h de espera o servidor pergunta; sem resposta, a sessão continua aberta.
  Widget _perguntaEspera(BuildContext context) => Card(
    color: Theme.of(context).colorScheme.tertiaryContainer,
    child: Padding(
      padding: const EdgeInsets.all(12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Text('Você está esperando há mais de uma hora. Deseja continuar aguardando?'),
          const SizedBox(height: 8),
          BotaoAcao(texto: 'Sim, continuar aguardando', aoPressionar: () => _acao('continuar-espera')),
        ],
      ),
    ),
  );
}
