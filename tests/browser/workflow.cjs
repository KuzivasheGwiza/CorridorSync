const { chromium } = require('playwright-core');
const { randomUUID } = require('node:crypto');
const assert = require('node:assert/strict');
// Use a disposable simulation database; this test creates accounts and journals.
const origin = process.env.CORRIDORSYNC_TEST_ORIGIN;
if (!origin || !['localhost', '127.0.0.1'].includes(new URL(origin).hostname))
  throw new Error('Set CORRIDORSYNC_TEST_ORIGIN to a local test instance.');
const password = randomUUID();
const tag = randomUUID().slice(0, 8);
const email = (name) => name + tag + '@example.test';
(async () => {
  const browser = await chromium.launch({ channel: 'chrome', headless: true });
  const errors = [];
  try {
    async function visit(link = origin, width = 1280) {
      const p = await browser.newPage({ viewport: { width, height: 900 } });
      p.setDefaultTimeout(10000);
      p.on('pageerror', (err) => errors.push(err.stack));
      p.on('response', async (r) => {
        if (r.status() >= 500)
          console.log('Server error', r.status(), r.url(), (await r.text().catch(() => '')).slice(0, 500));
      });
      await p.goto(link, { waitUntil: 'networkidle' });
      return p;
    }
    const shot = (p, n) =>
      process.env.CORRIDORSYNC_SCREENSHOTS
        ? p.screenshot({ path: process.env.CORRIDORSYNC_SCREENSHOTS + '/' + n + '.png', fullPage: true })
        : Promise.resolve();
    async function api(p, path, data, csrf = true) {
      return await p.evaluate(
        async ({ path, data, csrf }) => {
          const session = await (await fetch('/api/v1/auth/session')).json();
          const response = await fetch(
            '/api/v1/' + path,
            data === undefined
              ? {}
              : {
                  method: 'POST',
                  headers: {
                    'Content-Type': 'application/json',
                    ...(csrf ? { 'X-CSRF-TOKEN': session.csrf } : {}),
                  },
                  body: JSON.stringify(data),
                },
          );
          const result = await response.json().catch(() => null);
          return { status: response.status, result };
        },
        { path, data, csrf },
      );
    }
    async function register(p, name, owner = false) {
      if (owner) {
        await p.locator('#toggle').click();
        await p.fill('[name=workspace]', name + ' Transport');
      }
      await p.fill('[name=name]', name);
      await p.fill('[name=email]', email(name));
      await p.fill('[name=password]', password);
      await p.locator('#signin .primary').click();
      await p.locator('.profile').waitFor();
    }
    const owner = await visit();
    await shot(owner, 'signin');
    assert.equal((await api(owner, 'shipments')).status, 401);
    assert.equal((await api(owner, 'auth/login', { email: email('owner'), password }, false)).status, 400);
    await register(owner, 'owner', true);
    console.log('registration, anonymous and CSRF checks passed');
    async function invite(name, role) {
      await owner.locator('.taskLine [data-action=team]').click();
      await owner.fill('#invite [name=email]', email(name));
      await owner.selectOption('#invite [name=role]', role);
      await owner.locator('#invite button').click();
      const link = await owner.locator('.inviteLink').inputValue();
      await owner.keyboard.press('Escape');
      const p = await visit(link, name === 'review' ? 390 : 1280);
      if (name === 'review') {
        const wrong = await api(p, 'auth/register', {
          email: email('wrong'),
          name: 'Wrong person',
          password,
          invite: link.split('=')[1],
        });
        assert.equal(wrong.status, 400);
      }
      await register(p, name);
      if (name === 'review') {
        const retry = await visit();
        const replay = await api(retry, 'auth/register', {
          email: email(name),
          name,
          password,
          invite: link.split('=')[1],
        });
        assert.equal(replay.status, 400);
        await retry.close();
      }
      assert.equal((await api(p, 'auth/session')).result.user.role, role);
      return p;
    }
    const reviewer = await invite('review', 'Compliance');
    const border = await invite('border', 'Border');
    const colleague = await invite('colleague', 'Agent');
    const outsider = await visit();
    await register(outsider, 'outsider', true);
    assert.equal((await api(reviewer, 'auth/team')).status, 403);
    assert.equal((await api(reviewer, 'shipments', {})).status, 403);
    console.log('invites, roles and team authorization passed');
    await owner.locator('[data-action=create]').click();
    for (const [key, value] of Object.entries({
      description: 'Laptop computers',
      unitValue: '125.1532',
      weightKg: '80.55',
      quantity: '5',
      cartons: '2',
    }))
      await owner.fill('#draft [name=' + key + ']', value);
    await owner.fill('[name=hsCode]', 'laptop');
    await owner.getByRole('option').filter({ hasText: '84713000' }).click();
    await shot(owner, 'manifest');
    await owner.locator('#addCargo').click();
    const second = owner.locator('fieldset').nth(1);
    await second.locator('[name=hsCode]').fill('coffee arabica');
    await second.getByRole('option').filter({ hasText: '09011110' }).click();
    for (const [key, value] of Object.entries({
      description: 'Green arabica beans',
      quantity: '2',
      cartons: '2',
      weightKg: '10',
      unitValue: '12',
    }))
      await second.locator('[name=' + key + ']').fill(value);
    await second.locator('summary').click();
    await second.locator('[name=permitNumber]').fill('SIM-123');
    const pdf = Buffer.from('%PDF-1.4\n%%EOF');
    await second
      .locator('[type=file]')
      .setInputFiles({ name: 'test-permit.pdf', mimeType: 'application/pdf', buffer: pdf });
    await owner.locator('#draft .primary').click();
    await owner.locator('[data-operation=pre-clear]').waitFor();
    const original = (await api(owner, 'shipments')).result[0];
    const id = original.id;
    assert.equal(original.lineItems.length, 2);
    await owner.locator('[data-action=correct]').click();
    await owner
      .locator('.tariffTerms')
      .nth(1)
      .getByText(/officer/i)
      .waitFor();
    await owner.locator('[name=driverName]').fill('Demo Driver');
    await owner.locator('#draft .primary').click();
    await owner.locator('[data-operation=pre-clear]').waitFor();
    const edited = (await api(owner, 'shipments')).result[0];
    assert.equal(edited.id, id);
    assert.equal(edited.driverName, 'Demo Driver');
    assert.equal(edited.lineItems[1].permitFileName, 'test-permit.pdf');
    const permitPath = 'shipments/' + id + '/permits/' + edited.lineItems[1].id;
    assert.equal((await api(colleague, permitPath)).status, 404);
    assert.equal((await api(reviewer, permitPath)).status, 404);
    assert.equal((await api(outsider, permitPath)).status, 404);
    assert.equal((await api(colleague, 'shipments')).result.length, 0);
    assert.equal((await api(outsider, 'shipments')).result.length, 0);
    assert.equal((await api(colleague, 'shipments/' + id + '/pre-clear', {})).status, 404);
    assert.equal((await api(owner, 'shipments/' + id + '/resolve-risk', { approved: true })).status, 403);
    await owner.locator('[data-operation=pre-clear]').click();
    await owner.locator('dialog').waitFor({ state: 'hidden' });
    assert.equal((await api(border, 'shipments')).result.length, 0);
    console.log('tenant isolation, agent separation and submission passed');
    await reviewer.locator('.title [data-action=refresh]').click();
    await reviewer.locator('.id').first().click();
    const download = await reviewer.request.get(origin + '/api/v1/' + permitPath);
    assert.ok(download.ok());
    assert.deepEqual(await download.body(), pdf);
    assert.match(download.headers()['content-disposition'], /attachment/);
    assert.equal((await api(reviewer, 'shipments/' + id + '/resolve-risk', { approved: true })).status, 409);
    await reviewer.locator('[data-rate]').fill('10');
    await shot(reviewer, 'review');
    await reviewer.locator('[data-operation=approve]').click();
    await reviewer.locator('dialog').waitFor({ state: 'hidden' });
    let available = false;
    for (let i = 0; i < 25; i++) {
      if ((await api(border, 'shipments')).result.length === 1) {
        available = true;
        break;
      }
      await new Promise((resolve) => setTimeout(resolve, 1000));
    }
    assert.ok(available, 'Outbox did not dispatch');
    await border.locator('.title [data-action=refresh]').click();
    await border.locator('.id').first().click();
    await border.locator('[name=crossed]').check();
    await border.locator('[data-operation=settle-border]').click();
    await border.locator('dialog').waitFor({ state: 'hidden' });
    assert.equal((await api(owner, 'shipments')).result[0].status, 'BorderCleared');
    assert.equal((await api(border, 'shipments/' + id + '/settle-border', {})).status, 404);
    assert.equal((await api(reviewer, permitPath)).status, 404);
    const balance = (await api(owner, 'escrow')).result;
    assert.equal(balance.availableBalance, 50000 - (2.4 + 3.96 + 93.8649));
    assert.equal(balance.heldEscrowBalance, 0);
    assert.equal(balance.items.length, 2);
    assert.equal((await api(reviewer, 'escrow')).status, 403);
    console.log('review, simulated dispatch, settlement and replay prevention passed');
    const draft = {
      description: 'Parts',
      hsCode: '87089990',
      currency: 'USD',
      quantity: 1,
      unitValue: 8,
      weightKg: 3,
      cartons: 1,
      corridorCode: 'ZA-BW-TLK',
      estimatedBorderArrival: new Date(Date.now() + 86400000).toISOString(),
    };
    const returned = await api(owner, 'shipments', draft);
    assert.equal(returned.status, 201);
    const reviewPath = 'shipments/' + returned.result.id;
    assert.equal((await api(owner, reviewPath + '/pre-clear', {})).result.status, 'PendingRiskReview');
    assert.equal(
      (await api(reviewer, reviewPath + '/resolve-risk', { approved: false, note: 'Correct invoice value' }))
        .result.status,
      'BlockedForRemediation',
    );
    const blocked = (await api(owner, 'shipments')).result.find((x) => x.id === returned.result.id);
    assert.ok(blocked.history[0].message.includes('Correct invoice value'));
    assert.equal((await api(border, 'shipments')).result.length, 0);
    console.log('return for correction passed');
    const manifest = {
      corridorCode: draft.corridorCode,
      estimatedBorderArrival: draft.estimatedBorderArrival,
      lines: [{ ...draft, unitValue: 110 }],
    };
    const postManifest = (line) => api(owner, 'shipments/manifest', { ...manifest, lines: [line] });
    assert.equal((await postManifest({ ...draft, hsCode: '00000000' })).status, 400);
    assert.equal(
      (await postManifest({ ...draft, permitNumber: 'ABC', permit: { name: 'fake.pdf', content: 'YWJj' } }))
        .status,
      400,
    );
    assert.equal((await postManifest({ ...draft, keepPermit: edited.lineItems[1].id })).status, 400);
    const mismatch = await postManifest({ ...draft, packingCartons: 2 });
    const mismatchPath = 'shipments/' + mismatch.result.id;
    assert.equal((await api(owner, mismatchPath + '/preview')).result.status, 'BlockedForRemediation');
    assert.equal((await api(owner, mismatchPath + '/pre-clear', {})).result.status, 'BlockedForRemediation');
    const stale = { ...manifest, id: mismatch.result.id, version: mismatch.result.version };
    assert.equal((await api(owner, 'shipments/manifest', stale)).status, 409);
    const broken = (await api(owner, 'shipments')).result.find((x) => x.id === stale.id);
    const corrected = await api(owner, 'shipments/manifest', { ...stale, version: broken.version });
    assert.equal(corrected.result.status, 'Draft');
    assert.equal((await api(owner, mismatchPath + '/preview')).result.status, 'ReadyForPreLodgement');
    assert.equal((await api(owner, 'escrow')).result.availableBalance, balance.availableBalance);
    assert.equal((await api(owner, mismatchPath + '/cancel', {})).result.status, 'Cancelled');
    console.log(
      'upload validation, preview, blocked manifest, stale edit, correction and cancellation passed',
    );

    // Two trucks can each afford a hold but not both together.
    const trucks = await Promise.all(
      ['GP 012', 'GP 034'].map((vehicleRegistration) =>
        api(owner, 'shipments/manifest', {
          ...manifest,
          vehicleRegistration,
          corridorCode: 'ZA-ZW-BBG',
          lines: [{ ...draft, description: 'Laptops', hsCode: '84713000', unitValue: 650, quantity: 340 }],
        }),
      ),
    );
    const race = await Promise.all(
      trucks.map((t) => api(owner, 'shipments/' + t.result.id + '/pre-clear', {})),
    );
    assert.deepEqual(race.map((r) => r.status).sort(), [202, 409]);
    const held = (await api(owner, 'escrow')).result;
    assert.equal(held.heldEscrowBalance, 33150);
    assert.equal(held.availableBalance, Number((balance.availableBalance - 33150).toFixed(4)));
    const truckId = trucks[race.findIndex((t) => t.status === 202)].result.id;
    for (let i = 0; i < 25; i++) {
      if ((await api(border, 'shipments')).result.some((s) => s.id === truckId)) break;
      await new Promise((resolve) => setTimeout(resolve, 1000));
    }
    assert.equal((await api(owner, 'shipments/' + truckId + '/cancel', {})).result.status, 'Cancelled');
    assert.equal((await api(border, 'shipments/' + truckId + '/settle-border', {})).status, 404);
    const released = (await api(owner, 'escrow')).result;
    assert.equal(released.heldEscrowBalance, 0);
    assert.equal(released.availableBalance, balance.availableBalance);
    assert.equal(released.items[0].type, 'Reversal');
    await owner.locator('a[href="#escrow"]').click();
    await owner.locator('[data-action=fund]').click();
    await owner.fill('#fund [name=amount]', '1000');
    await owner.locator('#fund button').click();
    await owner.locator('dialog').waitFor({ state: 'hidden' });
    assert.equal((await api(owner, 'escrow')).result.availableBalance, balance.availableBalance + 1000);
    assert.equal(
      (await api(owner, 'escrow/fund', { amount: 1000, version: released.rowVersion })).status,
      409,
    );
    await owner.locator('.wallet summary').click();
    await shot(owner, 'wallet');
    await owner.locator('nav a[href="#dashboard"]').click();
    await owner.setViewportSize({ width: 390, height: 850 });
    await owner.locator('[data-action=create]').click();
    await owner.fill('[name=hsCode]', '30049090');
    await owner.locator('.permit[open]').waitFor();
    await owner.locator('[name=permitNumber]').focus();
    assert.ok(await owner.locator('dialog').evaluate((el) => el.scrollWidth <= el.clientWidth));
    await shot(owner, 'mobile-permit');
    await owner.keyboard.press('Escape');
    await owner.setViewportSize({ width: 1280, height: 900 });
    console.log('competing holds, reversal, wallet top-up, replay and mobile form checks passed');
    const member = (await api(reviewer, 'auth/session')).result.user;
    assert.equal((await api(outsider, 'auth/team/' + member.id + '/access', false)).status, 404);
    assert.equal((await api(owner, 'auth/team/' + member.id + '/access', false)).status, 204);
    assert.equal((await api(reviewer, 'shipments')).status, 401);
    await owner.locator('.profile').click();
    await owner.locator('[data-action=logout]').click();
    await owner.locator('#signin').waitFor();
    assert.equal((await api(owner, 'shipments')).status, 401);
    await owner.fill('[name=email]', email('owner'));
    await owner.fill('[name=password]', password);
    await owner.locator('#signin .primary').click();
    await owner.locator('.id').first().waitFor();
    await shot(owner, 'signedin');
    assert.deepEqual(errors, []);
    console.log('revocation, logout, login, persistence passed');
  } finally {
    await browser.close();
  }
})().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
