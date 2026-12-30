// ORVEX Home: a customizable grid of widgets that read the same real, read-only frames as the other sections (state, work) and
// poll the media / audio / OBS / quick / gaming routes only while a widget that needs them is on screen. Nothing here is simulated:
// a widget whose data does not exist shows an empty state. Layout is saved on this device only (localStorage), never synchronized.
import { h, icon, D, agentClock, sessionLog, api, setText, pilotPost, bridge, store, transport, sessName, goPage, fmtHM } from '../main.js';
import { W } from '../registry.js';
import { buildTimer, buildCalendar } from './jarvis-daily.js';

export const HOME_KEY = 'orvex.home.v1';
export const COLS = 12, ROWS = 6, GAP = 8;

const L = {
  en: { edit: 'Edit Home', add: 'Add widget', reset: 'Restore default', cancel: 'Cancel', save: 'Save', remove: 'Remove', resize: 'Resize', catalog: 'Widget catalog', close: 'Close',
    apPending: (n) => n + (n === 1 ? ' approval waiting' : ' approvals waiting'), noRoom: 'No free space for that widget', hint: 'Drag to move, corner to resize', online: 'Online', offline: 'Waiting for the PC', link: 'Local link, not the Internet', usb: 'USB', wifi: 'Wi-Fi',
    agents: 'Agents', claude: 'Claude Code', codex: 'Codex', none: 'No sessions', idle: 'idle', working: 'working', waiting: 'need you', more: (n) => `+${n} more in Agents`,
    local: 'Approvals are made on the PC only', media: 'Now playing', nothing: 'Nothing is playing', nothingD: 'Start music on the PC.', playing: 'Playing', paused: 'Paused',
    volume: 'Volume', mute: 'Mute', unmute: 'Unmute', play: 'Play', pause: 'Pause', prev: 'Previous', next: 'Next', quick: 'Quick actions',
    quickEmpty: 'No quick actions are enabled on the PC.', opening: 'Opening', running: 'is already open', tooFast: 'Wait a moment', unavailable: 'Not available', failed: 'Could not open',
    obs: 'OBS', obsOff: 'OBS not connected', scene: 'Scene', net: 'Network', down: 'Down', up: 'Up', battery: 'Tablet battery', charging: 'charging', gaming: 'Gaming',
    noGame: 'No game running', noFrames: 'No frame data', fps: 'FPS', low: '1% low', ms: 'ms', avg: 'avg', ev: { started: 'appeared', busy: 'started working', waiting: 'needs you', idle: 'went idle', completed: 'completed a turn', aborted: 'was interrupted', ended: 'ended', approval: 'needs your approval', 'sent-allow': 'approval sent', 'sent-deny': 'rejection sent', unconfirmed: 'decision not confirmed', expired: 'request expired', cancelled: 'request cancelled', delegated: 'left to the PC' }, recent: 'Recent activity', noRecent: 'Nothing new since this tablet connected.',
    hardware: 'Hardware', unavail: 'Not available', placed: 'Layout saved', invalid: 'That position is not valid' },
  es: { edit: 'Editar Inicio', add: 'Añadir widget', reset: 'Restaurar', cancel: 'Cancelar', save: 'Guardar', remove: 'Quitar', resize: 'Redimensionar', catalog: 'Catálogo de widgets', close: 'Cerrar',
    apPending: (n) => n + (n === 1 ? ' aprobación pendiente' : ' aprobaciones pendientes'), noRoom: 'No hay hueco para ese widget', hint: 'Arrastra para mover, la esquina para redimensionar', online: 'En línea', offline: 'Esperando al PC', link: 'Enlace local, no Internet', usb: 'USB', wifi: 'Wi-Fi',
    agents: 'Agentes', claude: 'Claude Code', codex: 'Codex', none: 'Sin sesiones', idle: 'inactiva', working: 'trabajando', waiting: 'te necesita', more: (n) => `+${n} más en Agentes`,
    local: 'Las aprobaciones se hacen solo en el PC', media: 'Reproduciendo', nothing: 'No se reproduce nada', nothingD: 'Inicia música en el PC.', playing: 'Reproduciendo', paused: 'En pausa',
    volume: 'Volumen', mute: 'Silenciar', unmute: 'Activar sonido', play: 'Reproducir', pause: 'Pausar', prev: 'Anterior', next: 'Siguiente', quick: 'Acciones rápidas',
    quickEmpty: 'No hay acciones rápidas activadas en el PC.', opening: 'Abriendo', running: 'ya está abierta', tooFast: 'Espera un momento', unavailable: 'No disponible', failed: 'No se pudo abrir',
    obs: 'OBS', obsOff: 'OBS sin conexión', scene: 'Escena', net: 'Red', down: 'Bajada', up: 'Subida', battery: 'Batería de la tablet', charging: 'cargando', gaming: 'Gaming',
    noGame: 'Ningún juego en ejecución', noFrames: 'Sin datos de frames', fps: 'FPS', low: '1 % bajo', ms: 'ms', avg: 'medios', ev: { started: 'apareció', busy: 'empezó a trabajar', waiting: 'te necesita', idle: 'pasó a inactiva', completed: 'completó un turno', aborted: 'fue interrumpida', ended: 'terminó', approval: 'necesita tu aprobación', 'sent-allow': 'aprobación enviada', 'sent-deny': 'rechazo enviado', unconfirmed: 'decisión sin confirmar', expired: 'la solicitud caducó', cancelled: 'solicitud cancelada', delegated: 'se deja al PC' }, recent: 'Actividad reciente', noRecent: 'Sin novedades desde que se conectó la tablet.',
    hardware: 'Hardware', unavail: 'No disponible', placed: 'Diseño guardado', invalid: 'Esa posición no es válida' },
};

