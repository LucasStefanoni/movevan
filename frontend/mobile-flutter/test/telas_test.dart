import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:movevan/core/api.dart';
import 'package:movevan/core/movevan_api.dart';
import 'package:movevan/core/sessao.dart';
import 'package:movevan/core/tempo_real.dart';
import 'package:movevan/gps/rastreador.dart';
import 'package:material_ui/material_ui.dart';
import 'package:package_info_plus/package_info_plus.dart';
import 'package:movevan/ui/app.dart';
import 'package:movevan/ui/comum.dart';
import 'package:movevan/ui/telas/suporte.dart';
import 'package:movevan/ui/tema.dart';
import 'package:movevan/mapa/mapa.dart' show estiloMapa;
import 'dart:convert' show jsonDecode;
import 'package:movevan/ui/servicos.dart';

import 'api_test.dart' show ArmazenamentoMemoria, json, tokens;

Servicos _servicos(Future<http.Response> Function(http.Request) servidor, {String? refresh, PreferenciaTema? tema}) {
  final cliente = ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria(refresh), http: MockClient(servidor));
  final api = MoveVanApi(cliente);
  final sessao = Sessao(cliente, api);
  return Servicos(sessao: sessao, api: api, rastreador: Rastreador(api), tempoReal: TempoReal(() => sessao.accessToken), tema: tema);
}

