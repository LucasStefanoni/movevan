import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router } from '@angular/router';
import { finalize } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { OrdemVinculos, Pagina, StatusVinculo, VinculoResumoAdmin } from '../core/modelos';
import { StatusComponent } from '../shared/componentes';
import { DataHoraPipe, RotuloPipe } from '../shared/formatacao';

/** Fila de solicitações de vínculo (padrão: pendentes, mais antigas primeiro) e consulta do histórico. */
@Component({
  selector: 'rv-vinculos',
  imports: [MatTableModule, MatPaginatorModule, MatFormFieldModule, MatSelectModule, MatInputModule, MatIconModule,
    MatTooltipModule, MatProgressBarModule, FormsModule, StatusComponent, DataHoraPipe, RotuloPipe],
  template: `
    <h1>Vínculos</h1>
    <div class="filtros">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Situação</mat-label>
        <mat-select [ngModel]="status()" (ngModelChange)="status.set($event); irParaPrimeira()">
          <mat-option [value]="null">Todas</mat-option>
          @for (s of situacoes; track s) { <mat-option [value]="s">{{ s | rotulo }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Código do motorista</mat-label>
        <input matInput maxlength="4" inputmode="numeric" [ngModel]="codigo()"
               (ngModelChange)="codigo.set($event); codigoAlterado($event)" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Ordenar por</mat-label>
        <mat-select [ngModel]="ordem()" (ngModelChange)="ordem.set($event); irParaPrimeira()">
          <mat-option value="ANTIGOS">Mais antigas primeiro</mat-option>
          <mat-option value="RECENTES">Mais recentes primeiro</mat-option>
        </mat-select>
      </mat-form-field>
    </div>

    @if (carregando()) { <mat-progress-bar mode="indeterminate" /> }
    <div class="tabela-rolagem">
      <table mat-table [dataSource]="pagina()?.itens ?? []">
        <ng-container matColumnDef="data"><th mat-header-cell *matHeaderCellDef>Solicitado em</th><td mat-cell *matCellDef="let v">{{ v.dataSolicitacao | dataHora }}</td></ng-container>
        <ng-container matColumnDef="status">
          <th mat-header-cell *matHeaderCellDef>Situação</th>
          <td mat-cell *matCellDef="let v">
            <rv-status [valor]="v.status" />
            @if (v.ehTroca) { <mat-icon class="troca" matTooltip="Troca de motorista: o passageiro já tem vínculo ativo">swap_horiz</mat-icon> }
          </td>
        </ng-container>
        <ng-container matColumnDef="passageiro"><th mat-header-cell *matHeaderCellDef>Passageiro</th><td mat-cell *matCellDef="let v">{{ v.passageiroNome }}</td></ng-container>
        <ng-container matColumnDef="responsavel"><th mat-header-cell *matHeaderCellDef>Responsável</th><td mat-cell *matCellDef="let v">{{ v.responsavelNome }}</td></ng-container>
        <ng-container matColumnDef="motorista"><th mat-header-cell *matHeaderCellDef>Motorista</th><td mat-cell *matCellDef="let v">{{ v.motoristaNome }} <span class="codigo">({{ v.codigoMotorista }})</span></td></ng-container>
        <tr mat-header-row *matHeaderRowDef="colunas"></tr>
        <tr mat-row *matRowDef="let v; columns: colunas" class="linha-clicavel" tabindex="0"
            (click)="abrir(v)" (keydown.enter)="abrir(v)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="mat-cell vazio" [attr.colspan]="colunas.length">Nenhuma solicitação encontrada.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="pagina()?.total ?? 0" [pageIndex]="indice()" [pageSize]="tamanho()" [pageSizeOptions]="[20, 50, 100]"
                   (page)="mudarPagina($event)" />
  `,
  styles: `
    .troca { vertical-align: middle; margin-left: 6px; font-size: 20px; color: var(--mat-sys-primary); }
    .codigo { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class VinculosPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly router = inject(Router);

  protected readonly colunas = ['data', 'status', 'passageiro', 'responsavel', 'motorista'];
  protected readonly situacoes: StatusVinculo[] = ['PENDENTE', 'APROVADO', 'REJEITADO', 'CANCELADO', 'ENCERRADO'];

  protected readonly status = signal<StatusVinculo | null>('PENDENTE');
  protected readonly codigo = signal('');
  protected readonly ordem = signal<OrdemVinculos>('ANTIGOS');
  protected readonly indice = signal(0);
  protected readonly tamanho = signal(20);
  protected readonly pagina = signal<Pagina<VinculoResumoAdmin> | null>(null);
  protected readonly carregando = signal(false);

  constructor() {
    this.carregar();
  }

  /** Filtra quando o código está completo (4 dígitos) ou foi apagado. */
  protected codigoAlterado(valor: string): void {
    if (valor.length === 0 || /^\d{4}$/.test(valor)) this.irParaPrimeira();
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

  protected abrir(v: VinculoResumoAdmin): void {
    void this.router.navigate(['/vinculos', v.id]);
  }

  private carregar(): void {
    this.carregando.set(true);
    this.api
      .vinculos({
        status: this.status(),
        codigoMotorista: /^\d{4}$/.test(this.codigo()) ? this.codigo() : null,
        ordem: this.ordem(),
        pagina: this.indice() + 1,
        tamanhoPagina: this.tamanho(),
      })
      .pipe(finalize(() => this.carregando.set(false)))
      .subscribe({ next: (p) => this.pagina.set(p), error: (e: unknown) => this.feedback.erro(e) });
  }
}
