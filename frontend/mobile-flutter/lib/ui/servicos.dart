import 'package:material_ui/material_ui.dart';

import '../core/movevan_api.dart';
import '../core/sessao.dart';
import '../core/tempo_real.dart';
import '../gps/rastreador.dart';
import 'tema.dart';

/// Serviços do app disponíveis para as telas (injeção simples, sem pacote de estado).
class Servicos {
  Servicos({required this.sessao, required this.api, required this.rastreador, required this.tempoReal, PreferenciaTema? tema})
      : tema = tema ?? PreferenciaTema();

  final Sessao sessao;
  final PreferenciaTema tema;
  final MoveVanApi api;
  final Rastreador rastreador;
  final TempoReal tempoReal;

  static Servicos de(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<_Escopo>()!.servicos;
}

class EscopoServicos extends StatelessWidget {
  const EscopoServicos({super.key, required this.servicos, required this.child});

  final Servicos servicos;
  final Widget child;

  @override
  Widget build(BuildContext context) => _Escopo(servicos: servicos, child: child);
}

class _Escopo extends InheritedWidget {
  const _Escopo({required this.servicos, required super.child});

  final Servicos servicos;

  @override
  bool updateShouldNotify(_Escopo antigo) => servicos != antigo.servicos;
}

extension ServicosContexto on BuildContext {
  Servicos get servicos => Servicos.de(this);
}
