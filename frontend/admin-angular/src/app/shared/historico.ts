import { Component, effect, inject, input, signal } from '@angular/core';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { RegistroAuditoria } from '../core/modelos';
import { DataHoraPipe, formatarDataHora } from './formatacao';

const ACOES: Record<string, string> = {
  USUARIO_APROVADO: 'Cadastro aprovado',
  USUARIO_REJEITADO: 'Cadastro rejeitado',
  CADASTRO_REENVIADO: 'Cadastro reenviado pelo usuário',
  USUARIO_BLOQUEADO: 'Conta bloqueada',
  USUARIO_DESATIVADO: 'Conta desativada',
  USUARIO_REATIVADO: 'Conta reativada',
  ADMINISTRADOR_PROVISIONADO: 'Administrador provisionado',
  SENHA_REDEFINIDA: 'Senha redefinida',
  REUSO_REFRESH_TOKEN_DETECTADO: 'Reutilização de sessão detectada',
  PARAMETRO_ALTERADO: 'Parâmetro alterado',
  CHAVE_ROTAS_DEFINIDA_ADMIN: 'Chave Google de rotas definida pelo administrador',
  CHAVE_ROTAS_REMOVIDA_ADMIN: 'Chave Google de rotas removida pelo administrador',
  VINCULO_APROVADO: 'Vínculo aprovado',
  TROCA_MOTORISTA_APROVADA: 'Troca de motorista aprovada',
  VINCULO_REJEITADO: 'Vínculo rejeitado',
  VINCULO_ENCERRADO: 'Vínculo encerrado',
  VINCULO_CANCELADO_DESATIVACAO: 'Solicitação cancelada (passageiro desativado)',
  EXPORTACAO_DADOS_TITULAR: 'Exportação de dados pelo titular',
  SOLICITACAO_TITULAR_CRIADA: 'Solicitação LGPD aberta',
  SOLICITACAO_TITULAR_CONCLUIDA: 'Solicitação LGPD concluída',
};

export function rotuloAcao(acao: string): string {
  return ACOES[acao] ?? acao;
}

const ISO_UTC = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?Z$/;

/** Converte o JSON de valores auditados em texto curto "campo: valor" (datas no fuso de São Paulo). */
export function resumirValores(json: string | null): string {
  if (!json) return '';
  try {
    const objeto = JSON.parse(json) as Record<string, unknown>;
    return Object.entries(objeto)
      .filter(([, v]) => v !== null && v !== undefined)
      .map(([k, v]) => {
        if (typeof v === 'string' && ISO_UTC.test(v)) return `${k}: ${formatarDataHora(v)}`;
        return `${k}: ${typeof v === 'object' ? JSON.stringify(v) : String(v)}`;
      })
      .join(' · ');
  } catch {
    return json;
  }
}

/** Histórico de auditoria de uma entidade (spec 11: detalhe com histórico; registro de operador e data). */
@Component({
  selector: 'rv-historico',
  imports: [DataHoraPipe],
  template: `
    @if (registros().length === 0) {
      <p class="vazio">Sem registros de auditoria.</p>
    } @else {
      <ol class="linha-do-tempo">
        @for (r of registros(); track r.id) {
          <li>
            <div class="cabecalho"><strong>{{ acao(r.acao) }}</strong><span>{{ r.dataHora | dataHora }}</span></div>
            <div class="detalhe">
              {{ r.usuarioId === null ? 'Sistema' : 'Usuário #' + r.usuarioId }}
              @if (r.motivo) { · Motivo: {{ r.motivo }} }
            </div>
            @if (r.valoresAnteriores || r.valoresNovos) {
              <div class="valores">{{ resumir(r.valoresAnteriores) }} → {{ resumir(r.valoresNovos) }}</div>
            }
          </li>
        }
      </ol>
    }
  `,
  styles: `
    .linha-do-tempo { list-style: none; padding: 0; margin: 0; }
    li { padding: 10px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    li:last-child { border-bottom: 0; }
    .cabecalho { display: flex; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
    .cabecalho span, .detalhe, .valores { font-size: 13px; color: var(--mat-sys-on-surface-variant); }
    .valores { font-family: monospace; overflow-wrap: anywhere; }
    .vazio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class HistoricoComponent {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);

  readonly entidade = input.required<string>();
  readonly entidadeId = input.required<string | number>();
  /** Incrementar para recarregar após uma ação. */
  readonly versao = input(0);

  protected readonly registros = signal<RegistroAuditoria[]>([]);
  protected readonly acao = rotuloAcao;
  protected readonly resumir = resumirValores;

  constructor() {
    effect(() => {
      this.versao();
      this.api
        .auditoria({ entidade: this.entidade(), entidadeId: String(this.entidadeId()), pagina: 1, tamanhoPagina: 50 })
        .subscribe({ next: (p) => this.registros.set(p.itens), error: (e: unknown) => this.feedback.erro(e) });
    });
  }
}
