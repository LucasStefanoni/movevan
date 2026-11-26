import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatExpansionModule } from '@angular/material/expansion';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { finalize } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { Pagina, RegistroAuditoria } from '../core/modelos';
import { DataHoraPipe } from '../shared/formatacao';
import { resumirValores, rotuloAcao } from '../shared/historico';

/** Consulta de auditoria (spec 21). Somente leitura: registros não podem ser alterados nem apagados. */
@Component({
  selector: 'rv-auditoria',
  imports: [MatExpansionModule, MatPaginatorModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule,
    MatProgressBarModule, FormsModule, DataHoraPipe],
  template: `
    <h1>Auditoria</h1>
    <form class="filtros" (ngSubmit)="irParaPrimeira()">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Entidade</mat-label>
        <mat-select [(ngModel)]="entidade" name="entidade">
          <mat-option [value]="null">Todas</mat-option>
          @for (e of entidades; track e.valor) { <mat-option [value]="e.valor">{{ e.rotulo }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic" class="estreito">
        <mat-label>ID da entidade</mat-label>
        <input matInput [(ngModel)]="entidadeId" name="entidadeId" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Ação</mat-label>
        <mat-select [(ngModel)]="acao" name="acao">
          <mat-option [value]="null">Todas</mat-option>
          @for (a of acoes; track a) { <mat-option [value]="a">{{ rotular(a) }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic" class="estreito">
        <mat-label>De</mat-label>
        <input matInput type="date" [(ngModel)]="de" name="de" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic" class="estreito">
        <mat-label>Até</mat-label>
        <input matInput type="date" [(ngModel)]="ate" name="ate" />
      </mat-form-field>
      <button mat-flat-button type="submit">Filtrar</button>
    </form>

    @if (carregando()) { <mat-progress-bar mode="indeterminate" /> }
    <mat-accordion multi>
      @for (r of pagina()?.itens ?? []; track r.id) {
        <mat-expansion-panel>
          <mat-expansion-panel-header>
            <mat-panel-title>{{ rotular(r.acao) }}</mat-panel-title>
            <mat-panel-description>{{ r.dataHora | dataHora }} · {{ rotuloEntidade(r.entidade) }} #{{ r.entidadeId }}</mat-panel-description>
          </mat-expansion-panel-header>
          <dl>
            <dt>Autor</dt><dd>{{ r.usuarioId === null ? 'Sistema' : 'Usuário #' + r.usuarioId }}</dd>
            @if (r.motivo) { <dt>Motivo</dt><dd>{{ r.motivo }}</dd> }
            @if (r.valoresAnteriores) { <dt>Antes</dt><dd><code>{{ resumir(r.valoresAnteriores) }}</code></dd> }
            @if (r.valoresNovos) { <dt>Depois</dt><dd><code>{{ resumir(r.valoresNovos) }}</code></dd> }
            @if (r.correlationId) { <dt>Correlation ID</dt><dd><code>{{ r.correlationId }}</code></dd> }
          </dl>
        </mat-expansion-panel>
      } @empty {
        @if (!carregando()) { <p class="vazio">Nenhum registro encontrado.</p> }
      }
    </mat-accordion>
    <mat-paginator [length]="pagina()?.total ?? 0" [pageIndex]="indice()" [pageSize]="tamanho()" [pageSizeOptions]="[20, 50, 100]"
                   (page)="mudarPagina($event)" />
  `,
  styles: `
    .estreito { width: 160px; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 6px 16px; margin: 0; }
    dt { color: var(--mat-sys-on-surface-variant); }
    dd { margin: 0; overflow-wrap: anywhere; }
    .vazio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class AuditoriaPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);

  protected readonly entidades = [
    { valor: 'Usuario', rotulo: 'Conta' },
    { valor: 'VinculoMotoristaPassageiro', rotulo: 'Vínculo' },
    { valor: 'ParametroSistema', rotulo: 'Parâmetro' },
    { valor: 'SessaoAutenticacao', rotulo: 'Sessão' },
  ];
  protected readonly acoes = [
    'USUARIO_APROVADO', 'USUARIO_REJEITADO', 'CADASTRO_REENVIADO', 'USUARIO_BLOQUEADO', 'USUARIO_DESATIVADO',
    'USUARIO_REATIVADO', 'VINCULO_APROVADO', 'TROCA_MOTORISTA_APROVADA', 'VINCULO_REJEITADO', 'VINCULO_ENCERRADO',
    'VINCULO_CANCELADO_DESATIVACAO', 'PARAMETRO_ALTERADO', 'SENHA_REDEFINIDA', 'REUSO_REFRESH_TOKEN_DETECTADO',
    'ADMINISTRADOR_PROVISIONADO',
  ];
  protected readonly rotular = rotuloAcao;
  protected rotuloEntidade(entidade: string): string {
    return this.entidades.find((e) => e.valor === entidade)?.rotulo ?? entidade;
  }
  protected readonly resumir = resumirValores;

  protected entidade: string | null = null;
  protected entidadeId = '';
  protected acao: string | null = null;
  protected de = '';
  protected ate = '';

  protected readonly indice = signal(0);
  protected readonly tamanho = signal(20);
  protected readonly pagina = signal<Pagina<RegistroAuditoria> | null>(null);
  protected readonly carregando = signal(false);

  constructor() {
    this.carregar();
  }

  protected irParaPrimeira(): void {
    this.indice.set(0);
    this.carregar();
  }

  protected mudarPagina(e: PageEvent): void {
    this.indice.set(e.pageIndex);
    this.tamanho.set(e.pageSize);
    this.carregar();
  }

  private carregar(): void {
    this.carregando.set(true);
    this.api
      .auditoria({
        entidade: this.entidade,
        entidadeId: this.entidadeId.trim() || null,
        acao: this.acao,
        // Dias inteiros no fuso de operação (America/Sao_Paulo, UTC−3).
        de: this.de ? `${this.de}T00:00:00-03:00` : null,
        ate: this.ate ? `${this.ate}T23:59:59-03:00` : null,
        pagina: this.indice() + 1,
        tamanhoPagina: this.tamanho(),
      })
      .pipe(finalize(() => this.carregando.set(false)))
      .subscribe({ next: (p) => this.pagina.set(p), error: (e: unknown) => this.feedback.erro(e) });
  }
}
