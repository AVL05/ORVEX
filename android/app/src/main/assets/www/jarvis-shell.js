// ORVEX shell around the dashboard: header (wordmark, section, connection, notifications) and the minimal clock shown while the PC is
// unreachable. Notifications are the real session events this panel already observes (sessionLog: Claude Code / Codex), kept on this
// device only. No Android notification access is used and nothing from other apps is shown.
import { h, icon, D, sessionLog, store, setText, chime, haptic, LOCALE } from './main.js';

const KEY = 'orvex.notify.v1';
const TXT = {
  en: { hist: 'Notifications', clear: 'Clear', dnd: 'Do not disturb', sound: 'Sounds', none: 'No notifications', dismiss: 'Dismiss', close: 'Close', off: 'Offline', retry: 'No connection to the PC. Retrying…',
    ev: { waiting: 'needs you on the PC', completed: 'completed a turn', aborted: 'was interrupted', approval: 'needs your approval', 'sent-allow': 'approval sent to the product (not confirmed by it)', 'sent-deny': 'rejection sent to the product (not confirmed by it)', unconfirmed: 'decision not confirmed', expired: 'request expired', cancelled: 'request cancelled', delegated: 'left to the product on the PC', hot: 'is running hot' }, claude: 'Claude Code', codex: 'Codex', bell: 'Notifications', online: 'Online', noPc: 'No PC' },
  es: { hist: 'Notificaciones', clear: 'Limpiar', dnd: 'No molestar', sound: 'Sonidos', none: 'Sin notificaciones', dismiss: 'Descartar', close: 'Cerrar', off: 'Sin conexión', retry: 'Sin conexión con el PC. Reintentando…',
    ev: { waiting: 'te necesita en el PC', completed: 'completó un turno', aborted: 'fue interrumpida', approval: 'necesita tu aprobación', 'sent-allow': 'aprobación enviada al producto (sin confirmar por él)', 'sent-deny': 'rechazo enviado al producto (sin confirmar por él)', unconfirmed: 'decisión sin confirmar', expired: 'la solicitud caducó', cancelled: 'solicitud cancelada', delegated: 'se deja al producto en el PC', hot: 'se está calentando mucho' }, claude: 'Claude Code', codex: 'Codex', bell: 'Notificaciones', online: 'En línea', noPc: 'Sin PC' },
};
let started = false;

const QUIET = new Set(['sent-allow', 'sent-deny', 'unconfirmed', 'expired', 'cancelled', 'delegated']);
// what is worth a sound: something waits for the owner (rising tone), or a turn or an alert that ended (two beeps)
const URGENT = new Set(['waiting', 'approval', 'hot']), DONE = new Set(['completed', 'aborted']);
export const HOT_GPU = 85, HOT_FOR = 15_000, HOT_AGAIN = 600_000;

