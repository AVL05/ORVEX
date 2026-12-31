const { test, expect } = require('@playwright/test');

// Phase 03: a frame that changes nothing a widget shows must not touch that widget's DOM or canvas (every touch costs a
// layout and, on the tablet, a composited frame), and a frame that does change it must still show the change.
async function open(page, widgets) {
  await page.goto('/panel/');
  await page.evaluate((w) => {
    localStorage.clear();
    localStorage.setItem('orvex-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: w }],
    }));
  }, widgets);
  await page.reload();
  await page.evaluate(() => window.onAppPause(true)); // no demo polling in between
}

const mutationsDuring = (page, selector, act) => page.evaluate(async ([sel, body]) => {
  const root = document.querySelector(sel);
  let n = 0;
  const mo = new MutationObserver((l) => { n += l.length; });
  mo.observe(root, { subtree: true, childList: true, characterData: true, attributes: true });
  await (new Function('return (' + body + ')()'))();
  await new Promise((r) => setTimeout(r, 50));
  mo.disconnect();
  return n;
}, [selector, act.toString()]);

const sessionsFrame = (over = {}) => ({
  sessions: ['claude', 'codex'].map((tool, i) => ({
    id: tool + ':' + i, tool, name: tool + '-' + i, project: 'project ' + (i + 1), status: 'idle', waitingFor: null,
    since: Date.now() - 5 * 60_000, startedAt: Date.now() - 600_000, model: 'm', effort: 'high', totalTokens: 10, ...over })),
  github: { user: null, notifications: 0, reviewRequests: [], myPrs: [], error: null },
});

test('the sessions list is left alone by a work frame that changes nothing, and follows one that does', async ({ page }) => {
  await open(page, [{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }]);
  await page.evaluate(async (f) => { const { D, emit } = await import('/panel/main.js'); D.work = f; emit('work'); }, sessionsFrame());
  await expect(page.locator('button.sess')).toHaveCount(2);
  const first = await page.locator('button.sess').first().elementHandle();

  // The observer watches the sessions list, not #pager: the pager's own style attribute is rewritten by a 120 ms timer
  // after it is positioned (scroll-snap is switched off and back on), which is unrelated to the rows and landed inside
  // the window on a loaded machine. Wait for that timer too, so nothing unrelated is still pending.
  await page.waitForFunction(() => document.querySelector('#pager').style.scrollSnapType === '');
  const list = await first.evaluate((e) => { e.parentElement.dataset.probe = 'sessions-list'; return '[data-probe="sessions-list"]'; });
  const same = await mutationsDuring(page, list, async () => {
    const { D, emit } = await import('/panel/main.js');
    D.work = { ...D.work, sessions: D.work.sessions.map((s) => ({ ...s })) }; // a new frame with equal content
    emit('work'); emit('tick'); emit('work');
  });
  expect(same).toBe(0);
  expect(await first.evaluate((e) => e.isConnected)).toBe(true); // the very same row

  await page.evaluate(async (f) => { const { D, emit } = await import('/panel/main.js'); D.work = f; emit('work'); }, sessionsFrame({ status: 'busy', totalTokens: 99 }));
  await expect(page.locator('button.sess.busy')).toHaveCount(2);
  expect(await first.evaluate((e) => e.isConnected)).toBe(false); // rebuilt

  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    D.work = { ...D.work, sessions: D.work.sessions.map((s) => ({ ...s, since: Date.now() - 3 * 60_000 })) }; emit('work');
  });
  await expect(page.locator('button.sess .ds').first()).toHaveText(/3m|3 m/); // the age moved by whole minutes
});

test('a kept row opens the newest details of its session', async ({ page }) => {
  await open(page, [{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }]);
  await page.evaluate(async (f) => { const { D, emit } = await import('/panel/main.js'); D.work = f; emit('work'); }, sessionsFrame({ model: 'old-model' }));
  await expect(page.locator('button.sess')).toHaveCount(2);
  // a field the row does not draw but the details do (the session object is replaced, the signature covers it, so the row
  // is rebuilt: either way the click must show the current value)
  await page.evaluate(async (f) => { const { D, emit } = await import('/panel/main.js'); D.work = f; emit('work'); }, sessionsFrame({ model: 'new-model' }));
  await page.locator('button.sess').first().click();
  await expect(page.getByRole('dialog')).toContainText('new-model');
});

test('a stat tile and a chart do not redraw identical frames, and do redraw changed ones', async ({ page }) => {
  await open(page, [
    { id: 'b', type: 'stat', x: 0, y: 0, w: 3, h: 3, options: { metric: 'cpu' } },
    { id: 'c', type: 'chart', x: 3, y: 0, w: 6, h: 3, options: { metrics: ['cpu'] } },
  ]);
  const clears = () => page.evaluate(() => window.__clears);
  await page.evaluate(() => {
    window.__clears = 0;
    const proto = CanvasRenderingContext2D.prototype, orig = proto.clearRect;
    proto.clearRect = function (...a) { window.__clears++; return orig.apply(this, a); };
  });
  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    D.state = { ...D.state, cpu: { ...(D.state?.cpu || {}), load: 20 } };
    emit('state');
  });
  await page.waitForTimeout(100);
  const settled = await clears();
  const quiet = await mutationsDuring(page, '#pager', async () => { const { emit } = await import('/panel/main.js'); emit('state'); emit('state'); });
  expect(quiet).toBe(0);
  expect(await clears()).toBe(settled);

  // the history scrolls (a new sample): the chart is drawn again
  await page.evaluate(async () => {
    const { hist, emit } = await import('/panel/main.js');
    for (const k of Object.keys(hist)) if (Array.isArray(hist[k]) && hist[k].length) hist[k].push((hist[k].at(-1) || 0) + 7);
    emit('state');
  });
  expect(await clears()).toBeGreaterThan(settled);
});

