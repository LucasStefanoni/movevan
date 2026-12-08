import 'api.dart';
import 'modelos.dart';

/// Chamadas tipadas da API usadas pelo app (responsável e motorista).
class MoveVanApi {
  MoveVanApi(this._api);

  final ApiClient _api;

  // ---------------------------------------------------------------- autenticação e perfil
  Future<List<DocumentoLegal>> documentosVigentes() async =>
      ((await _api.getPublico('/legal/documentos-vigentes')) as List).map((e) => DocumentoLegal.fromJson(e)).toList();

  Future<void> registrar({
    required TipoUsuario tipo,
    required String nome,
    required String email,
    required String cpf,
    required String telefone,
    required String senha,
    required List<int> documentosAceitos,
  }) =>
      _api.postPublico('/auth/register', {
        'tipoUsuario': tipo.name,
        'nomeCompleto': nome,
        'email': email,
        'cpf': cpf,
        'telefone': telefone,
        'senha': senha,
        'documentosAceitos': documentosAceitos,
      });

  Future<Tokens> login(String email, String senha) async => Tokens.fromJson(
      await _api.postPublico('/auth/login', {'email': email, 'senha': senha, 'dispositivo': 'App MoveVan'}) as Map<String, dynamic>);

  Future<void> logout() => _api.post('/auth/logout');

  Future<void> esqueciSenha(String email) => _api.postPublico('/auth/password/forgot', {'email': email});

  Future<void> redefinirSenha(String token, String novaSenha) =>
      _api.postPublico('/auth/password/reset', {'token': token, 'novaSenha': novaSenha});

  Future<Perfil> perfil() async => Perfil.fromJson(await _api.get('/me') as Map<String, dynamic>);

  Future<Perfil> atualizarPerfil({String? nome, String? telefone}) async =>
      Perfil.fromJson(await _api.patch('/me', {'nomeCompleto': nome, 'telefone': telefone}) as Map<String, dynamic>);

  Future<Perfil> reenviarCadastro({required String nome, required String cpf, required String telefone}) async =>
      Perfil.fromJson(await _api.post('/me/reenviar-cadastro', {'nomeCompleto': nome, 'cpf': cpf, 'telefone': telefone})
          as Map<String, dynamic>);

  // ---------------------------------------------------------------- responsável
  Future<List<Passageiro>> passageiros() async =>
      ((await _api.get('/passageiros')) as List).map((e) => Passageiro.fromJson(e)).toList();

  Future<Passageiro> passageiro(int id) async => Passageiro.fromJson(await _api.get('/passageiros/$id') as Map<String, dynamic>);

  Future<Passageiro> criarPassageiro(String nome, DateTime nascimento, Endereco endereco) async =>
      Passageiro.fromJson(await _api.post('/passageiros', {
        'nomeCompleto': nome,
        'dataNascimento': _data(nascimento),
        'endereco': endereco.toJson(),
      }) as Map<String, dynamic>);

  Future<Passageiro> atualizarPassageiro(int id, String nome, DateTime nascimento) async => Passageiro.fromJson(
      await _api.put('/passageiros/$id', {'nomeCompleto': nome, 'dataNascimento': _data(nascimento)}) as Map<String, dynamic>);

  Future<void> salvarEndereco(int passageiroId, Endereco endereco, {required bool novo}) => novo
      ? _api.post('/passageiros/$passageiroId/endereco', endereco.toJson())
      : _api.put('/passageiros/$passageiroId/endereco', endereco.toJson());

  Future<void> desativarPassageiro(int id) => _api.patch('/passageiros/$id/desativar');

  Future<List<Vinculo>> vinculos() async => ((await _api.get('/vinculos')) as List).map((e) => Vinculo.fromJson(e)).toList();

  Future<Vinculo> solicitarVinculo(int passageiroId, String codigo) async => Vinculo.fromJson(
      await _api.post('/vinculos', {'passageiroId': passageiroId, 'codigoMotorista': codigo}) as Map<String, dynamic>);

  Future<void> cancelarSolicitacao(int vinculoId) => _api.patch('/vinculos/$vinculoId/cancelar');

