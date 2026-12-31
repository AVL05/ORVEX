// Idle-cost probe for the panel (Phase 03): how much DOM, layout and script work a panel that nobody touches does per second.
// Not a test: it prints numbers. Needs the demo site running (see playwright.config.js):
//   python tools/pages/build.py .ui-site && python tools/ui-tests/serve.py .ui-site 8781
//   cd tools/ui-tests && node perf-idle.js [seconds] [url]
// The counts (DOM nodes added, layouts, style recalculations) are deterministic enough to compare two builds; the times are
// those of this computer's browser, NOT of the tablet's WebView, and are only good for comparing runs on the same computer.
const { chromium } = require('@playwright/test');

(async () => {
  const seconds = +process.argv[2] || 30;
  const url = process.argv[3] || 'http://127.0.0.1:8781/panel/';
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  await page.goto(url);
  const orvex = process.env.PERF_DASHBOARD === 'orvex'; // PERF_DASHBOARD=orvex PERF_SECTION=0..4 measures the built-in dashboard
  await page.evaluate((ox) => {
    localStorage.clear();
    if (ox) { localStorage.setItem('orvex-dashboard', 'orvex'); localStorage.setItem('orvex-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' } })); return; }
    localStorage.setItem('orvex-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [
        { id: 'a', type: 'sessions', x: 0, y: 0, w: 6, h: 6, options: {} },
        { id: 'b', type: 'metric', x: 6, y: 0, w: 3, h: 3, options: { metric: 'cpu' } },
        { id: 'c', type: 'metric', x: 9, y: 0, w: 3, h: 3, options: { metric: 'ram' } },
        { id: 'd', type: 'chart', x: 6, y: 3, w: 6, h: 3, options: { metrics: ['cpu', 'gpu'] } },
      ] }],
    }));
  }, orvex);
  await page.reload();
  await page.waitForTimeout(3000);
  if (orvex && +process.env.PERF_SECTION) { await page.locator('#dots .dot').nth(+process.env.PERF_SECTION).click(); await page.waitForTimeout(1500); }
  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    const now = Date.now();
    D.work = { sessions: ['claude', 'claude', 'codex'].map((tool, i) => ({
      id: tool + ':' + i, tool, name: tool + '-' + i, project: 'project ' + (i + 1), status: i === 2 ? 'idle' : 'busy', waitingFor: null,
      since: now - 60_000 * (i + 1), startedAt: now - 600_000, model: 'm', effort: 'high' })),
      github: { user: null, notifications: 0, reviewRequests: [], myPrs: [], error: null } };
    emit('work');
    window.__churn = { added: 0, removed: 0, mutations: 0 };
    new MutationObserver((list) => { for (const m of list) { window.__churn.mutations++; window.__churn.added += m.addedNodes.length; window.__churn.removed += m.removedNodes.length; } })
      .observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true });
  });
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('Performance.enable');
  const get = async () => Object.fromEntries((await cdp.send('Performance.getMetrics')).metrics.map((m) => [m.name, m.value]));
  const m0 = await get();
  await page.evaluate(() => { window.__churn = { added: 0, removed: 0, mutations: 0 }; });
  await page.waitForTimeout(seconds * 1000);
  const m1 = await get();
  const churn = await page.evaluate(() => window.__churn);
  const d = (k) => m1[k] - m0[k];
  const widgets = await page.evaluate(() => ({ canvases: document.querySelectorAll('canvas').length, sessions: document.querySelectorAll('button.sess').length }));
  const out = {
    seconds, widgets,
    layoutsPerSec: +(d('LayoutCount') / seconds).toFixed(2), styleRecalcsPerSec: +(d('RecalcStyleCount') / seconds).toFixed(2),
    domMutationsPerSec: +(churn.mutations / seconds).toFixed(1), nodesAddedPerSec: +(churn.added / seconds).toFixed(1), nodesRemovedPerSec: +(churn.removed / seconds).toFixed(1),
    scriptMsPerSec: +(d('ScriptDuration') * 1000 / seconds).toFixed(2), taskMsPerSec: +(d('TaskDuration') * 1000 / seconds).toFixed(2),
    layoutMsPerSec: +(d('LayoutDuration') * 1000 / seconds).toFixed(2), styleMsPerSec: +(d('RecalcStyleDuration') * 1000 / seconds).toFixed(2),
  };
  console.log(JSON.stringify(out));
  await browser.close();
})();
