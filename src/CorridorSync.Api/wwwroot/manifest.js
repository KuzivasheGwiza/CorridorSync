import { request } from './session.js';
import { corridors, day } from './data.js';

const localTime = (t) => new Date(t - new Date(t).getTimezoneOffset() * 60000).toISOString().slice(0, 16);
const lookup = (query) => request('shipments/tariffs?q=' + encodeURIComponent(query));
const numberInput = (name, label, max, step = '1') =>
  `<label>${label}<input name="${name}" required type="number" min="${step}" step="${step}" max="${max}"></label>`;

function wireLookup(card, initial, escape) {
  const input = card.querySelector('[name=hsCode]');
  const list = card.querySelector('[role=listbox]');
  const help = card.querySelector('.tariffHelp');
  const sadc = card.querySelector('[name=sadc]');
  const permit = card.querySelector('.permit');
  let timer,
    generation = 0,
    active = -1,
    results = [];
  function close() {
    list.hidden = true;
    active = -1;
    input.setAttribute('aria-expanded', 'false');
    input.removeAttribute('aria-activedescendant');
  }
  function select(item) {
    generation++;
    clearTimeout(timer);
    input.value = item.code;
    input.setCustomValidity('');
    help.textContent = item.name;
    const profile = item.profile;
    card.querySelector('.tariffTerms').textContent = profile
      ? `Training profile · Duty ${profile.mfnDutyRatePct}% · SADC threshold ${profile.minValueAddThresholdPct}%${profile.requiresImportPermit ? ' · Permit required' : ''}`
      : 'Schedule index · A compliance officer must verify requirements and enter a simulation duty rate.';
    sadc.disabled = !profile;
    if (!profile) sadc.checked = false;
    sadc.onchange();
    permit.open = !!(profile?.requiresImportPermit || card.querySelector('[name=permitNumber]').value);
    permit.querySelector('summary').textContent = profile?.requiresImportPermit
      ? 'Import permit · Number and file needed for clearance'
      : 'Import permit · Add number and file';
    close();
  }
  async function search(id) {
    const term = input.value.trim();
    try {
      const matches = await lookup(term);
      if (id !== generation) return;
      results = matches;
      const exact = matches.find((m) => m.code === term.replaceAll('.', ''));
      if (exact) return select(exact);
      if (document.activeElement !== input) return;
      active = -1;
      list.innerHTML =
        matches
          .map(
            (m, i) =>
              `<div role="option" id="${list.id}-${i}" aria-selected="false" data-index="${i}"><b>${m.code}</b><span>${escape(m.name)}${m.profile ? '<small>Training profile</small>' : ''}</span></div>`,
          )
          .join('') || '<p class="hint">No match. Try a shorter product name or code.</p>';
      list.hidden = false;
      input.setAttribute('aria-expanded', 'true');
    } catch (err) {
      if (id === generation) help.textContent = err.message;
    }
  }
  input.oninput = () => {
    clearTimeout(timer);
    close();
    input.setCustomValidity('Select a matching HS code from the results.');
    help.textContent = 'Search by product or code, then select a result.';
    card.querySelector('.tariffTerms').textContent = '';
    const id = ++generation;
    timer = setTimeout(() => search(id), 150);
  };
  input.onfocus = () => {
    if (!input.value || !input.validity.valid) search(++generation);
  };
  input.onblur = close;
  list.onmousedown = (e) => e.preventDefault();
  list.onclick = (e) => {
    const choice = e.target.closest('[role=option]');
    if (choice) select(results[choice.dataset.index]);
  };
  input.onkeydown = (e) => {
    if (e.key === 'Escape' && !list.hidden) {
      e.preventDefault();
      close();
      return;
    }
    if (e.key === 'Enter') {
      e.preventDefault();
      if (!list.hidden && results.length) select(results[Math.max(0, active)]);
      else if (!input.validity.valid) search(++generation);
      return;
    }
    if (!['ArrowUp', 'ArrowDown'].includes(e.key)) return;
    e.preventDefault();
    if (list.hidden || !results.length) return;
    active = (active + (e.key === 'ArrowDown' ? 1 : -1) + results.length) % results.length;
    Array.from(list.children).forEach((el, i) => el.setAttribute('aria-selected', String(i === active)));
    input.setAttribute('aria-activedescendant', list.children[active].id);
    list.children[active].scrollIntoView({ block: 'nearest' });
  };
  if (initial) {
    input.value = initial;
    input.oninput();
  }
}

