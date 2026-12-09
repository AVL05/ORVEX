/* Pantalla Agentes + solicitud de aprobación (simulada en local, sin endpoints reales). */
(function () {
  const { ic, esc, logo, S, sessions, STATUS, AGENT, REQUEST, fmtDur } = J;
  const SORDER = ['await', 'work', 'idle', 'stop', 'done', 'disc'];
  const tl = (s) => {
    const base = { s1: [['15:34', 'Leyó PilotUsbTransport.cs', 'ok'], ['15:36', 'Editó PilotUsbTransportTests.cs', 'run'], ['15:38', 'Pide permiso: dotnet test', 'warn']],
      s2: [['15:20', 'Leyó init.lua', 'ok'], ['15:26', 'Editó lua/plugins/lsp.lua', 'run']], s3: [['14:30', 'Añadió middleware de límite', 'ok'], ['14:52', 'Turno completado', 'ok']],
      s4: [['15:10', 'Corrigió 14 enlaces', 'ok'], ['15:17', 'Turno completado', 'ok']], s5: [['15:24', 'Editó Tax.cs', 'run'], ['15:30', 'Interrumpida por el usuario', 'stop']], s6: [['14:40', 'Última actividad registrada', 'off']] }[s.id] || [];
    const arr = base.slice();
    if (s.id === 's1' && !S.pending) arr[2] = ['15:38', S.approvals.s1 === 'approved' ? 'Aprobado una vez · ejecutando dotnet test' : S.approvals.s1 === 'rejected' ? 'Solicitud rechazada' : 'Solicitud caducada', S.approvals.s1 === 'rejected' ? 'err' : 'ok'];
    return arr;
  };
  const rel = (hm) => { const [h, m] = hm.split(':').map(Number); const d = new Date(); const mins = Math.max(0, (d.getHours() * 60 + d.getMinutes()) - (h * 60 + m)); return mins < 1 ? 'ahora' : mins < 60 ? `hace ${mins} min` : `hace ${Math.floor(mins / 60)} h`; };
  const filtered = (L) => L.filter((s) => (S.fAgent === 'all' || s.ag === S.fAgent) && (S.fStatus === 'all' || s.st === S.fStatus)).sort((a, b) => SORDER.indexOf(a.st) - SORDER.indexOf(b.st));

  function filters(L) {
    const cnt = (f) => L.filter(f).length;
    const ag = [['all', 'Todos', null], ['claude', 'Claude Code', 'claude'], ['codex', 'Codex', 'codex']];
    const st = [['all', 'Todos'], ['await', 'Esperando permiso'], ['work', 'Trabajando'], ['idle', 'Inactiva'], ['done', 'Completada'], ['stop', 'Interrumpida'], ['disc', 'Desconectada']];
    return `<div class="fbar" role="group" aria-label="Filtrar por agente">${ag.map((a) => `<button class="pill ${S.fAgent === a[0] ? 'on' : ''}" data-act="fag:${a[0]}" aria-pressed="${S.fAgent === a[0]}">${a[2] ? logo(a[2], 20) : ''}${a[1]}<b>${a[0] === 'all' ? L.length : cnt((s) => s.ag === a[0])}</b></button>`).join('')}</div>
      <div class="fbar" role="group" aria-label="Filtrar por estado">${st.map((s) => { const n = s[0] === 'all' ? L.length : cnt((x) => x.st === s[0]); return `<button class="pill ${S.fStatus === s[0] ? 'on' : ''}" data-act="fst:${s[0]}" aria-pressed="${S.fStatus === s[0]}" ${n === 0 && s[0] !== 'all' ? 'style="opacity:.55"' : ''}>${s[1]}<b>${n}</b></button>`; }).join('')}</div>`;
  }

  function screen() {
    const L = sessions();
    if (!L.length) return `<div class="card" style="height:100%"><div class="empty" style="margin:auto"><span class="logo" style="--sz:64px">${ic('bot', 'lg')}</span><div class="big">Sin sesiones activas</div><div>Cuando abras Claude Code o Codex en el PC aparecerán aquí.</div><div class="row" style="margin-top:8px">${logo('claude', 28)}${logo('codex', 28)}</div></div></div>`;
    const F = filtered(L);
    const sel = F.find((s) => s.id === S.selected) || F[0];
    const aw = L.filter((s) => s.st === 'await').length, wk = L.filter((s) => s.st === 'work').length;
    const list = F.length ? F.map((s) => `<button class="srow lg ${s.id === (sel && sel.id) ? 'on' : ''} ${s.st === 'await' ? 'pend' : ''}" data-act="session:${s.id}">${logo(s.ag, 40)}<span class="grow"><span class="row" style="gap:8px"><b class="nowrap">${esc(s.proj)}</b><span class="ag">${AGENT[s.ag]}</span></span><span class="sub clamp2" style="display:-webkit-box">${esc(s.title)}</span><span class="muted" style="display:block;font-size:12px">${fmtDur(s.dur)} · inicio ${s.start}</span></span><span class="chip ${STATUS[s.st][1]}">${STATUS[s.st][0]}</span></button>`).join('')
      : `<div class="empty"><div class="big">Ninguna sesión coincide</div><div>No hay sesiones de ${S.fAgent === 'all' ? 'ningún agente' : AGENT[S.fAgent]} con estado «${S.fStatus === 'all' ? 'cualquiera' : STATUS[S.fStatus][0]}».</div><button class="btn sm" data-act="fclear">Quitar filtros</button></div>`;
    const a = sel ? S.approvals[sel.id] : null;
    const detail = sel ? `<div class="row" style="gap:14px;align-items:flex-start">${logo(sel.ag, 52)}<div class="grow"><div class="up">${AGENT[sel.ag]} · proyecto</div><div class="big">${esc(sel.proj)}</div></div><span class="chip ${STATUS[sel.st][1]}" style="height:28px;font-size:13px">${STATUS[sel.st][0]}</span></div>
        <div><div class="up" style="margin-bottom:4px">Conversación</div><div class="dtitle">${esc(sel.title)}</div></div>
        <div class="dgrid"><div class="kv2"><span class="up">Duración</span><b class="mono-num">${fmtDur(sel.dur)}</b></div><div class="kv2"><span class="up">Inicio</span><b class="mono-num">${sel.start}</b></div><div class="kv2"><span class="up">Actividad actual</span><b>${esc(sel.act)}</b></div></div>
        ${sel.id === 's1' && (S.pending || a !== 'pending') ? approvalCard(sel, a) : ''}
        <div class="hr"></div>
        <div class="up">Actividad reciente</div>
        <div class="col" style="gap:0">${tl(sel).slice().reverse().map((t) => `<div class="trow"><span class="muted mono-num">${t[0]}</span><i class="dot ${t[2]}"></i><span class="grow">${esc(t[1])}</span><span class="rel">${rel(t[0])}</span></div>`).join('')}</div>
        <div class="muted" style="font-size:12px;margin-top:auto">${ic('info', 'sm')} Datos de demostración. En la integración actual, el nombre real del proyecto y el título de la conversación aún no están disponibles.</div>`
      : `<div class="empty" style="margin:auto"><span class="logo" style="--sz:56px">${ic('filter', 'lg')}</span><div class="big">Selecciona una sesión</div><div>Ajusta los filtros para ver sesiones.</div></div>`;
    return `<div class="agents">
      <div class="card" style="gap:10px"><div class="card-h">${ic('bot', 'sm')}<span class="t">Sesiones</span><span class="r"><span class="chip run">${wk} trabajando</span>${aw ? `<span class="chip warn">${aw} pendiente</span>` : ''}</span></div>${filters(L)}<div class="col slist" style="gap:6px">${list}</div></div>
      <div class="card" style="gap:var(--s4);overflow:auto">${detail}</div></div>`;
  }
  function approvalCard(sel, a) {
    if (a === 'pending' && S.pending) return `<div class="aprv"><div class="row">${ic('shield-check')}<b>Solicitud de permiso</b><span class="chip warn" style="margin-left:auto">Pendiente · ${REQUEST.s1.since}</span></div><div class="code"><span class="p">$ </span>${esc(REQUEST.s1.cmd)}</div><button class="btn primary" data-act="approval" style="align-self:flex-start">Revisar solicitud</button></div>`;
    const m = { approved: ['Aprobada una vez', 'ok'], rejected: ['Rechazada', 'err'], expired: ['Caducada', 'off'] }[a] || ['Resuelta', 'ok'];
    return `<div class="aprv resolved"><div class="row">${ic('shield-check')}<b>Solicitud resuelta</b><span class="chip ${m[1]}" style="margin-left:auto">${m[0]}</span></div><div class="sub nowrap">${esc(REQUEST.s1.cmd)}</div></div>`;
  }
  function sheet() {
    const s = sessions().find((x) => x.id === 's1'); const el = J.$('#approval');
    el.classList.toggle('open', S.approvalOpen);
    if (!S.approvalOpen || !s) { el.innerHTML = ''; return; }
    const a = S.approvals.s1, r = REQUEST.s1, pend = a === 'pending';
    const stc = { pending: ['Pendiente', 'warn'], approved: ['Aprobada una vez', 'ok'], rejected: ['Rechazada', 'err'], expired: ['Caducada', 'off'] }[a];
    el.innerHTML = `<div class="sheet" role="dialog" aria-modal="true" aria-label="Solicitud de aprobación"><div class="row" style="gap:12px">${logo('claude', 44)}<div class="grow"><div class="up">Claude Code solicita permiso</div><div class="big">Ejecutar comando</div></div><span class="chip ${stc[1]}" style="height:28px;font-size:13px">${stc[0]}</span><button class="iconbtn" data-act="approval-close" aria-label="Cerrar">${ic('x')}</button></div>
      <dl class="kv" style="grid-template-columns:150px 1fr"><dt>Agente</dt><dd style="text-align:left">Claude Code</dd><dt>Proyecto</dt><dd style="text-align:left">${s.proj}</dd><dt>Conversación</dt><dd style="text-align:left">${esc(s.title)}</dd><dt>Operación</dt><dd style="text-align:left">${r.op}</dd><dt>Alcance</dt><dd style="text-align:left">${r.scope}</dd></dl>
      <div><div class="up" style="margin-bottom:6px">Comando solicitado</div><div class="code"><span class="p">$ </span>${esc(r.cmd)}</div></div>
      ${pend ? `<div class="row" style="gap:12px"><button class="btn ok" style="flex:1" data-act="approve">${ic('check')}Aprobar una vez</button><button class="btn danger" style="flex:1" data-act="reject">${ic('x')}Rechazar</button></div><div class="muted" style="font-size:12px">${ic('lock', 'sm')} Solo se aprueba esta solicitud. No hay aprobación permanente. <b>Simulación local:</b> no se envía nada a ningún agente.</div>`
        : `<div class="sub">${a === 'expired' ? 'La solicitud caducó antes de resolverse.' : 'Resuelta en el prototipo. Ningún agente real ha recibido esta respuesta.'}</div><button class="btn" data-act="approval-close">Cerrar</button>`}</div>`;
  }
  J.agents = { screen, sheet };
})();