// ---------------------------------------------------------------------------------------------------------------------
// Catalog. sizes: [w, h] presets; min/max bound the resize. needs: the routes a widget reads (polled only while it is present).
export const DEFS = {
  clock: { icon: 'clock', es: 'Reloj y fecha', en: 'Clock and date', sizes: [[2, 2], [3, 2], [4, 3]], min: [2, 1], max: [6, 4] },
  conn: { icon: 'wifi', es: 'Conexión', en: 'Connection', sizes: [[2, 1], [3, 2]], min: [2, 1], max: [4, 2] },
  net: { icon: 'activity', es: 'Red', en: 'Network', sizes: [[3, 2], [4, 2]], min: [2, 1], max: [6, 3] },
  hardware: { icon: 'cpu', es: 'Hardware', en: 'Hardware', sizes: [[4, 3], [4, 2], [6, 3]], min: [3, 2], max: [6, 6] },
  cpu: { icon: 'cpu', es: 'CPU', en: 'CPU', sizes: [[2, 2], [3, 2]], min: [2, 1], max: [4, 3] },
  gpu: { icon: 'gauge', es: 'GPU', en: 'GPU', sizes: [[2, 2], [3, 2]], min: [2, 1], max: [4, 3] },
  ram: { icon: 'hard-drive', es: 'RAM', en: 'RAM', sizes: [[2, 2], [3, 2]], min: [2, 1], max: [4, 3] },
  agents: { icon: 'bot', es: 'Agentes', en: 'Agents', sizes: [[4, 2], [5, 4], [5, 6]], min: [3, 2], max: [8, 6] },
  media: { icon: 'music', es: 'Multimedia', en: 'Media', sizes: [[4, 3], [6, 3], [4, 2]], min: [3, 2], max: [8, 4], needs: ['m', 'a'] },
  volume: { icon: 'volume-2', es: 'Volumen del sistema', en: 'System volume', sizes: [[3, 1], [4, 2]], min: [2, 1], max: [6, 2], needs: ['a'] },
  quick: { icon: 'rocket', es: 'Accesos rápidos', en: 'Quick actions', sizes: [[4, 2], [6, 3]], min: [3, 2], max: [8, 4], needs: ['q', 'o', 'a'] },
  obs: { icon: 'video', es: 'Estado de OBS', en: 'OBS status', sizes: [[3, 2], [4, 2]], min: [2, 1], max: [6, 3], needs: ['o'] },
  battery: { icon: 'battery', es: 'Batería de la tablet', en: 'Tablet battery', sizes: [[2, 1], [2, 2]], min: [2, 1], max: [3, 2] },
  gaming: { icon: 'gamepad-2', es: 'Resumen de gaming', en: 'Gaming summary', sizes: [[4, 2], [4, 3]], min: [3, 2], max: [6, 4], needs: ['g'] },
  timer: { icon: 'timer', es: 'Temporizador', en: 'Timer', sizes: [[3, 2], [4, 2]], min: [3, 2], max: [6, 3] },
  calendar: { icon: 'calendar', es: 'Calendario', en: 'Calendar', sizes: [[3, 4], [4, 4]], min: [3, 3], max: [5, 6] },
};
export const DEFAULT_LAYOUT = [
  { id: 'w1', type: 'clock', x: 0, y: 0, w: 3, h: 2 },
  { id: 'w2', type: 'conn', x: 0, y: 2, w: 3, h: 2 },
  { id: 'w3', type: 'net', x: 0, y: 4, w: 3, h: 2 },
  { id: 'w4', type: 'agents', x: 3, y: 0, w: 5, h: 6 },
  { id: 'w5', type: 'media', x: 8, y: 0, w: 4, h: 3 },
  { id: 'w6', type: 'hardware', x: 8, y: 3, w: 4, h: 3 },
];

