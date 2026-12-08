import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';
import 'package:movevan/core/busca_endereco.dart';
import 'package:movevan/ui/telas/endereco_form.dart';

http.Response _json(Object corpo, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(corpo)), status, headers: {'content-type': 'application/json; charset=utf-8'});

const _viaCepPaulista = {
  'cep': '01310-100',
  'logradouro': 'Avenida Paulista',
  'bairro': 'Bela Vista',
  'localidade': 'São Paulo',
  'uf': 'SP',
};

void main() {
  group('BuscaEndereco.porCep (ViaCEP)', () {
    test('consulta só os dígitos e devolve rua, bairro, cidade e UF', () async {
      Uri? chamada;
      final b = BuscaEndereco(cliente: MockClient((r) async {
        chamada = r.url;
        return _json(_viaCepPaulista);
      }));
      final e = await b.porCep('01310-100');
      expect(chamada.toString(), 'https://viacep.com.br/ws/01310100/json/');
      expect((e!.logradouro, e.bairro, e.cidade, e.uf), ('Avenida Paulista', 'Bela Vista', 'São Paulo', 'SP'));
    });

    test('CEP inexistente ({"erro": true}) devolve null', () async {
      final b = BuscaEndereco(cliente: MockClient((_) async => _json({'erro': true})));
      expect(await b.porCep('99999999'), isNull);
    });

    test('CEP incompleto não chama o serviço', () async {
      var chamadas = 0;
      final b = BuscaEndereco(cliente: MockClient((_) async {
        chamadas++;
        return _json(_viaCepPaulista);
      }));
      expect(await b.porCep('0131'), isNull);
      expect(chamadas, 0);
    });

    test('falha do serviço lança BuscaCepFalhou', () async {
      final erro500 = BuscaEndereco(cliente: MockClient((_) async => http.Response('x', 500)));
      expect(() => erro500.porCep('01310100'), throwsA(isA<BuscaCepFalhou>()));
      final semRede = BuscaEndereco(cliente: MockClient((_) async => throw http.ClientException('offline')));
      expect(() => semRede.porCep('01310100'), throwsA(isA<BuscaCepFalhou>()));
    });
  });

  group('BuscaEndereco.localizar', () {
    test('monta o endereço completo com Brasil e devolve a posição', () async {
      String? consultado;
      final b = BuscaEndereco(
        cliente: MockClient((_) async => _json({})),
        geocodificador: (t) async {
          consultado = t;
          return (latitude: -23.56, longitude: -46.65);
        },
      );
      final p = await b.localizar(
          logradouro: 'Avenida Paulista', numero: '1000', bairro: 'Bela Vista', cidade: 'São Paulo', uf: 'SP', cep: '01310-100');
      expect(consultado, 'Avenida Paulista, 1000, Bela Vista, São Paulo - SP, 01310100, Brasil');
      expect(p, (latitude: -23.56, longitude: -46.65));
    });

    test('erro do geocodificador (ex.: aparelho sem serviço) vira null', () async {
      final b = BuscaEndereco(cliente: MockClient((_) async => _json({})), geocodificador: (_) async => throw Exception('sem serviço'));
      expect(await b.localizar(logradouro: 'Rua A', cidade: 'X', uf: 'SP'), isNull);
    });
  });

  group('EnderecoForm', () {
    Future<GlobalKey<EnderecoFormState>> montar(WidgetTester tester, BuscaEndereco busca) async {
      tester.view.physicalSize = const Size(800, 2400);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final chave = GlobalKey<EnderecoFormState>();
      await tester.pumpWidget(MaterialApp(
        home: Scaffold(body: SingleChildScrollView(child: EnderecoForm(key: chave, busca: busca))),
      ));
      return chave;
    }

    testWidgets('digitar o CEP preenche os campos e posiciona o ponto de embarque', (tester) async {
      final chave = await montar(
        tester,
        BuscaEndereco(
          cliente: MockClient((_) async => _json(_viaCepPaulista)),
          geocodificador: (_) async => (latitude: -23.5614, longitude: -46.6559),
        ),
      );
      await tester.enterText(find.widgetWithText(TextFormField, 'CEP'), '01310100');
      await tester.pumpAndSettle();

      expect(find.widgetWithText(TextFormField, 'Avenida Paulista'), findsOneWidget);
      expect(find.widgetWithText(TextFormField, 'Bela Vista'), findsOneWidget);
      expect(find.widgetWithText(TextFormField, 'São Paulo'), findsOneWidget);
      expect(find.widgetWithText(TextFormField, 'SP'), findsOneWidget);
      expect(find.textContaining('Marcador posicionado pelo endereço'), findsOneWidget);

      await tester.enterText(find.widgetWithText(TextFormField, 'Número'), '1000');
      final e = chave.currentState!.valor()!;
      expect((e.latitude, e.longitude, e.cidade, e.estado), (-23.5614, -46.6559, 'São Paulo', 'SP'));
    });

    testWidgets('CEP inexistente avisa e não marca o ponto', (tester) async {
      await montar(tester, BuscaEndereco(cliente: MockClient((_) async => _json({'erro': true})), geocodificador: (_) async => null));
      await tester.enterText(find.widgetWithText(TextFormField, 'CEP'), '99999999');
      await tester.pumpAndSettle();
      expect(find.textContaining('CEP não encontrado'), findsOneWidget);
      expect(find.text('Ponto marcado no mapa.'), findsNothing);
    });
  });
}
