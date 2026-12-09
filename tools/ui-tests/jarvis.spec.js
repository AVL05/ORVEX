const { test, expect } = require('@playwright/test');

// The built-in dashboard (jarvis.js): five sections behind a rail, made of widgets the pilot serves. Runs on the web demo
// (made-up data) with ?dashboard=jarvis, at the tablet's CSS size (1280 x 800).
test.use({ viewport: { width: 1280, height: 800 } });

async function open(page, { lang = 'en', name } = {}) {
  await page.goto('/panel/?dashboard=jarvis');
  await page.evaluate(([l, n]) => {
    localStorage.clear();
    localStorage.setItem('pb-dashboard', 'jarvis');
    if (n) localStorage.setItem('pb-product-name', n);
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], display: { language: l } }));
  }, [lang, name]);
  await page.reload();
  await expect(page.locator('#dots .dot')).toHaveCount(5);
}
const section = async (page, i) => { if (i) await page.locator('#dots .dot').nth(i).click(); await expect(page.locator('#dots .dot').nth(i)).toHaveClass(/\bon\b/); await page.waitForTimeout(700); };

test('the rail names the five sections and opens each one', async ({ page }) => {
  await open(page);
  await expect(page.locator('#dots .dot-nm')).toHaveText(['Home', 'System', 'Agents', 'Gaming', 'Multimedia']);
  await expect(page.locator('.jv-brand')).toHaveText('ORVEX');
  const ids = [];
  for (let i = 0; i < 5; i++) { await section(page, i); ids.push(await page.evaluate(() => document.querySelectorAll('.page')[[...document.querySelectorAll('#dots .dot')].findIndex((d) => d.classList.contains('on'))].dataset.id)); }
  expect(ids).toEqual(['jv-home', 'jv-system', 'jv-ai', 'jv-gaming', 'jv-media']);
});

test('the rail speaks Spanish and the name is configurable', async ({ page }) => {
  await open(page, { lang: 'es', name: 'Friday' });
  await expect(page.locator('#dots .dot-nm')).toHaveText(['Inicio', 'Sistema', 'Agentes', 'Juegos', 'Multimedia']);
  await expect(page.locator('.jv-brand')).toHaveText('Friday');
});

test('touch targets are finger-sized and nothing overflows the screen, in every section', async ({ page }) => {
  await open(page);
  for (let i = 0; i < 5; i++) {
    await section(page, i);
    const bad = await page.evaluate((idx) => {
      const out = [];
      for (const d of document.querySelectorAll('#dots .dot')) { const r = d.getBoundingClientRect(); if (r.width < 48 || r.height < 48) out.push('dot ' + r.width + 'x' + r.height); }
      const page = document.querySelectorAll('.page')[idx];
      for (const w of page.querySelectorAll('.w')) {
        const r = w.getBoundingClientRect();
        if (r.right > innerWidth + 1 || r.bottom > innerHeight + 1 || r.left < -1) out.push('widget ' + w.className + ' outside the screen');
      }
      if (document.documentElement.scrollWidth > innerWidth) out.push('page scrolls sideways');
      return out;
    }, i);
    expect(bad, 'section ' + i).toEqual([]);
  }
});

test('Home shows the system, the agents and the player without leaving the page', async ({ page }) => {
  await open(page);
  await section(page, 0);
  const home = page.locator('.jv-home');
  await expect(home.locator('.hm-tile')).toHaveCount(4);
  await expect(home.locator('.hm-tile small')).toHaveText(['CPU', 'GPU', 'RAM', 'VRAM']);
  await expect(home.locator('.hm-agent')).toHaveCount(2);
  await expect(home.locator('.hm-agents .hm-ct b')).toHaveText('Agents');
  await expect(home.locator('.hm-conn')).toHaveText('Online · USB');
});

// AI Command Center: the frames are injected through the panel's own applyWork, with the pilot DTO shape.
const frame = (sessions) => sessions.map((s, i) => ({ id: 's' + i, project: 'Project ' + (i + 1), name: s.tool + ' ' + (i + 1), since: Date.now() - 120000, startedAt: Date.now() - 3600000, ...s }));
const feed = (page, sessions) => page.evaluate(async (list) => { const m = await import('/panel/main.js'); m.applyWork({ sessions: list }); }, sessions);
// the demo keeps feeding made-up sessions: pause it, start from an empty list and an empty log, then drive the frames by hand
const quiet = async (page) => { await page.evaluate(async () => { window.onAppPause(true); const m = await import('/panel/main.js'); m.applyWork({ sessions: [] }); m.sessionLog.length = 0; }); };

