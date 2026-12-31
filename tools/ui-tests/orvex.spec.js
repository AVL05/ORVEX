const { test, expect } = require('@playwright/test');

// The built-in dashboard (orvex.js): six sections behind a rail, made of widgets the pilot serves. Runs on the web demo
// (made-up data) with ?dashboard=orvex, at the tablet's CSS size (1280 x 800).
test.use({ viewport: { width: 1280, height: 800 } });

async function open(page, { lang = 'en', name, layout } = {}) {
  await page.goto('/panel/?dashboard=orvex');
  await page.evaluate(([l, n, lay]) => {
    localStorage.clear();
    if (lay) localStorage.setItem('orvex.home.v1', JSON.stringify(lay));
    localStorage.setItem('orvex-dashboard', 'orvex');
    if (n) localStorage.setItem('orvex-product-name', n);
    localStorage.setItem('orvex-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], display: { language: l } }));
  }, [lang, name, layout]);
  await page.reload();
  await expect(page.locator('#dots .dot')).toHaveCount(6);
}
const section = async (page, i) => { if (i) await page.locator('#dots .dot').nth(i).click(); await expect(page.locator('#dots .dot').nth(i)).toHaveClass(/\bon\b/); await page.waitForTimeout(700); };

test('the rail names the six sections and opens each one', async ({ page }) => {
  await open(page);
  await expect(page.locator('#dots .dot-nm')).toHaveText(['Home', 'System', 'Agents', 'Gaming', 'Multimedia', 'Deck']);
  await expect(page.locator('#ox-top .ox-logo')).toHaveAttribute('alt', 'ORVEX');
  const ids = [];
  for (let i = 0; i < 6; i++) { await section(page, i); ids.push(await page.evaluate(() => document.querySelectorAll('.page')[[...document.querySelectorAll('#dots .dot')].findIndex((d) => d.classList.contains('on'))].dataset.id)); }
  expect(ids).toEqual(['ox-home', 'ox-system', 'ox-ai', 'ox-gaming', 'ox-media', 'ox-deck']);
});

test('the dock speaks Spanish', async ({ page }) => {
  await open(page, { lang: 'es' });
  await expect(page.locator('#dots .dot-nm')).toHaveText(['Inicio', 'Sistema', 'Agentes', 'Gaming', 'Multimedia', 'Deck']);
});

test('touch targets are finger-sized and nothing overflows the screen, in every section', async ({ page }) => {
  await open(page);
  for (let i = 0; i < 6; i++) {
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

test('Home: the approved default arrangement shows real data and no fake telemetry', async ({ page }) => {
  await open(page);
  await section(page, 0);
  const home = page.locator('.ox-home');
  await expect(home.locator('.hm-w')).toHaveCount(6);
  expect(await home.locator('.hm-w').evaluateAll((l) => l.map((e) => e.dataset.type))).toEqual(['clock', 'conn', 'net', 'agents', 'media', 'hardware']);
  await expect(home.locator('.hm-connw b')).toHaveText('Online · USB');
  await expect(home.locator('.hm-hw')).toHaveCount(4);
  await expect(home.locator('.hm-hwl')).toHaveText(['CPU', 'GPU', 'RAM', 'VRAM']);
  await expect(home.locator('.hm-agw .hm-wh b')).toHaveText('Agents');
  await expect(home.locator('.hm-mediaw .hm-none')).toBeVisible(); // nothing playing: an empty state, never invented music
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
  const ai = page.locator('.ox-ai');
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
  const ai = page.locator('.ox-ai');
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
  const ai = page.locator('.ox-ai');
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

test('AI: an agent that restarts gives its sessions new ids, which is not a session that ended and another that appeared', async ({ page }) => {
  await open(page);
  await section(page, 2);
  await quiet(page);
  const [a, b] = frame([{ tool: 'claude', status: 'busy' }, { tool: 'claude', status: 'idle', startedAt: 5000 }]);
  await feed(page, [a, b]);
  const kinds = () => page.evaluate(async () => (await import('/panel/main.js')).sessionLog.map((e) => e.id + ' ' + e.kind));
  expect(await kinds()).toEqual(['s0 started', 's1 started']);
  await feed(page, [{ ...a, id: 'n0' }, { ...b, id: 'n1', status: 'busy' }]); // a real change is still told
  expect(await kinds()).toEqual(['s0 started', 's1 started', 'n1 busy']);
  await feed(page, [{ ...a, id: 'n0' }, { ...b, id: 'other', startedAt: 9000 }]); // another session is another session
  expect((await kinds()).slice(3)).toEqual(['other started', 'n1 ended']);
});

test('AI: a long session title never hides what happened to it', async ({ page }) => {
  await open(page);
  await section(page, 2);
  await quiet(page);
  await feed(page, frame([{ tool: 'claude', status: 'busy', title: 'A very long conversation title '.repeat(6) }]));
  const row = page.locator('.ox-ai .ai-ev').first(), what = row.locator('.ai-ev-x span');
  await expect(what).toHaveText('appeared');
  const [r, w] = [await row.boundingBox(), await what.boundingBox()];
  expect(w.x + w.width).toBeLessThanOrEqual(r.x + r.width + 1);
});

test('AI: a permission request and its answer are told in Spanish', async ({ page }) => {
  await open(page, { lang: 'es' });
  await section(page, 2);
  await quiet(page);
  const show = (pending, recent) => page.evaluate(async ([p, r]) => { const m = await import('/panel/main.js'), now = Date.now(), base = { id: 'aaaaaaaaaaaa', tool: 'claude', session: 'x', project: 'demo', title: null, action: 'Run a command' };
    m.applyWork({ sessions: [], approvals: { now, pending: p ? [{ ...base, digest: 'bbbbbbbbbbbbbbbb', detail: 'mkdir a', highRisk: true, createdAt: now, expiresAt: now + 60000 }] : [], recent: r ? [{ ...base, outcome: 'sent', decision: 'deny', at: now }] : [] } }); }, [pending, recent]);
  const ai = page.locator('.ox-ai');
  await show(false, false);
  await show(true, false);
  await expect(ai.locator('.ai-apa')).toHaveText('Ejecutar un comando');
  await show(false, true);
  await expect(ai.locator('.ai-apo')).toContainText('Ejecutar un comando');
  await expect(ai.locator('.ai-ev-x span').first()).toHaveText('rechazo enviado');
});

test('AI: Spanish labels', async ({ page }) => {
  await open(page, { lang: 'es' });
  await section(page, 2);
  await quiet(page);
  await feed(page, frame([{ tool: 'codex', status: 'busy' }]));
  await expect(page.locator('.ox-ai')).toContainText('Agentes');
  await expect(page.locator('.ox-ai .ai-sec.codex .ai-counts')).toContainText('1 trabajando');
  await expect(page.locator('.ox-ai .ai-sec.claude .ai-empty')).toContainText('Sin sesiones de Claude Code');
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
  const g = page.locator('.ox-game');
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
  const g = page.locator('.ox-game');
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
  const g = page.locator('.ox-game');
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
  const low = (v) => page.locator('.ox-game .gm-card').nth(2).locator('b');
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
const FULL = [{ id: 'q', type: 'quick', x: 0, y: 0, w: 6, h: 3 }, { id: 'm', type: 'media', x: 6, y: 0, w: 6, h: 3 }, { id: 'v', type: 'volume', x: 0, y: 3, w: 4, h: 1 }, { id: 'o', type: 'obs', x: 4, y: 3, w: 4, h: 2 }];
const homePage = async (page, v) => { await page.addInitScript((x) => { window.__pilotMedia = x; window.__pilotWrites = []; }, v); await open(page, { layout: FULL }); await section(page, 0); return page.locator('.ox-home'); };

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
  await expect(home.locator('.hm-quickw .hm-none')).toContainText('No quick actions are enabled');
  await mmSet(page, { media: { status: 404 }, audio: { status: 404 }, obs: { state: 'disabled' }, quick: { status: 404 } }); // an older agent
  await expect(home.locator('.hm-mediaw .hm-none')).toBeVisible();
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

test('a volume slider is filled up to its value, when it arrives and while it is dragged', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: AUDIO, obs: OBS });
  const fill = (l) => l.evaluate((el) => el.style.getPropertyValue('--p'));
  const master = box.locator('.mm-master input'), apps = box.locator('.mm-srow input');
  await expect.poll(() => fill(master)).toBe('40%');
  expect([await fill(apps.nth(0)), await fill(apps.nth(1))]).toEqual(['55%', '80%']);
  await master.evaluate((el) => { el.value = 5; el.dispatchEvent(new Event('input')); });
  expect(await fill(master)).toBe('5%');
});

test('Home: the volume slider is filled up to its value', async ({ page }) => {
  const home = await homePage(page, { media: MEDIA, audio: AUDIO, obs: OBS_ON, quick: QUICK });
  await expect.poll(() => home.locator('.hm-range').evaluate((el) => el.style.getPropertyValue('--p'))).toBe('40%');
});

test.describe('with a finger', () => {
  test.use({ hasTouch: true });
  // desktop Chromium keeps the drag for the slider by itself; the tablet's WebView turned the page unless the style says so
  const keeps = (slider) => expect(slider).toHaveCSS('touch-action', 'pan-y');
  /** Drags a finger sideways over the slider, from one share of its width to another, and says how far the pager moved. */
  async function drag(page, slider, from, to) {
    const cdp = await page.context().newCDPSession(page), b = await slider.boundingBox();
    const at = (k) => [{ x: b.x + b.width * k, y: b.y + b.height / 2 }], left = () => page.evaluate(() => document.getElementById('pager').scrollLeft);
    const before = await left();
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: at(from) });
    for (let i = 1; i <= 12; i++) { await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: at(from + (to - from) * i / 12) }); await page.waitForTimeout(16); }
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await page.waitForTimeout(900);
    return Math.abs(await left() - before);
  }

  test('dragging a volume slider moves the volume and never turns the page', async ({ page }) => {
    const box = await mmPage(page, { media: MEDIA, audio: AUDIO, obs: OBS });
    for (const slider of [box.locator('.mm-master input'), box.locator('.mm-srow input').first()]) {
      await expect(slider).toBeEnabled();
      await keeps(slider);
      expect(await drag(page, slider, 0.9, 0.1)).toBeLessThan(2);
      expect(await drag(page, slider, 0.1, 0.9)).toBeLessThan(2);
    }
    expect((await page.evaluate(() => window.__pilotWrites)).at(-1).body.volume).toBeGreaterThan(80);
  });

  test('Home: dragging the volume slider never turns the page', async ({ page }) => {
    const home = await homePage(page, { media: MEDIA, audio: AUDIO, obs: OBS_ON, quick: QUICK });
    await keeps(home.locator('.hm-range'));
    expect(await drag(page, home.locator('.hm-range'), 0.9, 0.1)).toBeLessThan(2);
  });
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
  await expect(page.locator('.ox-conn .ox-on')).toBeVisible();
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(false); });
  await expect(page.locator('.ox-conn .ox-off')).toBeVisible();
  await expect(page.locator('.ox-conn .ox-on')).toBeHidden();
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(true); });
  await expect(page.locator('.ox-conn .ox-on')).toBeVisible();
});

