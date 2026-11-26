import { Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth';
import { mensagemDeErro } from '../core/feedback';

@Component({
  selector: 'rv-login',
  imports: [ReactiveFormsModule, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatProgressBarModule],
  template: `
    <div class="fundo">
      <mat-card class="cartao" appearance="outlined">
        @if (enviando()) { <mat-progress-bar mode="indeterminate" /> }
        <mat-card-header>
          <mat-card-title>RotaVan · Painel administrativo</mat-card-title>
          <mat-card-subtitle>Acesso restrito a administradores</mat-card-subtitle>
        </mat-card-header>
        <mat-card-content>
          @if (expirada()) { <p class="aviso">Sua sessão expirou. Entre novamente.</p> }
          @if (erro()) { <p class="erro" role="alert">{{ erro() }}</p> }
          <form [formGroup]="form" (ngSubmit)="entrar()">
            <mat-form-field appearance="outline">
              <mat-label>E-mail</mat-label>
              <input matInput type="email" formControlName="email" autocomplete="username" required />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>Senha</mat-label>
              <input matInput type="password" formControlName="senha" autocomplete="current-password" required />
            </mat-form-field>
            <button mat-flat-button type="submit" [disabled]="form.invalid || enviando()">Entrar</button>
          </form>
        </mat-card-content>
      </mat-card>
    </div>
  `,
  styles: `
    .fundo { min-height: 100vh; display: grid; place-items: center; padding: 16px; box-sizing: border-box; background: var(--mat-sys-surface-container-low); }
    .cartao { width: 100%; max-width: 420px; overflow: hidden; }
    form { display: flex; flex-direction: column; gap: 4px; margin-top: 16px; }
    .erro { color: var(--mat-sys-error); margin: 16px 0 0; }
    .aviso { margin: 16px 0 0; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Query string ?expirada=1, preenchida pelo interceptor. */
  readonly expirada = input<string | undefined>();

  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    senha: ['', Validators.required],
  });
  protected readonly enviando = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected entrar(): void {
    if (this.form.invalid) return;
    this.enviando.set(true);
    this.erro.set(null);
    const { email, senha } = this.form.getRawValue();
    this.auth.login(email, senha).subscribe({
      next: () => void this.router.navigate(['/painel']),
      error: (e: unknown) => {
        this.erro.set(mensagemDeErro(e));
        this.enviando.set(false);
      },
    });
  }
}
