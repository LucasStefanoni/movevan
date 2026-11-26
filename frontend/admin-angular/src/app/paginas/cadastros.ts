import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { finalize } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { CadastroResumo, Pagina, TipoUsuario } from '../core/modelos';
import { CpfPipe, DataHoraPipe, RotuloPipe, TelefonePipe } from '../shared/formatacao';

/** Fila de cadastros PENDENTES, em ordem de chegada (spec 11: filas separadas). */
@Component({
  selector: 'rv-cadastros',
  imports: [MatTableModule, MatPaginatorModule, MatFormFieldModule, MatSelectModule, MatProgressBarModule, FormsModule,
    CpfPipe, TelefonePipe, DataHoraPipe, RotuloPipe],
  template: `
    <h1>Cadastros pendentes</h1>
    <div class="filtros">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Perfil</mat-label>
        <mat-select [ngModel]="tipo()" (ngModelChange)="tipo.set($event); irParaPrimeira()">
          <mat-option [value]="null">Todos</mat-option>
          <mat-option value="MOTORISTA">Motoristas</mat-option>
          <mat-option value="RESPONSAVEL">Responsáveis</mat-option>
        </mat-select>
      </mat-form-field>
    </div>

    @if (carregando()) { <mat-progress-bar mode="indeterminate" /> }
    <div class="tabela-rolagem">
      <table mat-table [dataSource]="pagina()?.itens ?? []">
        <ng-container matColumnDef="nome"><th mat-header-cell *matHeaderCellDef>Nome</th><td mat-cell *matCellDef="let c">{{ c.nomeCompleto }}</td></ng-container>
        <ng-container matColumnDef="tipo"><th mat-header-cell *matHeaderCellDef>Perfil</th><td mat-cell *matCellDef="let c">{{ c.tipoUsuario | rotulo }}</td></ng-container>
        <ng-container matColumnDef="email"><th mat-header-cell *matHeaderCellDef>E-mail</th><td mat-cell *matCellDef="let c">{{ c.email }}</td></ng-container>
        <ng-container matColumnDef="cpf"><th mat-header-cell *matHeaderCellDef>CPF</th><td mat-cell *matCellDef="let c">{{ c.cpf | cpf }}</td></ng-container>
        <ng-container matColumnDef="telefone"><th mat-header-cell *matHeaderCellDef>Celular</th><td mat-cell *matCellDef="let c">{{ c.telefone | telefone }}</td></ng-container>
        <ng-container matColumnDef="data"><th mat-header-cell *matHeaderCellDef>Cadastro em</th><td mat-cell *matCellDef="let c">{{ c.dataCadastro | dataHora }}</td></ng-container>
        <tr mat-header-row *matHeaderRowDef="colunas"></tr>
        <tr mat-row *matRowDef="let c; columns: colunas" class="linha-clicavel" tabindex="0"
            (click)="abrir(c)" (keydown.enter)="abrir(c)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="mat-cell vazio" [attr.colspan]="colunas.length">Nenhum cadastro aguardando análise.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="pagina()?.total ?? 0" [pageIndex]="indice()" [pageSize]="tamanho()" [pageSizeOptions]="[20, 50, 100]"
                   (page)="mudarPagina($event)" />
  `,
})
export class CadastrosPendentesPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly router = inject(Router);

  protected readonly colunas = ['nome', 'tipo', 'email', 'cpf', 'telefone', 'data'];
  protected readonly tipo = signal<TipoUsuario | null>(null);
  protected readonly indice = signal(0);
  protected readonly tamanho = signal(20);
  protected readonly pagina = signal<Pagina<CadastroResumo> | null>(null);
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

  protected abrir(c: CadastroResumo): void {
    void this.router.navigate(['/usuarios', c.id]);
  }

  private carregar(): void {
    this.carregando.set(true);
    this.api
      .cadastrosPendentes(this.tipo(), this.indice() + 1, this.tamanho())
      .pipe(finalize(() => this.carregando.set(false)))
      .subscribe({ next: (p) => this.pagina.set(p), error: (e: unknown) => this.feedback.erro(e) });
  }
}
