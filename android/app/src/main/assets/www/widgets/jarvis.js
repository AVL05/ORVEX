import { h, icon, D, agentClock, shortDur, sessionLog, api, setText, pilotPost } from '../main.js';
import { W } from '../registry.js';

// ---------------------------------------------------------------------------------------------------------------------
// Agents (Claude Code and Codex, information only). Everything here comes from the pilot's read-only "work" frame (alias, state, timing, outcome of
// Claude Code and Codex sessions) and from the transitions this panel observed itself. Nothing is inferred: "completed"
// needs the tool's own outcome, an idle session is only idle, and no tokens, progress or approval details exist here.
const AI = {
  en: { title: 'Agents', claude: 'Claude Code', codex: 'Codex', working: 'Working', waiting: 'Needs you', idle: 'Idle', completed: 'Completed', aborted: 'Interrupted',
    active: (n) => `${n} active`, w: (n) => `${n} working`, q: (n) => `${n} waiting`, none: 'No sessions',
    empty: (n) => `No ${n} sessions. Open one on the PC and it will appear here.`, noData: 'Waiting for data from the PC…',
    pick: 'Select a session', started: 'Started', last: 'Last change', turn: 'Current turn', length: 'Open for', state: 'State',
    attention: (n) => `${n} needs your attention on the PC`, local: 'Approvals and rejections are only made on the PC.',
    timeline: 'Recent activity', tlEmpty: 'No changes seen since this tablet connected.', tlNote: 'Only changes seen while connected.',
    ev: { started: 'appeared', busy: 'started working', waiting: 'needs you', idle: 'went idle', completed: 'completed a turn', aborted: 'was interrupted', ended: 'ended' },
    ago: 'ago', now: 'now', limit: 'Waiting status is reported by Claude Code only; Codex reports working, idle and its turn outcome.', ram: 'RAM' },
  es: { title: 'Agentes', claude: 'Claude Code', codex: 'Codex', working: 'Trabajando', waiting: 'Te necesita', idle: 'Inactiva', completed: 'Completada', aborted: 'Interrumpida',
    active: (n) => `${n} ${n === 1 ? 'activa' : 'activas'}`, w: (n) => `${n} trabajando`, q: (n) => `${n} en espera`, none: 'Sin sesiones',
    empty: (n) => `Sin sesiones de ${n}. Abre una en el PC y aparecerá aquí.`, noData: 'Esperando datos del PC…',
    pick: 'Selecciona una sesión', started: 'Inicio', last: 'Último cambio', turn: 'Turno actual', length: 'Abierta desde hace', state: 'Estado',
    attention: (n) => `${n} necesita tu atención en el PC`, local: 'Las aprobaciones y rechazos se hacen solo en el PC.',
    timeline: 'Actividad reciente', tlEmpty: 'Sin cambios desde que se conectó la tablet.', tlNote: 'Solo cambios vistos mientras estaba conectada.',
    ev: { started: 'apareció', busy: 'empezó a trabajar', waiting: 'te necesita', idle: 'pasó a inactiva', completed: 'completó un turno', aborted: 'fue interrumpida', ended: 'terminó' },
    ago: 'hace', now: 'ahora', limit: 'El estado «en espera» solo lo informa Claude Code; Codex informa trabajando, inactiva y el resultado de su turno.', ram: 'RAM' },
};
const ORDER = { waiting: 0, busy: 1, idle: 2 };

W['jv-ai'] = {
  needs: ['work', 'state', 'tick'],
  create(box) {
    const es = /^es/i.test(document.documentElement.lang || navigator.language || '');
    const T = es ? AI.es : AI.en;
    box.classList.add('jv-ai');
    const attn = h('div', 'ai-attn'); attn.hidden = true;
    const chips = h('div', 'ai-chips');
    const head = h('div', 'ai-head', h('b', null, T.title), chips);
    const master = h('div', 'ai-master');
    const detail = h('div', 'ai-detail');
    const tl = h('div', 'ai-tl');
    box.append(head, attn, h('div', 'ai-body', master, h('div', 'ai-side', detail, tl)));
    let selected = null, sig = '', tlSig = null, lastDetail = null;

    const dur = (ms) => ms < 60_000 ? T.now : shortDur(ms);
    const stateOf = (s) => s.status === 'waiting' ? 'waiting' : s.status === 'busy' ? 'busy' : s.outcome === 'completed' ? 'completed' : s.outcome === 'aborted' ? 'aborted' : 'idle';
    const stateText = (k) => ({ waiting: T.waiting, busy: T.working, completed: T.completed, aborted: T.aborted, idle: T.idle })[k];
    const rank = (s) => ORDER[s.status] ?? 2;
    const chip = (label, pct, text) => h('span', 'ai-chip', h('small', null, label), h('b', null, text), h('i', null, h('u', null)));
    const setChip = (el, pct, text) => { el.querySelector('b').textContent = text; el.querySelector('u').style.width = Math.max(2, Math.min(100, pct || 0)) + '%'; };
    const cpuC = chip('CPU'), gpuC = chip('GPU'), ramC = chip(T.ram);
    chips.append(cpuC, gpuC, ramC);

    const sessions = () => (D.work?.sessions || []).filter((s) => s.tool === 'claude' || s.tool === 'codex');

    const buildMaster = (list) => {
      const secs = [['claude', T.claude, '✳'], ['codex', T.codex, '◎']].map(([tool, name, glyph]) => {
        const mine = list.filter((s) => s.tool === tool).sort((a, b) => rank(a) - rank(b) || b.since - a.since);
        const nw = mine.filter((s) => s.status === 'busy').length, nq = mine.filter((s) => s.status === 'waiting').length;
        const counters = h('div', 'ai-counts', h('em', mine.length ? 'on' : '', mine.length ? T.active(mine.length) : T.none));
        if (nw) counters.append(h('em', 'busy', T.w(nw)));
        if (nq) counters.append(h('em', 'waiting', T.q(nq)));
        const rows = mine.length ? mine.map((s) => {
          const k = stateOf(s);
          const r = h('button', 'ai-row ' + k + (s.id === selected ? ' sel' : ''), h('span', 'ai-dot'), h('span', 'ai-name', s.project), h('span', 'ai-st', stateText(k)), h('span', 'ai-t'));
          r.dataset.id = s.id;
          r.addEventListener('click', () => { selected = s.id; sig = ''; paint(true); });
          return r;
        }) : [h('div', 'ai-empty', !D.work ? T.noData : T.empty(name))];
        return h('section', 'ai-sec ' + tool, h('div', 'ai-sec-h', h('span', 'ai-glyph', glyph), h('b', null, name), counters), ...rows);
      });
      master.replaceChildren(...secs);
    };

    const detailRows = (s) => {
      const k = stateOf(s), now = agentClock();
      const rows = [[T.state, stateText(k)], [T.started, s.startedAt ? new Date(s.startedAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : '—'],
        [T.length, s.startedAt ? dur(now - s.startedAt) : '—'], [T.last, s.since ? (now - s.since < 60_000 ? T.now : T.ago + ' ' + dur(now - s.since)) : '—']];
      if (s.status === 'busy' && s.turnStartedAt) rows.splice(1, 0, [T.turn, dur(now - s.turnStartedAt)]);
      return rows;
    };

    const paintDetail = (list) => {
      const s = list.find((x) => x.id === selected);
      if (!s) { detail.replaceChildren(h('div', 'ai-empty big', list.length ? T.pick : '')); detail.className = 'ai-detail none'; lastDetail = null; return; }
      const k = stateOf(s);
      detail.className = 'ai-detail ' + k;
      const grid = h('div', 'ai-grid');
      for (const [a, b] of detailRows(s)) grid.append(h('span', null, a), h('b', null, b));
      detail.replaceChildren(h('div', 'ai-dh', h('span', 'ai-glyph', s.tool === 'claude' ? '✳' : '◎'), h('div', null, h('b', null, s.project), h('small', null, s.tool === 'claude' ? T.claude : T.codex)), h('em', 'ai-badge ' + k, stateText(k))),
        grid, h('div', 'ai-note', k === 'waiting' ? T.local : T.limit));
    };

    const paintTl = () => {
      const log = sessionLog.slice(-12).reverse();
      const key = log.map((e) => e.at + e.kind + e.id).join('|');
      if (key === tlSig) return;
      tlSig = key;
      const kids = log.length ? log.map((e) => h('div', 'ai-ev ' + e.kind, h('span', 'ai-ev-t', new Date(e.at).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })),
        h('span', 'ai-ev-d'), h('span', 'ai-ev-x', h('b', null, e.name || (e.tool === 'codex' ? T.codex : T.claude)), ' ' + (T.ev[e.kind] || e.kind)))) : [h('div', 'ai-empty', T.tlEmpty)];
      tl.replaceChildren(h('div', 'ai-tl-h', h('b', null, T.timeline), h('small', null, T.tlNote)), ...kids);
    };

    const paint = (force) => {
      const list = sessions();
      if (!list.some((s) => s.id === selected)) selected = (list.slice().sort((a, b) => rank(a) - rank(b) || b.since - a.since)[0] || {}).id || null;
      const next = list.map((s) => s.id + s.status + (s.outcome || '') + s.project).join('|') + selected + (D.work ? 1 : 0);
      if (force || next !== sig) { sig = next; buildMaster(list); }
      const waiting = list.filter((s) => s.status === 'waiting');
      attn.hidden = !waiting.length;
      if (waiting.length) { const t0 = T.attention(waiting.map((s) => s.project).join(', ')); if (attn.dataset.k !== t0) { attn.dataset.k = t0; attn.replaceChildren(h('b', null, '!'), h('span', null, t0), h('small', null, T.local)); } }
      for (const r of master.querySelectorAll('.ai-row')) {
        const s = list.find((x) => x.id === r.dataset.id); if (!s) continue;
        const el = r.querySelector('.ai-t'); const v = s.since ? dur(agentClock() - (s.status === 'busy' && s.turnStartedAt ? s.turnStartedAt : s.since)) : '';
        if (el.textContent !== v) el.textContent = v;
      }
      paintDetail(list); paintTl();
    };
    const pc = () => {
      const p = D.state?.pc; if (!p) return;
      setChip(cpuC, p.cpu, p.cpu == null ? '—' : Math.round(p.cpu) + '%');
      setChip(gpuC, p.gpu?.util, p.gpu?.util == null ? '—' : Math.round(p.gpu.util) + '%');
      setChip(ramC, p.ramTotalGb ? (p.ramUsedGb / p.ramTotalGb) * 100 : 0, p.ramTotalGb ? p.ramUsedGb.toFixed(1) + '/' + Math.round(p.ramTotalGb) + ' GB' : '—');
    };
    return { update(kind) { if (kind === 'state') pc(); else paint(false); if (kind === 'work') pc(); } };
  },
};