export function startJarvisShell() {
  if (started) return; started = true;
  let es = /^es/i.test(LOCALE), T = es ? TXT.es : TXT.en;
  const st = store.get(KEY, null) || {};
  const state = { dnd: !!st.dnd, sound: st.sound !== false, items: Array.isArray(st.items) ? st.items.slice(-50) : [] };
  const save = () => store.set(KEY, { dnd: state.dnd, sound: state.sound, items: state.items.slice(-50) });
  let open = false, seen = sessionLog.length;

  const logo = h('img', 'jv-logo'); logo.src = 'brand/orvex-logo-horizontal-dark.png'; logo.alt = 'ORVEX'; logo.width = 92; logo.height = 28; // PNG: the WebView refuses SVG sub-resources
  const crumb = h('span', 'jv-crumb');
  const dnd = h('button', 'jv-dnd', icon('bell-off'), h('span', null, T.dnd)); dnd.type = 'button'; dnd.hidden = !state.dnd;
  const bell = h('button', 'jv-ib', icon('bell')); bell.type = 'button'; bell.setAttribute('aria-label', T.bell);
  const badge = h('span', 'jv-badge'); badge.hidden = true; bell.append(badge);
  const top = h('header', null, logo, crumb, h('span', 'jv-sp'), dnd, h('span', 'jv-conn', h('i'), h('span', 'jv-on', T.online), h('span', 'jv-off', T.noPc)), bell);
  top.id = 'jv-top';
  const toasts = h('div'); toasts.id = 'jv-toasts'; toasts.setAttribute('aria-live', 'polite');
  const drawer = h('aside'); drawer.id = 'jv-drawer'; drawer.hidden = true; drawer.setAttribute('aria-label', T.hist);
  const clk = h('div', 'jv-clockmode'); clk.id = 'jv-clockmode'; clk.hidden = true; clk.setAttribute('aria-live', 'polite');
  const cImg = h('img'); cImg.src = 'brand/orvex-logo-stacked-dark.png'; cImg.alt = 'ORVEX'; const cT = h('b'), cM = h('span');
  clk.append(cImg, cT, cM);
  document.body.append(top, toasts, drawer, clk);

  const nm = (e) => e.name || (e.tool === 'codex' ? T.codex : T.claude);
  const paintBadge = () => { const n = state.items.filter((i) => !i.read).length; badge.hidden = !n; setText(badge, String(n)); };
  const paintDrawer = () => {
    drawer.hidden = !open; bell.classList.toggle('on', open); if (!open) return;
    const sw = h('button', 'jv-switch' + (state.dnd ? ' on' : ''), h('span', null, T.dnd), h('i')); sw.type = 'button'; sw.setAttribute('role', 'switch'); sw.setAttribute('aria-checked', String(state.dnd));
    sw.onclick = () => { state.dnd = !state.dnd; if (state.dnd) toasts.replaceChildren(); dnd.hidden = !state.dnd; save(); paintDrawer(); };
    const sn = h('button', 'jv-switch' + (state.sound ? ' on' : ''), h('span', null, T.sound), h('i')); sn.type = 'button'; sn.setAttribute('role', 'switch'); sn.setAttribute('aria-checked', String(state.sound));
    sn.onclick = () => { state.sound = !state.sound; save(); paintDrawer(); if (state.sound) chime(70, false); };
    const x = h('button', 'jv-ib', icon('x')); x.type = 'button'; x.setAttribute('aria-label', T.close); x.onclick = () => { open = false; paintDrawer(); };
    const clr = h('button', 'hm-tb ghost', h('span', null, T.clear)); clr.type = 'button'; clr.onclick = () => { state.items = []; save(); paintBadge(); paintDrawer(); };
    const rows = state.items.length ? state.items.slice().reverse().map((i) => {
      const d = h('button', 'jv-ib', icon('x')); d.type = 'button'; d.setAttribute('aria-label', T.dismiss);
      d.onclick = () => { state.items = state.items.filter((o) => o.id !== i.id); save(); paintBadge(); paintDrawer(); };
      return h('div', 'jv-ni', h('div', null, h('b', 'nw', i.name), h('small', null, T.ev[i.kind] + ' · ' + new Date(i.at).toLocaleTimeString(es ? 'es' : 'en', { hour: '2-digit', minute: '2-digit' }))), d);
    }) : [h('div', 'hm-none', T.none)];
    drawer.replaceChildren(h('div', 'jv-dh', h('b', null, T.hist), clr, x), h('div', 'jv-dl', ...rows), h('div', 'jv-dd', sn, sw));
    state.items.forEach((i) => { i.read = true; }); save(); paintBadge();
  };
  bell.onclick = () => { open = !open; paintDrawer(); };
  dnd.onclick = () => { state.dnd = false; dnd.hidden = true; save(); if (open) paintDrawer(); };

  const toast = (i) => {
    const x = h('button', 'jv-ib', icon('x')); x.type = 'button'; x.setAttribute('aria-label', T.dismiss);
    const el = h('div', 'jv-toast' + (URGENT.has(i.kind) ? ' warn' : ''), h('div', null, h('b', null, i.tool === 'gpu' ? 'ORVEX' : i.tool === 'codex' ? T.codex : T.claude), h('span', null, i.name + ' ' + T.ev[i.kind])), x);
    el.setAttribute('role', 'status'); x.onclick = () => el.remove(); toasts.append(el); while (toasts.children.length > 3) toasts.firstChild.remove();
    setTimeout(() => el.remove(), 5200);
  };

  let lastCrumb = '', offSince = 0, hotSince = 0, hotLast = -HOT_AGAIN;
  setInterval(() => {
    if (/^es/i.test(LOCALE) !== es) { // the language arrives with the configuration, after the shell starts
      es = !es; T = es ? TXT.es : TXT.en; setText(dnd.lastChild, T.dnd); setText(top.querySelector('.jv-on'), T.online); setText(top.querySelector('.jv-off'), T.noPc); bell.setAttribute('aria-label', T.bell); drawer.setAttribute('aria-label', T.hist); if (open) paintDrawer();
    }
    // new real session events since the last look
    if (sessionLog.length < seen) seen = 0;
    const fresh = sessionLog.slice(seen).filter((e) => T.ev[e.kind]).map((e) => ({ id: e.at + e.kind + e.id, at: e.at, tool: e.tool, kind: e.kind, name: nm(e), read: open }));
    // a GPU that stays very hot is worth saying once, not once a second
    const temp = D.state?.pc?.gpu?.temp, now = Date.now();
    hotSince = temp >= HOT_GPU ? hotSince || now : 0;
    if (hotSince && now - hotSince >= HOT_FOR && now - hotLast >= HOT_AGAIN) { hotLast = now; fresh.push({ id: 'hot' + now, at: now, tool: 'gpu', kind: 'hot', name: 'GPU ' + Math.round(temp) + ' °C', read: open }); }
    for (const i of fresh) { state.items.push(i); if (!state.dnd && !QUIET.has(i.kind)) toast(i); } // how a request ended is history, not a pop-up
    if (!state.dnd && state.sound) {
      const urgent = fresh.some((i) => URGENT.has(i.kind));
      if (urgent || fresh.some((i) => DONE.has(i.kind))) { chime(urgent ? 80 : 55, urgent); haptic(); }
    }
    if (fresh.length || sessionLog.length !== seen) { seen = sessionLog.length; state.items = state.items.slice(-50); save(); paintBadge(); if (open) paintDrawer(); }
    const c = document.querySelector('#dots .dot.on .dot-nm')?.textContent || ''; if (c !== lastCrumb) { lastCrumb = c; setText(crumb, c); }
    // minimal clock while the PC is unreachable (after a short grace period, so a blip does not flash it)
    const off = document.body.classList.contains('offline');
    if (off) { if (!offSince) offSince = Date.now(); } else offSince = 0;
    const show = off && Date.now() - offSince > 8000; clk.hidden = !show;
    if (show) { const n = new Date(); setText(cT, n.toLocaleTimeString(es ? 'es' : 'en', { hour: '2-digit', minute: '2-digit' })); setText(cM, T.retry); }
  }, 1000);
}
