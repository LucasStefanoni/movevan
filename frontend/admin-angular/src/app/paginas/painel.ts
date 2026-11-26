import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { Monitoramento } from '../core/modelos';
import { DataHoraPipe } from '../shared/formatacao';

@Component({
  selector: 'rv-painel',
  imports: [MatCardModule, MatIconModule, MatButtonModule, RouterLink, DataHoraPipe],
  template: `
    <h1>Painel</h1>
    <div class="grade">
      <mat-card appearance="outlined" class="indicador">
        <mat-card-content>
          <div class="numero">{{ cadastros() ?? '—' }}</div>
          <div class="legenda">Cadastros aguardando análise</div>
        </mat-card-content>
        <mat-card-actions><a mat-button routerLink="/cadastros">Abrir fila</a></mat-card-actions>
      </mat-card>
      <mat-card appearance="outlined" class="indicador">
        <mat-card-content>
          <div class="numero">{{ vinculos() ?? '—' }}</div>
          <div class="legenda">Solicitações de vínculo pendentes</div>
        </mat-card-content>
        <mat-card-actions><a mat-button routerLink="/vinculos">Abrir fila</a></mat-card-actions>
      </mat-card>
    </div>

    @if (monitoramento(); as m) {
      <h2>Processamento em segundo plano</h2>
      <mat-card appearance="outlined">
        <mat-card-content class="monitor">
          <div [class.alerta]="m.outboxComFalha > 0">
            <span class="rotulo">Eventos com falha</span><span class="valor">{{ m.outboxComFalha }}</span>
          </div>
          <div>
            <span class="rotulo">Eventos na fila</span><span class="valor">{{ m.outboxPendentes }}</span>
            @if (m.outboxPendenteMaisAntigo) { <span class="detalhe">desde {{ m.outboxPendenteMaisAntigo | dataHora }}</span> }
          </div>
          <div [class.alerta]="m.notificacoesComFalha > 0">
            <span class="rotulo">Notificações com falha</span><span class="valor">{{ m.notificacoesComFalha }}</span>
          </div>
          <div><span class="rotulo">Notificações a enviar</span><span class="valor">{{ m.notificacoesPendentes }}</span></div>
          <div><span class="rotulo">Provedor de rotas (ETA)</span><span class="valor texto">{{ m.provedorRotas }}</span></div>
          <div><span class="rotulo">Provedor de push</span><span class="valor texto">{{ m.provedorPush }}</span></div>
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    h1 { margin-top: 0; }
    .grade { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 16px; }
    .numero { font: var(--mat-sys-display-medium); }
    .legenda { color: var(--mat-sys-on-surface-variant); }
    .monitor { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: 16px; }
    .monitor > div { display: flex; flex-direction: column; }
    .rotulo { font-size: 12px; color: var(--mat-sys-on-surface-variant); }
    .valor { font: var(--mat-sys-headline-small); }
    .valor.texto { font: var(--mat-sys-title-medium); }
    .detalhe { font-size: 12px; color: var(--mat-sys-on-surface-variant); }
    .alerta .valor { color: var(--mat-sys-error); }
  `,
})
export class PainelPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);

  protected readonly cadastros = signal<number | null>(null);
  protected readonly vinculos = signal<number | null>(null);
  protected readonly monitoramento = signal<Monitoramento | null>(null);

  constructor() {
    forkJoin({
      cadastros: this.api.cadastrosPendentes(null, 1, 1),
      vinculos: this.api.vinculos({ status: 'PENDENTE', pagina: 1, tamanhoPagina: 1 }),
      monitoramento: this.api.monitoramento(),
    }).subscribe({
      next: (r) => {
        this.cadastros.set(r.cadastros.total);
        this.vinculos.set(r.vinculos.total);
        this.monitoramento.set(r.monitoramento);
      },
      error: (e: unknown) => this.feedback.erro(e),
    });
  }
}
