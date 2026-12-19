import { request, user, roleLabel } from './session.js';

export async function teamDialog(show, escape, notify) {
  const team = await request('auth/team');
  const people = team.members
    .map(
      (
        person,
      ) => `<div class="member"><span><b>${escape(person.name)}</b> · ${roleLabel(person.role)}${person.isOwner ? ' · Owner' : ''}
    <small>${escape(person.email)}${person.disabled ? ' · Disabled' : ''}</small></span>
    ${person.isOwner ? '' : `<button class="link" data-member="${person.id}" data-enable="${person.disabled}">${person.disabled ? 'Enable' : 'Disable'}</button>`}</div>`,
    )
    .join('');
  const pending = team.invites
    .map(
      (i) => `<div class="member"><span>${escape(i.email)}<small>${roleLabel(i.role)} · Invited</small></span>
    <button class="link" data-revoke="${escape(i.email)}" data-role="${i.role}">Revoke</button></div>`,
    )
    .join('');
  show(
    'Manage team',
    `<p class="hint">${escape(user.workspace)} · Invite people to work in this simulation.</p>
  <form id="invite">
    <div class="formGrid">
      <label class="wide">Teammate email<input type="email" required maxlength="254" name="email" placeholder="teammate@company.com"></label>
      <label class="wide">Role<select name="role"><option value="Compliance">Compliance officer</option><option value="Border">Border official</option><option value="Agent">Clearing agent</option></select></label>
      <button class="wide primary">Create invitation link</button>
    </div>
  </form>
  <div id="invited"></div>
  <div class="error" id="teamError" role="alert"></div>
  <div id="members">${people}${pending}</div>`,
  );
  const form = document.querySelector('#invite');
  const fail = (err) => (document.querySelector('#teamError').textContent = err.message);
  form.onsubmit = async (e) => {
    e.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    form.querySelector('button').disabled = true;
    try {
      const { code } = await request('auth/invite', data);
      await teamDialog(show, escape, notify);
      const panel = document.querySelector('#invited');
      panel.innerHTML = `<p class="hint">Share privately with ${escape(data.email)}. The link works once and expires in 24 hours. A localhost link opens on this computer only.</p>
        <input class="inviteLink" readonly aria-label="Invitation link">
        <button class="secondary">Copy invitation link</button><br>`;
      const link = panel.querySelector('input');
      link.value = location.origin + '/#join=' + code;
      panel.querySelector('button').onclick = async (e) => {
        try {
          await navigator.clipboard.writeText(link.value);
          e.target.textContent = 'Copied';
        } catch {
          link.select();
          e.target.textContent = 'Select and copy the link';
        }
      };
      link.focus();
      link.select();
    } catch (err) {
      fail(err);
      form.querySelector('button').disabled = false;
    }
  };
  document.querySelector('#members').onclick = async (e) => {
    const b = e.target.closest('button');
    if (!b) return;
    b.disabled = true;
    try {
      if (b.dataset.member)
        await request('auth/team/' + b.dataset.member + '/access', b.dataset.enable === 'true');
      else await request('auth/revoke-invite', { email: b.dataset.revoke, role: b.dataset.role });
      await teamDialog(show, escape, notify);
    } catch (err) {
      fail(err);
      b.disabled = false;
    }
  };
}

export function taskControls(record, escape) {
  const button = (label, operation, cls = 'primary') =>
    `<button class="${cls}" data-action="task" data-operation="${operation}" data-version="${record.version}" data-key="${record.key}">${label}</button>`;
  let controls = '';
  if (user.role === 'Agent' && record.status === 'Draft')
    controls =
      `<button class="secondary" data-action="correct" data-key="${record.key}">Edit draft</button>` +
      button('Submit for pre-clearance', 'pre-clear');
  if (user.role === 'Agent' && record.status === 'BlockedForRemediation')
    controls = `<button class="primary" data-action="correct" data-key="${record.key}">Correct manifest</button>`;
  if (
    user.role === 'Agent' &&
    ['Draft', 'BlockedForRemediation', 'PendingRiskReview', 'PreLodged'].includes(record.status)
  )
    controls += button('Cancel shipment', 'cancel', 'link danger');
  if (user.role === 'Compliance' && record.status === 'PendingRiskReview')
    controls = `<label class="wide">Review note<input name="note" maxlength="300" placeholder="Required when returning a shipment"></label>
    ${button('Return for correction', 'return', 'secondary')}${button('Approve risk', 'approve')}`;
  if (user.role === 'Border' && record.status === 'PreLodged')
    controls = `<label class="wide"><input required name="crossed" type="checkbox"> I confirm this simulated crossing</label>${button('Settle crossing', 'settle-border')}`;
  return `<p class="hint">Simulation only · No real funds or customs filings.${record.duty || record.vat ? `<br>Duty: USD ${record.duty.toFixed(4)} · VAT: USD ${record.vat.toFixed(4)}` : ''}
</p>
    <ul class="history">${record.history.map((e) => `<li>${escape(e.message)}<small>${new Date(e.createdAt).toLocaleString('en-GB')}</small></li>`).join('')}</ul>
    <div class="error" role="alert"></div>
    <div class="workControls">${controls}</div>`;
}

export async function applyTask(button, load, notify, modal) {
  const { operation, key } = button.dataset;
  const error = modal.querySelector('.error');
  const note = modal.querySelector('[name=note]')?.value.trim();
  const isReview = ['approve', 'return'].includes(operation);
  if (operation === 'return' && !note) {
    error.textContent = 'Add a reason for the agent.';
    return;
  }
  if (operation === 'settle-border' && !modal.querySelector('[name=crossed]').checked) {
    error.textContent = 'Please confirm the crossing.';
    return;
  }
  if (
    operation === 'cancel' &&
    !confirm('Cancel this shipment and release any held simulation funds? This cannot be undone.')
  )
    return;
  const rates = {};
  if (operation === 'approve') {
    for (const input of modal.querySelectorAll('[data-rate]')) {
      if (!input.reportValidity()) return;
      rates[input.dataset.rate] = input.valueAsNumber;
    }
  }
  const controls = modal.querySelectorAll('button');
  controls.forEach((b) => (b.disabled = true));
  try {
    const result = await request(
      'shipments/' + key + '/' + (isReview ? 'resolve-risk' : operation),
      isReview ? { approved: operation === 'approve', note, rates } : {},
      button.dataset.version,
    );
    modal.close();
    await load();
    notify(result.message);
  } catch (err) {
    controls.forEach((b) => (b.disabled = false));
    error.textContent = err.message;
  }
}