test('AI: Claude Code and Codex have their own sections with counters, states and a selected detail', async ({ page }) => {
  await open(page);
  await section(page, 2);
  await quiet(page);
  await feed(page, frame([{ tool: 'claude', status: 'busy', turnStartedAt: Date.now() - 90000 }, { tool: 'claude', status: 'idle' }, { tool: 'codex', status: 'idle', outcome: 'completed' }]));
  const ai = page.locator('.jv-ai');
  await expect(ai.locator('.ai-sec.claude .ai-counts')).toContainText('2 active');
  await expect(ai.locator('.ai-sec.claude .ai-counts')).toContainText('1 working');
  await expect(ai.locator('.ai-sec.codex .ai-row')).toHaveCount(1);
  await expect(ai.locator('.ai-sec.codex .ai-row')).toContainText('Completed');
  await expect(ai.locator('.ai-sec.claude .ai-row.idle')).toContainText('Idle'); // idle is never reported as completed
  await expect(ai.locator('.ai-detail')).toContainText('Current turn'); // the busy one is selected first
  await ai.locator('.ai-sec.codex .ai-row').click();
  await expect(ai.locator('.ai-detail .ai-badge')).toHaveText('Completed');
  const text = await ai.innerText();
  expect(text).not.toMatch(/token|progress|\bdone\b|[A-Z]:[\\/]/i);
});

test('AI: empty states, no attention banner, and a timeline that starts empty', async ({ page }) => {
  await open(page);
  await section(page, 2);
  await quiet(page);
  await feed(page, []);
  const ai = page.locator('.jv-ai');
  await expect(ai.locator('.ai-sec.claude .ai-empty')).toContainText('No Claude Code sessions');
  await expect(ai.locator('.ai-sec.codex .ai-empty')).toContainText('No Codex sessions');
  await expect(ai.locator('.ai-attn')).toBeHidden();
  await expect(ai.locator('.ai-tl .ai-empty')).toContainText('No changes seen');
});

test('AI: a session that needs the user raises the banner (decision stays on the PC) and the timeline records observed changes only', async ({ page }) => {
  await open(page);
  await section(page, 2);
  await quiet(page);
  await feed(page, frame([{ tool: 'claude', status: 'busy' }]));
  await feed(page, frame([{ tool: 'claude', status: 'waiting' }]));
  const ai = page.locator('.jv-ai');
  await expect(ai.locator('.ai-attn')).toBeVisible();
  await expect(ai.locator('.ai-attn')).toContainText('only made on the PC');
  expect(await ai.locator('.ai-attn button, .ai-detail button').count()).toBe(0); // nothing to approve or reject here
  await feed(page, frame([{ tool: 'claude', status: 'idle' }]));
  await expect(ai.locator('.ai-attn')).toBeHidden();
  await expect(ai.locator('.ai-ev')).toHaveCount(3); // appeared, needs you, went idle
  await expect(ai.locator('.ai-ev').first()).toContainText('went idle');
  await expect(ai.locator('.ai-ev').nth(1)).toContainText('needs you');
  await expect(ai.locator('.ai-ev').last()).toContainText('appeared');
  await feed(page, frame([{ tool: 'claude', status: 'idle', outcome: 'completed' }]));
  await expect(ai.locator('.ai-ev').first()).toContainText('completed a turn');
  await feed(page, []);
  await expect(ai.locator('.ai-ev').first()).toContainText('ended');
});

test('AI: Spanish labels', async ({ page }) => {
  await open(page, { lang: 'es' });
  await section(page, 2);
  await quiet(page);
  await feed(page, frame([{ tool: 'codex', status: 'busy' }]));
  await expect(page.locator('.jv-ai')).toContainText('Agentes');
  await expect(page.locator('.jv-ai .ai-sec.codex .ai-counts')).toContainText('1 trabajando');
  await expect(page.locator('.jv-ai .ai-sec.claude .ai-empty')).toContainText('Sin sesiones de Claude Code');
});

test('System shows real metrics', async ({ page }) => {
  await open(page);
  await section(page, 1);
  await expect(page.locator('.page').nth(1).locator('.w-stat, .w-gauge')).not.toHaveCount(0);
  await expect(page.locator('.page').nth(1).locator('.w-meters, .w-topprocs')).not.toHaveCount(0);
});