function readPermit(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = () => reject(new Error('Unable to read permit file.'));
    reader.onload = () => resolve({ name: file.name, content: reader.result.split(',')[1] });
    reader.readAsDataURL(file);
  });
}

export function openManifest({ show, escape, previous, corridor, done }) {
  const now = Date.now(),
    route = previous?.route || corridor;
  show(
    previous ? 'Edit shipment · ' + previous.id : 'New shipment',
    `<form id="draft">
    <div class="manifestIntro">Transport details <small>Simulation · No funds reserved on save</small></div>
    <div class="formGrid">
      <label>Corridor<select name="corridorCode">${Object.entries(corridors)
        .map(
          ([code, c]) =>
            `<option value="${code}" ${route === code ? 'selected' : ''}>ZA → ${c.country} · ${c.border}</option>`,
        )
        .join('')}</select></label>
      <label>Estimated border arrival · Local time<input name="estimatedBorderArrival" required type="datetime-local" min="${localTime(now + 60000)}" value="${localTime(previous?.arrival > now ? previous.arrival : now + day * 2)}"></label>
      <label>Vehicle registration<input name="vehicleRegistration" required maxlength="24" pattern="[A-Za-z0-9 \\-]+" value="${escape(previous?.plate || 'GP 88 KL ZN')}"></label>
      <label>Driver name<input name="driverName" maxlength="80" placeholder="Simulation driver" value="${escape(previous?.driver || '')}"></label>
    </div>
    <div id="cargoLines"></div>
    <button class="secondary" type="button" id="addCargo">+ Add cargo line</button>
    <div class="manifestFooter"><div class="error" role="alert"></div><div class="formActions">
      <small id="lineSummary"></small>
      <button type="button" class="secondary" data-action="close">Cancel</button>
      <button class="primary">${previous ? 'Save changes' : 'Save draft'}</button>
    </div></div></form>`,
    'manifest',
  );
  const form = document.querySelector('#draft');
  const lines = form.querySelector('#cargoLines');
  const add = form.querySelector('#addCargo');
  let serial = 0;
  function update() {
    const n = lines.children.length;
    Array.from(lines.children).forEach((card, i) => {
      card.querySelector('.lineNo').textContent = 'Cargo line ' + String(i + 1).padStart(2, '0');
      card.querySelector('.removeLine').hidden = n === 1;
    });
    form.querySelector('#lineSummary').textContent = n + (n === 1 ? ' cargo line' : ' cargo lines');
    add.disabled = n >= 30;
  }
  function append(l = {}) {
    const card = document.createElement('fieldset');
    const id = 'hsMatches' + ++serial;
    card.innerHTML = `<div class="manifestIntro"><span class="lineNo"></span><button type="button" class="link removeLine">Remove line</button></div>
      <div class="formGrid">
        <label class="wide">Cargo description · As shown on the invoice<input name="description" maxlength="120" required placeholder="e.g. 15-inch laptop computers, model X"></label>
        <div class="wide lookup"><label>HS code<input name="hsCode" role="combobox" aria-autocomplete="list" aria-expanded="false" aria-controls="${id}" autocomplete="off" maxlength="100" required placeholder="Search by product or code, e.g. coffee or 0901"></label>
        <div role="listbox" aria-label="HS matches" hidden id="${id}"></div>
        <small class="tariffHelp" aria-live="polite">Search the SARS index or choose a training profile. Confirm the code against your documents.</small>
        <small class="tariffTerms"></small></div>
        ${numberInput('quantity', 'Quantity (units)', 10000000)}
        <label>Unit value<div class="price"><select name="currency" aria-label="Currency"><option>USD</option><option>ZAR</option></select><input name="unitValue" required type="number" step="0.0001" min="0.0001" max="999999999.9999" aria-label="Unit value"></div></label>
        ${numberInput('cartons', 'Invoice cartons', 1000000)}
        ${numberInput('weightKg', 'Invoice gross weight (kg)', 34000, '0.0001')}
        <label class="wide tick"><input type="checkbox" name="match" checked>Packing list matches the invoice counts and weight</label>
        ${numberInput('packingCartons', 'Packing list cartons', 1000000)}
        ${numberInput('packingWeightKg', 'Packing list weight (kg)', 34000, '0.0001')}
        <label class="wide tick"><input type="checkbox" name="sadc" disabled>Claim SADC origin with a certificate (training profiles only)</label>
        <label class="wide">Regional value added (%)<input name="localValueAddPct" type="number" min="0" step="0.0001" max="100" required></label>
      </div><details class="permit"><summary>Import permit · Add number and file</summary>
        <div class="formGrid"><label>Permit number<input name="permitNumber" maxlength="50" placeholder="Number on the permit"></label>
        <label>Permit file<input name="file" type="file" accept=".pdf,.jpg,.jpeg,.png"></label></div>
        ${l.permitFileName ? `<label class="tick"><input type="checkbox" name="keep" checked>Keep ${escape(l.permitFileName)} unless replaced</label>` : ''}
        <small>PDF, JPEG or PNG · 4 MiB per file, 12 MiB total. Use test documents only.</small>
      </details>`;
    lines.append(card);
    const f = (name) => card.querySelector('[name="' + name + '"]');
    for (const [key, value] of Object.entries({
      description: l.description,
      quantity: l.quantityUnits,
      unitValue: l.declaredUnitValue,
      currency: l.declaredCurrency,
      cartons: l.invoiceCartonCount,
      weightKg: l.invoiceGrossWeightKg,
      packingCartons: l.packingListCartonCount,
      packingWeightKg: l.packingListGrossWeightKg,
      localValueAddPct: l.localValueAddPct,
      permitNumber: l.attachedPermitNumber,
    }))
      if (value != null) f(key).value = value;
    f('match').checked =
      l.invoiceCartonCount === l.packingListCartonCount &&
      l.invoiceGrossWeightKg === l.packingListGrossWeightKg;
    f('sadc').checked = !!l.hasSadcOriginCertificate;
    const toggle = (name, hide) => {
      f(name).disabled = hide;
      f(name).closest('label').hidden = hide;
    };
    f('match').onchange = () =>
      ['packingCartons', 'packingWeightKg'].forEach((n) => toggle(n, f('match').checked));
    f('sadc').onchange = () => toggle('localValueAddPct', !f('sadc').checked);
    f('match').onchange();
    f('sadc').onchange();
    if (l.permitFileName) card.dataset.prior = l.id;
    card.querySelector('.removeLine').onclick = () => {
      card.remove();
      update();
    };
    wireLookup(card, l.hsCode, escape);
    update();
    return card;
  }
  for (const line of previous?.lines || [{}]) append(line);
  add.onclick = () => append().querySelector('input').focus();
  form.onsubmit = async (e) => {
    e.preventDefault();
    const button = form.querySelector('.primary'),
      error = form.querySelector('.error');
    error.textContent = '';
    button.disabled = true;
    try {
      const data = {
        id: previous?.key,
        version: previous?.version,
        lines: [],
        corridorCode: form.elements.corridorCode.value,
        estimatedBorderArrival: new Date(form.elements.estimatedBorderArrival.value).toISOString(),
        vehicleRegistration: form.elements.vehicleRegistration.value.trim(),
        driverName: form.elements.driverName.value.trim(),
      };
      let total = 0;
      for (const card of lines.children) {
        const f = (name) => card.querySelector('[name="' + name + '"]');
        const line = {
          description: f('description').value,
          hsCode: f('hsCode').value,
          currency: f('currency').value,
          sadc: f('sadc').checked,
          permitNumber: f('permitNumber').value,
        };
        for (const name of [
          'quantity',
          'unitValue',
          'cartons',
          'weightKg',
          'packingCartons',
          'packingWeightKg',
          'localValueAddPct',
        ])
          if (!f(name).disabled) line[name] = Number(f(name).value);
        const file = f('file').files[0];
        if (file) {
          total += file.size;
          if (file.size > 4194304 || total > 12582912)
            throw new Error('Use permits up to 4 MiB each and 12 MiB total.');
          line.permit = await readPermit(file);
        } else if (f('keep')?.checked) line.keepPermit = card.dataset.prior;
        data.lines.push(line);
      }
      done(await request('shipments/manifest', data));
    } catch (err) {
      error.textContent = err.message;
      button.disabled = false;
    }
  };
}