test('without the flag the web demo keeps the designed pages', async ({ page }) => {
  await page.goto('/panel/');
  await page.evaluate(() => localStorage.removeItem('orvex-dashboard'));
  await page.reload();
  await expect(page.locator('#ox-top')).toHaveCount(0);
  expect(await page.evaluate(() => document.body.classList.contains('orvex'))).toBe(false);
});

test('the built-in layout only asks for what the pilot serves', async ({ page }) => {
  const types = new Set();
  await page.goto('/panel/?dashboard=orvex');
  const used = await page.evaluate(async () => {
    const { orvexPages } = await import('/panel/orvex.js');
    return orvexPages(false).flatMap((p) => p.widgets.map((w) => w.type + ':' + JSON.stringify(w.options)));
  });
  for (const u of used) types.add(u.split(':')[0]);
  // the pilot's widget schemas (PilotWidgetOptions.cs); ox-media, ox-ai and ox-game are drawn by the panel itself and requests nothing
  const allowed = new Set(['clock', 'analog', 'stat', 'gauge', 'chart', 'meters', 'gpu', 'topprocs', 'processes', 'sessions', 'label', 'ox-home', 'ox-media', 'ox-ai', 'ox-game', 'ox-deck']);
  expect([...types].filter((t) => !allowed.has(t))).toEqual([]);
});