// Gaming Center: frames come from /api/gaming; here they are injected into the widget through D.gaming + the tick path by
// answering the request. Empty states must be explicit and nothing may be invented when there are no frames.
// the web demo answers /api/gaming itself; window.__gaming overrides the answer (a "status" key answers with that HTTP status)
const gamingRoute = (page, body, status = 200) => page.evaluate(([b, st]) => { window.__gaming = st === 200 ? b : { status: st }; }, [body, status]);
const history = Array.from({ length: 90 }, (_, i) => ({ fps: 140 + (i % 7), avgMs: 7 + (i % 5) / 4, maxMs: 9 + (i % 9) }));
const GAME = { state: 'capturing', game: 'eldenring', sessionStartedAt: Date.now() - 3_725_000, fps: 143.4, fpsAvg: 139.9, fps1Low: 97.2, frameMs: 6.98, frameP99Ms: 11.2, metric: 'presented', windowSec: 60, history };

test('Gaming: big FPS, average, 1% low and frame time with the game and its session', async ({ page }) => {
  await open(page);
  await gamingRoute(page, GAME);
  await section(page, 3);
  const g = page.locator('.jv-game');
  await expect(g.locator('.gm-name')).toHaveText('eldenring');
  await expect(g.locator('.gm-sess')).toContainText('Session 1:02');
  await expect(g.locator('.gm-card').nth(0).locator('b')).toHaveText('143');
  await expect(g.locator('.gm-card').nth(1).locator('b')).toHaveText('140');
  await expect(g.locator('.gm-card').nth(2).locator('b')).toHaveText('97');
  await expect(g.locator('.gm-card').nth(3).locator('b')).toHaveText('7.0');
  await expect(g.locator('.gm-card').nth(3)).toContainText('p99 11.2 ms');
  await expect(g.locator('.gm-pill')).toHaveText('Capturing');
  await expect(g.locator('.gm-chart')).toContainText('last 90 s');
  await expect(g.locator('.gm-empty')).toBeHidden();
  expect(await g.locator('.gm-res').count()).toBe(4);
  expect(await page.locator('.page').nth(3).locator('.w-gauge').count()).toBe(0); // no oversized gauges
});

test('Gaming: no game, game without collector, no permission and an old agent each say so, with no numbers', async ({ page }) => {
  await open(page);
  await section(page, 3);
  const g = page.locator('.jv-game');
  const cases = [
    [{ state: 'idle', history: [] }, 'No game running', 'Idle'],
    [{ state: 'no-collector', game: 'hades', sessionStartedAt: Date.now() - 60000, history: [] }, 'Frame telemetry not installed', 'Game detected'],
    [{ state: 'denied', game: 'hades', history: [] }, 'PresentMon has no permission', 'No permission'],
  ];
  for (const [body, title, pill] of cases) {
    await gamingRoute(page, body);
    await expect(g.locator('.gm-pill')).toHaveText(pill, { timeout: 8000 });
    await expect(g.locator('.gm-empty')).toContainText(title);
    await expect(g.locator('.gm-card').nth(0).locator('b')).toHaveText('—');
    await expect(g.locator('.gm-card').nth(2).locator('b')).toHaveText('—');
  }
  await gamingRoute(page, {}, 404);
  await expect(g.locator('.gm-pill')).toHaveText('Unavailable', { timeout: 8000 });
  expect(await page.locator('.page').nth(3).innerText()).not.toMatch(/frametime/i);
});

test('Gaming: Spanish labels and an explicit "N/D" for a missing sensor', async ({ page }) => {
  await open(page, { lang: 'es' });
  await gamingRoute(page, GAME);
  await section(page, 3);
  const g = page.locator('.jv-game');
  await expect(g.locator('.gm-card').first()).toContainText('FPS');
  await expect(g.locator('.gm-card').nth(1)).toContainText('FPS MEDIOS');
  await expect(g.locator('.gm-card').nth(2)).toContainText('1% BAJO');
  await expect(g.locator('.gm-pill')).toHaveText('Capturando');
  // the demo has a CPU temperature: take it away (a PC without LibreHardwareMonitor has none) and repaint
  await expect.poll(async () => {
    await page.evaluate(async () => { const m = await import('/panel/main.js'); if (m.D.state?.pc) m.D.state.pc.cpuTemp = null; m.emit('state'); });
    return await g.locator('.gm-sen').nth(1).innerText();
  }).toContain('requiere LibreHardwareMonitor');
});

const MEDIA = { available: true, app: 'Spotify', title: 'Blue in Green', artist: 'Miles Davis', album: 'Kind of Blue', state: 'playing', posMs: 61000, durMs: 337000, ageMs: 0, artId: 0,
  canPlayPause: true, canNext: true, canPrev: false, controlsEnabled: true };
