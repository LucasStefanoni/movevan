import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CadastroDetalhe,
  ChaveRotas,
  CadastroResumo,
  DocumentoLegalAdmin,
  DecisaoCadastro,
  FiltroAuditoria,
  FiltroUsuarios,
  FiltroVinculos,
  Monitoramento,
  Pagina,
  Parametro,
  RegistroAuditoria,
  SolicitacaoTitular,
  StatusSolicitacaoTitular,
  TipoDocumentoLegal,
  TipoUsuario,
  VinculoDetalheAdmin,
  VinculoResumoAdmin,
} from './modelos';

const BASE = '/api/v1/admin';

/** Remove filtros vazios e monta a query string. */
export function parametros(filtro: object): HttpParams {
  let params = new HttpParams();
  for (const [chave, valor] of Object.entries(filtro)) {
    if (valor !== null && valor !== undefined && valor !== '') params = params.set(chave, String(valor));
  }
  return params;
}

/** Cliente das rotas administrativas. O administrador é identificado pelo JWT, nunca por ID enviado. */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);

  // ---------------------------------------------------------------- cadastros e contas
  cadastrosPendentes(tipoUsuario: TipoUsuario | null, pagina: number, tamanhoPagina: number): Observable<Pagina<CadastroResumo>> {
    return this.http.get<Pagina<CadastroResumo>>(`${BASE}/cadastros-pendentes`, {
      params: parametros({ tipoUsuario, pagina, tamanhoPagina }),
    });
  }

  usuarios(filtro: FiltroUsuarios): Observable<Pagina<CadastroResumo>> {
    return this.http.get<Pagina<CadastroResumo>>(`${BASE}/usuarios`, { params: parametros(filtro) });
  }

  usuario(id: number): Observable<CadastroDetalhe> {
    return this.http.get<CadastroDetalhe>(`${BASE}/usuarios/${id}`);
  }

  aprovarUsuario(id: number): Observable<DecisaoCadastro> {
    return this.http.post<DecisaoCadastro>(`${BASE}/usuarios/${id}/aprovar`, {});
  }

  rejeitarUsuario(id: number, motivo: string): Observable<DecisaoCadastro> {
    return this.http.post<DecisaoCadastro>(`${BASE}/usuarios/${id}/rejeitar`, { motivo });
  }

  alterarSituacaoUsuario(id: number, acao: 'bloquear' | 'desativar' | 'reativar', motivo: string): Observable<DecisaoCadastro> {
    return this.http.post<DecisaoCadastro>(`${BASE}/usuarios/${id}/${acao}`, { motivo });
  }

  // ---------------------------------------------------------------- chave de rotas do motorista
  chaveRotas(usuarioId: number): Observable<ChaveRotas> {
    return this.http.get<ChaveRotas>(`${BASE}/usuarios/${usuarioId}/chave-rotas`);
  }

  /** Valida no Google e grava; a resposta traz só o final da chave. */
  salvarChaveRotas(usuarioId: number, chave: string): Observable<ChaveRotas> {
    return this.http.put<ChaveRotas>(`${BASE}/usuarios/${usuarioId}/chave-rotas`, { chave });
  }

  removerChaveRotas(usuarioId: number): Observable<void> {
    return this.http.delete<void>(`${BASE}/usuarios/${usuarioId}/chave-rotas`);
  }

  // ---------------------------------------------------------------- vínculos
  vinculos(filtro: FiltroVinculos): Observable<Pagina<VinculoResumoAdmin>> {
    return this.http.get<Pagina<VinculoResumoAdmin>>(`${BASE}/vinculos`, { params: parametros(filtro) });
  }

  vinculo(id: number): Observable<VinculoDetalheAdmin> {
    return this.http.get<VinculoDetalheAdmin>(`${BASE}/vinculos/${id}`);
  }

  decidirVinculo(id: number, acao: 'aprovar' | 'rejeitar' | 'encerrar', motivo?: string): Observable<VinculoDetalheAdmin> {
    return this.http.post<VinculoDetalheAdmin>(`${BASE}/vinculos/${id}/${acao}`, motivo === undefined ? {} : { motivo });
  }

  // ---------------------------------------------------------------- parâmetros, auditoria e monitoramento
  parametros(): Observable<Parametro[]> {
    return this.http.get<Parametro[]>(`${BASE}/parametros`);
  }

  atualizarParametros(alteracoes: { chave: string; valor: string; motivo: string }[]): Observable<Parametro[]> {
    return this.http.put<Parametro[]>(`${BASE}/parametros`, alteracoes);
  }

  auditoria(filtro: FiltroAuditoria): Observable<Pagina<RegistroAuditoria>> {
    return this.http.get<Pagina<RegistroAuditoria>>(`${BASE}/auditoria`, { params: parametros(filtro) });
  }

  // ---------------------------------------------------------------- LGPD
  solicitacoesTitular(status: StatusSolicitacaoTitular | null, pagina: number, tamanhoPagina: number): Observable<Pagina<SolicitacaoTitular>> {
    return this.http.get<Pagina<SolicitacaoTitular>>(`${BASE}/solicitacoes-titular`, { params: parametros({ status, pagina, tamanhoPagina }) });
  }

  concluirSolicitacaoTitular(id: number, atendida: boolean, resposta: string): Observable<SolicitacaoTitular> {
    return this.http.post<SolicitacaoTitular>(`${BASE}/solicitacoes-titular/${id}/concluir`, { atendida, resposta });
  }

  monitoramento(): Observable<Monitoramento> {
    return this.http.get<Monitoramento>(`${BASE}/monitoramento`);
  }

  // ---------------------------------------------------------------- documentos legais
  documentosLegais(): Observable<DocumentoLegalAdmin[]> {
    return this.http.get<DocumentoLegalAdmin[]>(`${BASE}/documentos-legais`);
  }

  publicarDocumentoLegal(tipoDocumento: TipoDocumentoLegal, versao: string, conteudo: string): Observable<DocumentoLegalAdmin> {
    return this.http.post<DocumentoLegalAdmin>(`${BASE}/documentos-legais`, { tipoDocumento, versao, conteudo });
  }
}