// ---- Home customization: edit mode, persistence, validity ----
const HOMEKEY = 'orvex.home.v1';
const ids = (page) => page.evaluate(() => window.__orvexHome.layout().map((i) => i.type));
const noOverlap = (page) => page.evaluate(() => { const l = window.__orvexHome.layout(); return l.every((a, i) => l.every((b, j) => i === j || a.x >= b.x + b.w || b.x >= a.x + a.w || a.y >= b.y + b.h || b.y >= a.y + a.h) && a.x >= 0 && a.y >= 0 && a.x + a.w <= 12 && a.y + a.h <= 6); });

test('Home edit: add and remove widgets, cancel discards, save persists across a reload', async ({ page }) => {
  await open(page); await section(page, 0);
  const home = page.locator('.ox-home');
  await home.locator('.hm-tb', { hasText: 'Edit Home' }).click();
  await home.locator('.hm-w[data-type="conn"] .hm-rm').click();
  expect(await ids(page)).not.toContain('conn');
  await home.locator('.hm-tb', { hasText: 'Cancel' }).click();
  expect(await ids(page)).toContain('conn');                                   // cancel restores
  expect(await page.evaluate((k) => localStorage.getItem(k), HOMEKEY)).toBeNull();
  await home.locator('.hm-tb', { hasText: 'Edit Home' }).click();
  await home.locator('.hm-w[data-type="conn"] .hm-rm').click();
  await home.locator('.hm-tb', { hasText: 'Add widget' }).click();
  await home.locator('.hm-cat-i', { hasText: 'Battery' }).click().catch(() => {});
  await home.locator('.hm-cat-i', { hasText: 'Tablet battery' }).click();
  expect(await noOverlap(page)).toBe(true);
  await home.locator('.hm-tb', { hasText: 'Save' }).click();
  await page.reload(); await section(page, 0);
  const t = await ids(page);
  expect(t).toContain('battery'); expect(t).not.toContain('conn'); expect(await noOverlap(page)).toBe(true);
  // restore the default, save, and the saved layout is the approved arrangement again
  await page.locator('.ox-home .hm-tb', { hasText: 'Edit Home' }).click();
  await page.locator('.ox-home .hm-tb', { hasText: 'Restore default' }).click();
  await page.locator('.ox-home .hm-tb', { hasText: 'Save' }).click();
  expect(await ids(page)).toEqual(['clock', 'conn', 'net', 'agents', 'media', 'hardware']);
});

