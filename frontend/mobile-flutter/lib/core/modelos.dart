// Contratos da API MoveVan (/api/v1). Datas chegam em UTC (ISO 8601) e são exibidas no horário local.
// Os enums usam os mesmos nomes da API (MAIÚSCULAS) para serialização direta.
// ignore_for_file: constant_identifier_names

DateTime? _data(Object? v) => v == null ? null : DateTime.parse(v as String).toLocal();
double? _num(Object? v) => v == null ? null : (v as num).toDouble();

enum TipoUsuario { RESPONSAVEL, MOTORISTA, ADMINISTRADOR }

enum StatusCadastro { PENDENTE, APROVADO, REJEITADO, BLOQUEADO, DESATIVADO }

enum StatusVinculo { PENDENTE, APROVADO, REJEITADO, CANCELADO, ENCERRADO }

enum StatusAcompanhamento { AGUARDANDO_MOTORISTA, ACOMPANHANDO, ENCERRADO, CANCELADO }

T _enum<T extends Enum>(List<T> valores, Object? nome) => valores.byName(nome as String);

class Tokens {
  Tokens({required this.accessToken, required this.refreshToken, required this.tipoUsuario, required this.statusCadastro});

  factory Tokens.fromJson(Map<String, dynamic> j) => Tokens(
        accessToken: j['accessToken'] as String,
        refreshToken: j['refreshToken'] as String,
        tipoUsuario: _enum(TipoUsuario.values, j['tipoUsuario']),
        statusCadastro: _enum(StatusCadastro.values, j['statusCadastro']),
      );

  final String accessToken;
  final String refreshToken;
  final TipoUsuario tipoUsuario;
  final StatusCadastro statusCadastro;
}

class Perfil {
  Perfil({
    required this.id,
    required this.nomeCompleto,
    required this.email,
    required this.cpf,
    required this.telefone,
    required this.tipoUsuario,
    required this.statusCadastro,
    required this.motivoReprovacao,
    required this.codigoMotorista,
  });

  factory Perfil.fromJson(Map<String, dynamic> j) => Perfil(
        id: j['id'] as int,
        nomeCompleto: j['nomeCompleto'] as String,
        email: j['email'] as String,
        cpf: j['cpf'] as String,
        telefone: j['telefone'] as String?,
        tipoUsuario: _enum(TipoUsuario.values, j['tipoUsuario']),
        statusCadastro: _enum(StatusCadastro.values, j['statusCadastro']),
        motivoReprovacao: j['motivoReprovacao'] as String?,
        codigoMotorista: j['codigoMotorista'] as String?,
      );

  final int id;
  final String nomeCompleto;
  final String email;
  final String cpf;
  final String? telefone;
  final TipoUsuario tipoUsuario;
  final StatusCadastro statusCadastro;
  final String? motivoReprovacao;
  final String? codigoMotorista;
}

class DocumentoLegal {
  DocumentoLegal({required this.id, required this.tipo, required this.versao, required this.conteudo});

  factory DocumentoLegal.fromJson(Map<String, dynamic> j) => DocumentoLegal(
        id: j['id'] as int,
        tipo: j['tipoDocumento'] as String,
        versao: j['versao'] as String,
        conteudo: j['conteudo'] as String,
      );

  final int id;
  final String tipo;
  final String versao;
  final String conteudo;

  String get titulo => tipo == 'TERMOS_USO' ? 'Termos de Uso' : 'Política de Privacidade';
}

class Endereco {
  Endereco({
    required this.cep,
    required this.logradouro,
    required this.numero,
    this.complemento,
    required this.bairro,
    required this.cidade,
    required this.estado,
    this.condominio,
    this.bloco,
    this.unidade,
    this.referencia,
    required this.latitude,
    required this.longitude,
  });

  factory Endereco.fromJson(Map<String, dynamic> j) => Endereco(
        cep: j['cep'] as String,
        logradouro: j['logradouro'] as String,
        numero: j['numero'] as String,
        complemento: j['complemento'] as String?,
        bairro: j['bairro'] as String,
        cidade: j['cidade'] as String,
        estado: j['estado'] as String,
        condominio: j['condominio'] as String?,
        bloco: j['bloco'] as String?,
        unidade: j['unidade'] as String?,
        referencia: j['referencia'] as String?,
        latitude: _num(j['latitude'])!,
        longitude: _num(j['longitude'])!,
      );

