import { formatarCep, formatarCpf, formatarData, formatarDataHora, formatarTelefone, rotulo } from './formatacao';
import { resumirValores, rotuloAcao } from './historico';

describe('formatação', () => {
  it('converte UTC para o horário de São Paulo', () => {
    // 01:30 UTC de 27/11 = 22:30 de 26/11 em São Paulo (UTC−3).
    expect(formatarDataHora('2026-11-27T01:30:00Z')).toBe('26/11/2026, 22:30');
  });

  it('data sem horário não muda de dia por causa do fuso', () => {
    expect(formatarData('2018-05-05')).toBe('05/05/2018');
  });

  it('valores ausentes viram travessão', () => {
    expect(formatarDataHora(null)).toBe('—');
    expect(formatarTelefone(null)).toBe('—');
  });

  it('formata documentos brasileiros', () => {
    expect(formatarCpf('52998224725')).toBe('529.982.247-25');
    expect(formatarTelefone('11987654321')).toBe('(11) 98765-4321');
    expect(formatarCep('01310100')).toBe('01310-100');
  });

  it('traduz enums e ações de auditoria', () => {
    expect(rotulo('RESPONSAVEL')).toBe('Responsável');
    expect(rotulo('ENCERRADO')).toBe('Encerrado');
    expect(rotuloAcao('TROCA_MOTORISTA_APROVADA')).toBe('Troca de motorista aprovada');
    expect(rotuloAcao('ACAO_NOVA')).toBe('ACAO_NOVA');
  });

  it('resume o JSON de valores auditados', () => {
    expect(resumirValores('{"statusCadastro":"PENDENTE","motivo":null}')).toBe('statusCadastro: PENDENTE');
    expect(resumirValores('não é json')).toBe('não é json');
    expect(resumirValores('{"dataAprovacao":"2026-11-26T16:54:14.2182942Z"}')).toBe('dataAprovacao: 26/11/2026, 13:54');
  });
});