test('Home edit: dragging onto another widget is refused and resizing respects the limits', async ({ page }) => {
  await open(page); await section(page, 0);
  const home = page.locator('.ox-home');
  await home.locator('.hm-tb', { hasText: 'Edit Home' }).click();
  const clock = home.locator('.hm-w[data-type="clock"]'), net = home.locator('.hm-w[data-type="net"]');
  const a = await clock.boundingBox(), b = await net.boundingBox();
  const before = await page.evaluate(() => JSON.stringify(window.__orvexHome.layout()));
  await page.mouse.move(a.x + a.width / 2, a.y + a.height / 2); await page.mouse.down(); await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: 6 }); await page.mouse.up();
  expect(await page.evaluate(() => JSON.stringify(window.__orvexHome.layout()))).toBe(before); // overlap: nothing moved
  expect(await noOverlap(page)).toBe(true);
  const rz = await home.locator('.hm-w[data-type="clock"] .hm-rz').boundingBox();
  await page.mouse.move(rz.x + 20, rz.y + 20); await page.mouse.down(); await page.mouse.move(rz.x + 900, rz.y + 20, { steps: 6 }); await page.mouse.up();
  const c = await page.evaluate(() => window.__orvexHome.layout().find((i) => i.type === 'clock'));
  expect(c.w).toBeLessThanOrEqual(6); expect(await noOverlap(page)).toBe(true);
});

test('Home: a damaged saved layout is repaired, never trusted', async ({ page }) => {
  const bad = [{ id: 'a', type: 'clock', x: 0, y: 0, w: 3, h: 2 }, { id: 'a', type: 'clock', x: 1, y: 1, w: 3, h: 2 }, { id: 'z', type: 'nonsense', x: 0, y: 0, w: 1, h: 1 },
    { id: 'c', type: 'agents', x: 99, y: -4, w: 40, h: 40 }, { id: 'd', type: 'cpu', x: 'x', y: null, w: 1, h: 1 }];
  await open(page, { layout: bad }); await section(page, 0);
  expect(await noOverlap(page)).toBe(true);
  const t = await ids(page);
  expect(t).not.toContain('nonsense'); expect(t.filter((x) => x === 'clock').length).toBe(2);
  await open(page, { layout: 'not-an-array' }); await section(page, 0);
  expect(await ids(page)).toEqual(['clock', 'conn', 'net', 'agents', 'media', 'hardware']);
});

test('Home: unsupported widgets are not in the catalog and the battery shows only real data', async ({ page }) => {
  await open(page); await section(page, 0);
  const home = page.locator('.ox-home');
  await home.locator('.hm-tb', { hasText: 'Edit Home' }).click(); await home.locator('.hm-tb', { hasText: 'Add widget' }).click();
  const names = await home.locator('.hm-cat-i span').allTextContents();
  expect(names).toEqual(expect.arrayContaining(['Clock and date', 'Connection', 'Network', 'Hardware', 'Agents', 'Media', 'System volume', 'Quick actions', 'OBS status', 'Tablet battery', 'Gaming summary']));
  expect(names.join('|')).not.toMatch(/approv|aprob|mic|prompt|chat/i);
});