  final String cep;
  final String logradouro;
  final String numero;
  final String? complemento;
  final String bairro;
  final String cidade;
  final String estado;
  final String? condominio;
  final String? bloco;
  final String? unidade;
  final String? referencia;
  final double latitude;
  final double longitude;

  Map<String, dynamic> toJson() => {
        'cep': cep,
        'logradouro': logradouro,
        'numero': numero,
        'complemento': complemento,
        'bairro': bairro,
        'cidade': cidade,
        'estado': estado,
        'pais': 'BR',
        'condominio': condominio,
        'bloco': bloco,
        'unidade': unidade,
        'referencia': referencia,
        'latitude': latitude,
        'longitude': longitude,
      };

  String get resumo => '$logradouro, $numero${complemento == null ? '' : ' - $complemento'} · $bairro · $cidade/$estado';
}

class Passageiro {
  Passageiro({required this.id, required this.nomeCompleto, required this.dataNascimento, required this.ativo, this.endereco});

  factory Passageiro.fromJson(Map<String, dynamic> j) => Passageiro(
        id: j['id'] as int,
        nomeCompleto: j['nomeCompleto'] as String,
        dataNascimento: DateTime.parse(j['dataNascimento'] as String),
        ativo: j['ativo'] as bool,
        endereco: j['endereco'] == null ? null : Endereco.fromJson(j['endereco'] as Map<String, dynamic>),
      );

  final int id;
  final String nomeCompleto;
  final DateTime dataNascimento;
  final bool ativo;
  final Endereco? endereco;
}

class MotoristaDoVinculo {
  MotoristaDoVinculo({required this.nomeCompleto, this.telefone, this.veiculo});

  factory MotoristaDoVinculo.fromJson(Map<String, dynamic> j) => MotoristaDoVinculo(
        nomeCompleto: j['nomeCompleto'] as String,
        telefone: j['telefone'] as String?,
        veiculo: j['veiculo'] == null
            ? null
            : '${j['veiculo']['modelo']} · ${j['veiculo']['cor']} · ${j['veiculo']['placa']}',
      );

  final String nomeCompleto;
  final String? telefone;
  final String? veiculo;
}

class Vinculo {
  Vinculo({
    required this.id,
    required this.passageiroId,
    required this.passageiroNome,
    required this.codigoMotorista,
    required this.status,
    required this.dataSolicitacao,
    this.motivoRejeicao,
    this.motivoEncerramento,
    this.motorista,
  });

  factory Vinculo.fromJson(Map<String, dynamic> j) => Vinculo(
        id: j['id'] as int,
        passageiroId: j['passageiroId'] as int,
        passageiroNome: j['passageiroNome'] as String,
        codigoMotorista: j['codigoMotorista'] as String,
        status: _enum(StatusVinculo.values, j['status']),
        dataSolicitacao: _data(j['dataSolicitacao'])!,
        motivoRejeicao: j['motivoRejeicao'] as String?,
        motivoEncerramento: j['motivoEncerramento'] as String?,
        motorista: j['motorista'] == null ? null : MotoristaDoVinculo.fromJson(j['motorista'] as Map<String, dynamic>),
      );

  final int id;
  final int passageiroId;
  final String passageiroNome;
  final String codigoMotorista;
  final StatusVinculo status;
  final DateTime dataSolicitacao;
  final String? motivoRejeicao;
  final String? motivoEncerramento;
  final MotoristaDoVinculo? motorista;
}

class PosicaoMotorista {
  PosicaoMotorista({required this.compartilhando, required this.desatualizada, this.latitude, this.longitude, this.dataCaptura});

  factory PosicaoMotorista.fromJson(Map<String, dynamic> j) => PosicaoMotorista(
        compartilhando: j['compartilhando'] as bool,
        desatualizada: j['desatualizada'] as bool,
        latitude: _num(j['latitude']),
        longitude: _num(j['longitude']),
        dataCaptura: _data(j['dataCaptura']),
      );

  final bool compartilhando;
  final bool desatualizada;
  final double? latitude;
  final double? longitude;
  final DateTime? dataCaptura;
}

class Acompanhamento {
  Acompanhamento({
    required this.id,
    required this.passageiroId,
    required this.passageiroNome,
    required this.status,
    required this.dataInicio,
    required this.destinoLatitude,
    required this.destinoLongitude,
    required this.destinoEndereco,
    required this.gpsDisponivel,
    required this.etaConfiavel,
    this.motivoEncerramento,
    this.motorista,
    this.etaMinutos,
    this.confirmacaoEsperaSolicitadaEm,
  });