// ---------------------------------------------------------------------------------------------------------------------
// Gaming Center. Frame numbers come from the agent's /api/gaming (aggregates of PRESENTED frames: the time between two
// Present() calls, not what the monitor displayed); everything else is the PC's existing telemetry. A figure that is not
// measured shows "—" and a reason, never a made-up value. The page asks once a second and only while it is on screen, and the
// agent only runs its frame collector while it is being asked and a game is in the foreground.
const GM = {
  en: { title: 'Gaming Center', idleT: 'No game running', idleD: 'Start a game in full screen and it will appear here with its FPS and frame times.',
    nocolT: 'Frame telemetry not installed', nocolD: 'The game is detected, but FPS needs Intel PresentMon next to the agent (see docs/custom/GAMING.md).',
    deniedT: 'PresentMon has no permission', deniedD: 'It needs an administrator or the "Performance Log Users" group to read frame events.',
    waitT: 'Waiting for frames…', waitD: 'The collector is running; frames appear when the game presents them.',
    errT: 'Frame collector stopped', errD: 'It will be tried again shortly.', absentT: 'Gaming telemetry unavailable', absentD: 'This agent does not offer it. Update the agent.',
    session: 'Session', fps: 'FPS', avg: 'AVG FPS', low: '1% LOW', ft: 'FRAME TIME', unitMs: 'ms', win: 'avg over 60 s', p99: 'p99', now: 'now', hist: 'Frame time (ms) · last 90 s',
    worst: 'worst frame', mean: 'mean', cpu: 'CPU', gpu: 'GPU', ram: 'RAM', vram: 'VRAM', gputemp: 'GPU temp', cputemp: 'CPU temp', power: 'GPU power', clock: 'GPU clock',
    na: 'N/A', cputempWhy: 'needs LibreHardwareMonitor', metric: 'Presented frames', states: { capturing: 'Capturing', waiting: 'Waiting', 'no-collector': 'Game detected', denied: 'No permission', error: 'Error', idle: 'Idle', unsupported: 'Unavailable', absent: 'Unavailable' } },
  es: { title: 'Centro de juegos', idleT: 'Ningún juego en ejecución', idleD: 'Abre un juego a pantalla completa y aparecerá aquí con sus FPS y tiempos de frame.',
    nocolT: 'Telemetría de frames no instalada', nocolD: 'El juego se detecta, pero los FPS necesitan Intel PresentMon junto al agente (ver docs/custom/GAMING.md).',
    deniedT: 'PresentMon sin permisos', deniedD: 'Necesita administrador o el grupo «Usuarios del registro de rendimiento» para leer eventos de frames.',
    waitT: 'Esperando frames…', waitD: 'El colector está activo; los frames aparecen cuando el juego los presenta.',
    errT: 'Colector de frames detenido', errD: 'Se reintentará en unos segundos.', absentT: 'Telemetría de juego no disponible', absentD: 'Este agente no la ofrece. Actualiza el agente.',
    session: 'Sesión', fps: 'FPS', avg: 'FPS MEDIOS', low: '1% BAJO', ft: 'TIEMPO DE FRAME', unitMs: 'ms', win: 'media de 60 s', p99: 'p99', now: 'ahora', hist: 'Tiempo de frame (ms) · últimos 90 s',
    worst: 'peor frame', mean: 'media', cpu: 'CPU', gpu: 'GPU', ram: 'RAM', vram: 'VRAM', gputemp: 'Temp. GPU', cputemp: 'Temp. CPU', power: 'Potencia GPU', clock: 'Frecuencia GPU',
    na: 'N/D', cputempWhy: 'requiere LibreHardwareMonitor', metric: 'Frames presentados', states: { capturing: 'Capturando', waiting: 'Esperando', 'no-collector': 'Juego detectado', denied: 'Sin permiso', error: 'Error', idle: 'Inactivo', unsupported: 'No disponible', absent: 'No disponible' } },
};

