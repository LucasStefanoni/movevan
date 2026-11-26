import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { debounceTime, distinctUntilChanged, finalize } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { CadastroResumo, OrdemUsuarios, Pagina, StatusCadastro, TipoUsuario } from '../core/modelos';
import { StatusComponent } from '../shared/componentes';
import { CpfPipe, DataHoraPipe, RotuloPipe, TelefonePipe } from '../shared/formatacao';

/** Gestão de contas (spec 11): todas as contas de responsáveis e motoristas, com filtros e ordenação. */
@Component({
  selector: 'rv-usuarios',
  imports: [MatTableModule, MatPaginatorModule, MatFormFieldModule, MatSelectModule, MatInputModule, MatIconModule,
    MatProgressBarModule, FormsModule, ReactiveFormsModule, StatusComponent, CpfPipe, TelefonePipe, DataHoraPipe, RotuloPipe],
  template: `
    <h1>Contas</h1>
    <div class="filtros">
      <mat-form-field appearance="outline" subscriptSizing="dynamic" class="busca">
        <mat-label>Buscar por nome, e-mail ou CPF</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput [formControl]="busca" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Situação</mat-label>
        <mat-select [ngModel]="status()" (ngModelChange)="status.set($event); irParaPrimeira()">
          <mat-option [value]="null">Todas</mat-option>
          @for (s of situacoes; track s) { <mat-option [value]="s">{{ s | rotulo }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Perfil</mat-label>
        <mat-select [ngModel]="tipo()" (ngModelChange)="tipo.set($event); irParaPrimeira()">
          <mat-option [value]="null">Todos</mat-option>
          <mat-option value="MOTORISTA">Motoristas</mat-option>
          <mat-option value="RESPONSAVEL">Responsáveis</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Ordenar por</mat-label>
        <mat-select [ngModel]="ordem()" (ngModelChange)="ordem.set($event); irParaPrimeira()">
          <mat-option value="RECENTES">Mais recentes</mat-option>
          <mat-option value="ANTIGOS">Mais antigos</mat-option>
          <mat-option value="NOME">Nome</mat-option>
        </mat-select>
      </mat-form-field>
    </div>

    @if (carregando()) { <mat-progress-bar mode="indeterminate" /> }
    <div class="tabela-rolagem">
      <table mat-table [dataSource]="pagina()?.itens ?? []">
        <ng-container matColumnDef="nome"><th mat-header-cell *matHeaderCellDef>Nome</th><td mat-cell *matCellDef="let u">{{ u.nomeCompleto }}</td></ng-container>
        <ng-container matColumnDef="tipo"><th mat-header-cell *matHeaderCellDef>Perfil</th><td mat-cell *matCellDef="let u">{{ u.tipoUsuario | rotulo }}</td></ng-container>
        <ng-container matColumnDef="status"><th mat-header-cell *matHeaderCellDef>Situação</th><td mat-cell *matCellDef="let u"><rv-status [valor]="u.statusCadastro" /></td></ng-container>
        <ng-container matColumnDef="email"><th mat-header-cell *matHeaderCellDef>E-mail</th><td mat-cell *matCellDef="let u">{{ u.email }}</td></ng-container>
        <ng-container matColumnDef="cpf"><th mat-header-cell *matHeaderCellDef>CPF</th><td mat-cell *matCellDef="let u">{{ u.cpf | cpf }}</td></ng-container>
        <ng-container matColumnDef="telefone"><th mat-header-cell *matHeaderCellDef>Celular</th><td mat-cell *matCellDef="let u">{{ u.telefone | telefone }}</td></ng-container>
        <ng-container matColumnDef="data"><th mat-header-cell *matHeaderCellDef>Cadastro em</th><td mat-cell *matCellDef="let u">{{ u.dataCadastro | dataHora }}</td></ng-container>
        <tr mat-header-row *matHeaderRowDef="colunas"></tr>
        <tr mat-row *matRowDef="let u; columns: colunas" class="linha-clicavel" tabindex="0"
            (click)="abrir(u)" (keydown.enter)="abrir(u)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="mat-cell vazio" [attr.colspan]="colunas.length">Nenhuma conta encontrada.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="pagina()?.total ?? 0" [pageIndex]="indice()" [pageSize]="tamanho()" [pageSizeOptions]="[20, 50, 100]"
                   (page)="mudarPagina($event)" />
  `,
  styles: `.busca { min-width: 280px; flex: 1; }`,
})
export class UsuariosPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly router = inject(Router);

  protected readonly colunas = ['nome', 'tipo', 'status', 'email', 'cpf', 'telefone', 'data'];
  protected readonly situacoes: StatusCadastro[] = ['PENDENTE', 'APROVADO', 'REJEITADO', 'BLOQUEADO', 'DESATIVADO'];

  protected readonly busca = new FormControl('', { nonNullable: true });
  protected readonly status = signal<StatusCadastro | null>(null);
  protected readonly tipo = signal<TipoUsuario | null>(null);
  protected readonly ordem = signal<OrdemUsuarios>('RECENTES');
  protected readonly indice = signal(0);
  protected readonly tamanho = signal(20);
  protected readonly pagina = signal<Pagina<CadastroResumo> | null>(null);
  protected readonly carregando = signal(false);

  constructor() {
    this.busca.valueChanges
      .pipe(debounceTime(400), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => this.irParaPrimeira());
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

  protected abrir(u: CadastroResumo): void {
    void this.router.navigate(['/usuarios', u.id]);
  }

  private carregar(): void {
    this.carregando.set(true);
    this.api
      .usuarios({
        status: this.status(),
        tipoUsuario: this.tipo(),
        busca: this.busca.value.trim() || null,
        ordem: this.ordem(),
        pagina: this.indice() + 1,
        tamanhoPagina: this.tamanho(),
      })
      .pipe(finalize(() => this.carregando.set(false)))
      .subscribe({ next: (p) => this.pagina.set(p), error: (e: unknown) => this.feedback.erro(e) });
  }
}
