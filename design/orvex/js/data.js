/* ORVEX prototype · estado de demostración y utilidades. NO se conecta a nada real. */
(function () {
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => [...r.querySelectorAll(s)];
  const ic = (n, c = '') => `<svg class="i ${c}" viewBox="0 0 24 24" aria-hidden="true">${(window.LUCIDE || {})[n] || ''}</svg>`;
  const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

  /* Logos: Claude Code, Spotify y OBS son marcas reales (simple-icons, CC0). Codex: sin logo oficial verificado → icono neutro temporal. */
  function logo(kind, sz = 36) {
    const st = `--sz:${sz}px;`;
    if (kind === 'claude') return `<span class="logo" style="${st}--bg-b:rgba(217,119,87,.14);--fg-b:#D97757" title="Claude Code"><svg viewBox="0 0 24 24"><path d="${BRAND.claudecode}"/></svg></span>`;
    if (kind === 'spotify') return `<span class="logo" style="${st}--bg-b:rgba(29,185,84,.14);--fg-b:#1DB954" title="Spotify"><svg viewBox="0 0 24 24"><path d="${BRAND.spotify}"/></svg></span>`;
    if (kind === 'obs') return `<span class="logo" style="${st}--bg-b:#302E31;--fg-b:#E4E4E7" title="OBS Studio"><svg viewBox="0 0 24 24"><path d="${BRAND.obsstudio}"/></svg></span>`;
    if (kind === 'codex') return `<span class="logo pending" style="${st}" title="Codex · icono neutro temporal (logo oficial sin verificar, ver DESIGN-ASSETS.md)"><svg viewBox="0 0 24 24">${LUCIDE.terminal}</svg></span>`;
    return '';
  }

  /* PRNG determinista para series de demostración */
  function prng(seed) { let s = seed >>> 0; return () => ((s = (s * 1664525 + 1013904223) >>> 0) / 4294967296); }
  function series(seed, n, base, amp, drift = 0) {
    const r = prng(seed); let v = base; const out = [];
    for (let i = 0; i < n; i++) { v += (r() - 0.5) * amp + (base - v) * 0.12 + drift; out.push(Math.max(0, v)); }
    return out;
  }

  const S = {
    screen: 'home', editing: false, dev: { open: false },
    connected: true, agentsActive: true, pending: true, game: 'active' /* active | idle | nocollector */, playing: true, obs: true,
    selected: 's1', approvalOpen: false, historyOpen: false, catalogOpen: false,
    fAgent: 'all', fStatus: 'all',
    settingsTab: 'dash', wifiPairing: false, obsOpen: null /* null = según conexión */, fps: 144,
    approvals: { s1: 'pending' }, // pending | approved | rejected | expired
    battery: { pct: 78, charging: true },
    prefs: { notifClaude: true, notifCodex: true, notifOrvex: true, dnd: false, dimClock: true, clockBright: 55, brightness: 70, autoDim: true, keepAwake: true, lang: 'es', fontScale: 'normal', usbFallback: true, wifi: false, usbPref: true },
    media: { pos: 107, dur: 217, vol: 62, muted: false, out: 'spk',
      outs: [{ id: 'spk', n: 'Altavoces (Realtek Audio)', ok: true, icon: 'monitor' }, { id: 'hs', n: 'Auriculares (G435 Wireless)', ok: true, icon: 'radio' }, { id: 'hdmi', n: 'Monitor (HDMI)', ok: true, icon: 'monitor' }, { id: 'usbdac', n: 'DAC USB (desconectado)', ok: false, icon: 'usb' }], outDefault: 'spk',
      inp: 'mic1', inVol: 80, inMuted: false,
      ins: [{ id: 'mic1', n: 'Micrófono (G435 Wireless)', ok: true }, { id: 'mic2', n: 'Micrófono (Realtek Audio)', ok: true }, { id: 'cam', n: 'GoPro Hero 12 (audio)', ok: false }], inDefault: 'mic1',
      apps: [{ id: 'spotify', n: 'Spotify', v: 74, m: false, brand: 'spotify' }, { id: 'game', n: 'Cities: Skylines II', v: 55, m: false }, { id: 'discord', n: 'Discord', v: 80, m: false }, { id: 'obs', n: 'OBS Studio', v: 100, m: true, brand: 'obs' }, { id: 'chrome', n: 'Brave', v: 45, m: false }, { id: 'code', n: 'Visual Studio Code', v: 30, m: false }, { id: 'steam', n: 'Steam', v: 60, m: false }, { id: 'sys', n: 'Sonidos del sistema', v: 40, m: false }] },
    obsState: { scene: 'Juego', scenes: ['Juego', 'Charla', 'Pantalla completa', 'Vuelvo enseguida'], mics: [{ n: 'Mic/Aux', m: false }, { n: 'Auriculares', m: true }], streaming: false, recording: true, recSecs: 754 },
    notifs: [], seq: 0, toasts: [],
    t0: Date.now()
  };
  const TRACK = { title: 'Blue in Green', artist: 'Miles Davis', album: 'Kind of Blue' };

  function sessions() {
    if (!S.agentsActive) return [];
    const p = S.pending ? 'await' : 'work';
    return [
      { id: 's1', ag: 'claude', proj: 'phonebox', title: 'Refactor de la adopción de reverse USB y limpieza de reglas antiguas', st: p, dur: 2532, act: S.pending ? 'Espera permiso para ejecutar un comando' : 'Ejecutando tests de PilotUsbTransport', start: '14:52' },
      { id: 's2', ag: 'claude', proj: 'dotfiles', title: 'Migrar la configuración de Neovim a Lua', st: 'work', dur: 1180, act: 'Editando lua/plugins/lsp.lua', start: '15:14' },
      { id: 's3', ag: 'codex', proj: 'api-gateway', title: 'Límite de peticiones por cliente con ventana deslizante', st: 'idle', dur: 4210, act: 'Sin actividad desde hace 6 min', start: '13:47' },
      { id: 's4', ag: 'codex', proj: 'docs-site', title: 'Revisar enlaces rotos de la documentación', st: 'done', dur: 905, act: 'Turno completado: 14 enlaces corregidos', start: '15:02' },
      { id: 's5', ag: 'claude', proj: 'billing-service', title: 'Corregir el redondeo del IVA en facturas rectificativas', st: 'stop', dur: 640, act: 'Interrumpida por el usuario', start: '15:20' },
      { id: 's6', ag: 'claude', proj: 'infra-scripts', title: 'Rotación de registros del servidor', st: 'disc', dur: 3300, act: 'Sin conexión con la sesión', start: '14:19' }
    ];
  }
  const STATUS = { work: ['Trabajando', 'run'], idle: ['Inactiva', 'off'], await: ['Esperando permiso', 'warn'], done: ['Completada', 'ok'], stop: ['Interrumpida', 'stop'], disc: ['Desconectada', 'off'] };
  const AGENT = { claude: 'Claude Code', codex: 'Codex' };
  const REQUEST = { s1: { op: 'Ejecutar comando de shell', cmd: 'dotnet test agent/PhoneBox.Agent.Tests --filter "FullyQualifiedName~PilotUsbTransport"', scope: 'Solo esta solicitud · directorio del proyecto phonebox', since: 'hace 48 s' } };

  const fmtDur = (s) => { const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60); return h ? `${h} h ${String(m).padStart(2, '0')} min` : `${m} min`; };
  const mmss = (s) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
  const hms = (s) => `${String(Math.floor(s / 3600)).padStart(2, '0')}:${mmss(s % 3600)}`;
  const nowHM = () => { const d = new Date(); return String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0'); };
  const DAYS = ['domingo', 'lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado'];
  const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
  const dateLong = () => { const d = new Date(); return `${DAYS[d.getDay()]}, ${d.getDate()} de ${MONTHS[d.getMonth()]}`; };

  /* gráficos SVG sin dependencias */
  function spark(data, w, h, color = 'var(--text-2)', fill = true) {
    const mn = Math.min(...data), mx = Math.max(Math.max(...data), mn + 8), n = data.length;
    const pts = data.map((v, i) => `${(i / (n - 1) * w).toFixed(1)},${(h - 2 - (v - mn) / (mx - mn) * (h - 4)).toFixed(1)}`);
    return `<svg class="chart" viewBox="0 0 ${w} ${h}" preserveAspectRatio="none" style="height:${h}px">${fill ? `<polygon points="0,${h} ${pts.join(' ')} ${w},${h}" fill="${color}" opacity=".12"/>` : ''}<polyline points="${pts.join(' ')}" fill="none" stroke="${color}" stroke-width="1.5" vector-effect="non-scaling-stroke"/></svg>`;
  }
  function lineChart(o) {
    const { w, h, series: ss, yMax, unit = '', xl = [], yTicks = 4, ref } = o;
    const L = unit.length > 2 ? 46 : 34, R = 6, T = 8, B = xl.length ? 18 : 6, pw = w - L - R, ph = h - T - B;
    let g = '';
    for (let i = 0; i <= yTicks; i++) { const y = T + ph - ph * i / yTicks; g += `<line x1="${L}" x2="${w - R}" y1="${y}" y2="${y}" stroke="var(--border)" stroke-width="1"/><text x="${L - 6}" y="${y + 4}" text-anchor="end">${Math.round(yMax * i / yTicks)}${i === yTicks ? unit : ''}</text>`; }
    xl.forEach((t, i) => { const x = L + pw * i / (xl.length - 1); g += `<text x="${x}" y="${h - 3}" text-anchor="${i === 0 ? 'start' : i === xl.length - 1 ? 'end' : 'middle'}">${t}</text>`; });
    if (ref) { const y = T + ph - ph * ref.v / yMax; g += `<line x1="${L}" x2="${w - R}" y1="${y}" y2="${y}" stroke="${ref.c}" stroke-dasharray="4 4" stroke-width="1"/><text x="${w - R - 2}" y="${y - 4}" text-anchor="end" style="fill:${ref.c}">${ref.l}</text>`; }
    ss.forEach((s) => {
      const n = s.data.length;
      const pts = s.data.map((v, i) => `${(L + pw * i / (n - 1)).toFixed(1)},${(T + ph - Math.min(v, yMax) / yMax * ph).toFixed(1)}`);
      if (s.fill) g += `<polygon points="${L},${T + ph} ${pts.join(' ')} ${L + pw},${T + ph}" fill="${s.color}" opacity=".10"/>`;
      g += `<polyline points="${pts.join(' ')}" fill="none" stroke="${s.color}" stroke-width="1.75" stroke-linejoin="round"/>`;
    });
    return `<svg class="chart" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${g}</svg>`;
  }
  /* Gráfico que ocupa todo el hueco disponible: se registra la configuración y J.fit() lo dibuja con el tamaño real del contenedor. */
  const CH = {}; let cid = 0;
  const chart = (o) => { const id = ++cid; CH[id] = o; return `<div class="cfit" data-cid="${id}" style="min-height:${o.h || 90}px"></div>`; };
  const chartReset = () => { for (const k in CH) delete CH[k]; };
  function fit(root = document) {
    $$('.cfit', root).forEach((el) => {
      const o = CH[el.dataset.cid]; if (!o) return;
      const w = Math.floor(el.clientWidth), h = Math.floor(el.clientHeight);
      if (w < 60 || h < 40) return;
      el.innerHTML = lineChart(Object.assign({}, o, { w, h }));
    });
  }
  const na = (t = 'N/D') => `<span class="na" title="No disponible: el dato no se está recibiendo (no es cero)">${t}</span>`;
  const bat = (b) => (b.charging ? 'battery-charging' : b.pct < 20 ? 'battery-low' : b.pct < 60 ? 'battery-medium' : 'battery-full');

  window.J = { $, $$, ic, esc, logo, prng, series, S, TRACK, sessions, STATUS, AGENT, REQUEST, fmtDur, mmss, hms, nowHM, dateLong, spark, lineChart, chart, chartReset, fit, na, bat };
})();
