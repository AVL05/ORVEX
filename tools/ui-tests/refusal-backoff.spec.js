const { test, expect } = require('@playwright/test');

// Phase 03B.1: a read the agent refuses with 403 is held back for a while (60 s, doubling to 10 min) - but a refusal
// belongs to the connection and the configuration it was answered under. A real change of either forgets it, a late
// answer from the old context cannot bring it back, and everything else leaves it alone.
async function open(page) {
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('orvex-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }] }],
    }));
  });
  await page.reload();
  await page.evaluate(() => window.onAppPause(true)); // no demo polling in between
  // A controlled network and clock. status[path] is read when the request is made; a gate holds one answer back.
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    const h = { m, now: 1_000_000_000_000, status: {}, calls: {}, gate: {}, marker: 0, version: 100 };
    Date.now = () => h.now;
    window.fetch = async (url) => {
      const k = String(url).replace(/^.*\/api/, '').replace(/\?.*/, '');
      h.calls[k] = (h.calls[k] || 0) + 1;
      const st = h.status[k] ?? 200;
      const g = h.gate[k]; delete h.gate[k]; // one answer only
      if (g) await g;
      return {
        ok: st >= 200 && st < 300, status: st, headers: new Headers({ 'content-type': 'application/json' }),
        json: async () => (k === '/config' ? { config: { ...m.cfg, marker: h.marker }, version: ++h.version } : { ok: 1 }),
        text: async () => '',
      };
    };
    // the panel's own calls on a reconnect (config, work, push...) are answered 200 and must not disturb the counts
    m.setOnline(true);
    await new Promise((r) => setTimeout(r, 50));
    await m.loadConfig();
    h.calls = {};
    window.__h = h;
  });
}

// ask for /push: 'sent' = went to the network and was answered, 'held' = refused locally without a request
const ask = (page, path = '/push', method = 'GET') => page.evaluate(async ([p, mth]) => {
  const h = window.__h, before = h.calls[p] || 0;
  try { await h.m.api(p, mth); return { out: 'ok', sent: (h.calls[p] || 0) - before }; } catch (e) { return { out: e.held ? 'held' : e.status, sent: (h.calls[p] || 0) - before }; }
}, [path, method]);
const set = (page, fn, arg) => page.evaluate(fn, arg);

test('after a 403, a reconnection that answers 200 is asked again at once', async ({ page }) => {
  await open(page);
  await set(page, () => { window.__h.status['/push'] = 403; });
  expect(await ask(page)).toEqual({ out: 403, sent: 1 });
  expect(await ask(page)).toEqual({ out: 'held', sent: 0 });
  await set(page, () => { const h = window.__h; h.status['/push'] = 200; h.m.setOnline(false); h.m.setOnline(true); });
  expect(await ask(page)).toMatchObject({ out: 'ok', sent: 1 });
});

test('after a 403, a real configuration change makes the next request eligible', async ({ page }) => {
  await open(page);
  await set(page, () => { window.__h.status['/push'] = 403; });
  expect(await ask(page)).toEqual({ out: 403, sent: 1 });
  expect(await ask(page)).toEqual({ out: 'held', sent: 0 });
  await set(page, async () => { const h = window.__h; h.status['/push'] = 200; h.marker++; await h.m.loadConfig(); });
  expect(await ask(page)).toMatchObject({ out: 'ok', sent: 1 });
});

test('a 403 that was already on its way when the connection came back does not start a backoff', async ({ page }) => {
  await open(page);
  const result = await page.evaluate(async () => {
    const h = window.__h; let release; h.gate['/push'] = new Promise((r) => { release = r; });
    h.status['/push'] = 403;
    const late = h.m.api('/push').then(() => 'ok', (e) => e.status); // answered 403 once released
    await new Promise((r) => setTimeout(r, 20));
    h.status['/push'] = 200; h.m.setOnline(false); h.m.setOnline(true); // the context changes while it is in flight
    await new Promise((r) => setTimeout(r, 20));
    const before = h.calls['/push'];
    release();
    const lateOut = await late;
    let next; try { await h.m.api('/push'); next = 'ok'; } catch (e) { next = e.held ? 'held' : e.status; }
    return { lateOut, next, sentAfter: h.calls['/push'] - before };
  });
  expect(result.lateOut).toBe(403);
  expect(result.next).toBe('ok');   // not held by the old context's answer
  expect(result.sentAfter).toBe(1);
});