  factory Acompanhamento.fromJson(Map<String, dynamic> j) {
    final destino = j['destino'] as Map<String, dynamic>;
    return Acompanhamento(
      id: j['id'] as int,
      passageiroId: j['passageiroId'] as int,
      passageiroNome: j['passageiroNome'] as String,
      status: _enum(StatusAcompanhamento.values, j['status']),
      motivoEncerramento: j['motivoEncerramento'] as String?,
      dataInicio: _data(j['dataInicio'])!,
      destinoLatitude: _num(destino['latitude'])!,
      destinoLongitude: _num(destino['longitude'])!,
      destinoEndereco: destino['enderecoSnapshot'] as String,
      motorista: j['motorista'] == null ? null : PosicaoMotorista.fromJson(j['motorista'] as Map<String, dynamic>),
      gpsDisponivel: j['gpsDisponivel'] as bool,
      etaMinutos: j['etaMinutos'] as int?,
      etaConfiavel: j['etaConfiavel'] as bool,
      confirmacaoEsperaSolicitadaEm: _data(j['confirmacaoEsperaSolicitadaEm']),
    );
  }

  final int id;
  final int passageiroId;
  final String passageiroNome;
  final StatusAcompanhamento status;
  final String? motivoEncerramento;
  final DateTime dataInicio;
  final double destinoLatitude;
  final double destinoLongitude;
  final String destinoEndereco;
  final PosicaoMotorista? motorista;
  final bool gpsDisponivel;
  final int? etaMinutos;
  final bool etaConfiavel;
  final DateTime? confirmacaoEsperaSolicitadaEm;

  bool get aberto => status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || status == StatusAcompanhamento.ACOMPANHANDO;
}

class Veiculo {
  Veiculo({required this.modelo, required this.placa, required this.ano, required this.cor});

  factory Veiculo.fromJson(Map<String, dynamic> j) =>
      Veiculo(modelo: j['modelo'] as String, placa: j['placa'] as String, ano: j['ano'] as int, cor: j['cor'] as String);

  final String modelo;
  final String placa;
  final int ano;
  final String cor;
}

class Compartilhamento {
  Compartilhamento({required this.id, required this.ativo, required this.intervaloEnvioSegundos});

  factory Compartilhamento.fromJson(Map<String, dynamic> j) => Compartilhamento(
        id: j['id'] as int,
        ativo: j['status'] == 'ATIVA',
        intervaloEnvioSegundos: j['intervaloEnvioSegundos'] as int,
      );

  final int id;
  final bool ativo;
  final int intervaloEnvioSegundos;
}

class Notificacao {
  Notificacao({required this.id, required this.titulo, required this.mensagem, required this.dataCriacao, this.dataLeitura});

  factory Notificacao.fromJson(Map<String, dynamic> j) => Notificacao(
        id: j['id'] as int,
        titulo: j['titulo'] as String,
        mensagem: j['mensagem'] as String,
        dataCriacao: _data(j['dataCriacao'])!,
        dataLeitura: _data(j['dataLeitura']),
      );

  final int id;
  final String titulo;
  final String mensagem;
  final DateTime dataCriacao;
  final DateTime? dataLeitura;
}

class SolicitacaoTitular {
  SolicitacaoTitular({required this.id, required this.tipo, required this.status, required this.dataSolicitacao, this.resposta});

  factory SolicitacaoTitular.fromJson(Map<String, dynamic> j) => SolicitacaoTitular(
        id: j['id'] as int,
        tipo: j['tipo'] as String,
        status: j['status'] as String,
        dataSolicitacao: _data(j['dataSolicitacao'])!,
        resposta: j['resposta'] as String?,
      );

  final int id;
  final String tipo;
  final String status;
  final DateTime dataSolicitacao;
  final String? resposta;
}

/// Chave Google (Routes API) do motorista: só o estado e os 4 últimos caracteres.
class ChaveRotas {
  ChaveRotas({required this.configurada, this.final_, this.dataAtualizacao});

  factory ChaveRotas.fromJson(Map<String, dynamic> j) => ChaveRotas(
        configurada: j['configurada'] as bool,
        final_: j['final'] as String?,
        dataAtualizacao: j['dataAtualizacao'] == null ? null : DateTime.parse(j['dataAtualizacao'] as String),
      );

  final bool configurada;
  final String? final_;
  final DateTime? dataAtualizacao;
}