test('Notifications: real session events, compact toast, history, dismissal and Do not disturb', async ({ page }) => {
  await open(page);
  await quiet(page);
  const fire = (kind, name) => page.evaluate(async ([k, n]) => { const m = await import('/panel/main.js'); m.sessionLog.push({ at: Date.now(), kind: k, id: 'x' + Math.random(), tool: 'claude', name: n }); }, [kind, name]);
  await fire('waiting', 'docs-site');
  await expect(page.locator('#ox-toasts .ox-toast')).toHaveCount(1, { timeout: 4000 });
  await expect(page.locator('#ox-top .ox-badge')).toHaveText('1');
  await page.locator('#ox-top .ox-ib').click();
  await expect(page.locator('#ox-drawer .ox-ni')).toHaveCount(1);
  await expect(page.locator('#ox-top .ox-badge')).toBeHidden();
  await page.getByRole('switch', { name: 'Do not disturb' }).click();            // Do not disturb: events are kept, no toast
  await expect(page.locator('#ox-top .ox-dnd')).toBeVisible();
  await page.evaluate(() => document.querySelectorAll('#ox-toasts .ox-toast').forEach((e) => e.remove()));
  await fire('completed', 'api-gateway');
  await expect(page.locator('#ox-drawer .ox-ni')).toHaveCount(2, { timeout: 4000 });
  await expect(page.locator('#ox-toasts .ox-toast')).toHaveCount(0);
  await page.locator('#ox-drawer .ox-ni .ox-ib').first().click();
  await expect(page.locator('#ox-drawer .ox-ni')).toHaveCount(1);
  await fire('idle', 'noise');                                                  // idle/started are not notifications
  await page.waitForTimeout(1300);
  await expect(page.locator('#ox-drawer .ox-ni')).toHaveCount(1);
});

test('the minimal clock appears only after the PC has been unreachable for a while and goes away on reconnection', async ({ page }) => {
  await open(page);
  await expect(page.locator('#ox-clockmode')).toBeHidden();
  await page.evaluate(async () => { window.onAppPause(true); (await import('/panel/main.js')).setOnline(false); }); // the demo would reconnect by itself
  await page.waitForTimeout(2000); await expect(page.locator('#ox-clockmode')).toBeHidden();   // a short blip does not flash it
  await expect(page.locator('#ox-clockmode')).toBeVisible({ timeout: 10000 });
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(true); });
  await expect(page.locator('#ox-clockmode')).toBeHidden({ timeout: 3000 });
});

test('the brand images are PNG and really load (the WebView refuses SVG sub-resources)', async ({ page }) => {
  await open(page);
  const ok = await page.evaluate(() => { const i = document.querySelector('#ox-top .ox-logo'); const c = document.querySelector('#ox-clockmode img'); return [i.src, i.complete && i.naturalWidth > 0, c.src, c.complete && c.naturalWidth > 0]; });
  expect(ok[0]).toMatch(/png$/); expect(ok[1]).toBe(true); expect(ok[2]).toMatch(/png$/); expect(ok[3]).toBe(true);
  const bad = await page.evaluate(() => [...document.querySelectorAll('img')].filter((i) => i.src.toLowerCase().split("?")[0].endsWith(".svg")).length);
  expect(bad).toBe(0);
});

test('the bundled brand and font are local and nothing is fetched from the Internet', async ({ page }) => {
  const external = [];
  page.on('request', (r) => { const u = new URL(r.url()); if (!['127.0.0.1', 'localhost'].includes(u.hostname) && u.protocol.startsWith('http')) external.push(r.url()); });
  await open(page); await section(page, 0); await section(page, 4);
  expect(external).toEqual([]);
  expect(await page.evaluate(() => document.fonts.check('13px "ORVEX Mono"'))).toBe(true);
});

test('13A: session labels show the real project and chat title and tell sessions of one project apart', async ({ page }) => {
  await open(page);
  const r = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    return [m.sessName({ project: 'ORVEX', slot: 2, siblings: 2 }), m.sessName({ project: 'ORVEX', slot: 1, siblings: 1 }),
      m.sessLabel({ project: 'ORVEX', title: 'Wire up the tablet', slot: 1, siblings: 2 }), m.sessLabel({ project: 'Project 1', slot: 1, siblings: 1 })];
  });
  expect(r).toEqual(['ORVEX #2', 'ORVEX', 'ORVEX — Wire up the tablet', 'Project 1']);
});

