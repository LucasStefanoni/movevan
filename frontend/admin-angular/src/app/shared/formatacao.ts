import { Pipe, PipeTransform } from '@angular/core';

/** Backend trabalha em UTC; o painel exibe no fuso de operação (AGENTS.md). */
const FUSO = 'America/Sao_Paulo';
const formatoDataHora = new Intl.DateTimeFormat('pt-BR', { timeZone: FUSO, dateStyle: 'short', timeStyle: 'short' });

export function formatarDataHora(valor: string | null | undefined): string {
  if (!valor) return '—';
  const data = new Date(valor);
  return Number.isNaN(data.getTime()) ? '—' : formatoDataHora.format(data);
}

/** Datas sem horário (ex.: nascimento, "2018-05-05") não sofrem conversão de fuso. */
export function formatarData(valor: string | null | undefined): string {
  if (!valor) return '—';
  const [ano, mes, dia] = valor.slice(0, 10).split('-');
  return ano && mes && dia ? `${dia}/${mes}/${ano}` : '—';
}

export function formatarCpf(cpf: string | null | undefined): string {
  return cpf && cpf.length === 11 ? `${cpf.slice(0, 3)}.${cpf.slice(3, 6)}.${cpf.slice(6, 9)}-${cpf.slice(9)}` : cpf || '—';
}

export function formatarTelefone(telefone: string | null | undefined): string {
  return telefone && telefone.length === 11 ? `(${telefone.slice(0, 2)}) ${telefone.slice(2, 7)}-${telefone.slice(7)}` : telefone || '—';
}

export function formatarCep(cep: string | null | undefined): string {
  return cep && cep.length === 8 ? `${cep.slice(0, 5)}-${cep.slice(5)}` : cep || '—';
}

const ROTULOS: Record<string, string> = {
  RESPONSAVEL: 'Responsável',
  MOTORISTA: 'Motorista',
  ADMINISTRADOR: 'Administrador',
  PENDENTE: 'Pendente',
  APROVADO: 'Aprovado',
  REJEITADO: 'Rejeitado',
  BLOQUEADO: 'Bloqueado',
  DESATIVADO: 'Desativado',
  CANCELADO: 'Cancelado',
  ENCERRADO: 'Encerrado',
};

export function rotulo(valor: string | null | undefined): string {
  return valor ? (ROTULOS[valor] ?? valor) : '—';
}

@Pipe({ name: 'dataHora' })
export class DataHoraPipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return formatarDataHora(valor);
  }
}

@Pipe({ name: 'data' })
export class DataPipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return formatarData(valor);
  }
}

@Pipe({ name: 'cpf' })
export class CpfPipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return formatarCpf(valor);
  }
}

@Pipe({ name: 'telefone' })
export class TelefonePipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return formatarTelefone(valor);
  }
}

@Pipe({ name: 'cep' })
export class CepPipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return formatarCep(valor);
  }
}

@Pipe({ name: 'rotulo' })
export class RotuloPipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return rotulo(valor);
  }
}

export const PIPES = [DataHoraPipe, DataPipe, CpfPipe, TelefonePipe, CepPipe, RotuloPipe] as const;
