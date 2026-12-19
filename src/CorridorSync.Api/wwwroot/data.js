import { request } from './session.js';
export const corridors = {
  'ZA-ZW-BBG': { code: 'ZW', country: 'Zimbabwe', border: 'Beitbridge', color: '#285df6' },
  'ZA-BW-TLK': { code: 'BW', country: 'Botswana', border: 'Tlokweng', color: '#009d85' },
  'ZA-ZM-KAZ': { code: 'ZM', country: 'Zambia', border: 'Kazungula', color: '#824ce5' },
};
export const statuses = {
  PreLodged: ['Pre-cleared', 'green', 'circle-check'],
  PendingRiskReview: ['Pending review', 'amber', 'clock-3'],
  ReadyForPreLodgement: ['In progress', 'blue', 'truck'],
  BorderCleared: ['Border cleared', 'green', 'shield-check'],
  BlockedForRemediation: ['Blocked', 'red', 'circle-alert'],
  Cancelled: ['Cancelled', 'gray', 'x'],
  Draft: ['Draft', 'gray', 'file-text'],
};

export const day = 86400000;
const goods = [
  ['Vehicle parts', '87089990', 110],
  ['Steel bars', '72142000', 780],
  ['Laptop computers', '84713000', 650],
  ['Medicaments', '30049090', 45],
  ['Bottled wine', '22042100', 12.5],
];
const plates = ['GP 88 KL ZN', 'KY 64 RS GP', 'FG 12 NB GP', 'BC 71 TY GP', 'JW 05 XT GP'];
const states = [
  'PreLodged',
  'PendingRiskReview',
  'ReadyForPreLodgement',
  'PreLodged',
  'BorderCleared',
  'BlockedForRemediation',
];
const start = Date.now();
// Deterministic, browser-only examples. No generated rows are ever posted to SQL.
export function examples() {
  const result = [];
  const volumes = [19, 16, 24, 12, 26, 14, 17, 15, 12, 22, 14, 18, 10, 21];
  for (let d = 0; d < 60; d++) {
    const count = volumes[d % volumes.length];
    for (let j = 0; j < count; j++) {
      const i = result.length;
      const status =
        d >= 7 && d < 14 && j === 0
          ? 'PendingRiskReview'
          : i < states.length
            ? states[i]
            : states[[0, 0, 1, 0, 2, 4, 0, 3, 0, 2, 3, 5, 0, 4, 1, 0][(i * 7 + d) % 16]];
      const route = Object.keys(corridors)[[0, 1, 2, 0, 2, 0, 1][i % 7]];
      const [description, hsCode, declaredUnitValue] = goods[(i + d) % 5];
      const age = [2, 8, 15, 32, 48][j] ?? 60 + Math.floor(((j - 5) * 1260) / (count - 5));
      const timestamp = start - day * d - age * 60000;
      const held = ['PreLodged', 'ReadyForPreLodgement'].includes(status);
      result.push({
        id: 'CS-' + (10842 - i),
        route,
        status,
        timestamp,
        arrival: timestamp + day * (status === 'BorderCleared' ? 0 : 2),
        held: held ? [4280, 2150, 3640, 1875, 5320, 2480, 3140][i % 7] : 0,
        plate: plates[i % 5],
        line: {
          description,
          hsCode,
          declaredUnitValue,
          declaredCurrency: 'USD',
          quantityUnits: 100 + (i % 20),
          invoiceCartonCount: 12 + (i % 8),
          invoiceGrossWeightKg: 1250 + (i % 16) * 100,
        },
      });
    }
  }
  return result;
}

export function fromApi(item) {
  return {
    key: item.id,
    history: item.history,
    duty: item.dutyAmount,
    vat: item.importVatAmount,
    id: 'CS-' + item.id.slice(0, 8).toUpperCase(),
    route: item.corridorCode,
    status: item.status,
    timestamp: Date.parse(item.history[0]?.createdAt || item.createdAt),
    arrival: Date.parse(item.estimatedBorderArrival),
    plate: item.vehicleRegistration || plates[0],
    driver: item.driverName,
    version: item.version,
    lines: item.lineItems,
    unpriced: item.unpricedLines,
    customs: item.customsValue,
    line: item.lineItems[0],
    held: ['ReadyForPreLodgement', 'PreLodged'].includes(item.status) ? item.escrowRequired : 0,
  };
}

export async function draftRequest(input) {
  return request('shipments', input);
}