void main() {
  testWidgets('sem sessão abre o login e valida os campos antes de chamar a API', (tester) async {
    var chamadas = 0;
    final s = _servicos((r) async {
      chamadas++;
      return json({}, 401);
    });
    await tester.pumpWidget(MoveVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    expect(find.text('Transporte escolar acompanhado'), findsOneWidget);
    await tester.tap(find.text('Entrar'));
    await tester.pumpAndSettle();

    expect(find.text('Informe um e-mail válido.'), findsOneWidget);
    expect(find.text('Informe a senha.'), findsOneWidget);
    expect(chamadas, 0);
  });

  testWidgets('cadastro pendente vai direto para a tela de análise (RN-01)', (tester) async {
    final s = _servicos((r) async => switch (r.url.path) {
          '/api/v1/auth/refresh' => json(tokens('1')..['statusCadastro'] = 'PENDENTE'),
          '/api/v1/me' => json({
              'id': 7,
              'nomeCompleto': 'Mariana Souza',
              'email': 'mariana@exemplo.com',
              'cpf': '52998224725',
              'telefone': '11987654321',
              'tipoUsuario': 'RESPONSAVEL',
              'statusCadastro': 'PENDENTE',
              'motivoReprovacao': null,
              'codigoMotorista': null,
            }),
          _ => json({}, 404),
        }, refresh: 'refresh-salvo');

    await tester.pumpWidget(MoveVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    expect(find.text('Cadastro em análise'), findsOneWidget);
    expect(find.textContaining('Olá, Mariana!'), findsOneWidget);
    expect(find.text('Meus passageiros'), findsNothing);
  });

  testWidgets('senha começa oculta e o olho mostra/oculta o texto', (tester) async {
    final s = _servicos((r) async => json({}, 401));
    await tester.pumpWidget(MoveVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    bool oculta() => tester.widget<EditableText>(find.descendant(of: find.byType(CampoSenha), matching: find.byType(EditableText))).obscureText;
    expect(oculta(), isTrue);
    await tester.tap(find.byTooltip('Mostrar senha'));
    await tester.pump();
    expect(oculta(), isFalse);
    await tester.tap(find.byTooltip('Ocultar senha'));
    await tester.pump();
    expect(oculta(), isTrue);
  });

  testWidgets('sem login, "Fale conosco" abre a tela de suporte, que mostra a versão instalada', (tester) async {
    PackageInfo.setMockInitialValues(
        appName: 'MoveVan', packageName: 'movevan.br', version: '1.0.3', buildNumber: '4', buildSignature: '');
    final s = _servicos((r) async => json({}, 401));
    await tester.pumpWidget(MoveVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.text('Precisa de ajuda? Fale conosco'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Precisa de ajuda? Fale conosco'));
    await tester.pumpAndSettle();

    expect(find.text('Ajuda e suporte'), findsOneWidget);
    expect(find.text('Fale conosco'), findsOneWidget);
    expect(find.text('MoveVan versão 1.0.3'), findsOneWidget);
  });

  testWidgets('lua liga o modo escuro, sol volta ao claro, e a escolha é gravada', (tester) async {
    final armazenamento = ArmazenamentoTemaMemoria();
    final s = _servicos((r) async => json({}, 401), tema: PreferenciaTema(armazenamento));
    await tester.pumpWidget(MoveVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    Brightness brilho() => Theme.of(tester.element(find.text('Transporte escolar acompanhado'))).brightness;
    expect(brilho(), Brightness.light);

    await tester.tap(find.byTooltip('Modo escuro'));
    await tester.pumpAndSettle();
    expect(brilho(), Brightness.dark);
    expect(armazenamento.valor, 'escuro');

    await tester.tap(find.byTooltip('Modo claro'));
    await tester.pumpAndSettle();
    expect(brilho(), Brightness.light);
    expect(armazenamento.valor, 'claro');
  });

  test('escolha gravada é restaurada ao abrir o app; sem escolha segue o sistema', () async {
    final escuro = PreferenciaTema(ArmazenamentoTemaMemoria('escuro'));
    await escuro.carregar();
    expect(escuro.modo, ThemeMode.dark);

    final semEscolha = PreferenciaTema(ArmazenamentoTemaMemoria());
    await semEscolha.carregar();
    expect(semEscolha.modo, ThemeMode.system);
  });

  test('mapa noturno no modo escuro, mantendo locais ocultos ao editar o ponto', () {
    expect(estiloMapa(escuro: false, editando: false), isNull);
    final escuroEditando = estiloMapa(escuro: true, editando: true)!;
    expect(escuroEditando, contains('#242f3e'));
    expect(escuroEditando, contains('"featureType":"poi","stylers":[{"visibility":"off"}]'));
    expect(jsonDecode(escuroEditando), isA<List>(), reason: 'estilo precisa ser JSON válido');
  });

  test('link do suporte vai para o WhatsApp sem dados do usuário', () {
    final link = linkSuporteWhatsApp();
    expect(link.toString(), startsWith('https://wa.me/5511966309382?text='));
    expect(link.queryParameters['text'], 'Olá! Preciso de ajuda com o app MoveVan.');
  });

  testWidgets('motorista cadastra a chave Google e o cartão passa a mostrar só o final', (tester) async {
    tester.view.physicalSize = const Size(1080, 7200);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    var configurada = false;
    String? corpoEnviado;
    final s = _servicos((r) async {
      switch ((r.method, r.url.path)) {
        case (_, '/api/v1/auth/refresh'):
          return json(tokens('1')..['tipoUsuario'] = 'MOTORISTA');
        case (_, '/api/v1/me'):
          return json({
            'id': 9, 'nomeCompleto': 'Carlos Andrade', 'email': 'carlos@exemplo.com', 'cpf': '52998224725',
            'telefone': '11912345678', 'tipoUsuario': 'MOTORISTA', 'statusCadastro': 'APROVADO',
            'motivoReprovacao': null, 'codigoMotorista': '8047',
          });
        case ('PUT', '/api/v1/motorista/chave-rotas'):
          corpoEnviado = r.body;
          configurada = true;
          return json({'configurada': true, 'final': 'stuv', 'dataAtualizacao': '2026-12-08T18:00:00Z'});
        case ('GET', '/api/v1/motorista/chave-rotas'):
          return json({'configurada': configurada, 'final': configurada ? 'stuv' : null,
            'dataAtualizacao': configurada ? '2026-12-08T18:00:00Z' : null});
        default:
          return json({}, 404);
      }
    }, refresh: 'refresh-salvo');

    await tester.pumpWidget(MoveVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.text('Cadastrar chave'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Cadastrar chave'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField).last, ' AIzaSyA1234567890abcdefghijklmnopqrstuv ');
    await tester.ensureVisible(find.text('Salvar chave'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Salvar chave'));
    await tester.pumpAndSettle();

    expect(corpoEnviado, '{"chave":"AIzaSyA1234567890abcdefghijklmnopqrstuv"}');
    expect(find.text('Algo deu errado. Tente novamente.'), findsNothing);
    await tester.ensureVisible(find.text('Chave Google cadastrada (final stuv)'));
    await tester.pumpAndSettle();
    expect(find.text('Chave Google cadastrada (final stuv)'), findsOneWidget);
    expect(find.textContaining('AIza'), findsNothing);
  });
}
