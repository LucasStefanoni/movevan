import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rotavan/core/api.dart';
import 'package:rotavan/core/rotavan_api.dart';
import 'package:rotavan/core/sessao.dart';
import 'package:rotavan/core/tempo_real.dart';
import 'package:rotavan/gps/rastreador.dart';
import 'package:rotavan/ui/app.dart';
import 'package:rotavan/ui/servicos.dart';

import 'api_test.dart' show ArmazenamentoMemoria, json, tokens;

Servicos _servicos(Future<http.Response> Function(http.Request) servidor, {String? refresh}) {
  final cliente = ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria(refresh), http: MockClient(servidor));
  final api = RotaVanApi(cliente);
  final sessao = Sessao(cliente, api);
  return Servicos(sessao: sessao, api: api, rastreador: Rastreador(api), tempoReal: TempoReal(() => sessao.accessToken));
}

void main() {
  testWidgets('sem sessão abre o login e valida os campos antes de chamar a API', (tester) async {
    var chamadas = 0;
    final s = _servicos((r) async {
      chamadas++;
      return json({}, 401);
    });
    await tester.pumpWidget(RotaVanApp(servicos: s));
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

    await tester.pumpWidget(RotaVanApp(servicos: s));
    await s.sessao.restaurar();
    await tester.pumpAndSettle();

    expect(find.text('Cadastro em análise'), findsOneWidget);
    expect(find.textContaining('Olá, Mariana!'), findsOneWidget);
    expect(find.text('Meus passageiros'), findsNothing);
  });
}
