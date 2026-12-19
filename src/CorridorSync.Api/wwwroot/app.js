import { corridors, statuses, day, examples, fromApi, draftRequest } from './data.js';
import { mapPanel, mountMap } from './map.js';
import { openManifest } from './manifest.js';
import { request, user, logout, roleLabel } from './session.js';
import { teamDialog, taskControls, applyTask } from './tasks.js';

const isAgent = user.role === 'Agent';
const readKey = 'cs.read.' + user.id;
const modeKey = 'cs.mode.' + user.id;

const $ = (selector) => document.querySelector(selector);
const modal = $('#modal');
const escape = (text) =>
  String(text).replace(
    /[&<>"']/g,
    (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c],
  );
const icon = (name, size = 18) =>
  `<svg class="icon" width="${size}" height="${size}" viewBox="0 0 24 24" aria-hidden="true"><use href="/assets/icons.svg#${name}"/></svg>`;
const money = (value) => '$' + value.toLocaleString('en-US', { maximumFractionDigits: 2 });
const date = (time) =>
  new Date(time).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
const relative = (time) => {
  const minutes = Math.max(0, Math.floor((Date.now() - time) / 60000));
  if (minutes < 1) return 'Just now';
  if (minutes < 60) return minutes + ' min ago';
  if (minutes < 1440) return Math.floor(minutes / 60) + ' hr ago';
  return date(time);
};
const pages = {
  dashboard: ['Dashboard', 'layout-dashboard'],
  shipments: ['Shipments', 'truck'],
  escrow: ['Escrow', 'wallet'],
  analytics: ['Analytics', 'chart-no-axes-combined'],
};
const headlines = {
  dashboard: 'Operations overview',
  shipments: 'Shipments',
  escrow: 'Duty escrow',
  analytics: 'Corridor analytics',
};
const sample = examples();
if (!isAgent) {
  delete pages.escrow;
  delete pages.analytics;
  pages.shipments[0] = 'My tasks';
  headlines.dashboard = user.role === 'Compliance' ? 'Compliance reviews' : 'Border crossings';
  headlines.shipments = 'My tasks';
}
let statement;
let saved = [],
  offline = false,
  demo = localStorage.getItem(modeKey) === 'demo',
  page = 'dashboard';
let range = demo ? 7 : 0,
  corridor = '',
  status = '',
  search = '',
  offset = 0,
  read = Number(localStorage.getItem(readKey) || 0);
let notifyTimer;
function notify(message) {
  $('#notice').textContent = message;
  clearTimeout(notifyTimer);
  notifyTimer = setTimeout(() => ($('#notice').textContent = ''), 4200);
}
const rows = () => (demo ? sample : saved);
const byRoute = (r) => !corridor || r.route === corridor;
const period = (prior = 0) =>
  rows().filter((r) => {
    const age = (Date.now() - r.timestamp) / day;
    return byRoute(r) && (!range || (age >= prior * range && age < (prior + 1) * range));
  });
const select = (name, label, options, current, symbol = '') =>
  `<label class="select">${symbol ? icon(symbol, 17) : ''}<select id="${name}" aria-label="${label}">${Object.entries(
    options,
  )
    .map(
      ([key, value]) =>
        `<option value="${key}" ${String(current) === key ? 'selected' : ''}>${value}</option>`,
    )
    .join('')}</select>${icon('chevron-down', 15)}</label>`;
const routeSelect = () =>
  select(
    'corridor',
    'Filter by corridor',
    { '': 'All corridors', ...Object.fromEntries(Object.entries(corridors).map(([k, v]) => [k, v.border])) },
    corridor,
  );
const badge = (s) => `<span class="badge ${statuses[s][1]}">${statuses[s][0]}</span>`;
const flag = (code) => `<img class="flag" alt="${code}" src="/assets/${code.toLowerCase()}.svg">`;
const routeLabel = (code) =>
  `<span class="route">${flag('ZA')} ZA ${icon('arrow-right', 14)} ${flag(corridors[code].code)} ${corridors[code].code}</span>`;
const close = `<button class="bare" data-action="close" aria-label="Close">${icon('x', 21)}</button>`;
function show(title, html, cls = '') {
  modal.className = cls;
  modal.innerHTML = `<div class="dialogHead"><h2 id="modalTitle">${title}</h2>${close}</div><div class="body">${html}</div>`;
  if (!modal.open) modal.showModal();
  modal.scrollTop = 0;
}
function header() {
  $('nav').innerHTML = Object.entries(pages)
    .map(
      ([key, [label, symbol]]) =>
        `<a href="#${key}" ${key === page ? 'aria-current="page"' : ''}>${icon(symbol)}${label}</a>`,
    )
    .join('');
  $('#tools').innerHTML =
    `<button class="mode" data-action="workspace">${demo ? 'Demo data' : 'My account'}${icon('chevron-down', 14)}</button>
    <button class="bare bell ${rows().some((r) => r.timestamp > read) ? 'unread' : ''}" aria-label="Notifications" data-action="alerts">${icon('bell', 21)}</button>
    <button class="profile" data-action="workspace" aria-label="Workspace settings"><span>${escape(
      user.name
        .split(/\s+/)
        .slice(0, 2)
        .map((n) => n[0])
        .join('')
        .toUpperCase(),
    )}</span>${icon('chevron-down', 15)}</button>`;
}
function render() {
  header();
  document.title = headlines[page] + ' · CorridorSync';
  const list = period();
  $('#main').innerHTML = `<div class="title"><h1>${headlines[page]}</h1><div class="actions">
    ${select('range', 'Date range', { 7: 'Last 7 days', 14: 'Last 14 days', 30: 'Last 30 days', 0: 'All time' }, range, 'calendar-days')}
    ${!isAgent ? `<button class="primary" data-action="refresh">${icon('refresh-cw')} Refresh queue</button>` : page === 'dashboard' || page === 'shipments' ? `<button class="primary" data-action="create">${icon('plus', 19)} New shipment</button>` : `<button class="primary" data-action="export">${icon('download')} Export CSV</button>`}</div></div>
    <div class="taskLine"><span><b>${escape(user.workspace)}</b> · ${roleLabel(user.role)} · ${demo ? 'Read-only examples' : 'Simulation'}</span>
      <div class="actions">${isAgent && !demo ? '<button class="link" data-action="refresh">Refresh</button>' : ''}${user.isOwner ? '<button class="link" data-action="team">Manage team</button>' : ''}</div></div>
    ${offline ? '<p class="error">Workspace unavailable. <button class="link" data-action="refresh">Reconnect</button></p>' : ''}
    ${
      page === 'dashboard'
        ? (isAgent ? metrics(list) : table(false)) +
          `<div class="middle">${mapPanel(icon, routeSelect())}<section class="activity"><div class="sectionHead"><h2>Recent activity</h2><button class="link" data-action="activity">View all</button></div>${activity(list.slice(0, 4))}</section></div>` +
          (isAgent ? table(true) : '')
        : page === 'shipments'
          ? table(false)
          : page === 'escrow'
            ? escrow(list)
            : metrics(list) + analytics(list)
    }`;
  if (page === 'dashboard') mountMap($('#map'), corridor, viewRoute, icon, demo);
  if ($('#records')) renderTable();
}

function spark(values, color) {
  const low = Math.min(...values),
    high = Math.max(...values);
  const pts = values.map((v, i) => [
    (i * 114) / (values.length - 1),
    high === low ? 25 : 35 - ((v - low) * 30) / (high - low),
  ]);
  let d = 'M' + pts[0];
  for (let i = 1; i < pts.length; i++) {
    const [x, y] = pts[i],
      [a, b] = pts[i - 1],
      mid = (x + a) / 2;
    d += ' C' + mid + ',' + b + ' ' + mid + ',' + y + ' ' + x + ',' + y;
  }
  return `<svg class="spark ${color}" viewBox="-2 0 118 48" aria-hidden="true">
    <defs><linearGradient id="${color}" x1="0" y1="0" x2="0" y2="1"><stop stop-color="currentColor" stop-opacity=".2"/><stop offset="1" stop-color="currentColor" stop-opacity="0"/></linearGradient></defs>
    <path d="${d} L114 48 H0 Z" fill="url(#${color})"/><path d="${d}" stroke="currentColor" stroke-linecap="round" stroke-width="2.4" fill="none"/></svg>`;
}
const sumHeld = (list) => list.reduce((sum, r) => sum + r.held, 0);
function metrics(list) {
  const prev = period(1);
  const defs = [
    ['Total shipments', 'package', 'blue', (a) => a.length, 'all'],
    [
      'Pre-cleared',
      'circle-check',
      'green',
      (a) => a.filter((r) => r.status === 'PreLodged').length,
      'PreLodged',
    ],
    [
      'Pending review',
      'clock-3',
      'amber',
      (a) => a.filter((r) => r.status === 'PendingRiskReview').length,
      'PendingRiskReview',
    ],
    ['Escrow held', 'wallet', 'purple', sumHeld, 'escrow'],
  ];
  const end = Date.now(),
    duration = (range || 60) * day;
  const bins = Array.from({ length: 14 }, (_, i) =>
    list.filter((r) => Math.floor(((end - r.timestamp) * 14) / duration) === 13 - i),
  );
  return (
    '<div class="metrics">' +
    defs
      .map(([title, symbol, color, calc, target]) => {
        const n = calc(list),
          p = calc(prev),
          change = p ? ((n - p) / p) * 100 : 0;
        const diff =
          range && p
            ? change === 0
              ? 'No change vs prev. ' + range + ' days'
              : `<span class="delta ${change < 0 === (color === 'amber') ? 'up' : 'down'}">${icon(change < 0 ? 'arrow-down' : 'arrow-up', 14)}${Math.abs(change).toFixed(1)}%</span> vs prev. ${range} days`
            : range
              ? 'No prior comparison'
              : 'All records';
        const amount = target === 'escrow' ? money(n) : n.toLocaleString();
        return `<button class="metric" data-metric="${target}"><span class="kTitle"><i class="tile ${color}">${icon(symbol, 19)}</i>${title}</span>
      <strong title="${amount}">${target === 'escrow' && n >= 1000000 ? '$' + (n / 1000000).toFixed(2) + 'M' : amount}</strong>
      <span class="comparison">${diff}</span>${spark(bins.map(calc), color)}</button>`;
      })
      .join('') +
    '</div>'
  );
}
const events = {
  PreLodged: ['Shipment pre-cleared', 'shield-check', 'green'],
  PendingRiskReview: ['Risk review required', 'circle-alert', 'amber'],
  ReadyForPreLodgement: ['Escrow reserved', 'wallet', 'purple'],
  BorderCleared: ['Border crossing cleared', 'circle-check', 'green'],
  BlockedForRemediation: ['Manifest blocked', 'file-warning', 'red'],
  Cancelled: ['Shipment cancelled', 'x', 'gray'],
  Draft: ['Shipment draft created', 'file-text', 'blue'],
};
const empty = (message) => `<div class="empty">${icon('inbox', 28)}${message}</div>`;
function activity(list) {
  return list.length
    ? `<div class="events">${list
        .map((r) => {
          const [label, symbol, color] = events[r.status];
          return `<button class="event" data-id="${r.id}"><i class="tile ${color}">${icon(symbol)}</i><span><b>${label}</b><small>${r.id} <em>·</em> ${corridors[r.route].border}</small></span><time>${relative(r.timestamp)}</time></button>`;
        })
        .join('')}</div>`
    : empty('No activity in this period');
}
function table(recent) {
  return `<section class="table"><div class="sectionHead"><h2>${recent ? 'Recent shipments' : 'Shipment register'}</h2>
    <div class="actions">${recent ? '<button data-action="all" class="link">View all shipments</button>' : routeSelect() + '<button class="secondary" data-action="export">' + icon('download', 16) + ' Export CSV</button>'}</div></div>
    ${
      recent
        ? ''
        : `<div class="filters"><label class="search">${icon('search')}<input id="search" type="search" aria-label="Search shipments" placeholder="Search ID, cargo, vehicle or border" value="${escape(search)}"></label>
    ${select('status', 'Filter by status', { '': 'All statuses', ...Object.fromEntries(Object.entries(statuses).map(([k, v]) => [k, v[0]])) }, status, 'list-filter')}</div>`
    }
    <div id="records"></div></section>`;
}
function matching() {
  return period().filter(
    (r) =>
      (!status || status === r.status) &&
      [
        r.id,
        r.plate,
        ...(r.lines || [r.line]).flatMap((l) => [l.description, l.hsCode, l.attachedPermitNumber]),
        r.driver,
        r.route,
        corridors[r.route].border,
      ]
        .join(' ')
        .toLowerCase()
        .includes(search.trim().toLowerCase()),
  );
}
function renderTable() {
  const recent = page === 'dashboard' && isAgent;
  const all = recent ? period() : page === 'escrow' ? period().filter((r) => r.held) : matching();
  const list = recent ? all.slice(0, 5) : all.slice(offset, offset + 10);
  $('#records').innerHTML = list.length
    ? `<div class="scroll"><table><thead><tr>
    ${['Shipment ID', 'Corridor', 'Border post', 'Vehicle', 'Escrow held', 'Status', 'Updated', ''].map((t) => '<th>' + t + '</th>').join('')}</tr></thead>
    <tbody>${list
      .map(
        (r) => `<tr data-id="${r.id}"><td><button class="id" data-id="${r.id}">${r.id}</button></td>
      <td>${routeLabel(r.route)}</td><td>${corridors[r.route].border}</td><td>${escape(r.plate)}</td><td>${r.held ? money(r.held) : '—'}</td>
      <td>${badge(r.status)}</td><td class="muted">${relative(r.timestamp)}</td><td>${icon('chevron-right', 16)}</td></tr>`,
      )
      .join('')}</tbody></table></div>
    ${recent ? '' : `<footer>${offset + 1}–${offset + list.length} of ${all.length}<button class="secondary" data-action="prev" ${offset ? '' : 'disabled'}>Previous</button><button class="secondary" data-action="next" ${offset + 10 >= all.length ? 'disabled' : ''}>Next</button></footer>`}`
    : empty(
        page === 'escrow'
          ? 'No escrow holds for this selection.'
          : isAgent
            ? 'No matching shipments. Try another filter or create a draft.'
            : user.role === 'Compliance'
              ? 'No flagged shipments awaiting review.'
              : 'No pre-cleared shipments awaiting crossing.',
      );
}

function analytics(list) {
  return `<section><div class="sectionHead"><h2>Shipments by corridor</h2>${routeSelect()}</div>
    <div class="breakdown">${Object.entries(corridors)
      .filter(([k]) => !corridor || k === corridor)
      .map(([code, c]) => {
        const volume = list.filter((r) => r.route === code).length,
          pct = list.length ? (100 * volume) / list.length : 0;
        return `<button data-route="${code}">${routeLabel(code)} ${c.border}<b>${volume} · ${pct.toFixed(1)}%</b>
      <span class="track"><i style="width:${pct}%;background:${c.color}"></i></span></button>`;
      })
      .join('')}</div></section>`;
}
function escrow(list) {
  const titles = {
    EscrowHold: 'Funds reserved',
    TopUp: 'Simulation top-up',
    CustomsSettlement: 'Customs settlement',
    Reversal: 'Hold released',
  };
  const wallet =
    demo || !statement
      ? ''
      : `<section class="wallet">
    <div class="sectionHead"><h2>My account · USD</h2><button data-action="fund" class="primary">Add test funds</button></div>
    <div class="walletTotals"><div>Available<strong>${money(statement.availableBalance)}</strong></div>
    <div>In escrow<strong>${money(statement.heldEscrowBalance)}</strong></div></div>
    <details><summary>Latest transactions · All corridors</summary>
    ${statement.items.map((i) => `<div class="member"><span>${titles[i.type]}<small>${date(i.createdAt)}${i.shipmentId ? ' · CS-' + i.shipmentId.slice(0, 8).toUpperCase() : ''}</small></span><b>USD ${i.amount.toFixed(4)}</b></div>`).join('') || '<p class="hint">No transactions yet. Opening simulation balance: USD 50,000.</p>'}</details></section>`;
  return (
    wallet +
    `<section><div class="sectionHead"><h2>Filtered holds · USD</h2>${routeSelect()}</div>
    <div class="balance"><strong>${money(sumHeld(list))}</strong><p>${list.filter((r) => r.held).length} active holds · ${demo ? 'Sample balances' : 'Simulated funds only'}</p></div></section>
    <section class="table"><div class="sectionHead"><h2>Escrow holds</h2></div><div id="records"></div></section>`
  );
}
async function fund() {
  if (demo || !statement || !isAgent) return;
  const current = await request('escrow');
  if (page !== 'escrow' || modal.open || demo) return;
  const version = current.rowVersion;
  show(
    'Add test funds',
    `<form id="fund"><p class="hint">Available: USD ${current.availableBalance.toFixed(4)}. No money will be transferred.</p>
    <div class="formGrid"><label class="wide">Amount (USD)<input type="number" name="amount" min="0.0001" max="1000000" step="0.0001" required></label></div>
    <div class="error" role="alert"></div><button class="primary">Add test funds</button></form>`,
  );
  $('#fund').onsubmit = async (e) => {
    e.preventDefault();
    const form = e.target;
    form.querySelector('button').disabled = true;
    try {
      await request('escrow/fund', { amount: form.elements.amount.valueAsNumber, version });
      modal.close();
      await load();
      notify('Simulation balance updated.');
    } catch (err) {
      form.querySelector('.error').textContent = err.message;
      form.querySelector('button').disabled = false;
    }
  };
}
function details(r) {
  const fields = {
    'Border post': corridors[r.route].border,
    Vehicle: r.plate,
    'Estimated arrival': new Date(r.arrival).toLocaleString('en-GB', {
      dateStyle: 'medium',
      timeStyle: 'short',
    }),
    Driver: r.driver || 'Simulation driver',
    'Escrow held': r.held ? money(r.held) + ' USD' : 'None',
    'Customs value': r.customs ? money(r.customs) + ' USD' : 'Not priced',
  };
  const dl = (obj) =>
    `<dl>${Object.entries(obj)
      .map(([k, v]) => `<div><dt>${k}</dt><dd>${escape(v)}</dd></div>`)
      .join('')}</dl>`;
  const cargo = (r.lines || [r.line])
    .map((l, i) => {
      const manual = r.unpriced?.includes(l.id);
      return `<div class="cargoDetail"><div class="manifestIntro"><b>Line ${i + 1} · ${escape(l.description)}</b><span>HS ${escape(l.hsCode)}</span></div>
      ${dl({
        Quantity: l.quantityUnits,
        'Unit value': l.declaredCurrency + ' ' + l.declaredUnitValue.toFixed(4),
        Invoice: l.invoiceCartonCount + ' cartons · ' + l.invoiceGrossWeightKg + ' kg',
        'Packing list':
          (l.packingListCartonCount ?? l.invoiceCartonCount) +
          ' cartons · ' +
          (l.packingListGrossWeightKg ?? l.invoiceGrossWeightKg) +
          ' kg',
        'SADC origin': l.hasSadcOriginCertificate ? l.localValueAddPct + '% regional value' : 'Not claimed',
        'Permit number': l.attachedPermitNumber || 'None',
      })}
      ${l.permitFileName ? `<a class="link" download href="/api/v1/shipments/${r.key}/permits/${l.id}">Download permit · ${escape(l.permitFileName)}</a>` : ''}
      ${l.reviewedDutyRatePct != null ? `<p class="hint">Reviewed duty: ${l.reviewedDutyRatePct}%</p>` : ''}
      ${manual ? (user.role === 'Compliance' ? `<div class="formGrid"><label class="wide">Simulation duty (%) · Verify classification and permits before approving<input data-rate="${l.id}" type="number" required min="0" max="100" step="0.0001"></label></div>` : '<p class="hint">Officer pricing required.</p>') : ''}
    </div>`;
    })
    .join('');
  const draft = !demo && isAgent && r.status === 'Draft';
  show(
    r.id,
    `<div class="between">${routeLabel(r.route)}${badge(r.status)}</div>${dl(fields)}${cargo}
    ${draft ? '<div id="preview" class="hint" aria-live="polite">Checking manifest and estimating escrow…</div>' : ''}
    ${demo ? '<p class="hint">Demonstration shipment · Sample data only.</p>' : taskControls(r, escape)}`,
    'shipmentDetail',
  );
  if (draft) preview(r);
}
async function preview(r) {
  const panel = $('#preview');
  const submit = modal.querySelector('[data-operation=pre-clear]');
  submit.disabled = true;
  try {
    const result = await request('shipments/' + r.key + '/preview');
    if (result.version !== r.version) throw new Error('The manifest changed. Refresh the workspace.');
    const amounts = result.escrowRequired
      ? `<br>Duty ${result.dutyAmount.toFixed(4)} + VAT ${result.importVatAmount.toFixed(4)}<br><b>Estimated escrow · USD ${result.escrowRequired.toFixed(4)}</b>`
      : '';
    panel.innerHTML = '<b>Pre-clearance preview</b><br>' + escape(result.message) + amounts;
    if (result.status === 'PendingRiskReview') panel.innerHTML += '<br>No hold until compliance approves.';
    if (result.status === 'BlockedForRemediation')
      panel.innerHTML += '<br>Submitting will mark the shipment blocked without reserving funds.';
    submit.disabled = false;
  } catch (err) {
    panel.textContent = err.message;
  }
}
function create(previous) {
  if (!isAgent) return;
  if (offline) return notify('Reconnect to the workspace before creating a shipment.');
  openManifest({
    show,
    escape,
    previous,
    corridor,
    done: (result) => {
      const item = fromApi(result);
      saved = [item, ...saved.filter((s) => s.key !== item.key)];
      switchMode(false);
      details(item);
    },
  });
}
function workspace() {
  show(
    escape(user.name),
    `<p class="hint">${escape(user.email)}<br>${escape(user.workspace)} · ${roleLabel(user.role)}${user.isOwner ? ' · Owner' : ''}</p>
    <div class="choices">${[
      ['demo', 'Demo data', 'Explore simulated routes, statuses and balances.'],
      ['local', 'My workspace', 'View your assigned shipments and tasks.'],
    ]
      .map(
        ([key, title, info]) =>
          `<button data-action="${key}"><span><b>${title}</b><small>${info}</small></span>${demo === (key === 'demo') ? icon('check') : ''}</button>`,
      )
      .join('')}</div>
    <div class="teamActions">${user.isOwner ? '<button class="secondary" data-action="team">Manage team</button>' : ''}<button class="primary" data-action="logout">Sign out</button></div>`,
  );
}
function switchMode(value) {
  demo = value;
  localStorage.setItem(modeKey, demo ? 'demo' : 'local');
  range = demo ? 7 : 0;
  modal.close();
  corridor = '';
  status = '';
  search = '';
  offset = 0;
  render();
}
function viewRoute(code) {
  const c = corridors[code],
    list = period().filter((r) => r.route === code);
  show(
    c.border,
    `<div class="between">${routeLabel(code)}<b>${list.length} shipments</b></div>
    <p class="hint">South Africa to ${c.country} · ${range ? 'Last ' + range + ' days' : 'All time'}</p>
    ${activity(list.slice(0, 4))}<button class="primary full" data-route="${code}">View shipments</button>`,
  );
}

function exportCsv() {
  const list =
    page === 'escrow' ? period().filter((r) => r.held) : page === 'shipments' ? matching() : period();
  if (!list.length) return notify('No shipments match the current filters.');
  const data = [
    'Shipment ID,Corridor,Border post,Status,Escrow held (USD),Updated (UTC)',
    ...list.map((r) =>
      [
        r.id,
        r.route,
        corridors[r.route].border,
        statuses[r.status][0],
        r.held,
        new Date(r.timestamp).toISOString(),
      ].join(','),
    ),
  ];
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([data.join('\r\n')], { type: 'text/csv' }));
  a.download = 'corridorsync-' + (demo ? 'demo' : 'local') + '-' + page + '.csv';
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 1000);
}
function go(target) {
  modal.close();
  offset = 0;
  search = '';
  if (location.hash === '#' + target) {
    render();
    window.scrollTo(0, 0);
  } else location.hash = target;
}
function navigate() {
  const key = location.hash.slice(1);
  page = Object.hasOwn(pages, key) ? key : 'dashboard';
  if (page !== 'shipments') status = '';
  search = '';
  offset = 0;
  render();
  window.scrollTo(0, 0);
}
window.addEventListener('hashchange', navigate);
document.addEventListener('change', (e) => {
  const { id, value } = e.target;
  if (id === 'range') range = Number(value);
  else if (id === 'corridor') corridor = value;
  else if (id === 'status') status = value;
  else return;
  offset = 0;
  render();
});
document.addEventListener('input', (e) => {
  if (e.target.id === 'search') {
    search = e.target.value;
    offset = 0;
    renderTable();
  }
});
document.addEventListener('click', (e) => {
  if (e.target === modal && !e.target.closest('.body,.dialogHead')) {
    modal.close();
    return;
  }
  const button = e.target.closest('[data-action],[data-id],[data-metric],[data-route]');
  if (!button) return;
  const { action, id, metric, route } = button.dataset;
  if (id) return details(rows().find((r) => r.id === id));
  if (action === 'team') return teamDialog(show, escape, notify).catch((err) => notify(err.message));
  if (action === 'logout')
    return logout().catch((err) => {
      modal.close();
      notify(err.message);
    });
  if (action === 'correct') return create(saved.find((r) => r.key === button.dataset.key));
  if (action === 'task') return applyTask(button, load, notify, modal);
  if (route) {
    corridor = route;
    status = '';
    return go('shipments');
  }
  if (metric) {
    status = ['all', 'escrow'].includes(metric) ? '' : metric;
    return go(metric === 'escrow' ? 'escrow' : 'shipments');
  }
  switch (action) {
    case 'fund':
      fund().catch((err) => notify(err.message));
      break;
    case 'workspace':
      workspace();
      break;
    case 'demo':
    case 'local':
      switchMode(action === 'demo');
      break;
    case 'refresh':
      load();
      break;
    case 'create':
      create();
      break;
    case 'all':
      status = '';
      go('shipments');
      break;
    case 'export':
      exportCsv();
      break;
    case 'close':
      modal.close();
      break;
    case 'activity':
      show('Recent activity', activity(period()));
      break;
    case 'alerts':
      show('Notifications', activity(rows().slice(0, 8)));
      read = Date.now();
      localStorage.setItem(readKey, read);
      header();
      break;
    case 'prev':
    case 'next':
      offset += action === 'prev' ? -10 : 10;
      renderTable();
      break;
    case 'expand':
      show('Corridor map', mapPanel(icon, '', true), 'large');
      mountMap(modal.querySelector('.map'), corridor, viewRoute, icon, demo);
      break;
  }
});
async function load() {
  try {
    const [data, account] = await Promise.all([draftRequest(), isAgent ? request('escrow') : null]);
    const next = data.map(fromApi);
    const changed = JSON.stringify(account) !== JSON.stringify(statement);
    statement = account;
    if (!changed && !offline && JSON.stringify(next) === JSON.stringify(saved) && !modal.open) return;
    saved = next;
    if (offset >= saved.length) offset = 0;
    offline = false;
  } catch {
    offline = true;
  }
  render();
}
navigate();
load();
setInterval(() => {
  if (
    !document.hidden &&
    !modal.open &&
    !demo &&
    !offline &&
    !document.activeElement.matches('input, select') &&
    (!isAgent ||
      page === 'escrow' ||
      saved.some((r) => ['PendingRiskReview', 'ReadyForPreLodgement', 'PreLodged'].includes(r.status)))
  )
    load();
}, 10000);
