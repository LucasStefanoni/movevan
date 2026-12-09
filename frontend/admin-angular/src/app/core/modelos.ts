// Contratos da API MoveVan (/api/v1). Espelham os DTOs do backend; datas chegam em UTC (ISO 8601).

export type TipoUsuario = 'RESPONSAVEL' | 'MOTORISTA' | 'ADMINISTRADOR';
export type StatusCadastro = 'PENDENTE' | 'APROVADO' | 'REJEITADO' | 'BLOQUEADO' | 'DESATIVADO';
export type StatusVinculo = 'PENDENTE' | 'APROVADO' | 'REJEITADO' | 'CANCELADO' | 'ENCERRADO';
export type OrdemUsuarios = 'RECENTES' | 'ANTIGOS' | 'NOME';
export type OrdemVinculos = 'ANTIGOS' | 'RECENTES';

export interface Pagina<T> {
  itens: T[];
  pagina: number;
  tamanhoPagina: number;
  total: number;
}

export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
  correlationId?: string;
}

export interface TokensResponse {
  accessToken: string;
  accessTokenExpiraEm: string;
  refreshToken: string;
  refreshTokenExpiraEm: string;
  tipoUsuario: TipoUsuario;
  statusCadastro: StatusCadastro;
}

export interface Perfil {
  id: number;
  nomeCompleto: string;
  email: string;
  cpf: string;
  telefone: string | null;
  tipoUsuario: TipoUsuario;
  statusCadastro: StatusCadastro;
  motivoReprovacao: string | null;
  dataCadastro: string;
  codigoMotorista: string | null;
}

export interface CadastroResumo {
  id: number;
  nomeCompleto: string;
  email: string;
  cpf: string;
  telefone: string | null;
  tipoUsuario: TipoUsuario;
  statusCadastro: StatusCadastro;
  dataCadastro: string;
}

export interface CadastroDetalhe extends CadastroResumo {
  dataAprovacao: string | null;
  aprovadoPorUsuarioId: number | null;
  dataRejeicao: string | null;
  rejeitadoPorUsuarioId: number | null;
  motivoReprovacao: string | null;
  codigoMotorista: string | null;
}

export interface DecisaoCadastro {
  id: number;
  statusCadastro: StatusCadastro;
  codigoMotorista: string | null;
}

export interface VinculoResumoAdmin {
  id: number;
  status: StatusVinculo;
  dataSolicitacao: string;
  passageiroId: number;
  passageiroNome: string;
  responsavelUsuarioId: number;
  responsavelNome: string;
  motoristaId: number;
  motoristaNome: string;
  codigoMotorista: string;
  ehTroca: boolean;
}

export interface PessoaAdmin {
  usuarioId: number;
  nomeCompleto: string;
  email: string;
  telefone: string | null;
  statusCadastro: StatusCadastro;
}

export interface Endereco {
  cep: string;
  logradouro: string;
  numero: string;
  complemento: string | null;
  bairro: string;
  cidade: string;
  estado: string;
  pais: string;
  condominio: string | null;
  bloco: string | null;
  unidade: string | null;
  referencia: string | null;
  latitude: number;
  longitude: number;
  dataAtualizacao: string;
}

export interface PassageiroAdmin {
  id: number;
  nomeCompleto: string;
  dataNascimento: string;
  ativo: boolean;
  endereco: Endereco | null;
}

export interface VeiculoResumo {
  modelo: string;
  cor: string;
  placa: string;
}

export interface MotoristaAdmin {
  motoristaId: number;
  usuario: PessoaAdmin;
  codigoMotorista: string;
  veiculo: VeiculoResumo | null;
  vinculosAtivos: number;
  capacidade: number;
}

export interface VinculoAtual {
  id: number;
  motoristaId: number;
  motoristaNome: string;
  codigoMotorista: string;
  dataAprovacao: string | null;
}

export interface VinculoDetalheAdmin {
  id: number;
  status: StatusVinculo;
  dataSolicitacao: string;
  passageiro: PassageiroAdmin;
  responsavel: PessoaAdmin;
  motorista: MotoristaAdmin;
  vinculoAtualDoPassageiro: VinculoAtual | null;
  ehTroca: boolean;
  dataAprovacao: string | null;
  aprovadoPorUsuarioId: number | null;
  vinculoSubstituidoId: number | null;
  dataRejeicao: string | null;
  rejeitadoPorUsuarioId: number | null;
  motivoRejeicao: string | null;
  dataCancelamento: string | null;
  dataEncerramento: string | null;
  encerradoPorUsuarioId: number | null;
  motivoEncerramento: string | null;
}

export interface Parametro {
  chave: string;
  valor: string;
  descricao: string;
  dataAtualizacao: string | null;
  atualizadoPorUsuarioId: number | null;
}

export interface RegistroAuditoria {
  id: number;
  usuarioId: number | null;
  acao: string;
  entidade: string;
  entidadeId: string;
  dataHora: string;
  valoresAnteriores: string | null;
  valoresNovos: string | null;
  motivo: string | null;
  correlationId: string | null;
}

export interface Monitoramento {
  outboxPendentes: number;
  outboxComFalha: number;
  outboxPendenteMaisAntigo: string | null;
  notificacoesPendentes: number;
  notificacoesComFalha: number;
  provedorPush: string;
  provedorRotas: string;
}

export type TipoSolicitacaoTitular = 'EXCLUSAO' | 'CORRECAO' | 'REVOGACAO_CONSENTIMENTO' | 'INFORMACAO';
export type StatusSolicitacaoTitular = 'ABERTA' | 'ATENDIDA' | 'RECUSADA';

export interface SolicitacaoTitular {
  id: number;
  usuarioId: number;
  nomeCompleto: string;
  email: string;
  tipo: TipoSolicitacaoTitular;
  detalhes: string | null;
  status: StatusSolicitacaoTitular;
  dataSolicitacao: string;
  dataConclusao: string | null;
  concluidaPorUsuarioId: number | null;
  resposta: string | null;
}

export interface FiltroUsuarios {
  status?: StatusCadastro | null;
  tipoUsuario?: TipoUsuario | null;
  busca?: string | null;
  ordem?: OrdemUsuarios;
  pagina: number;
  tamanhoPagina: number;
}

export interface FiltroVinculos {
  status?: StatusVinculo | null;
  codigoMotorista?: string | null;
  passageiroId?: number | null;
  motoristaId?: number | null;
  ordem?: OrdemVinculos;
  pagina: number;
  tamanhoPagina: number;
}

export interface FiltroAuditoria {
  entidade?: string | null;
  entidadeId?: string | null;
  acao?: string | null;
  usuarioId?: number | null;
  de?: string | null;
  ate?: string | null;
  pagina: number;
  tamanhoPagina: number;
}

export type TipoDocumentoLegal = 'TERMOS_USO' | 'POLITICA_PRIVACIDADE';

/** Documento legal como o administrador vê: todas as versões, vigente ou não. */
export interface DocumentoLegalAdmin {
  id: number;
  tipoDocumento: TipoDocumentoLegal;
  versao: string;
  dataPublicacao: string;
  ativo: boolean;
  conteudo: string;
}

/** Documento vigente, público (GET /api/v1/legal/documentos-vigentes). */
export interface DocumentoLegalVigente {
  id: number;
  tipoDocumento: TipoDocumentoLegal;
  versao: string;
  dataPublicacao: string;
  conteudo: string;
}

/** Chave Google (Routes API) do motorista: nunca vem a chave, só se está configurada e os 4 últimos caracteres. */
export interface ChaveRotas {
  configurada: boolean;
  final: string | null;
  dataAtualizacao: string | null;
}