test('13B: a pending permission request shows its exact action, asks twice when risky, and is counted on Home and in notifications', async ({ page }) => {
  await open(page);
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    const now = Date.now();
    const base = JSON.parse(JSON.stringify(m.D.work));
    // first frame primes the lists; the second one brings a new request
    m.applyWork({ ...base, approvals: { now, pending: [], recent: [] } });
    const s = base.sessions.find((x) => x.tool === 'claude') || base.sessions[0];
    m.applyWork({ ...base, approvals: { now, pending: [{ id: 'aaaaaaaaaaaa', digest: 'bbbbbbbbbbbbbbbb', tool: s.tool, session: s.id, project: s.project, title: null, action: 'Run a command', detail: 'git status --short', highRisk: true, createdAt: now, expiresAt: now + 60_000 }],
      recent: [{ id: 'cccccccccccc', tool: s.tool, session: s.id, project: s.project, action: 'Use the web', outcome: 'delegated', decision: null, confirmed: false, at: now }] } });
  });
  await page.locator('#dock button, .dock button, nav button').filter({ hasText: /agentes|agents/i }).first().click();
  const card = page.locator('.ai-ap');
  await expect(card).toHaveCount(1);
  await expect(card.locator('.ai-apd')).toHaveText('git status --short');
  await expect(card.locator('.ai-apa')).toHaveText('Run a command');
  await expect(page.locator('.ai-apo.delegated')).toContainText(/Left to the product|Se deja al producto/);
  // risky: the first tap only arms the button
  const ok = card.locator('.ai-ap-ok');
  await ok.click();
  await expect(ok).toHaveClass(/armed/);
  // the new request reached the notification history (not the quiet outcome)
  const kinds = await page.evaluate(async () => (await import('/panel/main.js')).sessionLog.map((e) => e.kind));
  expect(kinds).toContain('approval'); expect(kinds).toContain('delegated');
  // no approvals data (switch off or no permission): nothing is drawn
  await page.evaluate(async () => { const m = await import('/panel/main.js'); m.applyWork({ ...m.D.work, approvals: null }); });
  await expect(page.locator('.ai-appr')).toBeHidden();
});

test('the page overview keeps its connection button reachable under the ORVEX header', async ({ page }) => {
  await page.addInitScript(() => { window.Android = { connectionSettings: () => { window.connOpened = true; } }; });
  await open(page);
  await page.evaluate(() => window.onAndroidBack()); // Back on Home is how the tablet opens the overview
  await page.locator('#ovConn').click({ timeout: 3000 }); // fails when the header covers it
  expect(await page.evaluate(() => window.connOpened)).toBe(true);
});

test('Home: recent activity names each change in the panel language', async ({ page }) => {
  await open(page, { lang: 'es' });
  await quiet(page);
  await feed(page, frame([{ tool: 'claude', status: 'idle' }]));
  await feed(page, frame([{ tool: 'claude', status: 'busy' }]));
  const recent = page.locator('.ox-home .hm-recent');
  await expect(recent).toContainText('empezó a trabajar');
  await expect(recent).not.toContainText(/· (busy|idle|started)/);
});

test('Home: a long recent activity hides whole session rows instead of cutting one, and counts them', async ({ page }) => {
  await open(page, { lang: 'es' });
  await quiet(page);
  const long = 'Una sesión con un nombre tan largo que su cambio de estado necesita dos líneas';
  const list = Array.from({ length: 7 }, (_, i) => ({ tool: 'claude', status: 'idle', project: 'ORVEX', title: long + ' ' + i }));
  await feed(page, frame(list));
  await feed(page, frame(list.map((s, i) => ({ ...s, status: i < 4 ? 'busy' : 'idle' }))));
  const home = page.locator('.ox-home');
  await expect(home.locator('.hm-recent .hm-ev')).toHaveCount(4);
  const fit = () => home.evaluate((el) => {
    const box = el.querySelector('.hm-aglist').getBoundingClientRect(), rows = [...el.querySelectorAll('.hm-sess')];
    return { rows: rows.length, cut: rows.filter((r) => r.getBoundingClientRect().bottom > box.bottom + 1).length, more: el.querySelector('.hm-more').textContent };
  });
  await expect.poll(async () => (await fit()).cut).toBe(0);
  const { rows, more } = await fit();
  expect(more).toContain('+' + (7 - rows) + ' ');
});

