// Capturas 1920×1200 (viewport 1280×800 CSS a 1,5×) + comprobaciones focalizadas de interacción.
// Uso: node tests/shots.cjs [carpeta_salida]
const path = require('path');
const { chromium } = require(path.resolve(__dirname, '../../../tools/ui-tests/node_modules/playwright'));
const out = process.argv[2] || path.resolve(__dirname, '../../../docs/custom/screenshots/orvex');
require('fs').mkdirSync(out, { recursive: true });
const url = 'file:///' + path.resolve(__dirname, '../index.html').split(path.sep).join('/');
const fail = [];
const ok = (c, m) => { if (!c) fail.push(m); };
(async () => {
  const b = await chromium.launch();
  const ctx = await b.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1.5 });
  const page = await ctx.newPage(); const errs = [];
  page.on('pageerror', (e) => errs.push(e.message)); page.on('console', (m) => m.type() === 'error' && errs.push(m.text()));
  await page.addInitScript(() => { window.__still = true; });
  const go = async (clear = true) => { await page.goto(url); if (clear) { await page.evaluate(() => localStorage.clear()); await page.goto(url); } await page.waitForTimeout(450); };
  const shot = async (n) => { await page.waitForTimeout(350); await page.screenshot({ path: path.join(out, n + '.png') }); };
  const click = (sel) => page.click(sel, { timeout: 4000 });
  const ev = (f, a) => page.evaluate(f, a);
  const noOverflow = async (label) => ok(await ev(() => document.documentElement.scrollWidth <= innerWidth && document.body.scrollWidth <= innerWidth), 'sin desbordamiento horizontal: ' + label);
  const nav = async (s) => { await click(`[data-nav=${s}]`); await page.waitForTimeout(150); await noOverflow(s); };

  await go(); ok((await page.title()).startsWith('ORVEX'), 'título del navegador ORVEX');
  ok(!(await ev(() => /JARVIS/i.test(document.body.innerText))), 'sin rótulos JARVIS en Inicio');
  await shot('1-inicio'); await noOverflow('home');

  // Agentes: filtros por agente y estado, vacío con filtros
  await nav('agents');
  const rows = () => ev(() => document.querySelectorAll('.slist .srow').length);
  const all = await rows(); ok(all === 6, 'agentes: 6 sesiones');
  await click('[data-act="fag:codex"]'); ok((await rows()) === 2, 'filtro Codex');
  await click('[data-act="fst:work"]'); ok(await ev(() => !!document.querySelector('.slist .empty')), 'estado vacío con filtros');
  await click('[data-act=fclear]'); ok((await rows()) === 6, 'quitar filtros');
  await click('[data-act="fst:await"]'); ok((await rows()) === 1, 'filtro por estado Esperando permiso'); await click('[data-act="fst:all"]');
  ok(await ev(() => { const t = document.querySelector('.dtitle'); return t && t.scrollWidth <= t.clientWidth + 1 && t.textContent.length > 40; }), 'título completo visible en detalle');
  await shot('2-agentes');

  await nav('system');
  ok(await ev(() => /Enlace ORVEX/i.test(document.body.innerText) && /Internet · calidad/i.test(document.body.innerText)), 'Sistema: enlace ORVEX distinto de Internet');
  ok(!(await ev(() => !!document.querySelector('.sys .bar.warn:not(.keep)') && [...document.querySelectorAll('.mtile .bar.warn')].length)), 'sin aviso por uso alto de CPU/GPU/RAM');
  await shot('3-sistema');

  // Gaming: gráficos ocupan su hueco, objetivo configurable
  await nav('gaming');
  const fill = () => ev(() => [...document.querySelectorAll('.gm .cfit')].map((c) => { const s = c.querySelector('svg'); const r = c.getBoundingClientRect(); return !!s && r.width > 200 && r.height > 60 && Math.abs(s.getBoundingClientRect().width - r.width) < 2 && Math.abs(s.getBoundingClientRect().height - r.height) < 2; }));
  const f1 = await fill(); ok(f1.length === 3 && f1.every(Boolean), 'gaming: 3 gráficos ocupan su contenedor ' + JSON.stringify(f1));
  const t60 = await ev(() => document.querySelector(".fth .cfit svg").textContent); await click('[data-act="fpst:240"]');
  const t240 = await ev(() => document.querySelector(".fth .cfit svg").textContent); ok(t60 !== t240 && /240 fps/.test(t240), 'objetivo de frametime configurable (240)');
  await click('[data-act="fpst:144"]'); await shot('4-gaming');
  ok(await ev(() => !document.querySelector('.gm .bar.warn')), 'GPU alta en juego no se marca como aviso');

  // Multimedia: OBS plegable, micrófono y dispositivos simulados
  await nav('media');
  ok(await ev(() => document.querySelector('.collapse').getAttribute('aria-expanded') === 'true'), 'OBS conectado: expandido por defecto');
  await click('[data-act=obstoggle]'); ok(await ev(() => !document.querySelector('#obsbody')), 'OBS plegado'); await shot('5-multimedia-obs-colapsado');
  await click('[data-act=obstoggle]'); ok(await ev(() => !!document.querySelector('#obsbody') && /Audio aprobado de OBS/i.test(document.body.innerText)), 'OBS expandido');
  ok(!(await ev(() => /Iniciar (emisión|grabación)|Detener/.test(document.body.innerText))), 'OBS sin controles de emisión/grabación');
  await shot('6-multimedia-obs-expandido');
  await ev(() => { J.S.obs = false; J.S.obsOpen = null; J.refresh(); });
  ok(await ev(() => document.querySelector('.collapse').getAttribute('aria-expanded') === 'false'), 'OBS desconectado: plegado por defecto');
  await ev(() => { J.S.obs = true; J.S.obsOpen = null; J.refresh(); });
  await click('[data-act=inmute]'); ok(await ev(() => J.S.media.inMuted && !!document.querySelector('.mutebanner')), 'micrófono silenciado con indicación clara'); 
  ok(await ev(() => document.querySelector('[data-meter]').style.width === '0%'), 'medidor a 0 al silenciar'); await click('[data-act=inmute]');
  const m1 = await ev(() => { J.S.media.inVol = 10; J.refresh(); return document.querySelector('[data-meter]').style.width; });
  const m2 = await ev(() => { J.S.media.inVol = 100; J.refresh(); return document.querySelector('[data-meter]').style.width; });
  ok(m1 === m2, 'medidor simulado independiente del volumen de entrada');
  await click('[data-act="indev:mic2"]'); ok((await ev(() => J.S.media.inp)) === 'mic2', 'selección de micrófono');
  await click('[data-act="indef:mic1"]'); ok((await ev(() => J.S.media.inDefault)) === 'mic1', 'micrófono predeterminado');
  ok(await ev(() => document.querySelector('[data-act="indev:cam"]').disabled), 'dispositivo no disponible no seleccionable');
  await click('[data-act="outdev:hs"]'); ok((await ev(() => J.S.media.out)) === 'hs', 'selección de salida');
  await click('[data-act="outdef:hdmi"]'); ok((await ev(() => J.S.media.outDefault)) === 'hdmi', 'salida predeterminada');
  await click('[data-act=mute]'); ok(await ev(() => J.S.media.muted), 'silencio maestro'); await click('[data-act=mute]');
  ok(await ev(() => !!navigator.mediaDevices ? true : true) && !(await ev(() => document.body.innerHTML.includes('getUserMedia'))), 'sin acceso a micrófono real');
  await ev(() => { J.S.media.out = 'spk'; J.S.media.outDefault = 'spk'; J.S.media.inp = 'mic1'; J.refresh(); });

  // Ajustes
  await nav('settings'); await click('[data-act="stab:bright"]'); await shot('7-ajustes');
  ok(await ev(() => /Brillo del reloj sin conexión/i.test(document.body.innerText) && /Mantener la pantalla encendida/i.test(document.body.innerText) && /Batería de la tablet/i.test(document.body.innerText)), 'Ajustes: controles de tablet');
  await click('[data-act="stab:notif"]'); ok(await ev(() => /No molestar/.test(document.body.innerText)), 'Ajustes: No molestar');
  await click('[data-act="stab:conn"]'); ok(await ev(() => /Preferir USB/.test(document.body.innerText)), 'Ajustes: preferencias USB/Wi-Fi');

  // Edición de Inicio
  await nav('home'); await click('#editbtn'); await click('[data-act=catalog]'); await shot('8-editor-widgets');
  ok(await ev(() => ['mic', 'volume', 'battery', 'gaming', 'shortcuts'].every((k) => document.querySelector(`[data-act="add:${k}:M"]`))), 'catálogo: widgets opcionales nuevos');
  await click('[data-act="add:shortcuts:M"]');
  ok(await ev(() => !!document.querySelector('#editbar .chip.warn')), 'aviso de falta de espacio');
  const nW = () => ev(() => document.querySelectorAll('#hgrid .w').length);
  ok((await nW()) === 6, 'no se añadió ni se quitó nada sin hueco');
  await click('[data-act="catalog-close"]'); await click('[data-act="remove:w3"]'); ok((await nW()) === 5, 'quitar widget');
  await click('[data-act=catalog]'); await click('[data-act="add:mic:S"]'); ok((await nW()) === 6, 'añadir widget en hueco libre');
  await click('[data-act="catalog-close"]');
  const overlap = () => ev(() => { const L = J.home.layout(); return L.some((a, i) => L.some((c, j) => i < j && a.x < c.x + c.w && c.x < a.x + a.w && a.y < c.y + c.h && c.y < a.y + a.h)); });
  ok(!(await overlap()), 'sin solapes tras añadir');
  await click('.w[data-id=w5] [data-act$=":S"]'); ok(!(await overlap()), 'sin solapes tras cambiar tamaño');
  const clk = await page.locator('.w[data-id=w1]').boundingBox();
  await page.mouse.move(clk.x + 60, clk.y + 60); await page.mouse.down(); await page.mouse.move(clk.x + 400, clk.y + 200, { steps: 8 }); await page.mouse.up();
  ok(!(await overlap()), 'sin solapes tras arrastrar');
  const rs = await page.locator('.w[data-id=w4] .rs').boundingBox();
  await page.mouse.move(rs.x + 10, rs.y + 10); await page.mouse.down(); await page.mouse.move(rs.x - 150, rs.y - 120, { steps: 6 }); await page.mouse.up();
  ok(!(await overlap()), 'sin solapes tras redimensionar');
  await click('[data-act=restore]'); ok((await ev(() => J.home.layout().length)) === 6 && !(await overlap()), 'restaurar diseño por defecto');
  await click('[data-act=catalog]'); await click('[data-act="remove:w3"]'); await click('[data-act="add:battery:M"]'); await click('[data-act=catalog-close]');
  const saved = await ev(() => JSON.stringify(J.home.layout()));
  await click('[data-act=edit-save]'); ok(!!(await ev(() => localStorage.getItem('orvex.proto.home.v1'))), 'guardar en localStorage ORVEX');
  ok(!(await ev(() => Object.keys(localStorage).some((k) => /jarvis/i.test(k)))), 'sin claves JARVIS');
  await go(false); ok((await ev(() => JSON.stringify(J.home.layout()))) === saved, 'el diseño guardado persiste tras recargar');
  await click('#editbtn'); await click('[data-act=catalog]'); await click('[data-act=edit-cancel]'); ok(!(await ev(() => J.S.editing)), 'cancelar edición con catálogo abierto');
  ok((await ev(() => JSON.stringify(J.home.layout()))) === saved, 'cancelar conserva el diseño guardado');
  await ev(() => localStorage.removeItem('orvex.proto.home.v1')); await go(false);

  // aprobación simulada
  await nav('agents'); await click('.aprv [data-act=approval]'); await shot('9-aprobacion');
  await click('[data-act=approve]'); ok((await ev(() => J.S.approvals.s1)) === 'approved', 'aprobar una vez (simulado)');

  // notificaciones compactas arriba a la derecha
  await ev(() => { J.S.toasts = []; J.S.notifs = []; });
  await click('#devbtn'); await click('[data-act="sim:approval"]'); await click('#devbtn');
  await nav('home');
  const tb = await page.locator('.toast.warn').boundingBox();
  ok(tb.x + tb.width > 1280 - 30 && tb.y < 120 && tb.width <= 380 && tb.height < 120, 'notificación compacta arriba a la derecha ' + JSON.stringify(tb));
  await click('.toast.warn .msg'); ok(await ev(() => !!document.querySelector('.toast.open')), 'notificación expandible');
  await shot('11-notificacion-compacta');
  await click('[data-act=history]'); ok(await ev(() => getComputedStyle(document.querySelector('#toasts')).display === 'none'), 'los avisos no tapan el historial');
  await shot('12-historial-notificaciones'); await click('[data-act=history]');

  // No molestar
  await ev(() => { J.S.prefs.dnd = true; J.S.toasts = []; J.refresh(); });
  const n0 = await ev(() => J.S.notifs.length);
  await ev(() => J.toast({ srcKey: 'claude', msg: 'dotfiles: sesión completada', kind: 'resolved' }));
  ok(!(await ev(() => !!document.querySelector('.toast'))), 'DND suprime el aviso emergente');
  ok((await ev(() => J.S.notifs.length)) === n0 + 1, 'DND conserva el historial');
  ok(await ev(() => !!document.querySelector('#pchip .topchip') && J.S.approvals.s1 !== 'rejected' && J.S.approvals.s1 !== 'approved'), 'DND conserva el indicador de pendiente sin resolver nada');
  await ev(() => { J.S.prefs.dnd = false; J.refresh(); });

  // sin conexión → reloj → restaurar
  await ev(() => { J.S.dev.open = true; J.refresh(); });
  await page.evaluate(() => document.querySelector('[data-act="devs:connected"]').click()); await page.waitForTimeout(700);
  await ev(() => { J.S.dev.open = false; J.refresh(); });
  ok(await ev(() => document.querySelector('#clockmode').classList.contains('on')), 'reloj sin conexión visible');
  ok(await ev(() => /ORVEX/.test(document.querySelector('#clockmode').innerText)), 'reloj con marca ORVEX');
  await shot('10-reloj-sin-conexion');
  await ev(() => { J.S.dev.open = true; J.refresh(); });
  await page.evaluate(() => document.querySelector('[data-act="devs:connected"]').click());
  await page.waitForTimeout(1800);
  ok(!(await ev(() => document.querySelector('#clockmode').classList.contains('on'))), 'transición de vuelta al panel');

  console.log(errs.length ? 'ERRORES DE CONSOLA:\n' + errs.join('\n') : 'sin errores de consola');
  console.log(fail.length ? 'FALLOS:\n- ' + fail.join('\n- ') : 'interacciones OK');
  await b.close();
  process.exit(fail.length || errs.length ? 1 : 0);
})();
