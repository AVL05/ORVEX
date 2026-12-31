const { test, expect } = require('@playwright/test');

// The deck's level meters read in dB (-60 dBFS empty, 0 dBFS full), and the bar is clipped rather than scaled so its
// colours stay at the same dB marks (#793, step 1).
async function show(page) {
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('orvex-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'controls', title: 'Controls', widgets: [{ id: 'mixer', type: 'audio-mixer', x: 0, y: 0, w: 12, h: 6, options: {} }] }] }));
  });
  await page.goto('/panel/');
}

const inset = (peak) => `inset(0px ${((1 - Math.max(0, Math.min(1, 1 + 20 * Math.log10(peak) / 60))) * 100).toFixed(1)}% 0px 0px)`;

test('the meter maps a peak to dB', async ({ page }) => {
  await show(page);
  const levels = await page.evaluate(async () => {
    const { meterLevel } = await import('/panel/widgets/controls.js');
    return [1, 0.1, 0.001, 0.0001, 0, -1, 2, NaN, undefined].map(meterLevel);
  });
  expect(levels[0]).toBe(1);                  // 0 dBFS: full
  expect(levels[1]).toBeCloseTo(2 / 3, 10);   // -20 dBFS: two thirds, not a tenth
  expect(levels[2]).toBeCloseTo(0, 10);       // -60 dBFS: empty
  expect(levels.slice(3)).toEqual([0, 0, 0, 1, 0, 0]); // below -60 dBFS, nothing, invalid and over full scale
});

test('each channel bar is clipped to its level and keeps its colours in place', async ({ page }) => {
  // The demo's /api/controls/levels moves every peak by 0.8 + 0.4 * Math.random(), about 100 ms after the first paint,
  // so the exact values below would only hold until that answer arrives. 0.5 makes the factor exactly 1.
  await page.addInitScript(() => { Math.random = () => 0.5; });
  await show(page);
  // the demo's Spotify and Browser sessions peak at 0.55 and 0.25
  for (const [name, peak] of [['Spotify', 0.55], ['Browser', 0.25]]) {
    const bar = page.locator('.deck-channel', { hasText: name }).locator('.deck-meter i');
    await expect(bar).toBeVisible();
    await expect.poll(() => bar.evaluate((e) => getComputedStyle(e).clipPath)).toBe(inset(peak));
    expect(await bar.evaluate((e) => getComputedStyle(e).transform)).toBe('none');
  }
  // and it still holds once level polls have answered, which is where the race was
  await page.evaluate(() => {
    window.__levels = 0;
    const inner = window.fetch;
    window.fetch = async (input, init) => {
      const answer = await inner(input, init);
      if (String(typeof input === 'string' ? input : input.url).includes('/controls/levels')) window.__levels++;
      return answer;
    };
  });
  await expect.poll(() => page.evaluate(() => window.__levels), { timeout: 10000 }).toBeGreaterThan(2);
  for (const [name, peak] of [['Spotify', 0.55], ['Browser', 0.25]]) {
    const bar = page.locator('.deck-channel', { hasText: name }).locator('.deck-meter i');
    expect(await bar.evaluate((e) => getComputedStyle(e).clipPath)).toBe(inset(peak));
  }
});