test('Home: with no changes seen yet the recent activity says so', async ({ page }) => {
  await open(page); // the demo's first frame logs nothing, so the list starts empty
  await expect(page.locator('.ox-home .hm-recent .hm-none')).toBeVisible();
});

// ---- everyday widgets and "nothing is cut" ----
const DAILY = [{ id: 'c', type: 'calendar', x: 3, y: 0, w: 3, h: 3 }];

test('Calendar: shows this month with today marked, moves between months and returns', async ({ page }) => {
  await open(page, { layout: DAILY });
  await section(page, 0);
  const c = page.locator('.hm-calw'), title = c.locator('.hm-mtitle');
  const month = await title.innerText();
  await expect(c.locator('.today')).toHaveText(String(await page.evaluate(() => new Date().getDate())));
  await c.getByRole('button', { name: 'Next month' }).click();
  await expect(title).not.toHaveText(month);
  await expect(c.locator('.today')).toHaveCount(0);
  await c.getByRole('button', { name: 'Back to today' }).click();
  await expect(title).toHaveText(month);
});

// every widget at its smallest size: no text may stick out of its card (scrolling lists excepted)
test('Home: no widget cuts its content at its smallest size, in Spanish', async ({ page }) => {
  test.slow(); // one reload per widget
  await open(page, { lang: 'es' });
  const defs = await page.evaluate(async () => Object.entries((await import('/panel/widgets/orvex-home.js')).DEFS).map(([type, d]) => ({ type, w: d.min[0], h: d.min[1] })));
  for (const d of defs) {
    await page.evaluate((w) => localStorage.setItem('orvex.home.v1', JSON.stringify([w])), { id: 'a', x: 0, y: 0, ...d });
    await page.reload();
    await section(page, 0);
    await expect.poll(() => page.locator('.hm-w').evaluate((card) => {
      const box = card.getBoundingClientRect(), out = [];
      for (const e of card.querySelectorAll('*')) {
        if (e.closest('svg, [hidden], .hm-qin') || !(e.matches('button, input') || [...e.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim()))) continue;
        const r = e.getBoundingClientRect();
        if (r.width && (r.bottom > box.bottom + 1 || r.right > box.right + 1 || r.top < box.top - 1)) out.push(e.textContent.trim());
      }
      return out;
    }), { message: d.type }).toEqual([]);
  }
});

test('Multimedia: a long output name stays inside its card and the player buttons keep their shape', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: { ...AUDIO, output: { ...AUDIO.output, name: 'Speakers (Realtek High Definition Audio, High Fidelity Output)' } }, obs: OBS });
  await expect(box.locator('.mm-out')).toContainText('Speakers');
  const [out, card] = await Promise.all([box.locator('.mm-out').boundingBox(), box.locator('.mm-master').boundingBox()]);
  expect(out.x + out.width).toBeLessThanOrEqual(card.x + card.width);
  for (const b of await box.locator('.mm-ctl .mm-btn').all()) { const r = await b.boundingBox(); expect(Math.abs(r.width - r.height)).toBeLessThan(2); }
});

// ---- audio output, per-application deck (D-14) and alerts ----
const writes = (page) => page.evaluate(() => window.__pilotWrites.map((w) => w.path + ' ' + JSON.stringify(w.body)));
const OUTPUTS = [{ id: 'o0123456789a', name: 'Speakers', current: true }, { id: 'o0123456789b', name: 'Headset', current: false }];

test('Multimedia: one button per audio output, and only the other one asks for a change', async ({ page }) => {
  const box = await mmPage(page, { media: MEDIA, audio: { ...AUDIO, outputs: OUTPUTS }, obs: OBS });
  await expect(box.locator('.mm-outs button')).toHaveCount(2);
  await expect(box.locator('.mm-outs button[aria-pressed="true"]')).toHaveText('Speakers');
  await box.locator('.mm-outs button', { hasText: 'Speakers' }).click();
  await box.locator('.mm-outs button', { hasText: 'Headset' }).click();
  await expect.poll(() => writes(page)).toEqual(['/api/audio/output {"id":"o0123456789b"}']);
});

