import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../core/sessao.dart';
import 'servicos.dart';
import 'telas/acompanhamento.dart';
import 'telas/autenticacao.dart';
import 'telas/conta.dart';
import 'telas/suporte.dart';
import 'tema.dart';
import 'telas/motorista.dart';
import 'telas/passageiro.dart';
import 'telas/responsavel.dart';

/// Um único app com modos por perfil (spec 2): RESPONSAVEL e MOTORISTA. A rota inicial depende do perfil e da
/// situação do cadastro; quem não está aprovado vê só a tela de situação, notificações e privacidade (RN-01).
class MoveVanApp extends StatefulWidget {
  const MoveVanApp({super.key, required this.servicos});

  final Servicos servicos;

  @override
  State<MoveVanApp> createState() => _MoveVanAppState();
}

class _MoveVanAppState extends State<MoveVanApp> {
  late final GoRouter _rotas = criarRotas(widget.servicos.sessao);

  @override
  void initState() {
    super.initState();
    widget.servicos.sessao.addListener(_aoMudarSessao);
  }

  /// Tempo real e GPS acompanham a sessão.
  void _aoMudarSessao() {
    final s = widget.servicos;
    if (s.sessao.estado == EstadoSessao.logado && s.sessao.aprovado) {
      s.tempoReal.conectar();
      if (s.sessao.ehMotorista) s.rastreador.retomarSeAtivo();
    } else if (s.sessao.estado == EstadoSessao.deslogado) {
      s.tempoReal.desconectar();
      if (s.rastreador.ativo) s.rastreador.parar();
    }
  }

  @override
  void dispose() {
    widget.servicos.sessao.removeListener(_aoMudarSessao);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => EscopoServicos(
        servicos: widget.servicos,
        child: ListenableBuilder(
          listenable: widget.servicos.tema,
          builder: (context, _) => MaterialApp.router(
            title: 'MoveVan',
            debugShowCheckedModeBanner: false,
            theme: temaClaro,
            darkTheme: temaEscuro,
            themeMode: widget.servicos.tema.modo,
            routerConfig: _rotas,
            // Datas, seletores e textos padrão do Material em português (o app é só pt-BR).
            locale: const Locale('pt', 'BR'),
            supportedLocales: const [Locale('pt', 'BR')],
            localizationsDelegates: GlobalMaterialLocalizations.delegates,
          ),
        ),
      );
}

const _publicas = {'/login', '/cadastro', '/recuperar-senha'};
const _semAprovacao = {'/situacao', '/notificacoes', '/conta', '/privacidade'};

/// Liberadas em qualquer situação: logado ou não, aprovado ou não.
const _sempreLiberadas = {'/suporte'};

GoRouter criarRotas(Sessao sessao) => GoRouter(
      initialLocation: '/carregando',
      refreshListenable: sessao,
      redirect: (context, estado) {
        final local = estado.matchedLocation;
        if (_sempreLiberadas.contains(local) && sessao.estado != EstadoSessao.carregando) return null;
        switch (sessao.estado) {
          case EstadoSessao.carregando:
            return local == '/carregando' ? null : '/carregando';
          case EstadoSessao.deslogado:
            return _publicas.contains(local) ? null : '/login';
          case EstadoSessao.logado:
            final inicio = sessao.ehMotorista ? '/motorista' : '/responsavel';
            if (!sessao.aprovado) return _semAprovacao.contains(local) ? null : '/situacao';
            if (_publicas.contains(local) || local == '/carregando' || local == '/situacao') return inicio;
            if (sessao.ehMotorista && local.startsWith('/responsavel')) return inicio;
            if (!sessao.ehMotorista && local.startsWith('/motorista')) return inicio;
            return null;
        }
      },
      routes: [
        GoRoute(path: '/carregando', builder: (_, _) => const Scaffold(body: Center(child: CircularProgressIndicator()))),
        GoRoute(path: '/login', builder: (_, _) => const TelaLogin()),
        GoRoute(path: '/cadastro', builder: (_, _) => const TelaCadastro()),
        GoRoute(path: '/recuperar-senha', builder: (_, _) => const TelaRecuperarSenha()),
        GoRoute(path: '/situacao', builder: (_, _) => const TelaSituacaoCadastro()),
        GoRoute(path: '/notificacoes', builder: (_, _) => const TelaNotificacoes()),
        GoRoute(path: '/conta', builder: (_, _) => const TelaConta()),
        GoRoute(path: '/privacidade', builder: (_, _) => const TelaPrivacidade()),
        GoRoute(path: '/suporte', builder: (_, _) => const TelaSuporte()),
        GoRoute(path: '/responsavel', builder: (_, _) => const TelaInicioResponsavel(), routes: [
          GoRoute(path: 'passageiro/novo', builder: (_, _) => const TelaNovoPassageiro()),
          GoRoute(
            path: 'passageiro/:id',
            builder: (_, e) => TelaPassageiro(id: int.parse(e.pathParameters['id']!)),
          ),
          GoRoute(
            path: 'acompanhamento/:id',
            builder: (_, e) => TelaAcompanhamento(id: int.parse(e.pathParameters['id']!)),
          ),
        ]),
        GoRoute(path: '/motorista', builder: (_, _) => const TelaInicioMotorista()),
      ],
    );

/// Ações comuns da barra superior: modo escuro, notificações e conta.
List<Widget> acoesBarra(BuildContext context) => [
      const BotaoTema(),
      IconButton(tooltip: 'Notificações', icon: const Icon(Icons.notifications_outlined), onPressed: () => context.push('/notificacoes')),
      IconButton(tooltip: 'Minha conta', icon: const Icon(Icons.account_circle_outlined), onPressed: () => context.push('/conta')),
    ];
