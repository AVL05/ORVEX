/* Shell: dock, barra superior, enrutado, notificaciones, modo desarrollo, reloj sin conexión y acciones. */
(function () {
  const { $, $$, ic, esc, logo, S, sessions } = J;
  const NAV = [['home', 'Inicio', 'house'], ['agents', 'Agentes', 'bot'], ['system', 'Sistema', 'activity'], ['gaming', 'Gaming', 'gamepad-2'], ['media', 'Multimedia', 'music'], ['settings', 'Ajustes', 'settings']];
  const RENDER = { agents: () => J.agents.screen(), system: () => J.system.sistema(), gaming: () => J.system.gaming(), media: () => J.media.screen(), settings: () => J.settings.screen() };
  const pendingCount = () => (S.agentsActive && S.pending && S.approvals.s1 === 'pending' ? 1 : 0);
  S.toasts = [];

  function boot() {
    $('#app').innerHTML = `<header class="topbar"><span class="wordmark">ORVE<b>X</b></span><span class="demo-badge">DEMOSTRACIÓN · datos ficticios</span><span class="crumb up" id="crumb"></span><span class="spacer"></span><span id="pchip"></span><span id="dndchip"></span><span class="conn" id="conn"></span><button class="iconbtn" id="editbtn" data-act="edit" aria-label="Editar Inicio">${ic('pencil')}</button><button class="iconbtn" data-act="history" aria-label="Notificaciones" id="bellbtn">${ic('bell')}<span class="badge" id="bellbadge"></span></button><button class="iconbtn" data-act="dev-toggle" aria-label="Modo desarrollo" id="devbtn" style="font-size:12px;font-weight:700">DEV</button></header>
      <main>${NAV.map((n) => `<section class="screen" id="scr-${n[0]}" aria-label="${n[1]}"></section>`).join('')}</main>
      <nav class="dock" id="dock" aria-label="Secciones">${NAV.map((n) => `<button data-act="goto:${n[0]}" data-nav="${n[0]}" aria-label="${n[1]}">${ic(n[2], 'lg')}<span>${n[1]}</span>${n[0] === 'agents' ? '<span class="badge" id="dockbadge"></span>' : ''}</button>`).join('')}</nav>
      <div class="scrim" id="approval"></div><div class="toasts" id="toasts" aria-live="polite" aria-atomic="false"></div><aside class="drawer" id="drawer" aria-label="Historial de notificaciones"></aside><aside class="devp" id="dev" aria-label="Modo desarrollo"></aside><div class="clockmode" id="clockmode" aria-live="polite"></div>`;
    $('#scr-home').innerHTML = J.homeScreen();
    refresh(); tickLoop();
  }

  function refresh() {
    const n = pendingCount();
    document.body.classList.toggle('editing', S.editing);
    document.body.dataset.font = S.prefs.fontScale; document.body.classList.toggle('hist', S.historyOpen); document.body.classList.toggle('apv', S.approvalOpen);
    $('#pchip').innerHTML = n ? `<button class="topchip warn" data-act="approval" aria-label="1 solicitud pendiente: revisar">${ic('shield-check', 'sm')}1 pendiente</button>` : '';
    $('#dndchip').innerHTML = S.prefs.dnd ? `<button class="topchip dnd" data-act="pref:dnd" aria-label="No molestar activado: desactivar">${ic('bell-off', 'sm')}No molestar</button>` : '';
    $$('.screen').forEach((s) => s.classList.toggle('active', s.id === 'scr-' + S.screen));
    $$('#dock button').forEach((b) => b.classList.toggle('active', b.dataset.nav === S.screen));
    $('#crumb').textContent = (NAV.find((x) => x[0] === S.screen) || [])[1] || '';
    $('#conn').innerHTML = S.connected ? `<span class="dot ok"></span>USB · 4 ms` : `<span class="dot off"></span>Sin conexión`;
    $('#editbtn').style.display = S.screen === 'home' && !S.editing ? '' : 'none';
    const bb = $('#bellbadge'), unread = S.notifs.filter((x) => !x.read).length; bb.textContent = unread; bb.style.display = unread ? '' : 'none';
    const db = $('#dockbadge'); db.textContent = n; db.style.display = n ? '' : 'none';
    J.chartReset(); if (S.screen === 'home') J.home.render(); else { $('#scr-' + S.screen).innerHTML = RENDER[S.screen](); J.fit($('#scr-' + S.screen)); }
    J.agents.sheet(); drawer(); toasts(); dev(); clock();
  }
  J.refresh = refresh;

  /* ── notificaciones ── */
  const SRC = { claude: 'Claude Code', codex: 'Codex', orvex: 'ORVEX' };
  function toast(o) {
    const key = o.srcKey || (o.src === 'Claude Code' ? 'claude' : o.src === 'Codex' ? 'codex' : 'orvex');
    if ((key === 'claude' && !S.prefs.notifClaude) || (key === 'codex' && !S.prefs.notifCodex) || (key === 'orvex' && !S.prefs.notifOrvex)) return null;
    const n = { id: ++S.seq, key, src: SRC[key], msg: o.msg, kind: o.kind || 'info', detail: o.detail || '', approval: !!o.approval, t: J.nowHM(), read: false, expanded: false };
    S.notifs.unshift(n); if (!S.prefs.dnd) S.toasts.push(n.id);
    if (n.kind !== 'pending') setTimeout(() => { S.toasts = S.toasts.filter((x) => x !== n.id); toasts(); }, o.ttl || 5200);
    refresh(); return n;
  }
  J.toast = toast;
  const KIND = { pending: ['Pendiente', 'warn'], resolved: ['Resuelta', 'ok'], expired: ['Caducada', 'off'], info: ['Info', 'off'] };
  function toasts() {
    const t = $('#toasts'); const list = S.toasts.map((id) => S.notifs.find((n) => n.id === id)).filter(Boolean).slice(-3);
    t.innerHTML = list.map((n) => `<div class="toast ${n.kind === 'pending' ? 'warn' : ''} ${n.expanded ? 'open' : ''}" role="status" data-nid="${n.id}">${n.key === 'orvex' ? `<span class="logo wm" style="--sz:28px;font-weight:700">O</span>` : logo(n.key, 28)}<div class="msg" role="button" tabindex="0" aria-expanded="${n.expanded}" data-act="nopen:${n.id}" style="text-align:left;cursor:pointer"><div class="src">${n.src}${n.kind !== 'info' ? ` · <span style="color:var(--${KIND[n.kind][1] === 'warn' ? 'warn' : KIND[n.kind][1] === 'ok' ? 'ok' : 'text-3'})">${KIND[n.kind][0]}</span>` : ''}</div><div class="tx">${esc(n.msg)}</div>${n.expanded && n.detail ? `<div class="sub" style="margin-top:4px">${esc(n.detail)}</div>` : ''}${n.expanded && n.approval && n.kind === 'pending' ? `<div class="row" style="margin-top:8px"><button class="btn sm primary" data-act="approval">Revisar solicitud</button></div>` : ''}</div><button class="iconbtn" data-act="ndismiss:${n.id}" aria-label="Descartar">${ic('x')}</button></div>`).join('');
  }
  function drawer() {
    const d = $('#drawer'); d.classList.toggle('open', S.historyOpen);
    if (!S.historyOpen) return;
    d.innerHTML = `<div class="row" style="padding:var(--s3) var(--s4);border-bottom:1px solid var(--border)"><b>Historial</b><span class="chip off nodot">${S.notifs.length}</span><button class="btn ghost sm" style="margin-left:auto" data-act="nclear">Limpiar</button><button class="iconbtn" data-act="history" aria-label="Cerrar">${ic('x')}</button></div><div class="body">${S.notifs.length ? S.notifs.map((n) => `<button class="nrow" data-act="nopen:${n.id}">${n.key === 'orvex' ? `<span class="logo wm" style="--sz:32px;font-weight:700">O</span>` : logo(n.key, 32)}<span class="grow"><span class="row" style="gap:6px"><span class="up">${n.src}</span><span class="muted" style="font-size:12px">${n.t}</span></span><span class="sec" style="display:block">${esc(n.msg)}</span></span><span class="chip ${KIND[n.kind][1]}">${KIND[n.kind][0]}</span></button>`).join('') : `<div class="empty"><div>Sin notificaciones</div></div>`}</div>`;
  }

  /* ── modo desarrollo ── */
  function dev() {
    const d = $('#dev'); d.classList.toggle('open', S.dev.open); $('#devbtn').classList.toggle('on', S.dev.open);
    if (!S.dev.open) return;
    const T = (k, l, v) => `<button class="tgl" data-act="devs:${k}" role="switch" aria-checked="${v}"><span class="lbl">${l}</span><span class="switch ${v ? 'on' : ''}"></span></button>`;
    d.innerHTML = `<div class="row"><b>Modo desarrollo</b><span class="chip warn nodot" style="margin-left:auto">solo prototipo</span><button class="iconbtn" data-act="dev-toggle" aria-label="Cerrar">${ic('x')}</button></div><div class="up">Estado simulado</div>
      ${T('connected', 'PC conectado', S.connected)}${T('agentsActive', 'Agentes activos', S.agentsActive)}${T('pending', 'Aprobación pendiente', S.pending)}${T('playing', 'Spotify reproduciendo', S.playing)}${T('obs', 'OBS conectado', S.obs)}${T('charging', 'Tablet cargando', S.battery.charging)}
      <div class="up" style="margin-top:6px">Batería de la tablet</div><span class="seg"><button class="${S.battery.pct === 78 ? 'on' : ''}" data-act="batt:78">78%</button><button class="${S.battery.pct === 15 ? 'on' : ''}" data-act="batt:15">15%</button></span>
      <div class="up" style="margin-top:6px">Gaming</div><span class="seg"><button class="${S.game === 'active' ? 'on' : ''}" data-act="game:active">Activo</button><button class="${S.game === 'idle' ? 'on' : ''}" data-act="game:idle">Inactivo</button><button class="${S.game === 'nocollector' ? 'on' : ''}" data-act="game:nocollector">Sin colector</button></span>
      <div class="up" style="margin-top:6px">Notificaciones</div><div class="col" style="gap:6px"><button class="btn sm" data-act="sim:claude">Claude Code · sesión completada</button><button class="btn sm" data-act="sim:codex">Codex · sesión con error</button><button class="btn sm" data-act="sim:orvex">ORVEX · aviso</button><button class="btn sm" data-act="sim:approval">Solicitud de permiso nueva</button><button class="btn sm" data-act="sim:expire">Caducar solicitud</button></div>
      <button class="btn sm ghost" data-act="devreset" style="margin-top:6px">${ic('rotate-ccw', 'sm')}Restablecer demo</button>`;
  }

  /* ── reloj sin conexión ── */
  function clock() {
    const c = $('#clockmode');
    if (!S.connected) { if (!c.classList.contains('on')) { c.classList.remove('leaving'); c.classList.add('on'); } c.classList.toggle('dim', !!S.prefs.dimClock); c.style.filter = S.prefs.dimClock ? `brightness(${(0.25 + 0.75 * S.prefs.clockBright / 100).toFixed(2)})` : '';
      c.innerHTML = `<div class="ctime" data-live="bigclock">${J.nowHM()}</div><div class="cdate" data-live="date">${J.dateLong()}</div><div class="cstat"><span class="dot off"></span>ORVEX · PC desconectado · buscando conexión</div>`; }
  }
  function setConnected(v) {
    S.connected = v; const c = $('#clockmode');
    if (v) {
      c.innerHTML = `<div class="ctime" data-live="bigclock">${J.nowHM()}</div><div class="cdate" data-live="date">${J.dateLong()}</div><div class="cstat"><span class="dot ok"></span>Conexión restaurada</div>`;
      setTimeout(() => { c.classList.add('leaving'); setTimeout(() => { c.classList.remove('on', 'leaving'); J.toast({ srcKey: 'orvex', msg: 'Conexión con el PC restaurada', kind: 'info', ttl: 2600 }); }, 520); }, 900);
      refresh();
    } else refresh();
  }

  /* ── acciones ── */
  const A = Object.assign({}, J.home.A, {
    'goto': (a) => { S.screen = a[0]; S.historyOpen = false; if (S.editing) { J.home.A['edit-cancel'](); return; } refresh(); },
    'session': (a) => { S.selected = a[0]; if (S.screen !== 'agents') S.screen = 'agents'; refresh(); },
    'approval': () => { S.approvalOpen = true; refresh(); },
    'approval-close': () => { S.approvalOpen = false; refresh(); },
    'approve': () => { S.approvals.s1 = 'approved'; S.pending = false; S.approvalOpen = false; settleNotif('Aprobada una vez (simulación)'); J.toast({ srcKey: 'claude', msg: 'Solicitud aprobada una vez · phonebox', kind: 'resolved', ttl: 3000 }); },
    'reject': () => { S.approvals.s1 = 'rejected'; S.pending = false; S.approvalOpen = false; settleNotif('Rechazada (simulación)'); J.toast({ srcKey: 'claude', msg: 'Solicitud rechazada · phonebox', kind: 'resolved', ttl: 3000 }); },
    'media': (a) => { if (a[0] === 'toggle') S.playing = !S.playing; else S.media.pos = 0; refresh(); },
    'mute': () => { S.media.muted = !S.media.muted; refresh(); },
    'appmute': (a) => { const x = S.media.apps.find((p) => p.id === a[0]); x.m = !x.m; refresh(); },
    'outdev': (a) => { S.media.out = a[0]; refresh(); },
    'outdef': (a) => { S.media.outDefault = a[0]; S.media.out = a[0]; refresh(); },
    'indev': (a) => { S.media.inp = a[0]; refresh(); },
    'indef': (a) => { S.media.inDefault = a[0]; S.media.inp = a[0]; refresh(); },
    'inmute': () => { S.media.inMuted = !S.media.inMuted; refresh(); },
    'obstoggle': () => { S.obsOpen = !(S.obsOpen == null ? S.obs : S.obsOpen); refresh(); },
    'fag': (a) => { S.fAgent = a[0]; refresh(); },
    'fst': (a) => { S.fStatus = a[0]; refresh(); },
    'fclear': () => { S.fAgent = 'all'; S.fStatus = 'all'; refresh(); },
    'fpst': (a) => { S.fps = +a[0]; refresh(); },
    'batt': (a) => { S.battery.pct = +a[0]; refresh(); },
    'scene': (a) => { S.obsState.scene = a[0]; refresh(); },
    'mic': (a) => { const x = S.obsState.mics.find((m) => m.n === a[0]); x.m = !x.m; refresh(); },
    'launch': (a) => J.toast({ srcKey: 'orvex', msg: `Demostración: se pediría abrir ${a[0]} en el PC`, kind: 'info', ttl: 2600 }),
    'history': () => { S.historyOpen = !S.historyOpen; if (S.historyOpen) S.notifs.forEach((n) => (n.read = true)); refresh(); },
    'nclear': () => { S.notifs = []; S.toasts = []; refresh(); },
    'ndismiss': (a) => { S.toasts = S.toasts.filter((x) => x !== +a[0]); toasts(); },
    'nopen': (a) => { const n = S.notifs.find((x) => x.id === +a[0]); if (!n) return; n.read = true; if (n.approval && n.kind === 'pending' && S.historyOpen) { S.historyOpen = false; S.approvalOpen = true; } else n.expanded = !n.expanded; refresh(); },
    'pref': (a) => { S.prefs[a[0]] = !S.prefs[a[0]]; refresh(); },
    'fscale': (a) => { S.prefs.fontScale = a[0]; refresh(); },
    'stab': (a) => { S.settingsTab = a[0]; refresh(); },
    'wifi': () => { S.wifiPairing = !S.wifiPairing; refresh(); },
    'edit-go': () => { S.screen = 'home'; J.home.A.edit(); },
    'reset-home': () => { J.home.reset(); J.toast({ srcKey: 'orvex', msg: 'Diseño de Inicio restaurado', kind: 'info', ttl: 2200 }); },
    'dev-toggle': () => { S.dev.open = !S.dev.open; refresh(); },
    'devs': (a) => { const k = a[0]; if (k === 'connected') return setConnected(!S.connected); if (k === 'charging') { S.battery.charging = !S.battery.charging; return refresh(); } S[k] = !S[k]; if (k === 'pending' && S.pending) S.approvals.s1 = 'pending'; if (k === 'agentsActive' && !S.agentsActive) S.approvalOpen = false; refresh(); },
    'game': (a) => { S.game = a[0]; refresh(); },
    'sim': (a) => {
      if (a[0] === 'claude') J.toast({ srcKey: 'claude', msg: 'dotfiles: sesión completada', detail: 'Migrar la configuración de Neovim a Lua · 21 min', kind: 'resolved' });
      if (a[0] === 'codex') J.toast({ srcKey: 'codex', msg: 'api-gateway: la sesión terminó con un error', detail: 'Límite de peticiones por cliente · revisa el PC', kind: 'info' });
      if (a[0] === 'orvex') J.toast({ srcKey: 'orvex', msg: 'OBS se ha cerrado en el PC', kind: 'info' });
      if (a[0] === 'approval') { S.agentsActive = true; S.pending = true; S.approvals.s1 = 'pending'; S.selected = 's1'; J.toast({ srcKey: 'claude', msg: 'phonebox necesita tu permiso para ejecutar un comando', detail: 'dotnet test agent/PhoneBox.Agent.Tests …', kind: 'pending', approval: true }); }
      if (a[0] === 'expire') { if (S.approvals.s1 === 'pending') { S.approvals.s1 = 'expired'; S.pending = false; settleNotif('Caducada', 'expired'); J.toast({ srcKey: 'claude', msg: 'La solicitud de phonebox ha caducado', kind: 'expired', ttl: 3200 }); } }
    },
    'devreset': () => { Object.assign(S, { connected: true, agentsActive: true, pending: true, game: 'active', playing: true, obs: true, obsOpen: null, fAgent: 'all', fStatus: 'all', fps: 144 }); S.prefs.dnd = false; S.battery = { pct: 78, charging: true }; S.approvals = { s1: 'pending' }; S.notifs = []; S.toasts = []; S.approvalOpen = false; refresh(); }
  });
  function settleNotif(txt, kind = 'resolved') { S.notifs.forEach((n) => { if (n.approval && n.kind === 'pending') { n.kind = kind; n.detail = txt; } }); S.toasts = S.toasts.filter((id) => { const n = S.notifs.find((x) => x.id === id); return !(n && n.approval); }); }

  document.addEventListener('click', (e) => {
    if (e.target.matches('.scrim') && S.approvalOpen) { S.approvalOpen = false; refresh(); return; }
    const el = e.target.closest('[data-act]'); if (!el || el.matches('input[type=range]')) return;
    const [name, ...args] = el.dataset.act.split(':'); const f = A[name]; if (f) { e.preventDefault(); f(args, el); }
  });
  document.addEventListener('input', (e) => {
    const el = e.target; if (!el.matches('input[type=range][data-act]')) return;
    const [name, id] = el.dataset.act.split(':'), v = +el.value; el.style.setProperty('--p', v + '%');
    if (name === 'vol') S.media.vol = v; else if (name === 'appvol') S.media.apps.find((p) => p.id === id).v = v; else if (name === 'bright') S.prefs.brightness = v; else if (name === 'cbright') S.prefs.clockBright = v; else if (name === 'invol') S.media.inVol = v; else if (name === 'seek') S.media.pos = Math.round(v / 100 * S.media.dur);
    const lab = el.parentElement.querySelector('.mono-num:not(input)'); if (lab && name !== 'seek') lab.textContent = v + '%';
  });
  document.addEventListener('pointerdown', (e) => J.home.pointerdown(e));
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape') { if (S.approvalOpen) { S.approvalOpen = false; refresh(); } else if (S.historyOpen) { S.historyOpen = false; refresh(); } } });

  /* ── ritmo ── */
  function tickLoop() {
    let n = 0;
    setInterval(() => {
      n++; $$('[data-live=clock],[data-live=bigclock]').forEach((x) => (x.textContent = J.nowHM())); $$('[data-live=date]').forEach((x) => (x.textContent = J.dateLong()));
      if (S.playing && S.connected) { S.media.pos = (S.media.pos + 1) % S.media.dur; $$('[data-live=pos]').forEach((x) => (x.textContent = J.mmss(S.media.pos))); $$('[data-live=pos2]').forEach((x) => (x.textContent = `${J.mmss(S.media.pos)} / ${J.mmss(S.media.dur)}`)); }
      if (n % 2 === 0 && !document.hidden && S.connected && (S.screen === 'system' || S.screen === 'gaming') && !window.__still) { J.system.bump(); J.chartReset(); $('#scr-' + S.screen).innerHTML = RENDER[S.screen](); J.fit($('#scr-' + S.screen)); }
    }, 1000);
  }
  /* medidor de micrófono simulado: independiente del volumen configurado, solo se anima si está visible */
  let mt = 0;
  setInterval(() => {
    if (document.hidden || window.__still) return;
    const els = $$('[data-meter]'); if (!els.length) return; mt += 0.9;
    const lvl = S.media.inMuted ? 0 : Math.round(38 + 26 * Math.sin(mt) * Math.sin(mt * 0.37) + 12 * Math.sin(mt * 2.3));
    els.forEach((e) => (e.style.width = Math.max(0, Math.min(100, lvl)) + '%'));
  }, 250);
  window.addEventListener('resize', () => J.fit());
  window.addEventListener('DOMContentLoaded', boot);
})();
