// Teste de carga (spec 14: "picos de atualizações GPS, conexões SignalR, fan-out por motorista").
// Ferramenta: k6 (https://k6.io). NÃO foi executado no desenvolvimento (k6 não instalado); rodar contra
// homologação, nunca contra produção:
//
//   k6 run -e API=https://homolog.rotavan.exemplo.com.br -e TOKENS=tokens.json tests/carga/gps-e-acompanhamento.js
//
// tokens.json: { "motoristas": ["<access token>", ...], "responsaveis": ["<access token>", ...] }
// gerado por um script de massa de dados em homologação (cada motorista com 20 passageiros vinculados e
// acompanhamentos abertos, para exercitar o fan-out do SignalR e o cálculo de ETA).
import http from 'k6/http';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';
import { Trend } from 'k6/metrics';

const API = __ENV.API;
const tokens = new SharedArray('tokens', () => [JSON.parse(open(__ENV.TOKENS))])[0];
const latenciaGps = new Trend('rotavan_latencia_envio_gps', true);

export const options = {
  scenarios: {
    // 200 motoristas enviando a cada 10 s (GPS_INTERVAL_SECONDS) — o pico de uma manhã de rotas.
    motoristas: { executor: 'constant-vus', vus: 200, duration: '10m', exec: 'motorista' },
    // Responsáveis consultando o acompanhamento (o app usa SignalR; isto mede o caminho REST de estado inicial).
    responsaveis: { executor: 'constant-arrival-rate', rate: 50, timeUnit: '1s', duration: '10m',
      preAllocatedVUs: 100, exec: 'responsavel' },
  },
  thresholds: {
    'http_req_failed': ['rate<0.01'],
    'rotavan_latencia_envio_gps': ['p(95)<300'],
    'http_req_duration{cenario:responsavel}': ['p(95)<300'],
  },
};

function cabecalhos(token) {
  return { headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' } };
}

export function motorista() {
  const token = tokens.motoristas[(__VU - 1) % tokens.motoristas.length];
  const inicio = http.post(`${API}/api/v1/motorista/compartilhamentos/iniciar`, null, cabecalhos(token));
  const sessao = inicio.json('id');
  let lat = -23.56 - Math.random() * 0.05;
  for (let i = 0; i < 60; i++) {
    lat += 0.0003; // ~33 m a cada 10 s ≈ 12 km/h
    const corpo = JSON.stringify({ pontos: [{ latitude: lat, longitude: -46.65, precisaoMetros: 8, dataCaptura: new Date().toISOString() }] });
    const r = http.post(`${API}/api/v1/motorista/compartilhamentos/${sessao}/localizacoes`, corpo, cabecalhos(token));
    latenciaGps.add(r.timings.duration);
    check(r, { 'gps aceito': (x) => x.status === 200 && x.json('aceitos') === 1 });
    sleep(10);
  }
}

export function responsavel() {
  const token = tokens.responsaveis[Math.floor(Math.random() * tokens.responsaveis.length)];
  const r = http.get(`${API}/api/v1/acompanhamentos`, Object.assign(cabecalhos(token), { tags: { cenario: 'responsavel' } }));
  check(r, { 'acompanhamentos ok': (x) => x.status === 200 });
}
