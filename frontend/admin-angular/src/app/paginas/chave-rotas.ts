import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { filter, finalize, switchMap } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { ChaveRotas } from '../core/modelos';
import { confirmar } from '../shared/componentes';
import { DataHoraPipe } from '../shared/formatacao';

/** Formato das chaves de API do Google (o servidor valida de novo e testa no Google). */
const FORMATO_CHAVE = /^AIza[0-9A-Za-z_-]{35}$/;

/**
 * Chave Google (Routes API) do motorista para a previsão de chegada. O motorista também pode configurá-la no app;
 * é a mesma configuração. A chave nunca volta da API: só os 4 últimos caracteres.
 */
@Component({
  selector: 'rv-chave-rotas',
  imports: [MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, FormsModule, DataHoraPipe],
  template: `
    <mat-card appearance="outlined">
      <mat-card-content>
        @if (chave(); as c) {
          @if (c.configurada && !editando()) {
            <p class="situacao"><mat-icon class="ok">check_circle</mat-icon>
              Chave Google cadastrada (final <strong>{{ c.final }}</strong>) · atualizada em {{ c.dataAtualizacao | dataHora }}</p>
            <div class="acoes">
              <button mat-stroked-button [disabled]="ocupado()" (click)="editar()">Trocar chave</button>
              <button mat-stroked-button class="botao-destrutivo" [disabled]="ocupado()" (click)="remover()">Remover chave</button>
            </div>
          } @else if (!editando()) {
            <p class="situacao"><mat-icon>info</mat-icon>
              Sem chave: a van aparece no mapa, mas os responsáveis não veem a previsão de chegada.</p>
            <div class="acoes"><button mat-flat-button [disabled]="ocupado()" (click)="editar()">Cadastrar chave</button></div>
          } @else {
            <form class="formulario" (ngSubmit)="salvar()">
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>Chave de API do Google (Routes API)</mat-label>
                <input matInput name="chave" [(ngModel)]="texto" [type]="mostrar() ? 'text' : 'password'" autocomplete="off"
                       spellcheck="false" placeholder="AIza..." />
                <button mat-icon-button matSuffix type="button" (click)="mostrar.set(!mostrar())"
                        [attr.aria-label]="mostrar() ? 'Ocultar chave' : 'Mostrar chave'">
                  <mat-icon>{{ mostrar() ? 'visibility_off' : 'visibility' }}</mat-icon>
                </button>
                <mat-hint>A chave é testada no Google antes de ser salva (1 consulta na conta do motorista).</mat-hint>
              </mat-form-field>
              <div class="acoes">
                <button mat-flat-button type="submit" [disabled]="ocupado() || !formatoValido()">Salvar chave</button>
                <button mat-button type="button" [disabled]="ocupado()" (click)="cancelar()">Cancelar</button>
              </div>
            </form>
          }
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .situacao { display: flex; align-items: center; gap: 8px; margin: 0 0 12px; }
    .ok { color: var(--mat-sys-primary); }
    .acoes { display: flex; gap: 8px; flex-wrap: wrap; }
    .formulario { display: flex; flex-direction: column; gap: 12px; max-width: 560px; }
  `,
})
export class ChaveRotasComponent {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly dialog = inject(MatDialog);

  /** Id do usuário do motorista. */
  readonly usuarioId = input.required<number>();
  /** Emitido após salvar/remover, para recarregar o histórico. */
  readonly alterada = output<void>();

  protected readonly chave = signal<ChaveRotas | null>(null);
  protected readonly editando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly mostrar = signal(false);
  protected texto = '';

  constructor() {
    effect(() => this.carregar(this.usuarioId()));
  }

  protected formatoValido(): boolean {
    return FORMATO_CHAVE.test(this.texto.trim());
  }

  protected editar(): void {
    this.texto = '';
    this.mostrar.set(false);
    this.editando.set(true);
  }

  protected cancelar(): void {
    this.texto = '';
    this.editando.set(false);
  }

  protected salvar(): void {
    if (!this.formatoValido()) return;
    this.ocupado.set(true);
    this.api
      .salvarChaveRotas(this.usuarioId(), this.texto.trim())
      .pipe(finalize(() => this.ocupado.set(false)))
      .subscribe({
        next: (c) => {
          this.chave.set(c);
          this.cancelar();
          this.feedback.sucesso(`Chave salva (final ${c.final}).`);
          this.alterada.emit();
        },
        error: (e: unknown) => this.feedback.erro(e),
      });
  }

  protected remover(): void {
    confirmar(this.dialog, {
      titulo: 'Remover chave',
      mensagem: 'Remover a chave Google deste motorista? A van continua no mapa, mas a previsão de chegada deixa de aparecer.',
      textoConfirmar: 'Remover',
      destrutivo: true,
    })
      .pipe(
        filter((r): r is string => r !== undefined),
        switchMap(() => {
          this.ocupado.set(true);
          return this.api.removerChaveRotas(this.usuarioId()).pipe(finalize(() => this.ocupado.set(false)));
        }),
      )
      .subscribe({
        next: () => {
          this.chave.set({ configurada: false, final: null, dataAtualizacao: null });
          this.feedback.sucesso('Chave removida.');
          this.alterada.emit();
        },
        error: (e: unknown) => this.feedback.erro(e),
      });
  }

  private carregar(id: number): void {
    this.api.chaveRotas(id).subscribe({
      next: (c) => this.chave.set(c),
      error: (e: unknown) => this.feedback.erro(e),
    });
  }
}