const AUDIO = { available: true, controlsEnabled: true, output: { name: 'Speakers (Realtek)', volume: 40, muted: false },
  sessions: [{ id: 'a0123456789a', name: 'Spotify', volume: 55, muted: false, active: true }, { id: 'a0123456789b', name: 'Google Chrome', volume: 80, muted: true, active: false }] };
const OBS = { state: 'connected', streaming: false, streamMs: 0, recording: true, recordPaused: false, recordMs: 61000, scene: 'Game', scenes: ['Game', 'Chat'] };
const mmSet = (page, v) => page.evaluate((x) => { window.__pilotMedia = x; window.__pilotWrites = []; }, v);
const mmPage = async (page, v) => { await open(page); await mmSet(page, v); await section(page, 4); return page.locator('.page').nth(4); };

test('Gaming: a valid 1% low under 10 keeps one decimal, an unavailable one is a dash and a real zero is not hidden', async ({ page }) => {
  await open(page);
  const low = (v) => page.locator('.jv-game .gm-card').nth(2).locator('b');
  await gamingRoute(page, { ...GAME, fps1Low: 4.26 });
  await section(page, 3);
  await expect(low()).toHaveText('4.3');
  await gamingRoute(page, { ...GAME, fps1Low: 0 });
  await expect(low()).toHaveText('0.0', { timeout: 6000 });
  await gamingRoute(page, { ...GAME, fps1Low: null });
  await expect(low()).toHaveText('—', { timeout: 6000 });
  await gamingRoute(page, { ...GAME, fps1Low: 12.6 });
  await expect(low()).toHaveText('13', { timeout: 6000 });
});

test('Gaming: the tablet does not walk back to Home while a game is captured, and may again afterwards', async ({ page }) => {
  await open(page);
  const busy = () => page.evaluate(async () => (await import('/panel/main.js')).gamingBusy());
  await gamingRoute(page, GAME);
  await section(page, 3);
  await expect.poll(busy).toBe(true);
  await gamingRoute(page, { state: 'idle', game: null, history: [] });
  await expect.poll(busy, { timeout: 6000 }).toBe(false);
  await gamingRoute(page, { status: 500 }, 500);
  await expect.poll(busy, { timeout: 6000 }).toBe(false);
});

test('Multimedia shows the player, the output, the mixer and OBS from the pilot DTOs', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: AUDIO, obs: OBS });
  await expect(box.locator('.mm-title')).toHaveText('Blue in Green');
  await expect(box.locator('.mm-artist')).toHaveText('Miles Davis');
  await expect(box.locator('.mm-out')).toHaveText('Speakers (Realtek)');
  await expect(box.locator('.mm-srow')).toHaveCount(2);
  await expect(box.locator('.mm-srow').first().locator('b')).toHaveText('Spotify');
  await expect(box.locator('.mm-obs .mm-obsst')).toContainText('Recording');
  await expect(box.locator('.mm-obs .mm-chip.cur')).toHaveText('Game');
  await expect(box.locator('.mm-off')).toBeHidden();
  // OBS only shows state while the PC has not enabled its scene and microphone controls: every button in its card is disabled
  await expect(box.locator('.mm-obs button:not(:disabled), .mm-obs input')).toHaveCount(0);
  await expect(box.locator('.mm-obs .mm-obshint')).toBeVisible();
});

// ---- Phase 09: OBS scene and microphones, quick launch, Home quick actions ----
const OBS_ON = { ...OBS, controlsEnabled: true, studioMode: true, scenes: ['Game', 'Chat', 'BRB'], mics: [{ name: 'Mic/Aux', muted: false }, { name: 'Headset', muted: true }] };
const QUICK = { enabled: true, home: { scenes: true, mics: true, masterMute: true },
  items: [{ id: 'q0123456789a', name: 'Visual Studio Code', available: true, hasIcon: false, home: true }, { id: 'q0123456789b', name: 'Steam', available: false, hasIcon: false, home: true }, { id: 'q0123456789c', name: 'Hidden', available: true, hasIcon: false, home: false }] };
const homePage = async (page, v) => { await page.addInitScript((x) => { window.__pilotMedia = x; window.__pilotWrites = []; }, v); await open(page); await section(page, 0); return page.locator('.jv-home'); };

