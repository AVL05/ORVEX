const { test, expect } = require('@playwright/test');
const fs = require('fs');
const path = require('path');

// The local administration page is a constant of the agent (OrvexLocal.cs): it is taken from there and run with made-up answers.
const source = fs.readFileSync(path.resolve(__dirname, '../../agent/ORVEX.Agent/OrvexLocal.cs'), 'utf8');
const html = source.match(/const string Html = """\r?\n([\s\S]*?)\r?\n\s*""";/)[1];
const boxes = ['pMedia', 'pObs', 'pQuick', 'pAppr', 'pDeck'];

test('the permissions ticked for one tablet are never carried over to the next one that asks', async ({ page }) => {
  let pending = null;
  const decisions = [];
  const wireless = () => ({ enabled: true, supported: true, port: 8767, preferred: 'auto', adapters: [], interfaces: [], devices: [],
    firewall: { found: true, rule: 'ORVEX Wireless' }, check: '0000 0000',
    pairing: { active: true, qr: '<svg xmlns="http://www.w3.org/2000/svg"/>', link: 'x', expiresAt: Date.now() + 60_000, pending } });
  await page.route('**/api/**', (r) => r.fulfill({ status: 500, body: '' }));
  await page.route('**/api/orvex/wireless', (r) => r.fulfill({ json: wireless() }));
  await page.route('**/api/orvex/wireless/pairing/decision', (r) => { decisions.push(r.request().postDataJSON()); pending = null; return r.fulfill({ json: {} }); });
  await page.route('**/orvex', (r) => r.fulfill({ contentType: 'text/html; charset=utf-8', body: html }));
  pending = { model: 'Tablet A', remote: '192.0.2.10', since: 1 };
  await page.goto('/orvex');
  await expect(page.locator('#wPendText')).toContainText('Tablet A');
  for (const id of boxes) { await expect(page.locator('#' + id)).not.toBeChecked(); await page.locator('#' + id).check(); }
  await page.waitForTimeout(2500); // the page refreshes itself every 2 s: the same request keeps what was ticked
  for (const id of boxes) await expect(page.locator('#' + id)).toBeChecked();
  await page.locator('#wApprove').click();
  await expect.poll(() => decisions.length).toBe(1);
  expect(decisions[0]).toEqual({ approve: true, media: true, obs: true, quick: true, approvals: true, deck: true });

  pending = { model: 'Tablet B', remote: '192.0.2.11', since: 2 };
  await expect(page.locator('#wPendText')).toContainText('Tablet B', { timeout: 5000 });
  for (const id of boxes) await expect(page.locator('#' + id)).not.toBeChecked();
  await page.locator('#wApprove').click();
  await expect.poll(() => decisions.length).toBe(2);
  expect(decisions[1]).toEqual({ approve: true, media: false, obs: false, quick: false, approvals: false, deck: false });
});