test('a read the agent refuses with 403 is not asked again for a while, and the core reads never are held back', async ({ page }) => {
  await open(page, [{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }]);
  const counts = await page.evaluate(async () => {
    const { api } = await import('/panel/main.js');
    const seen = {};
    window.fetch = async (url) => {
      const k = String(url).replace(/^.*\/api/, '').replace(/\?.*/, '');
      seen[k] = (seen[k] || 0) + 1;
      return { ok: false, status: 403, headers: new Headers(), json: async () => ({}), text: async () => '' };
    };
    for (let i = 0; i < 4; i++) {
      for (const p of ['/push', '/approvals', '/state?ev=0', '/work', '/config']) { try { await api(p); } catch (_) {} }
    }
    for (let i = 0; i < 2; i++) { try { await api('/run', 'POST'); } catch (_) {} }
    return seen;
  });
  expect(counts['/push']).toBe(1);
  expect(counts['/approvals']).toBe(1);
  expect(counts['/state']).toBe(4);   // never held back
  expect(counts['/work']).toBe(4);
  expect(counts['/config']).toBe(4);
  expect(counts['/run']).toBe(2);     // only reads are held back
});

test('a held-back read is asked again as soon as the agent answers it', async ({ page }) => {
  await open(page, [{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }]);
  const result = await page.evaluate(async () => {
    const { api } = await import('/panel/main.js');
    let status = 200, calls = 0;
    window.fetch = async () => { calls++; return { ok: status === 200, status, headers: new Headers({ 'content-type': 'application/json' }), json: async () => ({ ok: 1 }), text: async () => '' }; };
    const out = [];
    out.push((await api('/push')).ok); status = 403;
    try { await api('/push'); } catch (e) { out.push(e.status); }
    try { await api('/push'); } catch (e) { out.push(e.held === true); } // held: no new fetch
    return { out, calls };
  });
  expect(result.out).toEqual([1, 403, true]);
  expect(result.calls).toBe(2);
});

test('a configuration change that removes the sessions widget leaves no stale rows, and one that brings it back shows the current ones', async ({ page }) => {
  await open(page, [{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }]);
  await page.evaluate(async (f) => { const { D, emit } = await import('/panel/main.js'); D.work = f; emit('work'); }, sessionsFrame());
  await expect(page.locator('button.sess')).toHaveCount(2);
  const cfgWith = (widgets) => ({ night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' }, pages: [{ id: 'one', title: 'One', widgets }] });
  await page.evaluate(async (c) => { localStorage.setItem('orvex-demo-config', JSON.stringify(c)); const m = await import('/panel/main.js'); await m.loadConfig(); },
    cfgWith([{ id: 'b', type: 'stat', x: 0, y: 0, w: 3, h: 3, options: { metric: 'cpu' } }]));
  await expect(page.locator('button.sess')).toHaveCount(0);
  await page.evaluate(async (c) => { localStorage.setItem('orvex-demo-config', JSON.stringify(c)); const m = await import('/panel/main.js'); await m.loadConfig(); },
    cfgWith([{ id: 'a', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }]));
  await page.evaluate(async (f) => { const { D, emit } = await import('/panel/main.js'); D.work = f; emit('work'); }, sessionsFrame({ status: 'busy' }));
  await expect(page.locator('button.sess.busy')).toHaveCount(2);
});

test('memory meters, a chart and the process title keep their nodes when only the figures change', async ({ page }) => {
  await open(page, [
    { id: 'm', type: 'meters', x: 0, y: 0, w: 4, h: 4, options: {} },
    { id: 'c', type: 'chart', x: 4, y: 0, w: 4, h: 3, options: { metrics: ['cpu'] } },
    { id: 'n', type: 'chart', x: 8, y: 0, w: 4, h: 3, options: { metrics: ['down', 'up'] } },
    { id: 'p', type: 'topprocs', x: 0, y: 4, w: 4, h: 3, options: {} },
  ]);
  const frame = (ram) => page.evaluate(async (used) => {
    const { D, emit } = await import('/panel/main.js');
    D.state = { pc: { cpu: used * 5, cpuTemp: 40, ramUsedGb: used, ramTotalGb: 16, netDownBps: used * 1000, netUpBps: 10,
      uptimeSec: 3600, gpus: [], disks: [{ name: 'C:', usedGb: used * 10, totalGb: 500 }] } };
    D.procs = { groups: [] };
    emit('state');
  }, ram);
  await frame(4);
  await expect(page.locator('.meters .meter')).toHaveCount(2);
  // a kept bar must not animate: the transition would run on most frames of every second
  await expect(page.locator('.meters .track i').first()).toHaveCSS('transition-duration', '0s');
  // every element that exists after the first frame is still the same element after the figures change
  await page.evaluate(() => { window.__kept = [...document.querySelectorAll('.meters *, .s-main *, .tp-list ~ *, .w-title *')]; });
  await frame(8);
  await expect(page.locator('.meters .meter').first()).toContainText('8 / 16');
  await expect(page.locator('.meters .meter .track i').first()).toHaveAttribute('style', /width: 50%/);
  await expect(page.locator('.s-main b').first()).toHaveText('40');
  await expect(page.locator('.w-title')).toContainText('(40%)');
  expect(await page.evaluate(() => window.__kept.length > 8 && window.__kept.every((e) => e.isConnected))).toBe(true);
});
