import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { AcessoNegadoPainelError } from './auth';
import { ProblemDetails } from './modelos';

/** Converte erro HTTP (ProblemDetails, RFC 9457) em mensagem legível para o operador. */
export function mensagemDeErro(erro: unknown): string {
  if (erro instanceof AcessoNegadoPainelError) return erro.message;
  if (erro instanceof HttpErrorResponse) {
    const problema = (erro.error ?? null) as ProblemDetails | null;
    if (problema?.errors) {
      // Chaves em MAIÚSCULAS são parâmetros do sistema: o nome ajuda o operador a achar o campo.
      const mensagens = Object.entries(problema.errors).map(([campo, erros]) =>
        /^[A-Z0-9_]+$/.test(campo) ? `${campo}: ${erros.join(' ')}` : erros.join(' '),
      );
      if (mensagens.length) return mensagens.join(' ');
    }
    if (problema?.detail) return problema.detail;
    switch (erro.status) {
      case 0:
        return 'Não foi possível conectar à API.';
      case 401:
        return 'Sessão expirada. Entre novamente.';
      case 403:
        return 'Sem permissão para esta operação.';
      case 404:
        return 'Registro não encontrado.';
      case 429:
        return 'Muitas tentativas. Aguarde um minuto e tente de novo.';
    }
  }
  return 'Erro inesperado. Tente novamente.';
}

@Injectable({ providedIn: 'root' })
export class Feedback {
  private readonly snack = inject(MatSnackBar);

  sucesso(mensagem: string): void {
    this.snack.open(mensagem, 'OK', { duration: 4000 });
  }

  erro(erro: unknown): void {
    this.snack.open(mensagemDeErro(erro), 'Fechar', { duration: 8000, panelClass: 'snack-erro' });
  }
}
