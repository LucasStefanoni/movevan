import 'dart:convert';

import 'package:flutter/widgets.dart' show Locale;
import 'package:geocoding/geocoding.dart' as geo;
import 'package:http/http.dart' as http;

import 'formatacao.dart';

/// Endereço devolvido pela consulta de CEP (só o que o CEP informa; número e complemento são do usuário).
class EnderecoDoCep {
  const EnderecoDoCep({required this.logradouro, required this.bairro, required this.cidade, required this.uf});

  final String logradouro;
  final String bairro;
  final String cidade;
  final String uf;
}

/// Coordenada simples (evita depender do pacote de mapas aqui).
typedef Posicao = ({double latitude, double longitude});

/// Converte texto de endereço em coordenadas; devolve null quando não encontra.
typedef Geocodificador = Future<Posicao?> Function(String endereco);

/// Busca de endereço no cadastro do ponto de embarque (spec "Ponto de embarque": pesquisar, posicionar e arrastar).
/// - CEP → campos: ViaCEP (gratuito, sem chave).
/// - Endereço → posição inicial do marcador: geocodificador do próprio aparelho (gratuito, sem chave).
/// O usuário sempre confere e ajusta o marcador; a posição é só um ponto de partida. Ver `docs/decisoes.md`.
class BuscaEndereco {
  BuscaEndereco({http.Client? cliente, Geocodificador? geocodificador})
      : _cliente = cliente ?? http.Client(),
        _geocodificador = geocodificador ?? _geocodificadorDoAparelho;

  final http.Client _cliente;
  final Geocodificador _geocodificador;

  /// null quando o CEP não existe. Lança [BuscaCepFalhou] se o serviço não respondeu.
  Future<EnderecoDoCep?> porCep(String cep) async {
    final digitos = Fmt.somenteDigitos(cep);
    if (digitos.length != 8) return null;
    final http.Response r;
    try {
      r = await _cliente.get(Uri.https('viacep.com.br', '/ws/$digitos/json/')).timeout(const Duration(seconds: 8));
    } catch (_) {
      throw const BuscaCepFalhou();
    }
    if (r.statusCode == 400) return null; // formato recusado
    if (r.statusCode != 200) throw const BuscaCepFalhou();
    final Object? corpo;
    try {
      corpo = jsonDecode(utf8.decode(r.bodyBytes));
    } catch (_) {
      throw const BuscaCepFalhou();
    }
    if (corpo is! Map<String, dynamic> || corpo['erro'] != null) return null;
    final dados = corpo;
    String campo(String nome) => (dados[nome] as String? ?? '').trim();
    return EnderecoDoCep(logradouro: campo('logradouro'), bairro: campo('bairro'), cidade: campo('localidade'), uf: campo('uf'));
  }

  /// Posição aproximada do endereço; null se não encontrar ou se o aparelho não tiver geocodificador.
  Future<Posicao?> localizar({
    required String logradouro,
    String numero = '',
    String bairro = '',
    required String cidade,
    required String uf,
    String cep = '',
  }) async {
    final rua = [logradouro.trim(), numero.trim()].where((s) => s.isNotEmpty).join(', ');
    final partes = [rua, bairro.trim(), [cidade.trim(), uf.trim()].where((s) => s.isNotEmpty).join(' - '), Fmt.somenteDigitos(cep), 'Brasil']
        .where((s) => s.isNotEmpty);
    if (cidade.trim().isEmpty) return null;
    try {
      return await _geocodificador(partes.join(', ')).timeout(const Duration(seconds: 8));
    } catch (_) {
      return null;
    }
  }

  static Future<Posicao?> _geocodificadorDoAparelho(String endereco) async {
    final locais = await geo.Geocoding(locale: const Locale('pt', 'BR')).locationFromAddress(endereco);
    if (locais.isEmpty) return null;
    return (latitude: locais.first.latitude, longitude: locais.first.longitude);
  }
}

class BuscaCepFalhou implements Exception {
  const BuscaCepFalhou();
}