// ---- pure layout helpers (also used by the tests through window.__orvexHome) ----
const hit = (a, b) => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;
const inside = (r) => r.x >= 0 && r.y >= 0 && r.x + r.w <= COLS && r.y + r.h <= ROWS;
export const fits = (items, r, ignore) => inside(r) && !items.some((o) => o.id !== ignore && hit(o, r));
export const firstFit = (items, w, h) => { for (let y = 0; y + h <= ROWS; y++) for (let x = 0; x + w <= COLS; x++) if (fits(items, { x, y, w, h })) return { x, y }; return null; };
/** A saved layout is trusted for nothing: unknown types, bad numbers, sizes outside the widget's limits, overlaps and duplicates are repaired or dropped. */
export function sanitize(v) {
  if (!Array.isArray(v)) return null;
  const out = [], ids = new Set();
  for (const it of v) {
    const d = it && DEFS[it.type]; if (!d) continue;
    const n = (k) => Number.isInteger(it[k]) ? it[k] : NaN;
    const w = Math.min(d.max[0], Math.max(d.min[0], n('w') || d.sizes[0][0])), hh = Math.min(d.max[1], Math.max(d.min[1], n('h') || d.sizes[0][1]));
    let r = { x: n('x'), y: n('y'), w, h: hh };
    if (!(r.x >= 0 && r.y >= 0) || !fits(out, r)) { const p = firstFit(out, w, hh); if (!p) continue; r = { ...p, w, h: hh }; }
    let id = typeof it.id === 'string' && /^[\w-]{1,24}$/.test(it.id) ? it.id : 'w' + out.length; while (ids.has(id)) id += 'x';
    ids.add(id); out.push({ id, type: it.type, ...r });
  }
  return out;
}
export const loadLayout = () => { const s = sanitize(store.get(HOME_KEY, null)); return s ? s : JSON.parse(JSON.stringify(DEFAULT_LAYOUT)); };

const pct = (v) => (v == null ? '—' : Math.round(v) + ' %');
const lvl = (p) => (p >= 90 ? 'hot' : p >= 70 ? 'warm' : 'ok');
const rate = (bps, es) => {
  if (bps == null) return '—';
  const u = ['B/s', 'KB/s', 'MB/s', 'GB/s']; let i = 0, v = bps; while (v >= 1000 && i < 3) { v /= 1000; i++; }
  return v.toLocaleString('en', { maximumFractionDigits: v < 10 && i ? 1 : 0 }) + ' ' + u[i];
};

