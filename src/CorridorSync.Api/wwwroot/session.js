const access = document.getElementById('access');
const roles = { Agent: 'Clearing agent', Compliance: 'Compliance officer', Border: 'Border official' };
export const roleLabel = (role) => roles[role];
export let user;
let csrf,
  invite = location.hash.match(/^#join=([a-fA-F0-9]{64})$/)?.[1];
const channel = 'BroadcastChannel' in window ? new BroadcastChannel('cs-session') : null;
if (channel) channel.onmessage = () => location.reload();
window.addEventListener('pageshow', (e) => {
  if (e.persisted) location.reload();
});

export async function request(path, data, version) {
  const response = await fetch('/api/v1/' + path, {
    cache: 'no-store',
    ...(data !== undefined
      ? {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json',
            'X-CSRF-TOKEN': csrf,
            ...(version ? { 'If-Match': '"' + version + '"' } : {}),
          },
          body: JSON.stringify(data),
        }
      : {}),
  });
  const body = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) {
    if (response.status === 401 && user) {
      // Outstanding refreshes may still finish before navigation. Hide the
      // workspace immediately but keep its render targets until unload.
      document.querySelector('dialog')?.close();
      document.body.classList.add('signedOut');
      location.reload();
    }
    throw new Error(
      body?.detail ||
        Object.values(body?.errors || {}).flat()[0] ||
        {
          401: 'Email or password is incorrect.',
          403: 'You do not have permission for this action.',
          404: 'This task is no longer assigned to you. Refresh the queue.',
          429: 'Too many attempts. Please wait a minute.',
        }[response.status] ||
        'Unable to complete the request. Refresh and try again.',
    );
  }
  return body;
}
export async function logout() {
  await request('auth/logout', {});
  channel?.postMessage('signed-out');
  history.replaceState(null, '', location.pathname);
  location.reload();
}

const brand = '<div class="brand"><img src="/assets/mark.svg" alt="">CorridorSync</div>';
const pin = (name, x, y, flag) =>
  `<span class="pin" style="left:${x}%;top:${y}%"><b><img src="/assets/${flag}.svg" alt="">${name}</b></span>`;
function network() {
  return `<div class="network" aria-hidden="true">
    <div class="atlas">
      <svg viewBox="0 0 1000 1000" fill="none" preserveAspectRatio="none">
        <path d="M530 827 Q645 720 656 562 T712 267 M530 827 Q535 652 451 510 Q410 414 330 264 Q420 128 549 110 M530 827 Q440 831 388 721" stroke="#a7caff" stroke-width="3.5" stroke-dasharray="9 8"/>
      </svg>
      ${pin('Johannesburg', 53, 82.7, 'za')}${pin('Gaborone', 38.8, 72.1, 'bw')}${pin('Harare', 71.2, 26.7, 'zw')}${pin('Lusaka', 54.9, 11, 'zm')}
      <span class="crossing" style="left:33%;top:26.4%">Kazungula</span>
      <span class="crossing" style="left:65.6%;top:56.2%">Beitbridge</span>
      <span class="freight"><svg width="24" height="24" class="icon" viewBox="0 0 24 24"><use href="/assets/icons.svg#truck"/></svg></span>
    </div>
  </div>`;
}

function loginView(register = false) {
  document.title = (register ? 'Create account' : 'Sign in') + ' · CorridorSync';
  access.innerHTML = `<div class="accountSide">${brand}
    <form id="signin">
      <h1>${invite ? 'Join your team' : register ? 'Create a workspace' : 'Welcome back'}</h1>
      <p>${invite ? 'Use the email address your invitation was sent to.' : register ? 'Start a separate workspace as its owner and first clearing agent.' : 'Sign in to your CorridorSync workspace.'}</p>
      ${register ? `<label>Full name<input name="name" maxlength="80" required autocomplete="name" placeholder="Your full name"></label>${!invite ? '<label>Workspace name<input name="workspace" maxlength="100" required placeholder="Company or team name" autocomplete="organization"></label>' : ''}` : ''}
      <label>Email address<input name="email" type="email" maxlength="254" autocomplete="username" required placeholder="you@company.com"></label>
      <label>Password<span class="pass"><input name="password" type="password" required autocomplete="${register ? 'new-password' : 'current-password'}" minlength="${register ? 12 : 1}" maxlength="128" placeholder="${register ? 'At least 12 characters' : 'Enter your password'}"><button type="button" class="link reveal">Show</button></span></label>
      <div class="error" role="alert"></div>
      <button class="primary full" type="submit">${invite ? 'Join workspace' : register ? 'Create workspace' : 'Sign in'}</button>
      <div class="alternative">${register ? 'Already have an account?' : 'New to CorridorSync?'} <button class="link" type="button" id="toggle">${register ? 'Sign in' : 'Create a workspace'}</button></div>
    </form>
    <small>CorridorSync · Customs simulation workspace</small></div>${network()}`;
  const form = document.querySelector('#signin');
  form.querySelector('.reveal').onclick = (e) => {
    const p = form.elements.password;
    p.type = p.type === 'password' ? 'text' : 'password';
    e.target.textContent = p.type === 'password' ? 'Show' : 'Hide';
  };
  form.querySelector('#toggle').onclick = () => {
    if (invite) {
      invite = null;
      history.replaceState(null, '', location.pathname);
    }
    loginView(!register);
  };
  form.onsubmit = async (e) => {
    e.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    if (invite) data.invite = invite;
    const button = form.querySelector('[type=submit]');
    button.disabled = true;
    try {
      await request(register ? 'auth/register' : 'auth/login', data);
      channel?.postMessage('signed-in');
      history.replaceState(null, '', location.pathname);
      location.reload();
    } catch (err) {
      form.querySelector('.error').textContent = err.message;
      button.disabled = false;
    }
  };
}

async function boot() {
  try {
    const info = await request('auth/session');
    csrf = info.csrf;
    user = info.user;
    if (!user) return loginView(!!invite);
    if (invite) {
      access.innerHTML = `<div class="accountSide">${brand}<div><h1>You're already signed in</h1><p>Sign out before joining with a different email.</p><button class="primary full">Sign out to join</button></div></div>${network()}`;
      access.querySelector('button').onclick = async () => {
        await request('auth/logout', {});
        channel?.postMessage('signed-out');
        location.reload();
      };
      return;
    }
    await import('./app.js');
    document.body.classList.remove('signedOut');
    access.remove();
    const expiresIn = 8 * 60 * 60 * 1000;
    const verify = async () => {
      try {
        const current = await request('auth/session');
        if (current.user?.id !== user.id) location.reload();
      } catch {
        /* Failed requests are also checked at the API. */
      }
    };
    window.addEventListener('focus', verify);
    setInterval(verify, 60000);
    setTimeout(() => location.reload(), expiresIn);
  } catch {
    access.innerHTML =
      '<div class="accountSide">' +
      brand +
      '<p>Cannot reach the workspace. <button class="link">Retry</button></p></div>';
    access.querySelector('button').onclick = () => location.reload();
  }
}
boot();