W['jv-game'] = {
  needs: ['state', 'tick'],
  create(box) {
    const es = /^es/i.test(document.documentElement.lang || navigator.language || '');
    const T = es ? GM.es : GM.en;
    box.classList.add('jv-game');
    const name = h('b', 'gm-name'), pill = h('em', 'gm-pill'), sess = h('span', 'gm-sess');
    const head = h('div', 'gm-head', h('div', null, name, sess), pill);
    const card = (label, sub) => { const v = h('b', null, '—'), s = h('small', null, sub || ' '); const el = h('div', 'gm-card', h('span', null, label), v, s); return { el, v, s }; };
    const cFps = card(T.fps, T.now), cAvg = card(T.avg, T.win), cLow = card(T.low, T.win), cFt = card(T.ft, ' ');
    const cards = h('div', 'gm-cards', cFps.el, cAvg.el, cLow.el, cFt.el);
    const canvas = h('canvas');
    const yMax = h('span', 'gm-y');
    const chartBox = h('div', 'gm-chart', h('div', 'gm-ct', h('b', null, T.hist), h('small', null, T.metric)), h('div', 'gm-cv', canvas, yMax),
      h('div', 'gm-x', h('span', null, '−90 s'), h('span', null, '−45 s'), h('span', null, T.now)));
    const empty = h('div', 'gm-empty'); empty.hidden = true;
    const res = (label) => { const v = h('b', null, '—'), bar = h('u'); return { el: h('div', 'gm-res', h('span', null, label), v, h('i', null, bar)), v, bar }; };
    const rCpu = res(T.cpu), rGpu = res(T.gpu), rRam = res(T.ram), rVram = res(T.vram);
    const sen = (label) => { const v = h('b', null, '—'), n = h('small'); return { el: h('div', 'gm-sen', h('span', null, label), v, n), v, n }; };
    const sGt = sen(T.gputemp), sCt = sen(T.cputemp), sPw = sen(T.power), sCk = sen(T.clock);
    box.append(head, empty, cards, chartBox, h('div', 'gm-res-row', rCpu.el, rGpu.el, rRam.el, rVram.el), h('div', 'gm-sen-row', sGt.el, sCt.el, sPw.el, sCk.el));

    let g = null, absent = false, inflight = false, last = 0, drawKey = null;
    const f0 = (v, d = 0) => v == null || Number.isNaN(v) ? '—' : v.toFixed(d);
    const hms = (ms) => { const s = Math.max(0, Math.floor(ms / 1000)), hh = Math.floor(s / 3600), m = Math.floor(s / 60) % 60; return (hh ? hh + ':' + String(m).padStart(2, '0') : String(m)) + ':' + String(s % 60).padStart(2, '0'); };
    const state = () => absent ? 'absent' : g ? g.state : 'idle';

    const poll = () => {
      if (inflight || Date.now() - last < 900) return;
      inflight = true; last = Date.now();
      api('/gaming', 'GET', 2500).then((d) => { g = d; absent = false; D.gaming = d; D.gamingAt = Date.now(); }, () => { absent = true; D.gaming = null; }).finally(() => { inflight = false; paint(); });
    };

    const draw = () => {
      const pts = g?.history || [];
      const key = JSON.stringify([pts.length ? pts[pts.length - 1] : 0, pts.length, canvas.clientWidth, canvas.clientHeight]);
      if (key === drawKey) return; drawKey = key;
      const dpr = window.devicePixelRatio || 1, W0 = canvas.clientWidth, H0 = canvas.clientHeight;
      if (!W0 || !H0) { drawKey = null; return; }
      canvas.width = Math.round(W0 * dpr); canvas.height = Math.round(H0 * dpr);
      const c = canvas.getContext('2d'); c.scale(dpr, dpr); c.clearRect(0, 0, W0, H0);
      const maxs = pts.map((p) => p.maxMs).filter((v) => v != null);
      const top = Math.max(33.4, Math.min(200, Math.ceil((Math.max(0, ...maxs) * 1.15) / 10) * 10));
      yMax.textContent = Math.round(top) + ' ms';
      c.strokeStyle = 'rgba(255,255,255,.08)'; c.lineWidth = 1;
      for (const f of [0.25, 0.5, 0.75]) { c.beginPath(); c.moveTo(0, H0 * f); c.lineTo(W0, H0 * f); c.stroke(); }
      const X = (i) => (i / Math.max(1, pts.length - 1)) * W0, Y = (v) => H0 - Math.min(1, v / top) * (H0 - 4) - 2;
      const line = (sel, color, wd) => {
        c.strokeStyle = color; c.lineWidth = wd; c.beginPath(); let on = false;
        pts.forEach((p, i) => { const v = sel(p); if (v == null) { on = false; return; } if (!on) { c.moveTo(X(i), Y(v)); on = true; } else c.lineTo(X(i), Y(v)); });
        c.stroke();
      };
      line((p) => p.maxMs, 'rgba(251,146,60,.55)', 1.5);
      line((p) => p.avgMs, '#2dd4bf', 2.5);
    };

    const paint = () => {
      const st = state();
      const live = st === 'capturing' || st === 'waiting';
      const hasGame = g?.game && st !== 'idle';
      setText(name, hasGame ? g.game : T.title);
      setText(sess, hasGame && g.sessionStartedAt ? T.session + ' ' + hms(agentClock() - g.sessionStartedAt) : '');
      setText(pill, T.states[st] || st); pill.className = 'gm-pill ' + st;
      const msg = { idle: [T.idleT, T.idleD], 'no-collector': [T.nocolT, T.nocolD], denied: [T.deniedT, T.deniedD], error: [T.errT, T.errD], absent: [T.absentT, T.absentD], waiting: [T.waitT, T.waitD], unsupported: [T.absentT, T.absentD] }[st];
      empty.hidden = !msg || st === 'capturing';
      if (!empty.hidden && empty.dataset.k !== st) { empty.dataset.k = st; empty.replaceChildren(h('b', null, msg[0]), h('span', null, msg[1])); }
      const cap = st === 'capturing';
      setText(cFps.v, cap ? f0(g.fps) : '—'); setText(cAvg.v, cap ? f0(g.fpsAvg) : '—');
      setText(cLow.v, cap && g.fps1Low != null ? f0(g.fps1Low, g.fps1Low < 10 ? 1 : 0) : '—'); // a real value under 10 keeps its decimal; null is shown as —, never as 0
      setText(cLow.s, cap && g.fps1Low == null ? (es ? 'recogiendo datos' : 'collecting data') : T.win);
      setText(cFt.v, cap && g.frameMs != null ? f0(g.frameMs, 1) : '—');
      setText(cFt.s, cap && g.frameP99Ms != null ? T.p99 + ' ' + f0(g.frameP99Ms, 1) + ' ' + T.unitMs : T.unitMs);
      box.classList.toggle('no-frames', !cap);
      draw();
      const p = D.state?.pc, gp = p?.gpu;
      const pct = (r, v, txt) => { setText(r.v, txt); r.bar.style.width = (v == null ? 0 : Math.max(2, Math.min(100, v))) + '%'; };
      pct(rCpu, p?.cpu, p?.cpu == null ? '—' : Math.round(p.cpu) + '%');
      pct(rGpu, gp?.util, gp?.util == null ? '—' : Math.round(gp.util) + '%');
      pct(rRam, p?.ramTotalGb ? p.ramUsedGb / p.ramTotalGb * 100 : null, p?.ramTotalGb ? f0(p.ramUsedGb, 1) + ' / ' + Math.round(p.ramTotalGb) + ' GB' : '—');
      pct(rVram, gp?.vramTotal ? gp.vramUsed / gp.vramTotal * 100 : null, gp?.vramTotal ? f0(gp.vramUsed, 1) + ' / ' + Math.round(gp.vramTotal) + ' GB' : '—');
      const sv = (s, v, unit, why) => { setText(s.v, v == null ? T.na : Math.round(v) + ' ' + unit); setText(s.n, v == null ? (why || '') : ''); s.el.classList.toggle('off', v == null); };
      sv(sGt, gp?.temp, '°C'); sv(sCt, p?.cpuTemp, '°C', T.cputempWhy); sv(sPw, gp?.power, 'W'); sv(sCk, gp?.clock, 'MHz');
    };
    return { update(kind) { if (kind === 'tick') poll(); paint(); } };
  },
};