W['jv-home'] = {
  needs: ['state', 'work', 'tick'],
  create(box) {
    const es = /^es/i.test(document.documentElement.lang || navigator.language || '');
    const T = es ? L.es : L.en;
    box.classList.add('jv-home');
    let layout = loadLayout(), saved = null, editing = false, catalogOpen = false, flashT = 0;
    const data = { m: null, a: null, o: null, q: null, g: null };
    const last = { m: 0, a: 0, o: 0, q: 0, g: 0 }, busy = { m: false, a: false, o: false, q: false, g: false };
    const send = (route, body) => pilotPost(route, body);

    // ---- toolbar, grid and catalog ----
    const bar = h('div', 'hm-bar2');
    const grid = h('div', 'hm-grid'); grid.setAttribute('role', 'group'); grid.setAttribute('aria-label', es ? 'Widgets de Inicio' : 'Home widgets');
    const cat = h('aside', 'hm-cat'); cat.hidden = true; cat.setAttribute('aria-label', T.catalog);
    const note = h('span', 'hm-note'); note.setAttribute('role', 'status');
    box.append(bar, grid, cat);
    const flash = (t) => { setText(note, t); clearTimeout(flashT); flashT = setTimeout(() => setText(note, ''), 2600); };
    const btn = (ic, label, cls, fn) => { const b = h('button', 'hm-tb ' + (cls || ''), icon(ic), h('span', null, label)); b.type = 'button'; b.onclick = fn; return b; };
    const paintBar = () => {
      bar.replaceChildren(h('span', 'hm-hint', editing ? T.hint : ''), note, ...(editing
        ? [btn('plus', T.add, '', () => { catalogOpen = !catalogOpen; paintCat(); }), btn('rotate-ccw', T.reset, '', () => { layout = JSON.parse(JSON.stringify(DEFAULT_LAYOUT)); build(); }),
          btn('x', T.cancel, '', () => { layout = saved; editing = false; catalogOpen = false; box.classList.remove('editing'); build(); paintBar(); paintCat(); }),
          btn('check', T.save, 'primary', () => { store.set(HOME_KEY, layout); editing = false; catalogOpen = false; box.classList.remove('editing'); build(); paintBar(); paintCat(); flash(T.placed); })]
        : [btn('pencil', T.edit, '', () => { saved = JSON.parse(JSON.stringify(layout)); editing = true; box.classList.add('editing'); build(); paintBar(); })]));
    };
    const paintCat = () => {
      cat.hidden = !(editing && catalogOpen);
      if (cat.hidden) return;
      cat.replaceChildren(h('div', 'hm-cat-h', h('b', null, T.catalog), Object.assign(btn('x', T.close, 'ghost', () => { catalogOpen = false; paintCat(); }))),
        ...Object.entries(DEFS).map(([type, d]) => {
          const b = h('button', 'hm-cat-i', icon(d.icon), h('span', null, es ? d.es : d.en), h('small', null, d.sizes[0].join(' × '))); b.type = 'button';
          b.onclick = () => {
            for (const [w, hh] of d.sizes) { const p = firstFit(layout, w, hh); if (p) { layout.push({ id: 'w' + Date.now().toString(36) + layout.length, type, x: p.x, y: p.y, w, h: hh }); build(); return; } }
            flash(T.noRoom);
          };
          return b;
        }));
    };

    // ---- data: each source is asked at its own pace, never twice at once, and only when a widget in the layout needs it ----
    const needed = (k) => layout.some((it) => (DEFS[it.type].needs || []).includes(k));
    const poll = (k, force) => {
      if (!needed(k)) return;
      const every = { m: 1500, a: 3000, o: data.o?.state === 'connected' ? 3000 : 10000, q: data.q?.enabled ? 8000 : 10000, g: 4000 }[k];
      const path = { m: '/media', a: '/audio', o: '/obs', q: '/quick', g: '/gaming' }[k];
      if (busy[k] || (!force && Date.now() - last[k] < every - 100)) return;
      busy[k] = true; last[k] = Date.now();
      api(path, 'GET', 2500).then((d) => { data[k] = d; if (k === 'g') { D.gaming = d; D.gamingAt = Date.now(); } },
        () => { data[k] = k === 'o' ? { state: 'unreachable' } : null; if (k === 'g') D.gaming = null; })
        .finally(() => { busy[k] = false; paint(); });
    };

    // ---- widgets: build(body, w, h) returns a paint() that updates text in place ----
    const stat = (label, big, sub, bar) => { const v = h('b', 'hm-big'), s = h('span', 'hm-sub'), i = h('i'); const el = h('div', 'hm-stat', h('small', null, label), v, s, h('div', 'hm-meter', i)); el.querySelector('.hm-meter').hidden = !bar; return { el, set(t, st, p) { setText(v, t); setText(s, st || ''); if (bar) { i.style.width = Math.max(2, Math.min(100, p || 0)) + '%'; i.parentElement.dataset.l = lvl(p || 0); } } }; };
    const BUILD = {
      timer: (body) => buildTimer(body),
      calendar: (body) => buildCalendar(body),
      clock(body, w) {
        const t = h('b', 'hm-time'), d = h('span', 'hm-date'); t.style.fontSize = (w >= 4 ? 84 : w >= 3 ? 56 : 40) + 'px';
        body.append(h('div', 'hm-clockw', t, d));
        return () => { const n = new Date(agentClock()); setText(t, fmtHM(n)); setText(d, n.toLocaleDateString(es ? 'es' : 'en', { weekday: 'long', day: 'numeric', month: 'long' })); };
      },
      conn(body) {
        const dot = h('i', 'hm-dot'), t = h('b'), s = h('small');
        body.append(h('div', 'hm-connw', h('div', 'hm-row', dot, t), s));
        return () => { const ok = !!D.state?.pc; dot.className = 'hm-dot ' + (ok ? 'ok' : 'off'); const via = ok ? transport() : ''; const name = via === 'wifi' ? T.wifi : via === 'usb' ? T.usb : ''; setText(t, ok ? T.online + (name ? ' · ' + name : '') : T.offline); setText(s, via === 'wifi' ? T.link.replace('Enlace local', 'Enlace local (Wi-Fi)').replace('Local link', 'Local link (Wi-Fi)') : via === 'usb' ? T.link.replace('Enlace local', 'Enlace local (USB)').replace('Local link', 'Local link (USB)') : T.link); };
      },
      net(body) {
        const dn = h('b'), up = h('b'), ping = h('small');
        body.append(h('div', 'hm-netw', h('small', 'hm-lbl', T.net), h('div', 'hm-row', icon('arrow-down'), h('span', null, T.down), dn), h('div', 'hm-row', icon('arrow-up'), h('span', null, T.up), up), ping));
        return () => { const p = D.state?.pc; setText(dn, rate(p?.netDownBps, es)); setText(up, rate(p?.netUpBps, es)); const ms = D.state?.ping?.ms; setText(ping, ms != null ? `PING ${Math.round(ms)} ms` : ''); };
      },
      hardware(body, w, hh) {
        const rows = ['cpu', 'gpu', 'ram', 'vram'].map((k) => { const v = h('b'), i = h('i'); return { k, v, i, el: h('div', 'hm-hw', h('span', 'hm-hwl', k.toUpperCase()), h('div', 'hm-meter', i), v) }; });
        body.append(h('div', 'hm-hwbox', h('small', 'hm-lbl', T.hardware), ...rows.slice(0, hh >= 3 ? 4 : 3).map((r) => r.el)));
        return () => {
          const p = D.state?.pc, g = p?.gpu; if (!p) return;
          const val = { cpu: [p.cpu, pct(p.cpu) + (p.cpuTemp != null ? ' · ' + Math.round(p.cpuTemp) + '°' : '')], gpu: [g?.util, pct(g?.util) + (g?.temp != null ? ' · ' + Math.round(g.temp) + '°' : '')],
            ram: [p.ramTotalGb ? p.ramUsedGb / p.ramTotalGb * 100 : null, p.ramTotalGb ? `${p.ramUsedGb.toFixed(1)} / ${Math.round(p.ramTotalGb)} GB` : '—'],
            vram: [g?.vramTotal ? g.vramUsed / g.vramTotal * 100 : null, g?.vramTotal ? `${g.vramUsed.toFixed(1)} / ${Math.round(g.vramTotal)} GB` : '—'] };
          for (const r of rows) { const [pp, tx] = val[r.k]; setText(r.v, tx); r.i.style.width = Math.max(2, Math.min(100, pp || 0)) + '%'; r.i.parentElement.dataset.l = lvl(pp || 0); }
        };
      },
      cpu(body) { const s = stat('CPU', '', '', true); body.append(s.el); return () => { const p = D.state?.pc; if (p) s.set(pct(p.cpu), p.cpuTemp != null ? Math.round(p.cpuTemp) + ' °C' : '', p.cpu); }; },
      gpu(body) { const s = stat('GPU', '', '', true); body.append(s.el); return () => { const g = D.state?.pc?.gpu; if (g) s.set(pct(g.util), [g.temp != null ? Math.round(g.temp) + ' °C' : '', g.power != null ? Math.round(g.power) + ' W' : ''].filter(Boolean).join(' · '), g.util); }; },
      ram(body) { const s = stat('RAM', '', '', true); body.append(s.el); return () => { const p = D.state?.pc; if (p?.ramTotalGb) { const q = p.ramUsedGb / p.ramTotalGb * 100; s.set(pct(q), `${p.ramUsedGb.toFixed(1)} / ${Math.round(p.ramTotalGb)} GB`, q); } }; },
      agents(body, w, hh) {
        const attn = h('div', 'hm-attn'); attn.hidden = true;
        const apb = h('button', 'hm-attn hm-apb'); apb.type = 'button'; apb.hidden = true; apb.onclick = () => goPage(2); // Agents, where the requests can be answered
        const list = h('div', 'hm-aglist'), more = h('small', 'hm-more'), recent = h('div', 'hm-recent');
        body.append(h('div', 'hm-agw', h('div', 'hm-wh', icon('bot'), h('b', null, T.agents)), attn, apb, list, more, hh >= 5 ? h('div', 'hm-sech', T.recent) : '', hh >= 5 ? recent : ''));
        const rows = Math.max(2, Math.floor((hh * 100 - 100 - (hh >= 5 ? 150 : 0)) / 52)); let sig = '', rsig = null; // null: the empty log still has to paint its own note
        return () => {
          const ss = (D.work?.sessions || []).filter((s) => s.tool === 'claude' || s.tool === 'codex').sort((a, b) => (b.status === 'waiting') - (a.status === 'waiting') || (b.status === 'busy') - (a.status === 'busy'));
          const np = D.work?.approvals?.pending?.length || 0; apb.hidden = !np; if (np) setText(apb, '⚑ ' + T.apPending(np));
          const nq = ss.filter((s) => s.status === 'waiting').length; attn.hidden = !nq; if (nq) setText(attn, '! ' + nq + ' ' + T.waiting + (D.work?.approvals ? '' : ' · ' + T.local));
          if (hh >= 5) {
            const lg = sessionLog.slice(-4).reverse(), rs = lg.map((e) => e.at + e.kind + e.id).join('|');
            if (rs !== rsig) { rsig = rs; recent.replaceChildren(...(lg.length ? lg.map((e) => h('div', 'hm-ev', h('span', 'hm-ev-t', fmtHM(new Date(e.at))), h('span', null, (e.name || (e.tool === 'codex' ? T.codex : T.claude)) + ' · ' + (T.ev[e.kind] || e.kind)))) : [h('div', 'hm-none', T.noRecent)])); }
          }
          const sg = body.clientHeight + ':' + body.clientWidth + ':' + attn.hidden + ':' + apb.hidden + ':' + rsig + ':' + ss.map((s) => s.id + s.status + s.project + s.slot + (s.title || '')).join('|') + (D.work ? 1 : 0);
          if (sg !== sig) {
            sig = sg;
            list.replaceChildren(...(ss.length ? ss.slice(0, rows).map((s) => h('div', 'hm-sess ' + (s.status === 'waiting' ? 'waiting' : s.status === 'busy' ? 'busy' : 'idle'), h('span', 'hm-tool ' + s.tool, s.tool === 'claude' ? 'CC' : 'CX'), h('b', 'nw', sessName(s) || (s.tool === 'codex' ? T.codex : T.claude), s.title ? h('i', 'hm-ttl', s.title) : null),
              h('span', 'hm-st', s.status === 'waiting' ? T.waiting : s.status === 'busy' ? T.working : T.idle))) : [h('div', 'hm-none', D.work ? T.none : (es ? 'Esperando datos del PC…' : 'Waiting for data from the PC…'))]));
            // whatever sits below can leave less room than the row estimate: drop whole rows, never cut one
            const count = () => setText(more, ss.length > list.children.length ? T.more(ss.length - list.children.length) : '');
            for (count(); list.children.length && list.scrollHeight > list.clientHeight + 1; count()) list.lastChild.remove();
          }
        };
      },
      media(body, w, hh) {
        let artId = 0;
        const art = h('img', 'hm-art'); art.alt = ''; art.hidden = true; const ph = h('div', 'hm-art ph', icon('music'));
        const title = h('b', 'hm-title nw'), artist = h('span', 'hm-artist nw'), st = h('small', 'hm-state');
        const mk = (ic, label, cls) => { const b = h('button', 'hm-btn ' + (cls || ''), icon(ic)); b.type = 'button'; b.setAttribute('aria-label', label); return b; };
        const bp = mk('skip-back', T.prev), bpl = mk('play', T.play, 'big'), bn = mk('skip-forward', T.next);
        const op = (a) => send('/media/control', { action: a }).then(() => poll('m', true));
        bp.onclick = () => op('previous'); bn.onclick = () => op('next'); bpl.onclick = () => op(data.m?.state === 'playing' ? 'pause' : 'play');
        const empty = h('div', 'hm-none', T.nothing + '. ' + T.nothingD), np = h('div', 'hm-np', art, ph, h('div', 'hm-info', title, artist, st, h('div', 'hm-ctl', bp, bpl, bn)));
        body.append(h('div', 'hm-mediaw', h('div', 'hm-wh', icon('music'), h('b', null, T.media)), empty, np));
        return () => {
          const m = data.m, has = !!m?.available; empty.hidden = has; np.hidden = !has; if (!has) return;
          setText(title, m.title || '—'); setText(artist, m.artist || ''); setText(st, m.state === 'playing' ? T.playing : T.paused);
          if (m.artId && m.artId !== artId) { artId = m.artId; art.src = `/agent/api/media/art?id=${m.artId}`; } if (!m.artId) { artId = 0; art.removeAttribute('src'); }
          art.hidden = !m.artId; ph.hidden = !!m.artId;
          const play = m.state === 'playing', en = !!m.controlsEnabled; if (bpl.firstChild.dataset.icon !== (play ? 'pause' : 'play')) bpl.replaceChildren(icon(play ? 'pause' : 'play'));
          bpl.setAttribute('aria-label', play ? T.pause : T.play); bpl.disabled = !en || !m.canPlayPause; bn.disabled = !en || !m.canNext; bp.disabled = !en || !m.canPrev;
        };
      },
      volume(body) {
        const mute = h('button', 'hm-btn sm', icon('volume-2')); mute.type = 'button';
        const r = h('input', 'hm-range'); r.type = 'range'; r.min = 0; r.max = 100; r.step = 1; r.setAttribute('aria-label', T.volume); const v = h('b', 'hm-pct');
        const none = h('div', 'hm-none', T.unavail), row = h('div', 'hm-volrow', mute, r, v);
        body.append(h('div', 'hm-volw', h('div', 'hm-wh', icon('volume-2'), h('b', null, T.volume)), none, row));
        let drag = 0, timer = 0, sentAt = 0, pend = null;
        const flush = () => { timer = 0; if (pend == null) return; const x = pend; pend = null; sentAt = Date.now(); send('/audio/master', { volume: x }); };
        r.addEventListener('input', () => { const x = +r.value; setText(v, x + '%'); drag = Date.now(); pend = x; if (!timer) timer = setTimeout(flush, Math.max(0, 120 - (Date.now() - sentAt))); });
        r.addEventListener('change', () => { clearTimeout(timer); flush(); setTimeout(() => { drag = 0; poll('a', true); }, 400); });
        mute.onclick = () => { const a = data.a; if (!a?.output) return; const to = !a.output.muted; a.output.muted = to; send('/audio/master', { muted: to }).then(() => poll('a', true)); };
        return () => {
          const a = data.a, ok = !!a?.available && !!a.output; none.hidden = ok; row.hidden = !ok; if (!ok) return;
          if (!drag || Date.now() - drag > 1500) { r.value = a.output.volume; setText(v, a.output.volume + '%'); drag = 0; }
          r.disabled = mute.disabled = !a.controlsEnabled; mute.setAttribute('aria-label', a.output.muted ? T.unmute : T.mute);
          const want = a.output.muted ? 'volume-x' : 'volume-2'; if (mute.firstChild.dataset.icon !== want) mute.replaceChildren(icon(want));
        };
      },
      obs(body) {
        const dot = h('i', 'hm-dot'), t = h('b'), s = h('small');
        body.append(h('div', 'hm-connw', h('div', 'hm-wh', icon('video'), h('b', null, T.obs)), h('div', 'hm-row', dot, t), s));
        return () => { const o = data.o, ok = o?.state === 'connected'; dot.className = 'hm-dot ' + (ok ? 'ok' : 'off'); setText(t, ok ? (o.streaming ? (es ? 'En directo' : 'LIVE') : o.recording ? 'REC' : (es ? 'Conectado' : 'Connected')) : T.obsOff); setText(s, ok && o.scene ? T.scene + ': ' + o.scene : ''); };
      },
      battery(body) {
        const t = h('b', 'hm-big'), s = h('small');
        body.append(h('div', 'hm-stat', h('small', null, T.battery), t, s));
        return () => { let b = null; try { b = bridge && JSON.parse(bridge.battery()); } catch (_) {} setText(t, b ? b.level + ' %' : '—'); setText(s, b ? (b.plugged ? T.charging : '') : T.unavail); };
      },
      gaming(body) {
        const name = h('b', 'nw'), fps = h('b', 'hm-big'), s = h('small');
        body.append(h('div', 'hm-gamew', h('div', 'hm-wh', icon('gamepad-2'), h('b', null, T.gaming)), name, h('div', 'hm-row', fps, h('span', 'hm-sub', T.fps)), s));
        return () => {
          const g = data.g, cap = g?.state === 'capturing' && g.fps != null;
          setText(name, g?.game || T.noGame); setText(fps, cap ? Math.round(g.fps) : '—');
          setText(s, cap ? `${T.avg} ${Math.round(g.fpsAvg)} · ${T.low} ${g.fps1Low != null ? Math.round(g.fps1Low) : '—'}${g.frameMs != null ? ' · ' + g.frameMs.toFixed(1) + ' ' + T.ms : ''}` : g?.game ? T.noFrames : '');
        };
      },
      quick(body) {
        const note = h('small', 'hm-qnote'), inner = h('div', 'hm-qin');
        body.append(h('div', 'hm-quickw', h('div', 'hm-wh', icon('rocket'), h('b', null, T.quick), note), inner));
        let qs = '';
        const launch = (item, el) => { el.classList.add('busy'); send('/quick/launch', { id: item.id }).then((st) => { el.classList.remove('busy'); setText(note, st === 200 ? T.opening + ' ' + item.name : st === 202 ? item.name + ' ' + T.running : st === 429 ? T.tooFast : st === 409 ? T.unavailable : T.failed); clearTimeout(note._t); note._t = setTimeout(() => setText(note, ''), 2500); }); };
        return () => {
          const q = data.q, hq = q?.home || {}, o = data.o, a = data.a;
          const items = q?.enabled ? (q.items || []).filter((i) => i.home).slice(0, 8) : [];
          const live = o?.state === 'connected' && o.controlsEnabled, scenes = hq.scenes && live ? (o.scenes || []) : [], mics = hq.mics && live ? (o.mics || []) : [];
          const master = hq.masterMute && a?.available && a.output && a.controlsEnabled ? a.output : null;
          const sig = JSON.stringify([items, scenes, o?.scene, mics, !!master, master?.muted, es]); if (sig === qs) return; qs = sig;
          const kids = [];
          for (const i of items) { const b = h('button', 'hm-app'); b.type = 'button'; b.disabled = !i.available; b.append(i.hasIcon ? Object.assign(h('img', 'hm-appicon'), { src: `/agent/api/quick/icon?id=${i.id}`, alt: '' }) : h('span', 'hm-appicon ph', (i.name || '?')[0].toUpperCase()), h('span', 'nw', i.name)); b.onclick = () => launch(i, b); kids.push(b); }
          for (const sc of scenes.slice(0, 8)) { const b = h('button', 'hm-chip' + (sc === o.scene ? ' cur' : ''), sc); b.type = 'button'; b.onclick = () => { o.scene = sc; qs = ''; paint(); send('/obs/scene', { scene: sc }).then(() => poll('o', true)); }; kids.push(b); }
          for (const m of mics) { const b = h('button', 'hm-chip mic' + (m.muted ? ' muted' : ''), icon(m.muted ? 'mic-off' : 'mic'), h('span', null, m.name)); b.type = 'button'; b.onclick = () => { m.muted = !m.muted; qs = ''; paint(); send('/obs/mic', { name: m.name, muted: !!m.muted }).then(() => poll('o', true)); }; kids.push(b); }
          if (master) { const b = h('button', 'hm-chip mic' + (master.muted ? ' muted' : ''), icon(master.muted ? 'volume-x' : 'volume-2'), h('span', null, es ? 'Volumen general' : 'Master volume')); b.type = 'button'; b.onclick = () => { master.muted = !master.muted; qs = ''; paint(); send('/audio/master', { muted: !!master.muted }).then(() => poll('a', true)); }; kids.push(b); }
          inner.replaceChildren(...(kids.length ? kids : [h('div', 'hm-none', T.quickEmpty)]));
        };
      },
    };

    // ---- grid rendering and editing ----
    let painters = [];
    const place = (el, it) => { el.style.gridColumn = `${it.x + 1} / span ${it.w}`; el.style.gridRow = `${it.y + 1} / span ${it.h}`; };
    function build() {
      painters = []; const els = [];
      for (const it of layout) {
        const d = DEFS[it.type], el = h('section', 'hm-w hm-w-' + it.type + (it.w <= 2 ? ' narrow' : '') + (it.h <= 1 ? ' short' : '')); el.dataset.id = it.id; el.dataset.type = it.type; place(el, it);
        const body = h('div', 'hm-body'); el.append(body); painters.push(BUILD[it.type](body, it.w, it.h));
        if (editing) {
          const rm = h('button', 'hm-rm', icon('x')); rm.type = 'button'; rm.setAttribute('aria-label', T.remove + ' ' + (es ? d.es : d.en));
          rm.onclick = (e) => { e.stopPropagation(); layout = layout.filter((o) => o.id !== it.id); build(); };
          const rz = h('div', 'hm-rz', icon('maximize-2')); rz.setAttribute('aria-label', T.resize);
          el.append(h('div', 'hm-name', icon('grip-vertical'), h('span', null, es ? d.es : d.en)), rm, rz);
          el.addEventListener('pointerdown', (e) => startDrag(e, it, el, !!e.target.closest('.hm-rz')));
        }
        els.push(el);
      }
      const ghost = h('div', 'hm-ghost'); ghost.hidden = true; ghost.id = 'hm-ghost';
      grid.replaceChildren(...els, ghost); paint(); if (cat.hidden === false || catalogOpen) paintCat();
    }
    const metrics = () => { const r = grid.getBoundingClientRect(); return { cw: (r.width - GAP * (COLS - 1)) / COLS, ch: (r.height - GAP * (ROWS - 1)) / ROWS }; };
    function startDrag(e, it, el, resize) {
      if (e.target.closest('.hm-rm') || (e.button != null && e.button > 0)) return;
      e.preventDefault(); el.setPointerCapture(e.pointerId); el.classList.add('drag');
      const m = metrics(), sx = e.clientX, sy = e.clientY, d = DEFS[it.type], ghost = grid.querySelector('.hm-ghost');
      let target = { x: it.x, y: it.y, w: it.w, h: it.h };
      const move = (ev) => {
        const dx = ev.clientX - sx, dy = ev.clientY - sy;
        target = resize
          ? { x: it.x, y: it.y, w: Math.max(d.min[0], Math.min(d.max[0], Math.round((it.w * (m.cw + GAP) + dx) / (m.cw + GAP)))), h: Math.max(d.min[1], Math.min(d.max[1], Math.round((it.h * (m.ch + GAP) + dy) / (m.ch + GAP)))) }
          : { x: Math.round(it.x + dx / (m.cw + GAP)), y: Math.round(it.y + dy / (m.ch + GAP)), w: it.w, h: it.h };
        const ok = fits(layout, target, it.id); place(ghost, target); ghost.hidden = false; ghost.classList.toggle('bad', !ok);
      };
      const end = (ev) => {
        el.removeEventListener('pointermove', move); el.removeEventListener('pointerup', end); el.removeEventListener('pointercancel', end); el.classList.remove('drag'); ghost.hidden = true;
        if (ev.type !== 'pointercancel' && (target.x !== it.x || target.y !== it.y || target.w !== it.w || target.h !== it.h)) {
          if (fits(layout, target, it.id)) Object.assign(it, target); else flash(T.invalid);
        }
        build();
      };
      el.addEventListener('pointermove', move); el.addEventListener('pointerup', end); el.addEventListener('pointercancel', end);
    }
    const paint = () => { for (const p of painters) p(); };
    window.__orvexHome = { layout: () => layout, sanitize, fits, firstFit, DEFAULT_LAYOUT };
    paintBar(); build();
    return {
      update(kind) { if (kind === 'tick') for (const k of ['m', 'a', 'o', 'q', 'g']) poll(k); paint(); },
      destroy() { clearTimeout(flashT); delete window.__orvexHome; },
    };
  },
};