test('a 403 that was already on its way when the configuration changed does not start a backoff', async ({ page }) => {
  await open(page);
  const result = await page.evaluate(async () => {
    const h = window.__h; let release; h.gate['/push'] = new Promise((r) => { release = r; });
    h.status['/push'] = 403;
    const late = h.m.api('/push').then(() => 'ok', (e) => e.status);
    await new Promise((r) => setTimeout(r, 20));
    h.status['/push'] = 200; h.marker++; await h.m.loadConfig();
    const before = h.calls['/push'];
    release();
    const lateOut = await late;
    let next; try { await h.m.api('/push'); next = 'ok'; } catch (e) { next = e.held ? 'held' : e.status; }
    return { lateOut, next, sentAfter: h.calls['/push'] - before };
  });
  expect(result.lateOut).toBe(403);
  expect(result.next).toBe('ok');
  expect(result.sentAfter).toBe(1);
});

test('identical configuration polls and repeated online notifications keep the backoff', async ({ page }) => {
  await open(page);
  await set(page, async () => { const h = window.__h; h.marker++; await h.m.loadConfig(); h.status['/push'] = 403; });
  expect(await ask(page)).toEqual({ out: 403, sent: 1 });
  await set(page, async () => {
    const h = window.__h;
    for (let i = 0; i < 3; i++) await h.m.loadConfig(); // same marker: the same effective configuration
    for (let i = 0; i < 3; i++) h.m.setOnline(true);    // already online
    await new Promise((r) => setTimeout(r, 30));
    h.status['/push'] = 200;
  });
  expect(await ask(page)).toEqual({ out: 'held', sent: 0 });
});

test('inside one context the hold doubles from a minute to the ten-minute ceiling, and core reads and writes are never held', async ({ page }) => {
  await open(page);
  const expected = [60, 120, 240, 480, 600, 600];
  for (const secs of expected) {
    await set(page, () => { window.__h.status['/push'] = 403; });
    expect(await ask(page)).toEqual({ out: 403, sent: 1 });
    await set(page, (ms) => { window.__h.now += ms - 1; }, secs * 1000);
    expect(await ask(page)).toEqual({ out: 'held', sent: 0 });                 // one millisecond early
    expect(await ask(page, '/state')).toMatchObject({ sent: 1 });              // core read: never held
    expect(await ask(page, '/run', 'POST')).toMatchObject({ sent: 1 });        // write: never held
    await set(page, () => { window.__h.now += 1; });
    // eligible again (the loop asks again at the top and gets the next 403)
  }
});

test('an answer that is not a refusal clears the hold inside the same context', async ({ page }) => {
  await open(page);
  await set(page, () => { window.__h.status['/push'] = 403; });
  expect(await ask(page)).toEqual({ out: 403, sent: 1 });
  await set(page, () => { const h = window.__h; h.now += 60_000; h.status['/push'] = 200; });
  expect(await ask(page)).toMatchObject({ out: 'ok', sent: 1 });
  await set(page, () => { window.__h.status['/push'] = 403; });
  expect(await ask(page)).toEqual({ out: 403, sent: 1 });
  await set(page, () => { window.__h.now += 59_999; }); // the count restarted: a minute, not two
  expect(await ask(page)).toEqual({ out: 'held', sent: 0 });
  await set(page, () => { window.__h.now += 1; });
  expect(await ask(page)).toMatchObject({ sent: 1 });
});
