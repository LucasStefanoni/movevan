import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Observable, catchError, finalize, firstValueFrom, map, of, shareReplay, switchMap, tap, throwError } from 'rxjs';
import { Perfil, TokensResponse } from './modelos';

const CHAVE_REFRESH = 'rotavan.admin.refresh';

/**
 * Sessão do administrador.
 * - Access token (15 min) só em memória.
 * - Refresh token em sessionStorage: sobrevive a recarregar a página, mas some ao fechar a aba.
 *   Decisão registrada em docs/decisoes.md; a alternativa mais forte é cookie httpOnly no backend.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  readonly accessToken = signal<string | null>(null);
  readonly perfil = signal<Perfil | null>(null);
  readonly autenticado = computed(() => this.accessToken() !== null);

  private renovacao: Observable<string | null> | null = null;

  login(email: string, senha: string): Observable<void> {
    return this.http
      .post<TokensResponse>('/api/v1/auth/login', { email, senha, dispositivo: 'Painel administrativo' })
      .pipe(
        switchMap((tokens) => {
          if (tokens.tipoUsuario !== 'ADMINISTRADOR') {
            // Encerra a sessão recém-criada no servidor: o painel é exclusivo do administrador.
            return this.http
              .post('/api/v1/auth/logout', {}, { headers: { Authorization: `Bearer ${tokens.accessToken}` } })
              .pipe(
                catchError(() => of(null)),
                switchMap(() => throwError(() => new AcessoNegadoPainelError())),
              );
          }
          this.guardar(tokens);
          return this.carregarPerfil();
        }),
      );
  }

  /** Usado pelo guard: restaura a sessão a partir do refresh token da aba, se houver. */
  async garantirSessao(): Promise<boolean> {
    if (this.accessToken()) return true;
    if (!lerRefresh()) return false;
    const token = await firstValueFrom(this.renovar());
    if (!token) return false;
    await firstValueFrom(this.carregarPerfil().pipe(catchError(() => of(undefined))));
    return this.accessToken() !== null;
  }

  /** Rotaciona o refresh token. Chamadas concorrentes compartilham a mesma renovação. */
  renovar(): Observable<string | null> {
    const refreshToken = lerRefresh();
    if (!refreshToken) return of(null);
    this.renovacao ??= this.http
      .post<TokensResponse>('/api/v1/auth/refresh', { refreshToken, dispositivo: 'Painel administrativo' })
      .pipe(
        map((tokens) => {
          if (tokens.tipoUsuario !== 'ADMINISTRADOR') throw new AcessoNegadoPainelError();
          this.guardar(tokens);
          return tokens.accessToken;
        }),
        catchError(() => {
          this.limpar();
          return of(null);
        }),
        finalize(() => (this.renovacao = null)),
        shareReplay(1),
      );
    return this.renovacao;
  }

  logout(): void {
    const token = this.accessToken();
    this.limpar();
    if (token) {
      this.http
        .post('/api/v1/auth/logout', {}, { headers: { Authorization: `Bearer ${token}` } })
        .pipe(catchError(() => of(null)))
        .subscribe();
    }
    void this.router.navigate(['/login']);
  }

  /** Sessão expirada ou revogada no servidor (ex.: senha trocada, conta bloqueada). */
  sessaoExpirada(): void {
    this.limpar();
    void this.router.navigate(['/login'], { queryParams: { expirada: 1 } });
  }

  private carregarPerfil(): Observable<void> {
    return this.http.get<Perfil>('/api/v1/me').pipe(
      tap((perfil) => this.perfil.set(perfil)),
      map(() => undefined),
    );
  }

  private guardar(tokens: TokensResponse): void {
    this.accessToken.set(tokens.accessToken);
    try {
      sessionStorage.setItem(CHAVE_REFRESH, tokens.refreshToken);
    } catch {
      /* armazenamento indisponível: a sessão dura até recarregar a página */
    }
  }

  private limpar(): void {
    this.accessToken.set(null);
    this.perfil.set(null);
    try {
      sessionStorage.removeItem(CHAVE_REFRESH);
    } catch {
      /* nada a limpar */
    }
  }
}

export class AcessoNegadoPainelError extends Error {
  constructor() {
    super('Acesso restrito a administradores.');
  }
}

function lerRefresh(): string | null {
  try {
    return sessionStorage.getItem(CHAVE_REFRESH);
  } catch {
    return null;
  }
}

const ROTAS_SEM_RENOVACAO = ['/api/v1/auth/login', '/api/v1/auth/refresh', '/api/v1/auth/logout'];

/** Anexa o Bearer às chamadas da API e, num 401, tenta renovar uma vez antes de devolver o erro. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith('/api/') || req.headers.has('Authorization')) return next(req);

  const auth = inject(AuthService);
  const comToken = (token: string | null) =>
    token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(comToken(auth.accessToken())).pipe(
    catchError((erro: unknown) => {
      if (!(erro instanceof HttpErrorResponse) || erro.status !== 401 || ROTAS_SEM_RENOVACAO.includes(req.url)) {
        return throwError(() => erro);
      }
      return auth.renovar().pipe(
        switchMap((token) => {
          if (!token) {
            auth.sessaoExpirada();
            return throwError(() => erro);
          }
          return next(comToken(token));
        }),
      );
    }),
  );
};

export const adminGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return (await auth.garantirSessao()) ? true : router.createUrlTree(['/login']);
};