test('OBS: scenes and approved microphones are buttons that send explicit, minimal requests', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: AUDIO, obs: OBS_ON });
  await expect(box.locator('.mm-obs .mm-chip.cur')).toHaveText('Game');
  await expect(box.locator('.mm-obs .mm-pills')).toContainText('Studio Mode');
  await expect(box.locator('.mm-obs .mm-obshint')).toBeHidden();
  await box.locator('.mm-obs button.mm-chip', { hasText: 'BRB' }).click();
  await box.locator('.mm-obs button.mm-chip.mic', { hasText: 'Mic/Aux' }).click();
  await box.locator('.mm-obs button.mm-chip.mic', { hasText: 'Headset' }).click();
  await expect.poll(() => page.evaluate(() => window.__pilotWrites.map((w) => w.path + ' ' + JSON.stringify(w.body)))).toEqual([
    '/api/obs/scene {"scene":"BRB"}', '/api/obs/mic {"name":"Mic/Aux","muted":true}', '/api/obs/mic {"name":"Headset","muted":false}']);
  // nothing in the card can start or stop a stream or a recording
  await expect(box.locator('.mm-obs')).not.toContainText(/start|stop|iniciar|detener/i);
});

test('Home: only what the PC enabled and supports is shown, and a shortcut sends just its id', async ({ page }) => {
  const home = await homePage(page, { media: MEDIA, audio: AUDIO, obs: OBS_ON, quick: QUICK });
  await expect(home.locator('.hm-title')).toHaveText('Blue in Green');
  await expect(home.locator('.hm-app')).toHaveCount(2);                     // "Hidden" is not for Home
  await expect(home.locator('.hm-app', { hasText: 'Steam' })).toBeDisabled(); // its program is missing on the PC
  await expect(home.locator('.hm-chip.cur')).toHaveText('Game');
  await expect(home.locator('.hm-chip.mic')).toHaveCount(3);                  // two OBS microphones and the master volume
  await home.locator('.hm-app', { hasText: 'Visual Studio Code' }).click();
  await home.locator('.hm-chip', { hasText: 'Chat' }).click();
  await home.locator('.hm-chip.mic', { hasText: 'Headset' }).click();
  await home.locator('.hm-chip.mic', { hasText: 'Master volume' }).click();
  await home.locator('.hm-btn[aria-label="Pause"]').click();
  const w = await page.evaluate(() => window.__pilotWrites.map((x) => x.path + ' ' + JSON.stringify(x.body)));
  expect(w).toEqual(['/api/quick/launch {"id":"q0123456789a"}', '/api/obs/scene {"scene":"Chat"}', '/api/obs/mic {"name":"Headset","muted":false}',
    '/api/audio/master {"muted":true}', '/api/media/control {"action":"pause"}']);
  expect(JSON.stringify(w)).not.toMatch(/exe|path|cmd|powershell|args/i);
});

test('Home: with launching and OBS controls off there are no quick-action buttons and the page says where to turn them on', async ({ page }) => {
  const home = await homePage(page, { media: MEDIA, audio: { ...AUDIO, controlsEnabled: false }, obs: { ...OBS_ON, controlsEnabled: false }, quick: { enabled: false, items: [], home: { scenes: true, mics: true, masterMute: true } } });
  await expect(home.locator('.hm-title')).toHaveText('Blue in Green');
  await expect(home.locator('.hm-app, .hm-chip')).toHaveCount(0);
  await expect(home.locator('.hm-quick .hm-none')).toContainText('ORVEX settings');
  await mmSet(page, { media: { status: 404 }, audio: { status: 404 }, obs: { state: 'disabled' }, quick: { status: 404 } }); // an older agent
  await expect(home.locator('.hm-empty')).toBeVisible();
  await expect(home.locator('.hm-app, .hm-chip')).toHaveCount(0);
});

test('Home: the three Home switches hide scenes, microphones and master mute independently', async ({ page }) => {
  const home = await homePage(page, { media: MEDIA, audio: AUDIO, obs: OBS_ON, quick: { ...QUICK, home: { scenes: false, mics: true, masterMute: false } } });
  await expect(home.locator('.hm-chip.mic')).toHaveCount(2);
  await expect(home.locator('.hm-chip:not(.mic)')).toHaveCount(0);
});

