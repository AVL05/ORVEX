/* Inicio modular: rejilla 12×6 sin solapes, arrastrar (con intercambio), redimensionar, tamaños S/M/L, catálogo y guardado en localStorage aislado. */
(function () {
  const { $, $$, ic, esc, logo, S, sessions, STATUS, AGENT, fmtDur, nowHM, dateLong, spark, series, mmss, TRACK, chart, na } = J;
  const COLS = 12, ROWS = 6, GAP = 8, KEY = 'orvex.proto.home.v1', LEGACY = 'jarvis2.proto.home.v1';
  const DEFAULT = [
    { id: 'w1', type: 'clock', x: 0, y: 0, w: 3, h: 2 },
    { id: 'w2', type: 'approvals', x: 0, y: 2, w: 3, h: 2 },
    { id: 'w3', type: 'network', x: 0, y: 4, w: 3, h: 2 },
    { id: 'w4', type: 'agents', x: 3, y: 0, w: 5, h: 6 },
    { id: 'w5', type: 'spotify', x: 8, y: 0, w: 4, h: 3 },
    { id: 'w6', type: 'hardware', x: 8, y: 3, w: 4, h: 3 }
  ];
  let layout, saved, msg = '', notice = '';
  const clone = (x) => JSON.parse(JSON.stringify(x));

  /* Carga no destructiva: nunca se descarta un widget guardado; si no cabe tal cual se recoloca o se aparca (parked). */
  function load() {
    let v = null;
    try { v = JSON.parse(localStorage.getItem(KEY) || localStorage.getItem(LEGACY)); } catch (e) {}
    if (!Array.isArray(v) || !v.length) return clone(DEFAULT);
    const out = [];
    v.forEach((it, i) => {
      const d = DEFS[it.type]; const w = +it.w || 3, h = +it.h || 2, x = +it.x || 0, y = +it.y || 0;
      const item = { id: String(it.id || 'w' + i), type: it.type, x, y, w, h };
      if (!d) { item.unknown = true; }
      out.push(item);
    });
    const placed = [];
    out.forEach((it) => {
      const ok = (x, y, w, h) => x >= 0 && y >= 0 && x + w <= COLS && y + h <= ROWS && !placed.some((o) => x < o.x + o.w && o.x < x + w && y < o.y + o.h && o.y < y + h);
      if (ok(it.x, it.y, it.w, it.h)) { placed.push(it); return; }
      let best = null, bd = 1e9;
      for (let x = 0; x + it.w <= COLS; x++) for (let y = 0; y + it.h <= ROWS; y++) if (ok(x, y, it.w, it.h)) { const d = (x - it.x) ** 2 + (y - it.y) ** 2; if (d < bd) { bd = d; best = [x, y]; } }
      if (best) { it.x = best[0]; it.y = best[1]; placed.push(it); notice = 'Se recolocaron widgets guardados que no cabían'; } else { it.parked = true; placed.push(it); notice = 'Hay widgets guardados sin hueco: se conservan aparcados'; }
    });
    return placed;
  }

  const cpu = series(11, 60, 38, 14), gpu = series(5, 60, 52, 18), net = series(9, 60, 14, 12);
  const art = (sz) => `<div class="art" style="width:${sz}px;height:${sz}px" title="Carátula de demostración"><i></i></div>`;
  const bar = (l, v, extra = '', cls = '') => `<div class="hw"><span class="sec">${l}</span><div class="bar ${cls}"><i style="width:${v}%"></i></div><span class="mono-num">${v}<small>%</small></span>${extra ? `<span class="muted hwm nowrap">${extra}</span>` : ''}</div>`;
  const legend = (items) => `<div class="legend">${items.map((i) => `<span><i style="background:${i[1]}"></i>${i[0]}</span>`).join('')}</div>`;

  const DEFS = {
    clock: { name: 'Reloj y fecha', desc: 'Hora y fecha actuales', icon: 'clock', sizes: { S: [2, 2], M: [3, 2], L: [4, 3] }, min: [2, 1], render: (w, h) =>
      `<div class="clockw"><div class="time" data-live="clock" style="font-size:${w >= 4 ? 96 : w >= 3 ? 64 : 44}px">${nowHM()}</div><div class="sub" data-live="date">${dateLong()}</div></div>` },
    agents: { name: 'Agentes', desc: 'Sesiones de Claude Code y Codex', icon: 'bot', sizes: { S: [4, 2], M: [5, 4], L: [5, 6] }, min: [3, 2], render: (w, h) => {
      const L = sessions().slice().sort((a, b) => (b.st === 'await') - (a.st === 'await'));
      if (!L.length) return `<div class="empty"><div class="big">Sin sesiones activas</div><div>Abre Claude Code o Codex en el PC.</div></div>`;
      const aw = L.filter((s) => s.st === 'await').length, wk = L.filter((s) => s.st === 'work').length;
      const two = h >= 4, rowH = two ? 74 : 54, rows = Math.max(1, Math.floor((h * 106 - 84 - (h >= 5 ? 120 : 0)) / (rowH + 6)));
      return `<div class="row" style="gap:6px;flex-wrap:wrap"><span class="chip run">${wk} trabajando</span>${aw ? `<span class="chip warn">${aw} te necesita</span>` : ''}<span class="chip off nodot">${L.length} sesiones</span></div>
      <div class="col" style="gap:6px;overflow:hidden">${L.slice(0, rows).map((s) => `<button class="srow ${s.st === 'await' ? 'pend' : ''}" data-act="session:${s.id}">${logo(s.ag, 32)}<span class="grow"><b class="nowrap" style="display:block">${esc(s.proj)}</b>${two ? `<span class="sub clamp2" style="display:block">${esc(s.title)}</span>` : ''}</span><span class="chip ${STATUS[s.st][1]}">${STATUS[s.st][0]}</span></button>`).join('')}</div>${L.length > rows ? `<div class="muted" style="font-size:12px">+${L.length - rows} más en Agentes</div>` : ''}
      ${h >= 5 ? `<div class="up" style="margin-top:auto">Actividad reciente</div>${[['15:38', 'phonebox pide permiso para un comando', 'warn'], ['15:36', 'phonebox editó los tests de transporte', 'run'], ['15:26', 'dotfiles editó lsp.lua', 'run']].map((t) => `<div class="row sub" style="gap:10px"><span class="muted mono-num">${t[0]}</span><i class="dot ${t[2]}"></i><span class="nowrap">${t[1]}</span></div>`).join('')}` : ''}` } },
    approvals: { name: 'Aprobaciones', desc: 'Solicitudes pendientes de revisar', icon: 'shield-check', sizes: { S: [3, 1], M: [3, 2], L: [4, 3] }, min: [2, 1], render: (w, h) => {
      const n = S.agentsActive && S.approvals.s1 === 'pending' && S.pending ? 1 : 0;
      if (!n) return `<div class="row" style="gap:12px"><div class="xl mono-num muted">0</div><div class="grow"><b>Sin pendientes</b>${h >= 2 ? `<div class="sub">Todo al día</div>` : ''}</div></div>`;
      return `<div class="row" style="gap:10px"><div class="big mono-num" style="color:var(--warn);font-size:34px">1</div><div class="grow"><b>Pendiente</b><div class="sub nowrap">phonebox · Claude Code</div></div><button class="btn sm primary" data-act="approval">Revisar</button></div>${h >= 2 ? `<div class="code mini nowrap"><span class="p">$ </span>dotnet test …PilotUsbTransport</div><div class="muted" style="font-size:12px">Solicitud hace 48 s · solo se aprueba una vez</div>` : ''}` } },
    hardware: { name: 'Hardware', desc: 'CPU, GPU, RAM, VRAM y temperaturas', icon: 'cpu', sizes: { S: [3, 2], M: [4, 3], L: [4, 4] }, min: [3, 2], render: (w, h) =>
      `<div class="col" style="gap:${h >= 3 ? 9 : 6}px">${bar('CPU', 38, h >= 4 ? 'Ryzen 7 5800X' : '')}${bar('GPU', 52, h >= 4 ? 'RTX 3060 12 GB' : '')}${h >= 3 ? bar('RAM', 71, h >= 4 ? '22,7 de 32 GB' : '') + bar('VRAM', 64, h >= 4 ? '7,7 de 12 GB' : '') : ''}</div>${h >= 3 ? `<div class="legend" style="margin-top:2px"><span><i style="background:#A1A1AA"></i>CPU</span><span><i style="background:#A78BFA"></i>GPU</span><span class="muted">% de uso · 60 s</span></div>${chart({ h: 60, yMax: 100, unit: '%', yTicks: 2, xl: ['-60 s', 'ahora'], series: [{ data: cpu, color: '#A1A1AA' }, { data: gpu, color: '#A78BFA', fill: true }] })}<div class="row sub" style="gap:14px;flex-wrap:wrap"><span>CPU 62 °C</span><span>GPU 68 °C</span></div>` : ''}` },
    spotify: { name: 'Spotify', desc: 'Reproducción y controles', icon: 'music', sizes: { S: [3, 2], M: [4, 3], L: [4, 4] }, min: [3, 2], render: (w, h) => {
      const pct = Math.round(S.media.pos / S.media.dur * 100);
      const ctrl = `<div class="row" style="gap:6px;justify-content:center"><button class="iconbtn" data-act="media:prev" aria-label="Anterior">${ic('skip-back')}</button><button class="iconbtn play" data-act="media:toggle" aria-label="${S.playing ? 'Pausa' : 'Reproducir'}">${ic(S.playing ? 'pause' : 'play')}</button><button class="iconbtn" data-act="media:next" aria-label="Siguiente">${ic('skip-forward')}</button></div>`;
      const prog = `<div class="bar" style="margin-top:2px"><i style="width:${pct}%;background:var(--spotify)"></i></div><div class="row sub mono-num" style="font-size:12px"><span data-live="pos">${mmss(S.media.pos)}</span><span class="spacer"></span><span>${mmss(S.media.dur)}</span></div>`;
      if (h < 3) return `<div class="row" style="gap:10px">${art(52)}<div class="grow"><b class="nowrap" style="display:block">${TRACK.title}</b><span class="sub nowrap" style="display:block">${TRACK.artist}</span></div>${ctrl}</div>`;
      return `<div class="row" style="gap:14px;align-items:flex-start">${art(h >= 4 ? 170 : 160)}<div class="grow col" style="gap:2px"><b class="nowrap" style="font-size:16px">${TRACK.title}</b><span class="sub nowrap">${TRACK.artist}</span><span class="muted nowrap" style="font-size:12px">${TRACK.album}</span><span style="margin-top:8px">${ctrl}</span></div></div><div style="margin-top:auto">${prog}</div>` } },
    network: { name: 'Red', desc: 'Enlace con la tablet, Internet y caudal', icon: 'network', sizes: { S: [3, 1], M: [3, 2], L: [4, 3] }, min: [2, 1], render: (w, h) =>
      `<div class="kv3"><span class="up">Enlace PC↔tablet</span><span><span class="chip ok">USB</span> <b class="mono-num">4 ms</b></span><span class="up">Internet</span><span><b class="mono-num">13 ms</b> <span class="muted">ping</span></span></div>${h >= 2 ? `<div class="row sub" style="gap:12px"><span>${ic('arrow-down', 'sm')} <b class="mono-num">1,2</b> MB/s</span><span>${ic('arrow-up', 'sm')} <b class="mono-num">0,3</b> MB/s</span></div>${h >= 3 ? `<div class="up">Caudal de Internet · MB/s · 60 s</div>` : ''}${chart({ h: h >= 3 ? 70 : 34, yMax: 40, yTicks: h >= 3 ? 2 : 1, xl: h >= 3 ? ['-60 s', 'ahora'] : [], series: [{ data: net, color: '#22C55E', fill: true }] })}` : ''}` },
    shortcuts: { name: 'Accesos rápidos', desc: 'Lanzador de aplicaciones aprobadas (opcional)', icon: 'rocket', sizes: { S: [3, 2], M: [4, 2], L: [6, 3] }, min: [3, 1], render: (w, h) => {
      const apps = [['spotify', 'Spotify'], ['obs', 'OBS Studio'], ['code', 'VS Code', 'terminal'], ['steam', 'Steam', 'gamepad-2'], ['exp', 'Archivos', 'folder-open']];
      return `<div class="apps">${apps.map((a) => `<button class="app" data-act="launch:${a[1]}">${a[2] ? `<span class="logo" style="--sz:30px">${ic(a[2], 'sm')}</span>` : logo(a[0], 30)}<span class="nowrap">${a[1]}</span></button>`).join('')}</div>` } },
    obs: { name: 'OBS Studio', desc: 'Escena y fuentes de audio (opcional)', icon: 'radio', sizes: { S: [3, 2], M: [4, 3], L: [4, 3] }, min: [3, 2], render: (w, h) => {
      if (!S.obs) return `<div class="row"><span class="chip off">OBS no conectado</span></div><div class="sub">Abre OBS en el PC.</div>`;
      return `<div class="row"><span class="chip ok">Conectado</span><span class="sub nowrap">Escena: <b style="color:var(--text)">${esc(S.obsState.scene)}</b></span></div>${h >= 3 ? `<div class="row" style="flex-wrap:wrap;gap:6px">${S.obsState.scenes.slice(0, 3).map((s) => `<button class="pill ${s === S.obsState.scene ? 'on' : ''}" data-act="scene:${s}">${esc(s)}</button>`).join('')}</div>` : ''}` } },
    volume: { name: 'Volumen general', desc: 'Volumen y silencio de la salida de Windows', icon: 'volume-2', sizes: { S: [3, 1], M: [4, 1], L: [4, 2] }, min: [3, 1], render: (w, h) => {
      const dev = S.media.outs.find((o) => o.id === S.media.out);
      return `<div class="row"><button class="iconbtn ${S.media.muted ? 'muted-on' : ''}" data-act="mute" aria-label="Silenciar">${ic(S.media.muted ? 'volume-x' : 'volume-2')}</button><input class="range" type="range" min="0" max="100" value="${S.media.vol}" data-act="vol" style="--p:${S.media.vol}%" aria-label="Volumen general"><b class="mono-num" style="width:48px;text-align:right">${S.media.vol}%</b></div>${h >= 2 ? `<div class="sub nowrap">${ic('monitor', 'sm')} ${esc(dev.n)}</div>` : ''}` } },
    mic: { name: 'Micrófono', desc: 'Silenciar y vigilar el micrófono de Windows (opcional)', icon: 'mic', sizes: { S: [3, 1], M: [3, 2], L: [4, 2] }, min: [3, 1], render: (w, h) => {
      const m = S.media, dev = m.ins.find((i) => i.id === m.inp);
      return `<div class="row"><button class="iconbtn ${m.inMuted ? 'muted-on' : ''}" data-act="inmute" aria-label="${m.inMuted ? 'Activar micrófono' : 'Silenciar micrófono'}">${ic(m.inMuted ? 'mic-off' : 'mic')}</button><div class="grow col" style="gap:4px"><span class="meter ${m.inMuted ? 'off' : ''}"><i data-meter style="width:${m.inMuted ? 0 : 46}%"></i></span>${h >= 2 ? `<span class="sub nowrap">${esc(dev.n)}</span>` : ''}</div><span class="chip ${m.inMuted ? 'err' : 'ok'}">${m.inMuted ? 'Silenciado' : 'Activo'}</span></div>` } },
    battery: { name: 'Batería de la tablet', desc: 'Nivel y carga de la tablet (opcional)', icon: 'battery-full', sizes: { S: [3, 1], M: [3, 2], L: [4, 2] }, min: [2, 1], render: (w, h) => {
      const b = S.battery;
      return `<div class="row" style="gap:12px">${ic(J.bat(b), 'lg')}<span class="big mono-num">${b.pct}<small>%</small></span><span class="chip ${b.charging ? 'ok' : b.pct < 20 ? 'err' : 'off'}">${b.charging ? 'Cargando' : 'En batería'}</span></div>${h >= 2 ? `<div class="bar ${b.pct < 20 && !b.charging ? 'err' : 'ok'}"><i style="width:${b.pct}%"></i></div><div class="sub">${b.charging ? 'Por USB desde el PC' : 'Sin cargador conectado'} · dato simulado</div>` : ''}` } },
    gaming: { name: 'Resumen de gaming', desc: 'FPS y juego actual (opcional)', icon: 'gamepad-2', sizes: { S: [3, 2], M: [4, 2], L: [4, 3] }, min: [3, 2], render: (w, h) => {
      if (S.game !== 'active') return `<div class="sub">${S.game === 'idle' ? 'Sin juego en ejecución' : 'Colector de FPS no disponible'}</div>`;
      return `<div class="row" style="align-items:baseline;gap:8px"><span class="xl mono-num" style="color:var(--ok)">142</span><span class="sub">FPS</span><span class="sub nowrap" style="margin-left:auto">Cities: Skylines II</span></div><div class="row sub" style="gap:14px;flex-wrap:wrap"><span>Media <b class="mono-num">132</b></span><span>1% low <b class="mono-num">96</b></span><span>7,0 ms</span></div>${h >= 3 ? `<div class="up">Frametime · ms · 30 s</div>${chart({ h: 50, yMax: 24, yTicks: 2, xl: ['-30 s', 'ahora'], series: [{ data: series(41, 60, 7, 1.5), color: '#22C55E', fill: true }] })}<div class="sub">Sesión: 1 h 12 min</div>` : `<div class="sub">Sesión: 1 h 12 min</div>`}` } }
  };
  J.HOME_DEFS = DEFS;
  layout = load(); saved = JSON.stringify(layout);

  const vis = () => layout.filter((l) => !l.parked);
  const fits = (it, x, y, w, h, ig) => x >= 0 && y >= 0 && x + w <= COLS && y + h <= ROWS && !vis().some((o) => o.id !== ig && x < o.x + o.w && o.x < x + w && y < o.y + o.h && o.y < y + h);
  function nearest(it, w, h, tx, ty) {
    let best = null, bd = 1e9;
    for (let x = 0; x + w <= COLS; x++) for (let y = 0; y + h <= ROWS; y++) if (fits(it, x, y, w, h, it.id)) { const d = (x - tx) ** 2 + (y - ty) ** 2; if (d < bd) { bd = d; best = [x, y]; } }
    return best;
  }

  function render() {
    const g = $('#hgrid'); if (!g) return;
    g.classList.toggle('editing', S.editing);
    g.innerHTML = vis().map((it) => {
      const d = DEFS[it.type];
      if (!d) return `<section class="card w" data-id="${it.id}" style="grid-column:${it.x + 1}/span ${it.w};grid-row:${it.y + 1}/span ${it.h}"><div class="empty"><b>Widget no disponible</b><span class="sub">«${esc(it.type)}» se conserva en tu diseño</span></div>${echrome(it, { name: it.type, sizes: {} })}</section>`;
      return `<section class="card w" data-id="${it.id}" style="grid-column:${it.x + 1}/span ${it.w};grid-row:${it.y + 1}/span ${it.h}">
        <div class="card-h">${ic(d.icon, 'sm')}<span class="t">${d.name}</span><span class="r">${it.type === 'agents' ? `<button class="btn ghost sm" data-act="goto:agents" style="min-height:28px;padding:0 6px" aria-label="Abrir Agentes">${ic('chevron-right', 'sm')}</button>` : ''}</span></div>
        <div class="wb" data-w="${it.w}" data-h="${it.h}">${d.render(it.w, it.h)}</div>${echrome(it, d)}</section>`;
    }).join('') + (!vis().length ? `<div class="empty" style="grid-column:1/-1;grid-row:1/-1"><div class="big">Inicio vacío</div><div>Pulsa «Añadir widget» para empezar.</div></div>` : '');
    const bar = $('#editbar'); if (bar) bar.innerHTML = editbar();
    renderCatalog(); J.fit(g);
  }
  const echrome = (it, d) => {
    const sizes = Object.entries(d.sizes || {}).map(([k, v]) => `<button class="${v[0] === it.w && v[1] === it.h ? 'on' : ''}" data-act="size:${it.id}:${k}" aria-label="Tamaño ${k}, ${v[0]} por ${v[1]}" title="${v[0]}×${v[1]}">${k}<small>${v[0]}×${v[1]}</small></button>`).join('');
    return `<div class="echrome"><span class="eh">${ic('grip', 'sm')}<b>${d.name}</b><span class="muted mono-num">${it.w}×${it.h}</span></span><span class="seg" role="group" aria-label="Tamaños">${sizes}</span><button class="iconbtn rm" data-act="remove:${it.id}" aria-label="Quitar ${d.name}">${ic('x')}</button><span class="rs" aria-label="Redimensionar" role="img">${ic('move-diagonal-2')}</span></div>`;
  };
  const editbar = () => `<div class="row" style="gap:8px">${msg ? `<span class="chip warn nodot" role="alert">${esc(msg)}</span>` : notice ? `<span class="chip off nodot">${esc(notice)}</span>` : `<span class="up" style="padding:0 8px">Editando Inicio</span>`}
    <button class="btn" data-act="catalog">${ic('plus')}Añadir widget</button><button class="btn" data-act="restore">${ic('rotate-ccw')}Restaurar</button><button class="btn ghost" data-act="edit-cancel">Cancelar</button><button class="btn primary" data-act="edit-save">${ic('save')}Guardar</button></div>`;
  function renderCatalog() {
    const c = $('#catalog'); if (!c) return;
    c.classList.toggle('open', S.catalogOpen && S.editing);
    c.innerHTML = `<div class="row" style="margin-bottom:8px"><b class="up">Catálogo de widgets</b><button class="iconbtn" style="margin-left:auto" data-act="catalog-close" aria-label="Cerrar catálogo">${ic('x')}</button></div><div class="col" style="gap:6px">${Object.entries(DEFS).map(([k, d]) => {
      const n = vis().filter((l) => l.type === k).length;
      return `<div class="cat"><span class="logo" style="--sz:36px">${ic(d.icon)}</span><div class="grow"><b class="nowrap" style="display:block">${d.name}${n ? ` <span class="muted" style="font-weight:400">×${n}</span>` : ''}</b><div class="sub clamp2" style="font-size:12px">${d.desc}</div></div><span class="seg" role="group" aria-label="Añadir ${d.name}">${Object.entries(d.sizes).map(([s, v]) => `<button data-act="add:${k}:${s}" aria-label="Añadir ${d.name} tamaño ${s}, ${v[0]} por ${v[1]}">${s}<small>${v[0]}×${v[1]}</small></button>`).join('')}</span></div>`; }).join('')}</div>`;
  }
  function add(type, k = 'M') {
    const d = DEFS[type]; const order = [k, ...['M', 'S', 'L'].filter((x) => x !== k)];
    for (const s of order) {
      const [w, h] = d.sizes[s] || d.sizes.M;
      for (let y = 0; y + h <= ROWS; y++) for (let x = 0; x + w <= COLS; x++) if (fits(null, x, y, w, h)) { layout.push({ id: 'w' + Date.now().toString(36) + layout.length, type, x, y, w, h }); msg = s !== k ? `Añadido en tamaño ${s}: no cabía ${k}` : ''; render(); if (msg) flash(msg); return; }
    }
    flash('No hay espacio libre: quita o reduce un widget');
  }
  function flash(t) { msg = t; const b = $('#editbar'); if (b) b.innerHTML = editbar(); clearTimeout(flash.t); flash.t = setTimeout(() => { msg = ''; const b2 = $('#editbar'); if (b2) b2.innerHTML = editbar(); }, 3600); }
  function setSize(id, k) {
    const it = layout.find((l) => l.id === id), [w, h] = DEFS[it.type].sizes[k];
    const p = fits(it, it.x, it.y, w, h, id) ? [it.x, it.y] : nearest(it, w, h, it.x, it.y);
    if (!p) return flash(`No cabe en ${w}×${h} sin solapar otro widget`);
    Object.assign(it, { x: p[0], y: p[1], w, h }); render();
  }

  /* arrastrar / redimensionar */
  function metrics() { const r = $('#hgrid').getBoundingClientRect(); return { r, cw: (r.width - GAP * (COLS - 1)) / COLS, ch: (r.height - GAP * (ROWS - 1)) / ROWS }; }
  function ghost(x, y, w, h, ok = true, label = '') { let g = $('#hgrid .dropghost'); if (!g) { g = document.createElement('div'); g.className = 'dropghost'; $('#hgrid').appendChild(g); } g.style.cssText = `grid-column:${x + 1}/span ${w};grid-row:${y + 1}/span ${h}`; g.classList.toggle('bad', !ok); g.textContent = label || `${w}×${h}`; }
  const unghost = () => { const g = $('#hgrid .dropghost'); if (g) g.remove(); };
  function pointerdown(e) {
    if (!S.editing) return;
    const el = e.target.closest('.w'); if (!el || e.target.closest('button')) return;
    const it = layout.find((l) => l.id === el.dataset.id), m = metrics();
    const resizing = !!e.target.closest('.rs');
    const sx = e.clientX, sy = e.clientY; let tgt = [it.x, it.y, it.w, it.h], swap = null;
    el.setPointerCapture(e.pointerId); el.classList.add('drag'); e.preventDefault();
    const mv = (ev) => {
      const dx = ev.clientX - sx, dy = ev.clientY - sy; swap = null;
      if (resizing) {
        const d = DEFS[it.type] || { min: [2, 1] };
        const w = Math.max(d.min[0], Math.min(COLS - it.x, Math.round((it.w * (m.cw + GAP) + dx) / (m.cw + GAP))));
        const h = Math.max(d.min[1], Math.min(ROWS - it.y, Math.round((it.h * (m.ch + GAP) + dy) / (m.ch + GAP))));
        if (fits(it, it.x, it.y, w, h, it.id)) { tgt = [it.x, it.y, w, h]; ghost(it.x, it.y, w, h); } else ghost(it.x, it.y, w, h, false, `${w}×${h} · no cabe`);
      } else {
        el.style.transform = `translate(${dx}px,${dy}px)`;
        const tx = Math.max(0, Math.min(COLS - it.w, Math.round(it.x + dx / (m.cw + GAP)))), ty = Math.max(0, Math.min(ROWS - it.h, Math.round(it.y + dy / (m.ch + GAP))));
        if (fits(it, tx, ty, it.w, it.h, it.id)) { tgt = [tx, ty, it.w, it.h]; ghost(tx, ty, it.w, it.h); return; }
        const over = vis().filter((o) => o.id !== it.id && tx < o.x + o.w && o.x < tx + it.w && ty < o.y + o.h && o.y < ty + it.h);
        if (over.length === 1 && over[0].w === it.w && over[0].h === it.h) { swap = over[0]; tgt = [over[0].x, over[0].y, it.w, it.h]; ghost(over[0].x, over[0].y, it.w, it.h, true, 'intercambiar'); return; }
        const p = nearest(it, it.w, it.h, tx, ty);
        if (p) { tgt = [p[0], p[1], it.w, it.h]; ghost(p[0], p[1], it.w, it.h); } else ghost(tx, ty, it.w, it.h, false, 'sin hueco');
      }
    };
    const up = () => { el.removeEventListener('pointermove', mv); el.removeEventListener('pointerup', up); el.removeEventListener('pointercancel', up); unghost(); if (swap) { swap.x = it.x; swap.y = it.y; } [it.x, it.y, it.w, it.h] = tgt; render(); };
    el.addEventListener('pointermove', mv); el.addEventListener('pointerup', up); el.addEventListener('pointercancel', up);
  }

  const A = {
    'edit': () => { S.editing = true; saved = JSON.stringify(layout); S.catalogOpen = false; msg = ''; J.refresh(); },
    'edit-save': () => { localStorage.setItem(KEY, JSON.stringify(layout)); S.editing = false; S.catalogOpen = false; notice = ''; J.toast({ srcKey: 'orvex', msg: 'Diseño de Inicio guardado (prototipo)', kind: 'info', ttl: 2400 }); J.refresh(); },
    'edit-cancel': () => { layout = JSON.parse(saved); S.editing = false; S.catalogOpen = false; msg = ''; J.refresh(); },
    'restore': () => { layout = clone(DEFAULT); notice = ''; render(); flash('Diseño por defecto restaurado · pulsa Guardar para conservarlo'); },
    'catalog': () => { S.catalogOpen = !S.catalogOpen; renderCatalog(); },
    'catalog-close': () => { S.catalogOpen = false; renderCatalog(); },
    'add': (a) => add(a[0], a[1] || 'M'),
    'remove': (a) => { layout = layout.filter((l) => l.id !== a[0]); render(); },
    'size': (a) => setSize(a[0], a[1])
  };
  J.home = { layout: () => layout, render, A, pointerdown, isEditing: () => S.editing, reset: () => { layout = clone(DEFAULT); localStorage.removeItem(KEY); notice = ''; render(); }, key: KEY, add: (t, k) => add(t, k) };
  J.homeScreen = () => `<div id="hgrid" class="hgrid"></div><div id="editbar" class="editbar"></div><aside id="catalog" class="catalog" aria-label="Catálogo de widgets"></aside>`;
})();
