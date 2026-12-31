// Screenshots of the built-in dashboard at the tablet's CSS size (1280 x 800 at 1.5x = 1920 x 1200), one per section:
//   node tools/ui-tests/orvex-shots.js <outDir> [baseUrl] [language]   (the web demo must be served; demo data, nothing real)
const { chromium } = require('@playwright/test');
const path = require('path');
(async () => {
  const out = path.resolve(process.argv[2] || 'orvex-shots');
  const base = process.argv[3] || 'http://127.0.0.1:8781';
  const browser = await chromium.launch();
  const page = await (await browser.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1.5 })).newPage();
  await page.goto(base + '/panel/?dashboard=orvex');
  await page.evaluate((lang) => {
    localStorage.setItem('orvex-dashboard', 'orvex');
    if (lang) localStorage.setItem('orvex-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], display: { language: lang } }));
  }, process.argv[4] || '');
  await page.reload();
  await page.waitForSelector('#dots .dot');
  await page.waitForTimeout(40000); // the charts draw the last minute: let the demo fill them
  const names = ['1-home', '2-system', '3-ai', '4-gaming', '5-multimedia'];
  for (let i = 0; i < names.length; i++) {
    if (i) await page.locator('#dots .dot').nth(i).click();
    await page.waitForTimeout(1800);
    await page.screenshot({ path: path.join(out, names[i] + '.png') });
  }
  await browser.close();
})();
