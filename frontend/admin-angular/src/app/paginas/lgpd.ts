import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { filter, finalize, switchMap } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { Pagina, SolicitacaoTitular, StatusSolicitacaoTitular, TipoSolicitacaoTitular } from '../core/modelos';
import { CampoComponent, confirmar } from '../shared/componentes';
import { DataHoraPipe } from '../shared/formatacao';

const TIPOS: Record<TipoSolicitacaoTitular, string> = {
  EXCLUSAO: 'Exclusão de dados',
  CORRECAO: 'Correção de dados',
  REVOGACAO_CONSENTIMENTO: 'Revogação de consentimento',
  INFORMACAO: 'Informação sobre o tratamento',
};
const STATUS: Record<StatusSolicitacaoTitular, string> = { ABERTA: 'Aberta', ATENDIDA: 'Atendida', RECUSADA: 'Recusada' };

/**
 * Solicitações do titular (LGPD art. 18). O painel registra a análise e a resposta; a execução (ex.: anonimização)
 * segue o procedimento definido pela revisão jurídica.
 */
@Component({
  selector: 'rv-lgpd',
  imports: [MatCardModule, MatButtonModule, MatFormFieldModule, MatSelectModule, MatPaginatorModule, MatProgressBarModule,
    FormsModule, RouterLink, CampoComponent, DataHoraPipe],
  template: `
    <h1>Solicitações LGPD</h1>
    <p class="ajuda">Pedidos de exclusão, correção, revogação de consentimento ou informação. Responda em até 15 dias
      (LGPD art. 19); a execução segue o procedimento aprovado pelo jurídico.</p>
    <div class="filtros">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Situação</mat-label>
        <mat-select [ngModel]="status()" (ngModelChange)="status.set($event); irParaPrimeira()">
          <mat-option [value]="null">Todas</mat-option>
          <mat-option value="ABERTA">Abertas</mat-option>
          <mat-option value="ATENDIDA">Atendidas</mat-option>
          <mat-option value="RECUSADA">Recusadas</mat-option>
        </mat-select>
      </mat-form-field>
    </div>

    @if (carregando()) { <mat-progress-bar mode="indeterminate" /> }
    <div class="lista">
      @for (s of pagina()?.itens ?? []; track s.id) {
        <mat-card appearance="outlined">
          <mat-card-header>
            <mat-card-title>{{ tipo(s.tipo) }}</mat-card-title>
            <mat-card-subtitle>{{ situacao(s.status) }} · aberta em {{ s.dataSolicitacao | dataHora }}</mat-card-subtitle>
          </mat-card-header>
          <mat-card-content class="grade-campos">
            <rv-campo rotulo="Titular"><a [routerLink]="['/usuarios', s.usuarioId]">{{ s.nomeCompleto }}</a> · {{ s.email }}</rv-campo>
            <rv-campo rotulo="Detalhes">{{ s.detalhes || '—' }}</rv-campo>
            @if (s.dataConclusao) {
              <rv-campo rotulo="Concluída em">{{ s.dataConclusao | dataHora }} · usuário #{{ s.concluidaPorUsuarioId }}</rv-campo>
              <rv-campo rotulo="Resposta">{{ s.resposta }}</rv-campo>
            }
          </mat-card-content>
          @if (s.status === 'ABERTA') {
            <mat-card-actions align="end">
              <button mat-stroked-button class="botao-destrutivo" [disabled]="carregando()" (click)="concluir(s, false)">Recusar</button>
              <button mat-flat-button [disabled]="carregando()" (click)="concluir(s, true)">Marcar como atendida</button>
            </mat-card-actions>
          }
        </mat-card>
      } @empty {
        @if (!carregando()) { <p class="vazio">Nenhuma solicitação.</p> }
      }
    </div>
    <mat-paginator [length]="pagina()?.total ?? 0" [pageIndex]="indice()" [pageSize]="tamanho()" [pageSizeOptions]="[20, 50]"
                   (page)="mudarPagina($event)" />
  `,
  styles: `
    .ajuda { color: var(--mat-sys-on-surface-variant); max-width: 760px; }
    .lista { display: flex; flex-direction: column; gap: 12px; }
  `,
})
export class LgpdPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly dialog = inject(MatDialog);

  protected readonly status = signal<StatusSolicitacaoTitular | null>('ABERTA');
  protected readonly indice = signal(0);
  protected readonly tamanho = signal(20);
  protected readonly pagina = signal<Pagina<SolicitacaoTitular> | null>(null);
  protected readonly carregando = signal(false);

  protected readonly tipo = (t: TipoSolicitacaoTitular) => TIPOS[t];
  protected readonly situacao = (s: StatusSolicitacaoTitular) => STATUS[s];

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

  protected concluir(s: SolicitacaoTitular, atendida: boolean): void {
    confirmar(this.dialog, {
      titulo: atendida ? 'Marcar como atendida' : 'Recusar solicitação',
      mensagem: `${TIPOS[s.tipo]} de ${s.nomeCompleto}. A resposta será enviada ao titular como notificação.`,
      textoConfirmar: atendida ? 'Concluir' : 'Recusar',
      exigirMotivo: true,
      destrutivo: !atendida,
    })
      .pipe(
        filter((resposta): resposta is string => resposta !== undefined),
        switchMap((resposta) => {
          this.carregando.set(true);
          return this.api.concluirSolicitacaoTitular(s.id, atendida, resposta).pipe(finalize(() => this.carregando.set(false)));
        }),
      )
      .subscribe({
        next: () => {
          this.feedback.sucesso('Solicitação concluída.');
          this.carregar();
        },
        error: (e: unknown) => {
          this.feedback.erro(e);
          this.carregar();
        },
      });
  }

  private carregar(): void {
    this.carregando.set(true);
    this.api
      .solicitacoesTitular(this.status(), this.indice() + 1, this.tamanho())
      .pipe(finalize(() => this.carregando.set(false)))
      .subscribe({ next: (p) => this.pagina.set(p), error: (e: unknown) => this.feedback.erro(e) });
  }
}