  Future<List<Acompanhamento>> acompanhamentosAbertos() async =>
      ((await _api.get('/acompanhamentos')) as List).map((e) => Acompanhamento.fromJson(e)).toList();

  Future<Acompanhamento> acompanhamento(int id) async =>
      Acompanhamento.fromJson(await _api.get('/acompanhamentos/$id') as Map<String, dynamic>);

  Future<Acompanhamento> iniciarAcompanhamento(int passageiroId) async =>
      Acompanhamento.fromJson(await _api.post('/acompanhamentos', {'passageiroId': passageiroId}) as Map<String, dynamic>);

  Future<Acompanhamento> acaoAcompanhamento(int id, String acao) async =>
      Acompanhamento.fromJson(await _api.post('/acompanhamentos/$id/$acao') as Map<String, dynamic>);

  // ---------------------------------------------------------------- motorista
  Future<Veiculo?> veiculo() async {
    try {
      return Veiculo.fromJson(await _api.get('/motorista/veiculo') as Map<String, dynamic>);
    } on ApiException catch (e) {
      if (e.status == 404) return null;
      rethrow;
    }
  }

  Future<Veiculo> salvarVeiculo(String modelo, String placa, int ano, String cor) async => Veiculo.fromJson(
      await _api.put('/motorista/veiculo', {'modelo': modelo, 'placa': placa, 'ano': ano, 'cor': cor}) as Map<String, dynamic>);

  /// Chave Google própria do motorista para a previsão de chegada. A API nunca devolve a chave, só o final.
  Future<ChaveRotas> chaveRotas() async => ChaveRotas.fromJson(await _api.get('/motorista/chave-rotas') as Map<String, dynamic>);

  Future<ChaveRotas> salvarChaveRotas(String chave) async =>
      ChaveRotas.fromJson(await _api.put('/motorista/chave-rotas', {'chave': chave}) as Map<String, dynamic>);

  Future<void> removerChaveRotas() => _api.delete('/motorista/chave-rotas');

  Future<Compartilhamento> iniciarCompartilhamento() async =>
      Compartilhamento.fromJson(await _api.post('/motorista/compartilhamentos/iniciar') as Map<String, dynamic>);

  Future<Compartilhamento?> compartilhamentoAtual() async {
    try {
      return Compartilhamento.fromJson(await _api.get('/motorista/compartilhamentos/atual') as Map<String, dynamic>);
    } on ApiException catch (e) {
      if (e.status == 404) return null;
      rethrow;
    }
  }

  /// Envia um lote (até 30 pontos). Retorna quantos foram aceitos.
  Future<int> enviarLocalizacoes(int sessaoId, List<Map<String, dynamic>> pontos) async {
    final r = await _api.post('/motorista/compartilhamentos/$sessaoId/localizacoes', {'pontos': pontos}) as Map<String, dynamic>;
    return r['aceitos'] as int;
  }

  Future<void> encerrarCompartilhamento(int sessaoId) => _api.post('/motorista/compartilhamentos/$sessaoId/encerrar');

  // ---------------------------------------------------------------- notificações e LGPD
  Future<List<Notificacao>> notificacoes() async {
    final pagina = await _api.get('/notificacoes?tamanhoPagina=50') as Map<String, dynamic>;
    return (pagina['itens'] as List).map((e) => Notificacao.fromJson(e)).toList();
  }

  Future<void> marcarLida(int id) => _api.patch('/notificacoes/$id/lida');

  Future<void> registrarDispositivo(String token, String plataforma) =>
      _api.post('/dispositivos', {'token': token, 'plataforma': plataforma});

  Future<Map<String, dynamic>> exportarDados() async => await _api.get('/me/exportacao') as Map<String, dynamic>;

  Future<List<SolicitacaoTitular>> solicitacoesTitular() async =>
      ((await _api.get('/me/solicitacoes-titular')) as List).map((e) => SolicitacaoTitular.fromJson(e)).toList();

  Future<void> solicitarDireito(String tipo, String? detalhes) =>
      _api.post('/me/solicitacoes-titular', {'tipo': tipo, 'detalhes': detalhes});

  static String _data(DateTime d) =>
      '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';
}