// ---------------------------------------------------------------------------------------------------------------------
// Multimedia Center. Reads come from the pilot's /media, /audio and /obs (explicit DTOs: no paths, no process names, no OBS
// settings). The six writes (play/pause/next/previous, master volume+mute, one app's volume+mute) only work when the PC has
// switched them on (controlsEnabled); until then every control is disabled and says so. OBS is shown read-only: nothing here
// can start or stop a stream or a recording.
const MM = {
  en: { title: 'Multimedia', noPlayer: 'Nothing is playing', noPlayerD: 'Start music or a video on the PC (Spotify, a browser…) and it will appear here.',
    playing: 'Playing', paused: 'Paused', out: 'Output', master: 'Master volume', mixer: 'Apps', mixEmpty: 'No app is producing audio.',
    noAudio: 'Audio unavailable', noAudioD: 'The PC did not report an output device.', mute: 'Mute', unmute: 'Unmute', muted: 'Muted',
    off: 'Controls are off. Turn them on in the PC\'s settings to use them from here.', offShort: 'Controls off',
    obs: 'OBS Studio', obsDisabled: 'OBS is not enabled on the PC', obsDown: 'OBS is not running or its WebSocket is off', obsAuth: 'OBS asks for a password on the PC',
    studio: 'Studio Mode', mics: 'Microphones', micLive: 'live', obsOff: 'Scene and microphone controls are off. Turn them on in ORVEX settings on the PC.', scene: 'Scene', scenes: 'Scenes', live: 'Live', rec: 'Recording', paused2: 'Paused', idle: 'Not live', unavail: 'Unavailable', prev: 'Previous', next: 'Next', play: 'Play', pause: 'Pause', sys: 'read-only' },
  es: { title: 'Multimedia', noPlayer: 'No se reproduce nada', noPlayerD: 'Inicia música o un vídeo en el PC (Spotify, un navegador…) y aparecerá aquí.',
    playing: 'Reproduciendo', paused: 'En pausa', out: 'Salida', master: 'Volumen general', mixer: 'Aplicaciones', mixEmpty: 'Ninguna aplicación emite audio.',
    noAudio: 'Audio no disponible', noAudioD: 'El PC no ha informado de ningún dispositivo de salida.', mute: 'Silenciar', unmute: 'Activar sonido', muted: 'Silenciado',
    off: 'Los controles están desactivados. Actívalos en los ajustes del PC para usarlos desde aquí.', offShort: 'Controles desactivados',
    obs: 'OBS Studio', obsDisabled: 'OBS no está activado en el PC', obsDown: 'OBS no está abierto o su WebSocket está desactivado', obsAuth: 'OBS pide una contraseña en el PC',
    studio: 'Modo estudio', mics: 'Micrófonos', micLive: 'activo', obsOff: 'El cambio de escena y de micrófonos está desactivado. Actívalo en los ajustes de ORVEX del PC.', scene: 'Escena', scenes: 'Escenas', live: 'En directo', rec: 'Grabando', paused2: 'En pausa', idle: 'Sin emitir', unavail: 'No disponible', prev: 'Anterior', next: 'Siguiente', play: 'Reproducir', pause: 'Pausar', sys: 'solo lectura' },
};