const DECK = { enabled: true, active: 'photoshop', profiles: [
  { id: 'photoshop', name: 'Photoshop', ready: true, buttons: [{ id: 'undo', icon: 'rotate-ccw', es: 'Deshacer', en: 'Undo' }] },
  { id: 'vscode', name: 'VS Code', ready: false, buttons: [{ id: 'save', icon: 'download', es: 'Guardar', en: 'Save' }] },
  { id: 'discord', name: 'Discord', ready: true, buttons: [{ id: 'mute', icon: 'mic-off', es: 'Silenciar micro', en: 'Mute mic' }] }] };
const deckPage = async (page, v, lang) => { await open(page, { lang }); await mmSet(page, { deck: v }); await section(page, 5); return page.locator('.ox-deck'); };

test('Deck: it follows the app in front, sends two ids and nothing else, and blocks the apps that are behind', async ({ page }) => {
  const box = await deckPage(page, DECK);
  await expect(box.locator('.dk-tab.cur')).toHaveText('Photoshop');
  await box.locator('.dk-btn', { hasText: 'Undo' }).click();
  await box.locator('.dk-tab', { hasText: 'VS Code' }).click();
  await expect(box.locator('.dk-btn')).toBeDisabled();
  await expect(box.locator('.dk-note')).toContainText('Bring VS Code to the front');
  await box.locator('.dk-tab', { hasText: 'Discord' }).click();
  await box.locator('.dk-btn', { hasText: 'Mute mic' }).click();
  await expect.poll(() => writes(page)).toEqual(['/api/deck/press {"profile":"photoshop","button":"undo"}', '/api/deck/press {"profile":"discord","button":"mute"}']);
  // another application comes to the front: the deck goes with it
  await page.evaluate((d) => { window.__pilotMedia = { deck: d }; }, { ...DECK, active: 'vscode', profiles: DECK.profiles.map((p) => ({ ...p, ready: p.id !== 'photoshop' })) });
  await expect(box.locator('.dk-tab.cur')).toHaveText('VS Code', { timeout: 6000 });
});

for (const [name, answer, text] of [['switched off', { enabled: false, active: null, profiles: [] }, 'El Deck está desactivado'], ['without permission', { status: 403 }, 'no tiene permiso'], ['on an older agent', { status: 404 }, 'no disponible']]) {
  test(`Deck: ${name} it only explains itself and has no buttons`, async ({ page }) => {
    const box = await deckPage(page, answer, 'es');
    await expect(box.locator('.dk-empty b')).toContainText(text, { timeout: 8000 });
    await expect(box.locator('button:visible')).toHaveCount(0);
  });
}

test('Alerts: a finished turn and a very hot GPU are announced, with a sound switch', async ({ page }) => {
  await open(page);
  await quiet(page);
  await page.evaluate(async () => { const m = await import('/panel/main.js'); m.D.state.pc.gpu.temp = 91; });
  await expect(page.locator('#ox-toasts')).toContainText('GPU 91 °C is running hot', { timeout: 25_000 });
  await page.getByRole('button', { name: 'Notifications' }).click();
  const sound = page.getByRole('switch', { name: 'Sounds' });
  await expect(sound).toHaveAttribute('aria-checked', 'true');
  await sound.click();
  await expect(sound).toHaveAttribute('aria-checked', 'false');
  await page.reload();
  await page.getByRole('button', { name: 'Notifications' }).click();
  await expect(sound).toHaveAttribute('aria-checked', 'false');
});

test('Agents: a command to approve is shown whole, left to right, with nothing scrolled away', async ({ page }) => {
  await open(page);
  await section(page, 2);
  await quiet(page);
  const detail = 'git commit -m "' + 'a long message '.repeat(20) + '"';
  await page.evaluate(async (cmd) => {
    const m = await import('/panel/main.js'); const now = Date.now();
    m.applyWork({ sessions: [], approvals: { now, recent: [], pending: [{ id: 'aaaaaaaaaaaa', digest: 'bbbbbbbbbbbbbbbb', tool: 'claude', session: 'x', project: 'demo', title: null, action: 'Run a command', detail: cmd, highRisk: true, createdAt: now, expiresAt: now + 60_000 }] } });
  }, detail);
  const pre = page.locator('.ai-apd');
  await expect(pre).toHaveText(detail);
  expect(await pre.evaluate((e) => ({ cut: e.scrollHeight - e.clientHeight > 1 || e.scrollWidth - e.clientWidth > 1, dir: getComputedStyle(e).direction, bidi: getComputedStyle(e).unicodeBidi }))).toEqual({ cut: false, dir: 'ltr', bidi: 'bidi-override' });
  for (const b of await page.locator('.ai-apb button').all()) await expect(b).toBeInViewport({ ratio: 1 });
});
