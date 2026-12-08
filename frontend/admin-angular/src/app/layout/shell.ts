import { BreakpointObserver } from '@angular/cdk/layout';
import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../core/auth';

/** Layout desktop-first; abaixo de 1024 px (tablet) o menu vira gaveta sobreposta (spec 11). */
@Component({
  selector: 'rv-shell',
  imports: [MatSidenavModule, MatToolbarModule, MatListModule, MatIconModule, MatButtonModule, MatTooltipModule,
    RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <mat-sidenav-container class="container">
      <mat-sidenav #menu [mode]="compacto() ? 'over' : 'side'" [opened]="!compacto()" class="menu">
        <div class="marca">MoveVan <span>Admin</span></div>
        <mat-nav-list>
          @for (item of itens; track item.rota) {
            <a mat-list-item [routerLink]="item.rota" routerLinkActive #ativo="routerLinkActive" [activated]="ativo.isActive"
               (click)="compacto() && menu.close()">
              <mat-icon matListItemIcon>{{ item.icone }}</mat-icon>
              <span matListItemTitle>{{ item.titulo }}</span>
            </a>
          }
        </mat-nav-list>
      </mat-sidenav>

      <mat-sidenav-content>
        <mat-toolbar class="barra">
          @if (compacto()) {
            <button mat-icon-button (click)="menu.toggle()" aria-label="Abrir menu"><mat-icon>menu</mat-icon></button>
          }
          <span class="espaco"></span>
          <span class="usuario">{{ nome() }}</span>
          <button mat-icon-button (click)="sair()" matTooltip="Sair" aria-label="Sair"><mat-icon>logout</mat-icon></button>
        </mat-toolbar>
        <main class="conteudo"><router-outlet /></main>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
  styles: `
    .container { height: 100vh; }
    .menu { width: 240px; border-right: 1px solid var(--mat-sys-outline-variant); }
    .marca { font: var(--mat-sys-title-large); padding: 20px 16px 12px; }
    .marca span { color: var(--mat-sys-primary); }
    .barra { position: sticky; top: 0; z-index: 2; background: var(--mat-sys-surface); border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .espaco { flex: 1; }
    .usuario { font: var(--mat-sys-body-medium); margin-right: 8px; }
    .conteudo { padding: 24px; max-width: 1400px; }
    @media (max-width: 600px) { .conteudo { padding: 16px; } .usuario { display: none; } }
  `,
})
export class ShellComponent {
  private readonly auth = inject(AuthService);

  protected readonly compacto = toSignal(
    inject(BreakpointObserver).observe('(max-width: 1023px)').pipe(map((r) => r.matches)),
    { initialValue: false },
  );
  protected readonly nome = computed(() => this.auth.perfil()?.nomeCompleto ?? '');

  protected readonly itens = [
    { rota: '/painel', titulo: 'Painel', icone: 'dashboard' },
    { rota: '/cadastros', titulo: 'Cadastros pendentes', icone: 'how_to_reg' },
    { rota: '/vinculos', titulo: 'Vínculos', icone: 'link' },
    { rota: '/usuarios', titulo: 'Contas', icone: 'group' },
    { rota: '/lgpd', titulo: 'Solicitações LGPD', icone: 'privacy_tip' },
    { rota: '/documentos-legais', titulo: 'Documentos legais', icone: 'gavel' },
    { rota: '/parametros', titulo: 'Parâmetros', icone: 'tune' },
    { rota: '/auditoria', titulo: 'Auditoria', icone: 'history' },
  ];

  protected sair(): void {
    this.auth.logout();
  }
}