test('Multimedia controls send exactly the allowed requests and respect what the player can do', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: AUDIO, obs: OBS });
  await expect(box.locator('.mm-title')).toHaveText('Blue in Green');
  await expect(box.locator('.mm-btn[aria-label="Previous"]')).toBeDisabled(); // the player said it cannot go back
  await box.locator('.mm-btn[aria-label="Pause"]').click();
  await box.locator('.mm-btn[aria-label="Next"]').click();
  await box.locator('.mm-master .mm-btn').click();
  await expect.poll(() => page.evaluate(() => window.__pilotWrites.map((w) => w.path + ' ' + JSON.stringify(w.body)))).toEqual([
    '/api/media/control {"action":"pause"}', '/api/media/control {"action":"next"}', '/api/audio/master {"muted":true}']);
});

test('dragging a volume slider is throttled and ends with the last value', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: AUDIO, obs: OBS });
  const r = box.locator('.mm-srow').first().locator('input');
  await expect(r).toBeEnabled();
  await r.evaluate((el) => { for (let v = 10; v <= 90; v += 2) { el.value = v; el.dispatchEvent(new Event('input')); } el.dispatchEvent(new Event('change')); });
  const w = await page.evaluate(() => window.__pilotWrites);
  expect(w.length).toBeLessThanOrEqual(3);
  expect(w.at(-1)).toEqual({ path: '/api/audio/session', body: { id: 'a0123456789a', volume: 90 } });
  expect(JSON.stringify(w)).not.toMatch(/exe|pid/i);
});

test('with the controls off every control is disabled and the page says why', async ({ page }) => {
  const box = await mmPage(page, { media: { ...MEDIA, controlsEnabled: false }, audio: { ...AUDIO, controlsEnabled: false }, obs: OBS });
  await expect(box.locator('.mm-title')).toHaveText('Blue in Green');
  await expect(box.locator('.mm-off')).toBeVisible();
  await expect(box.locator('.mm-btn:not(:disabled), .mm-range:not(:disabled)')).toHaveCount(0);
  expect(await page.evaluate(() => window.__pilotWrites)).toEqual([]);
});

test('Multimedia has honest empty and disconnected states', async ({ page }) => {
  const box = await mmPage(page, { media: { available: false, state: 'none', controlsEnabled: false }, audio: { available: false, sessions: [], controlsEnabled: false }, obs: { state: 'disabled' } });
  await expect(box.locator('.mm-nowplaying .mm-empty')).toBeVisible();
  await expect(box.locator('.mm-master .mm-empty')).toBeVisible();
  await expect(box.locator('.mm-mixer .mm-empty')).toBeVisible();
  await expect(box.locator('.mm-obs .mm-obsmsg')).toHaveText('OBS is not enabled on the PC');
  await mmSet(page, { media: { status: 404 }, audio: { status: 404 }, obs: { state: 'disconnected' } }); // an agent without these routes
  await expect(box.locator('.mm-nowplaying .mm-empty')).toBeVisible();
  await expect(box.locator('.mm-obs .mm-obsmsg')).toContainText('OBS is not running');
});

test('the connection indicator follows the link and recovers', async ({ page }) => {
  await open(page);
  await expect(page.locator('.jv-conn .jv-on')).toBeVisible();
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(false); });
  await expect(page.locator('.jv-conn .jv-off')).toBeVisible();
  await expect(page.locator('.jv-conn .jv-on')).toBeHidden();
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(true); });
  await expect(page.locator('.jv-conn .jv-on')).toBeVisible();
});

test('without the flag the web demo keeps the designed pages', async ({ page }) => {
  await page.goto('/panel/');
  await page.evaluate(() => localStorage.removeItem('pb-dashboard'));
  await page.reload();
  await expect(page.locator('.jv-brand')).toHaveCount(0);
  expect(await page.evaluate(() => document.body.classList.contains('jarvis'))).toBe(false);
});

test('the built-in layout only asks for what the pilot serves', async ({ page }) => {
  const types = new Set();
  await page.goto('/panel/?dashboard=jarvis');
  const used = await page.evaluate(async () => {
    const { jarvisPages } = await import('/panel/jarvis.js');
    return jarvisPages(false).flatMap((p) => p.widgets.map((w) => w.type + ':' + JSON.stringify(w.options)));
  });
  for (const u of used) types.add(u.split(':')[0]);
  // the pilot's widget schemas (PilotWidgetOptions.cs); jv-media, jv-ai and jv-game are drawn by the panel itself and requests nothing
  const allowed = new Set(['clock', 'analog', 'stat', 'gauge', 'chart', 'meters', 'gpu', 'topprocs', 'processes', 'sessions', 'label', 'jv-home', 'jv-media', 'jv-ai', 'jv-game']);
  expect([...types].filter((t) => !allowed.has(t))).toEqual([]);
});