W['jv-media'] = {
  needs: ['state', 'tick'],
  create(box) {
    const es = /^es/i.test(document.documentElement.lang || navigator.language || '');
    const T = es ? MM.es : MM.en;
    box.classList.add('jv-media');
    const mm = (s) => { const t = Math.max(0, Math.floor(s / 1000)); return Math.floor(t / 60) + ':' + String(t % 60).padStart(2, '0'); };
    let media = null, audio = null, obs = null, mediaAt = 0, last = { m: 0, a: 0, o: 0 }, busy = { m: false, a: false, o: false };
    let masterDrag = 0, sessDrag = new Set(), artId = 0;

    // ---- Now playing ----
    const art = h('img', 'mm-art'); art.alt = ''; art.hidden = true;
    const artPh = h('div', 'mm-art ph', icon('music'));
    const app = h('small', 'mm-app'), title = h('b', 'mm-title'), artist = h('span', 'mm-artist'), album = h('small', 'mm-album');
    const bar = h('i'), barW = h('div', 'mm-bar', bar), t0 = h('small'), t1 = h('small');
    const mkBtn = (ic, label, cls) => { const b = h('button', 'mm-btn ' + (cls || ''), icon(ic)); b.type = 'button'; b.setAttribute('aria-label', label); return b; };
    const bPrev = mkBtn('skip-back', T.prev), bPlay = mkBtn('play', T.play, 'big'), bNext = mkBtn('skip-forward', T.next);
    const state = h('em', 'mm-state');
    const npEmpty = h('div', 'mm-empty', h('b', null, T.noPlayer), h('span', null, T.noPlayerD));
    const npBody = h('div', 'mm-np', h('div', 'mm-art-box', art, artPh), h('div', 'mm-info', app, title, artist, album, h('div', 'mm-prog', t0, barW, t1), h('div', 'mm-ctl', bPrev, bPlay, bNext, state)));
    const np = h('section', 'mm-card mm-nowplaying', npEmpty, npBody);

    // ---- Master volume ----
    const outName = h('b', 'mm-out'), outLbl = h('small', null, T.out);
    const master = h('input', 'mm-range'); master.type = 'range'; master.min = 0; master.max = 100; master.step = 1; master.setAttribute('aria-label', T.master);
    const masterV = h('b', 'mm-pct'), bMute = mkBtn('volume-2', T.mute);
    const mvEmpty = h('div', 'mm-empty small', h('b', null, T.noAudio), h('span', null, T.noAudioD));
    const mvBody = h('div', 'mm-mv', h('div', 'mm-mv-h', h('div', null, outLbl, outName)), h('div', 'mm-row', bMute, master, masterV));
    const mv = h('section', 'mm-card mm-master', mvEmpty, mvBody);
    const offNote = h('div', 'mm-off', icon('lock'), h('span', null, T.off));

    // ---- Mixer ----
    const mixList = h('div', 'mm-list'); const mixEmpty = h('div', 'mm-empty small', h('span', null, T.mixEmpty));
    const mx = h('section', 'mm-card mm-mixer', h('div', 'mm-ct', h('b', null, T.mixer)), mixEmpty, mixList);
    const rows = new Map(); // opaque id -> row

    // ---- OBS ----
    const obsPill = h('em', 'mm-pill'), obsMsg = h('span', 'mm-obsmsg'), obsScene = h('b', 'mm-scene'), obsChips = h('div', 'mm-chips'), obsSt = h('div', 'mm-obsst');
    const studio = h('em', 'mm-pill'), obsMics = h('div', 'mm-chips'), micRow = h('div', 'mm-sc', h('small', null, T.mics), obsMics), obsHint = h('small', 'mm-obshint');
    const ob = h('section', 'mm-card mm-obs', h('div', 'mm-ct', h('b', null, T.obs), h('span', 'mm-pills', studio, obsPill)), obsMsg, obsSt, h('div', 'mm-sc', h('small', null, T.scene), obsScene), obsChips, micRow, obsHint);

    box.append(np, mv, mx, ob, offNote);

    const send = (route, body) => pilotPost(route, body);
    const on = () => !!(media?.controlsEnabled || audio?.controlsEnabled);

    const op = (action) => { send('/media/control', { action }).then(() => poll('m', true)); };
    bPrev.onclick = () => op('previous'); bNext.onclick = () => op('next');
    bPlay.onclick = () => op(media?.state === 'playing' ? 'pause' : 'play');
    bMute.onclick = () => { if (!audio?.output) return; const to = !audio.output.muted; audio.output.muted = to; paint(); send('/audio/master', { muted: to }).then(() => poll('a', true)); };

    // a slider sends at most one value per 120 ms while dragged, and always the last one when the finger lifts
    const slider = (el, setLabel, post, dragging) => {
      let timer = 0, sentAt = 0, pending = null;
      const flush = () => { timer = 0; if (pending == null) return; const v = pending; pending = null; sentAt = Date.now(); post(v); };
      el.addEventListener('input', () => { const v = +el.value; setLabel(v); dragging(true); pending = v; if (!timer) timer = setTimeout(flush, Math.max(0, 120 - (Date.now() - sentAt))); });
      el.addEventListener('change', () => { clearTimeout(timer); flush(); setTimeout(() => { dragging(false); poll('a', true); }, 400); });
    };
    slider(master, (v) => setText(masterV, v + '%'), (v) => send('/audio/master', { volume: v }), (d) => { masterDrag = d ? Date.now() : 0; });

    const poll = (k, force) => {
      const every = { m: 1000, a: 2000, o: 3000 }[k], path = { m: '/media', a: '/audio', o: '/obs' }[k];
      if (busy[k] || (!force && Date.now() - last[k] < every - 100)) return;
      busy[k] = true; last[k] = Date.now();
      api(path, 'GET', 2500).then((d) => { if (k === 'm') { media = d; mediaAt = Date.now(); } else if (k === 'a') audio = d; else obs = d; },
        () => { if (k === 'm') media = null; else if (k === 'a') audio = null; else obs = { state: 'unreachable' }; })
        .finally(() => { busy[k] = false; paint(); });
    };

    const paintNow = () => {
      const m = media;
      const has = !!m?.available;
      npEmpty.hidden = has; npBody.hidden = !has;
      if (!has) return;
      setText(app, m.app || ''); setText(title, m.title || '—'); setText(artist, m.artist || ''); setText(album, m.album || '');
      if (m.artId && m.artId !== artId) { artId = m.artId; art.src = `${'/agent/api'}/media/art?id=${m.artId}`; }
      if (!m.artId) { artId = 0; art.removeAttribute('src'); }
      art.hidden = !m.artId; artPh.hidden = !!m.artId;
      const playing = m.state === 'playing';
      const pos = Math.min(m.durMs || Infinity, m.posMs + (m.ageMs || 0) + (playing ? Date.now() - mediaAt : 0));
      setText(t0, mm(pos)); setText(t1, m.durMs ? mm(m.durMs) : '');
      bar.style.width = m.durMs ? Math.min(100, (pos / m.durMs) * 100).toFixed(1) + '%' : '0%';
      setText(state, playing ? T.playing : T.paused);
      const ic = bPlay.firstChild; if (ic.dataset.icon !== (playing ? 'pause' : 'play')) bPlay.replaceChildren(icon(playing ? 'pause' : 'play'));
      bPlay.setAttribute('aria-label', playing ? T.pause : T.play);
      const en = !!m.controlsEnabled;
      bPlay.disabled = !en || !m.canPlayPause; bNext.disabled = !en || !m.canNext; bPrev.disabled = !en || !m.canPrev;
    };

    const paintMaster = () => {
      const a = audio;
      const has = !!a?.available && !!a.output;
      mvEmpty.hidden = has; mvBody.hidden = !has;
      if (!has) return;
      setText(outName, a.output.name);
      if (!masterDrag || Date.now() - masterDrag > 1500) { master.value = a.output.volume; setText(masterV, a.output.volume + '%'); masterDrag = 0; }
      master.disabled = !a.controlsEnabled; bMute.disabled = !a.controlsEnabled;
      bMute.classList.toggle('on', a.output.muted);
      const want = a.output.muted ? 'volume-x' : 'volume-2';
      if (bMute.firstChild.dataset.icon !== want) bMute.replaceChildren(icon(want));
      bMute.setAttribute('aria-label', a.output.muted ? T.unmute : T.mute);
      master.classList.toggle('muted', a.output.muted);
    };

    const paintMixer = () => {
      const list = audio?.available ? audio.sessions : [];
      mixEmpty.hidden = list.length > 0;
      const seen = new Set();
      list.forEach((s, i) => {
        seen.add(s.id);
        let r = rows.get(s.id);
        if (!r) {
          const name = h('b'), range = h('input', 'mm-range'), pct = h('small', 'mm-pct'), mute = mkBtn('volume-2', T.mute, 'sm');
          range.type = 'range'; range.min = 0; range.max = 100; range.step = 1;
          const el = h('div', 'mm-srow', name, h('div', 'mm-row', mute, range, pct));
          r = { el, name, range, pct, mute, drag: 0, muted: false }; r.id = s.id; rows.set(s.id, r);
          slider(range, (v) => setText(pct, v + '%'), (v) => send('/audio/session', { id: r.id, volume: v }), (d) => { r.drag = d ? Date.now() : 0; });
          mute.onclick = () => { r.muted = !r.muted; r.el.classList.toggle('muted', r.muted); send('/audio/session', { id: r.id, muted: r.muted }).then(() => poll('a', true)); };
        }
        r.el.classList.toggle('quiet', !s.active);
        setText(r.name, s.name);
        if (!r.drag || Date.now() - r.drag > 1500) { r.range.value = s.volume; setText(r.pct, s.volume + '%'); r.drag = 0; }
        r.muted = s.muted; r.el.classList.toggle('muted', s.muted);
        const dis = !audio.controlsEnabled; r.range.disabled = dis; r.mute.disabled = dis;
        const want = s.muted ? 'volume-x' : 'volume-2'; if (r.mute.firstChild.dataset.icon !== want) r.mute.replaceChildren(icon(want));
        if (mixList.children[i] !== r.el) mixList.insertBefore(r.el, mixList.children[i] || null);
      });
      for (const [id, r] of rows) if (!seen.has(id)) { r.el.remove(); rows.delete(id); }
    };

    let chipsKey = '', micsKey = '';
    const paintObs = () => {
      const o = obs;
      const st = !o ? 'unreachable' : o.state;
      const live = st === 'connected';
      obsPill.className = 'mm-pill ' + (live ? (o.streaming ? 'live' : o.recording ? 'rec' : 'ok') : '');
      setText(obsPill, live ? (o.streaming ? T.live : o.recording ? (o.recordPaused ? T.paused2 : T.rec) : T.idle) : T.unavail);
      const msg = { disabled: T.obsDisabled, disconnected: T.obsDown, auth: T.obsAuth, unreachable: T.obsDown }[st];
      obsMsg.hidden = live; setText(obsMsg, msg || '');
      obsSt.hidden = !live; obsScene.parentElement.hidden = !live; obsChips.hidden = !live;
      studio.hidden = !(live && o.studioMode === true); setText(studio, T.studio);
      micRow.hidden = !live || !(o.mics || []).length; obsHint.hidden = !live || !!o.controlsEnabled; setText(obsHint, T.obsOff);
      if (!live) return;
      const parts = [];
      if (o.streaming) parts.push(`${T.live} ${hmsMs(o.streamMs)}`);
      if (o.recording) parts.push(`${o.recordPaused ? T.paused2 : T.rec} ${hmsMs(o.recordMs)}`);
      setText(obsSt, parts.join('  ·  ') || T.idle);
      setText(obsScene, o.scene || '—');
      const ctl = !!o.controlsEnabled;
      const key = JSON.stringify([o.scenes, o.scene, ctl]);
      if (key !== chipsKey) {
        chipsKey = key;
        obsChips.replaceChildren(...(o.scenes || []).map((s) => {
          const b = h('button', 'mm-chip' + (s === o.scene ? ' cur' : ''), s); b.type = 'button'; b.disabled = !ctl;
          b.onclick = () => { if (obs) { obs.scene = s; chipsKey = ''; paintObs(); } send('/obs/scene', { scene: s }).then(() => poll('o', true)); };
          return b;
        }));
      }
      const mkey = JSON.stringify([o.mics, ctl]);
      if (mkey !== micsKey) {
        micsKey = mkey;
        obsMics.replaceChildren(...(o.mics || []).map((m) => {
          const b = h('button', 'mm-chip mic' + (m.muted ? ' muted' : ''), icon(m.muted ? 'mic-off' : 'volume-2'), h('span', null, m.name + ' · ' + (m.muted ? T.muted : T.micLive))); b.type = 'button'; b.disabled = !ctl;
          b.onclick = () => { if (obs) { m.muted = !m.muted; micsKey = ''; paintObs(); } send('/obs/mic', { name: m.name, muted: !!m.muted }).then(() => poll('o', true)); };
          return b;
        }));
      }
    };
    const hmsMs = (ms) => { const s = Math.floor(ms / 1000), hh = Math.floor(s / 3600), m = Math.floor(s / 60) % 60; return (hh ? hh + ':' + String(m).padStart(2, '0') : String(m)) + ':' + String(s % 60).padStart(2, '0'); };

    const paint = () => {
      paintNow(); paintMaster(); paintMixer(); paintObs();
      offNote.hidden = on() || !(media?.available || audio?.available);
      box.classList.toggle('off', !on());
    };
    paint();

    return { update(kind) { if (kind === 'tick') { poll('m'); poll('a'); poll('o'); } paint(); } };
  },
};

// ---------------------------------------------------------------------------------------------------------------------
// Home: what matters while working, gaming or streaming, without opening another page. It shows the system numbers, a summary
// of the agents (information only), what is playing, and the quick actions the PC has approved. Nothing here is a copy of a
// whole section: it reads the same read-only frames, polls the multimedia routes only while this page is on screen, and shows a
// control only when the PC reports it as supported and enabled. Every write goes through the same three narrow routes.
const HM = {
  en: { online: 'Online · USB', offline: 'Waiting for the PC', agents: 'Agents', claude: 'Claude Code', codex: 'Codex', none: 'No sessions', idle: () => 'idle',
    working: (n) => `${n} working`, waiting: (n) => `${n} need${n === 1 ? 's' : ''} you`, attention: (n) => `${n} ${n === 1 ? 'session needs' : 'sessions need'} your attention on the PC`,
    recent: 'Recent activity', noRecent: 'Nothing new since this tablet connected.', media: 'Now playing', nothing: 'Nothing is playing', nothingD: 'Start music on the PC.',
    volume: 'Volume', mute: 'Mute', unmute: 'Unmute', play: 'Play', pause: 'Pause', prev: 'Previous', next: 'Next', quick: 'Quick actions',
    apps: 'Apps', scene: 'OBS scene', mics: 'Microphones', audio: 'Audio', muted: 'muted', soundOn: 'On', quickEmpty: 'No quick actions are enabled. Turn them on in the PC\'s ORVEX settings.',
    unavailable: 'Not available', tooFast: 'Wait a moment', failed: 'Could not open', opening: 'Opening', running: 'is already open' },
  es: { online: 'En línea · USB', offline: 'Esperando al PC', agents: 'Agentes', claude: 'Claude Code', codex: 'Codex', none: 'Sin sesiones', idle: (n) => (n === 1 ? 'inactiva' : 'inactivas'),
    working: (n) => `${n} trabajando`, waiting: (n) => `${n} te ${n === 1 ? 'necesita' : 'necesitan'}`, attention: (n) => `${n} ${n === 1 ? 'sesión necesita' : 'sesiones necesitan'} tu atención en el PC`,
    recent: 'Actividad reciente', noRecent: 'Sin novedades desde que se conectó la tablet.', media: 'Reproduciendo', nothing: 'No se reproduce nada', nothingD: 'Inicia música en el PC.',
    volume: 'Volumen', mute: 'Silenciar', unmute: 'Activar sonido', play: 'Reproducir', pause: 'Pausar', prev: 'Anterior', next: 'Siguiente', quick: 'Acciones rápidas',
    apps: 'Aplicaciones', scene: 'Escena de OBS', mics: 'Micrófonos', audio: 'Audio', muted: 'silenciado', soundOn: 'Activo', quickEmpty: 'No hay acciones rápidas activadas. Actívalas en los ajustes de ORVEX del PC.',
    unavailable: 'No disponible', tooFast: 'Espera un momento', failed: 'No se pudo abrir', opening: 'Abriendo', running: 'ya está abierta' },
};

W['jv-home'] = {
  needs: ['state', 'work', 'tick'],
  create(box) {
    const es = /^es/i.test(document.documentElement.lang || navigator.language || '');
    const T = es ? HM.es : HM.en, A = es ? AI.es : AI.en;
    box.classList.add('jv-home');
    let media = null, audio = null, obs = null, quick = null, mediaAt = 0, artId = 0, masterDrag = 0;
    const last = { m: 0, a: 0, o: 0, q: 0 }, busy = { m: false, a: false, o: false, q: false };

    // ---- system overview ----
    const time = h('b', 'hm-time'), date = h('span', 'hm-date'), conn = h('em', 'hm-conn');
    const tiles = {};
    const tile = (k, label) => { const v = h('b'), sub = h('span', 'hm-sub'), bar = h('i'); tiles[k] = { v, sub, bar }; return h('div', 'hm-tile', h('small', null, label), v, sub, h('div', 'hm-bar', bar)); };
    const top = h('section', 'hm-top', h('div', 'hm-clock', time, date, conn), tile('cpu', 'CPU'), tile('gpu', 'GPU'), tile('ram', 'RAM'), tile('vram', 'VRAM'));

    // ---- agents ----
    const attn = h('div', 'hm-attn'); attn.hidden = true;
    const agRows = h('div', 'hm-ag'), recent = h('div', 'hm-recent');
    const agents = h('section', 'hm-card hm-agents', h('div', 'hm-ct', h('b', null, T.agents)), attn, agRows, h('div', 'hm-sub-h', T.recent), recent);

    // ---- multimedia ----
    const art = h('img', 'hm-art'); art.alt = ''; art.hidden = true;
    const artPh = h('div', 'hm-art ph', icon('music'));
    const title = h('b', 'hm-title'), artist = h('span', 'hm-artist'), album = h('small', 'hm-album'), state = h('em', 'hm-state');
    const btn = (ic, label, cls) => { const b = h('button', 'hm-btn ' + (cls || ''), icon(ic)); b.type = 'button'; b.setAttribute('aria-label', label); return b; };
    const bPrev = btn('skip-back', T.prev), bPlay = btn('play', T.play, 'big'), bNext = btn('skip-forward', T.next), bMute = btn('volume-2', T.mute, 'sm');
    const vol = h('input', 'hm-range'); vol.type = 'range'; vol.min = 0; vol.max = 100; vol.step = 1; vol.setAttribute('aria-label', T.volume);
    const volV = h('b', 'hm-pct');
    const npEmpty = h('div', 'hm-empty', h('b', null, T.nothing), h('span', null, T.nothingD));
    const npBody = h('div', 'hm-np', art, artPh, h('div', 'hm-info', title, artist, album, h('div', 'hm-ctl', bPrev, bPlay, bNext, state)));
    const volRow = h('div', 'hm-vol', bMute, vol, volV);
    const mm = h('section', 'hm-card hm-media', h('div', 'hm-ct', h('b', null, T.media)), npEmpty, npBody, volRow);

    // ---- quick actions ----
    const qNote = h('small', 'hm-qnote');
    const quickBox = h('section', 'hm-quick');
    box.append(top, agents, mm, quickBox);

    const send = (route, body) => pilotPost(route, body);
    const op = (action) => send('/media/control', { action }).then(() => poll('m', true));
    bPrev.onclick = () => op('previous'); bNext.onclick = () => op('next'); bPlay.onclick = () => op(media?.state === 'playing' ? 'pause' : 'play');
    const muteMaster = () => { if (!audio?.output) return; const to = !audio.output.muted; audio.output.muted = to; paint(); send('/audio/master', { muted: to }).then(() => poll('a', true)); };
    bMute.onclick = muteMaster;
    let timer = 0, sentAt = 0, pending = null;
    const flush = () => { timer = 0; if (pending == null) return; const v = pending; pending = null; sentAt = Date.now(); send('/audio/master', { volume: v }); };
    vol.addEventListener('input', () => { const v = +vol.value; setText(volV, v + '%'); masterDrag = Date.now(); pending = v; if (!timer) timer = setTimeout(flush, Math.max(0, 120 - (Date.now() - sentAt))); });
    vol.addEventListener('change', () => { clearTimeout(timer); flush(); setTimeout(() => { masterDrag = 0; poll('a', true); }, 400); });

    // Each source is asked at its own pace, never twice at once; a source that is off or unreachable is asked rarely.
    const poll = (k, force) => {
      const every = { m: 1500, a: 3000, o: obs?.state === 'connected' ? 3000 : 10000, q: quick?.enabled ? 8000 : 10000 }[k];
      const path = { m: '/media', a: '/audio', o: '/obs', q: '/quick' }[k];
      if (busy[k] || (!force && Date.now() - last[k] < every - 100)) return;
      busy[k] = true; last[k] = Date.now();
      api(path, 'GET', 2500).then((d) => { if (k === 'm') { media = d; mediaAt = Date.now(); } else if (k === 'a') audio = d; else if (k === 'o') obs = d; else quick = d; },
        () => { if (k === 'm') media = null; else if (k === 'a') audio = null; else if (k === 'o') obs = { state: 'unreachable' }; else quick = null; })
        .finally(() => { busy[k] = false; paint(); });
    };

    // ---- painting (in place; the quick actions are rebuilt only when what they show changes) ----
    const lvl = (el, pct) => { el.style.width = Math.max(2, Math.min(100, pct || 0)) + '%'; el.parentElement.dataset.l = pct >= 90 ? 'hot' : pct >= 70 ? 'warm' : 'ok'; };
    const paintSystem = () => {
      const now = new Date(agentClock());
      setText(time, now.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }));
      setText(date, now.toLocaleDateString(es ? 'es' : 'en', { weekday: 'long', day: 'numeric', month: 'long' }));
      const p = D.state?.pc;
      conn.className = 'hm-conn ' + (p ? 'ok' : 'off'); setText(conn, p ? T.online : T.offline);
      if (!p) return;
      const set = (k, pct, text, sub) => { setText(tiles[k].v, text); setText(tiles[k].sub, sub || ''); lvl(tiles[k].bar, pct); };
      set('cpu', p.cpu, p.cpu == null ? '—' : Math.round(p.cpu) + '%', p.cpuTemp != null ? Math.round(p.cpuTemp) + '°C' : '');
      const g = p.gpu;
      set('gpu', g?.util, g?.util == null ? '—' : Math.round(g.util) + '%', [g?.temp != null ? Math.round(g.temp) + '°C' : '', g?.power != null ? Math.round(g.power) + ' W' : ''].filter(Boolean).join(' · '));
      set('ram', p.ramTotalGb ? p.ramUsedGb / p.ramTotalGb * 100 : 0, p.ramTotalGb ? Math.round(p.ramUsedGb / p.ramTotalGb * 100) + '%' : '—', p.ramTotalGb ? p.ramUsedGb.toFixed(1) + ' / ' + Math.round(p.ramTotalGb) + ' GB' : '');
      set('vram', g?.vramTotal ? g.vramUsed / g.vramTotal * 100 : 0, g?.vramTotal ? Math.round(g.vramUsed / g.vramTotal * 100) + '%' : '—', g?.vramTotal ? g.vramUsed.toFixed(1) + ' / ' + Math.round(g.vramTotal) + ' GB' : '');
    };

    let agSig = '', recSig = null;
    const paintAgents = () => {
      const list = (D.work?.sessions || []).filter((s) => s.tool === 'claude' || s.tool === 'codex');
      const waiting = list.filter((s) => s.status === 'waiting');
      attn.hidden = !waiting.length;
      if (waiting.length) setText(attn, '! ' + T.attention(waiting.length) + ' · ' + A.local);
      const sig = list.map((s) => s.id + s.status).join('|') + (D.work ? 1 : 0);
      if (sig !== agSig) {
        agSig = sig;
        agRows.replaceChildren(...[['claude', T.claude, '✳'], ['codex', T.codex, '◎']].map(([tool, name, glyph]) => {
          const mine = list.filter((s) => s.tool === tool);
          const nw = mine.filter((s) => s.status === 'busy').length, nq = mine.filter((s) => s.status === 'waiting').length;
          const k = nq ? 'waiting' : nw ? 'busy' : 'idle';
          const text = !mine.length ? T.none : [nw ? T.working(nw) : '', nq ? T.waiting(nq) : '', !nw && !nq ? mine.length + ' ' + T.idle(mine.length) : ''].filter(Boolean).join(' · ');
          return h('div', 'hm-agent ' + k, h('span', 'ai-dot'), h('span', 'hm-glyph', glyph), h('b', null, name), h('span', 'hm-agtext', text));
        }));
      }
      const log = sessionLog.slice(-4).reverse();
      const rs = log.map((e) => e.at + e.kind + e.id).join('|');
      if (rs !== recSig) {
        recSig = rs;
        recent.replaceChildren(...(log.length ? log.map((e) => h('div', 'hm-ev ' + e.kind, h('span', 'hm-ev-t', new Date(e.at).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })), h('span', 'ai-ev-d'),
          h('span', null, h('b', null, e.name || (e.tool === 'codex' ? T.codex : T.claude)), ' ' + (A.ev[e.kind] || e.kind)))) : [h('div', 'hm-none', T.noRecent)]));
      }
    };

    const paintMedia = () => {
      const m = media, has = !!m?.available;
      npEmpty.hidden = has; npBody.hidden = !has;
      if (has) {
        setText(title, m.title || '—'); setText(artist, m.artist || ''); setText(album, m.album || '');
        if (m.artId && m.artId !== artId) { artId = m.artId; art.src = `/agent/api/media/art?id=${m.artId}`; }
        if (!m.artId) { artId = 0; art.removeAttribute('src'); }
        art.hidden = !m.artId; artPh.hidden = !!m.artId;
        const playing = m.state === 'playing';
        setText(state, playing ? (es ? 'Reproduciendo' : 'Playing') : (es ? 'En pausa' : 'Paused'));
        const ic = bPlay.firstChild; if (ic.dataset.icon !== (playing ? 'pause' : 'play')) bPlay.replaceChildren(icon(playing ? 'pause' : 'play'));
        bPlay.setAttribute('aria-label', playing ? T.pause : T.play);
        const en = !!m.controlsEnabled; bPlay.disabled = !en || !m.canPlayPause; bNext.disabled = !en || !m.canNext; bPrev.disabled = !en || !m.canPrev;
      }
      const a = audio, ok = !!a?.available && !!a.output;
      volRow.hidden = !ok;
      if (!ok) return;
      if (!masterDrag || Date.now() - masterDrag > 1500) { vol.value = a.output.volume; setText(volV, a.output.volume + '%'); masterDrag = 0; }
      vol.disabled = !a.controlsEnabled; bMute.disabled = !a.controlsEnabled; bMute.classList.toggle('on', a.output.muted);
      const want = a.output.muted ? 'volume-x' : 'volume-2'; if (bMute.firstChild.dataset.icon !== want) bMute.replaceChildren(icon(want));
      bMute.setAttribute('aria-label', a.output.muted ? T.unmute : T.mute);
    };

    let qSig = '';
    const launch = (item, el) => {
      el.classList.add('busy');
      send('/quick/launch', { id: item.id }).then((st) => {
        el.classList.remove('busy');
        setText(qNote, st === 200 ? T.opening + ' ' + item.name : st === 202 ? item.name + ' ' + T.running : st === 429 ? T.tooFast : st === 409 ? T.unavailable : T.failed);
        clearTimeout(qNote._t); qNote._t = setTimeout(() => setText(qNote, ''), 2500);
      });
    };
    const paintQuick = () => {
      const hq = quick?.home || {};
      const items = quick?.enabled ? (quick.items || []).filter((i) => i.home).slice(0, 6) : [];
      const live = obs?.state === 'connected' && obs.controlsEnabled;
      const scenes = hq.scenes && live ? (obs.scenes || []) : [];
      const mics = hq.mics && live ? (obs.mics || []) : [];
      const master = hq.masterMute && audio?.available && audio.output && audio.controlsEnabled ? audio.output : null;
      const sig = JSON.stringify([items, scenes, obs?.scene, mics, !!master, master?.muted, es]);
      if (sig === qSig) return;
      qSig = sig;
      const groups = [];
      if (items.length) groups.push(h('div', 'hm-qg', h('small', null, T.apps), h('div', 'hm-qrow', ...items.map((i) => {
        const b = h('button', 'hm-app'); b.type = 'button'; b.disabled = !i.available;
        b.append(i.hasIcon ? Object.assign(h('img', 'hm-appicon'), { src: `/agent/api/quick/icon?id=${i.id}`, alt: '' }) : h('span', 'hm-appicon ph', (i.name || '?')[0].toUpperCase()), h('span', null, i.name));
        b.onclick = () => launch(i, b); return b;
      }))));
      if (scenes.length) groups.push(h('div', 'hm-qg', h('small', null, T.scene), h('div', 'hm-qrow', ...scenes.slice(0, 8).map((s) => {
        const b = h('button', 'hm-chip' + (s === obs.scene ? ' cur' : ''), s); b.type = 'button';
        b.onclick = () => { obs.scene = s; qSig = ''; paintQuick(); send('/obs/scene', { scene: s }).then(() => poll('o', true)); }; return b;
      }))));
      if (mics.length || master) groups.push(h('div', 'hm-qg', h('small', null, T.audio), h('div', 'hm-qrow',
        ...mics.map((m) => { const b = h('button', 'hm-chip mic' + (m.muted ? ' muted' : ''), icon(m.muted ? 'mic-off' : 'volume-2'), h('span', null, m.name)); b.type = 'button';
          b.onclick = () => { m.muted = !m.muted; qSig = ''; paintQuick(); send('/obs/mic', { name: m.name, muted: !!m.muted }).then(() => poll('o', true)); }; return b; }),
        ...(master ? [Object.assign(h('button', 'hm-chip mic' + (master.muted ? ' muted' : ''), icon(master.muted ? 'volume-x' : 'volume-2'), h('span', null, es ? 'Volumen general' : 'Master volume')), { type: 'button', onclick: muteMaster })] : []))));
      quickBox.replaceChildren(h('div', 'hm-ct', h('b', null, T.quick), qNote), ...(groups.length ? groups : [h('div', 'hm-none', T.quickEmpty)]));
    };

    const paint = () => { paintSystem(); paintAgents(); paintMedia(); paintQuick(); };
    paint();
    return { update(kind) { if (kind === 'tick') { poll('m'); poll('a'); poll('o'); poll('q'); } paint(); } };
  },
};
