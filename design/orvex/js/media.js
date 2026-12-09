/* Multimedia: centro de audio de escritorio. Todo simulado: no se accede al micrófono ni al audio reales. */
(function () {
  const { ic, esc, logo, S, TRACK, mmss } = J;
  const art = (sz) => `<div class="art" style="width:${sz}px;height:${sz}px" title="Carátula de demostración"><i></i></div>`;
  const stat = (ok) => (ok ? `<i class="dot ok" role="img" aria-label="Disponible" title="Disponible"></i>` : `<span class="st">No disponible</span>`);
  const obsOpen = () => (S.obsOpen == null ? S.obs : S.obsOpen);

  function devList(list, cur, dflt, kind, icon) {
    return `<div class="devs" role="listbox" aria-label="${kind === 'out' ? 'Dispositivos de salida' : 'Dispositivos de entrada'}">${list.map((d) => `<div class="dev ${d.id === cur ? 'on' : ''} ${d.ok ? '' : 'unavail'}" role="option" aria-selected="${d.id === cur}" style="padding:0 4px 0 0">
      <button class="row" style="flex:1;min-width:0;gap:10px;min-height:40px;padding:0 6px 0 10px;text-align:left;color:inherit" data-act="${kind}dev:${d.id}" ${d.ok ? '' : 'disabled'} aria-label="Usar ${esc(d.n)}">${ic(d.icon || icon, 'sm')}<span class="nm"><span class="nowrap">${esc(d.n)}</span></span>${stat(d.ok)}${d.id === cur ? ic('check', 'sm') : ''}</button>
      <button class="dflt ${d.id === dflt ? 'on' : ''}" data-act="${kind}def:${d.id}" aria-label="${d.id === dflt ? 'Predeterminado' : 'Hacer predeterminado'}: ${esc(d.n)}" aria-pressed="${d.id === dflt}" title="${d.id === dflt ? 'Predeterminado' : 'Hacer predeterminado'}" ${d.ok ? '' : 'disabled'}>${ic('star')}</button></div>`).join('')}</div>`;
  }

  function screen() {
    const m = S.media, pct = Math.round(m.pos / m.dur * 100), o = S.obsState;
    const open0 = obsOpen() && S.obs;
    const sp = `<div class="card sp ${open0 ? 'fixed' : ''}"><div class="card-h">${logo('spotify', 22)}<span class="t" style="color:var(--spotify)">Spotify</span><span class="r"><span class="chip ${S.playing ? 'ok' : 'off'}">${S.playing ? 'Reproduciendo' : 'En pausa'}</span></span></div>
      <div class="row" style="gap:16px;align-items:center">${art(open0 ? 88 : 150)}<div class="grow col" style="gap:2px"><div class="big nowrap" style="font-size:${open0 ? 18 : 22}px">${TRACK.title}</div><div class="sec nowrap" style="font-size:15px">${TRACK.artist}</div><div class="muted nowrap" style="font-size:13px">${TRACK.album}</div></div></div>
      <div><input class="range brand" type="range" min="0" max="100" value="${pct}" data-act="seek" style="--p:${pct}%" aria-label="Posición de la canción (simulada)"><div class="row sub mono-num"><span data-live="pos">${mmss(m.pos)}</span><span class="spacer"></span><span>${mmss(m.dur)}</span></div></div>
      <div class="row" style="gap:12px;justify-content:center"><button class="iconbtn" style="width:48px;height:48px" data-act="media:prev" aria-label="Anterior">${ic('skip-back', 'lg')}</button><button class="iconbtn play" style="width:${open0 ? 52 : 64}px;height:${open0 ? 52 : 64}px" data-act="media:toggle" aria-label="${S.playing ? 'Pausa' : 'Reproducir'}">${ic(S.playing ? 'pause' : 'play', 'lg')}</button><button class="iconbtn" style="width:48px;height:48px" data-act="media:next" aria-label="Siguiente">${ic('skip-forward', 'lg')}</button></div></div>`;

    const open = obsOpen();
    const obsHead = `<button class="collapse" data-act="obstoggle" aria-expanded="${open}" aria-controls="obsbody">${logo('obs', 24)}<span class="up" style="color:var(--text-2)">OBS Studio</span><span class="chip ${S.obs ? 'ok' : 'off'}" style="margin-left:6px">${S.obs ? 'Conectado' : 'No conectado'}</span>${S.obs && !open ? `<span class="muted" style="font-size:12px">${esc(o.scene)}${o.recording ? ' · REC' : ''}</span>` : ''}<span class="chev">${ic(open ? 'chevron-up' : 'chevron-down')}</span></button>`;
    const obsBody = !open ? '' : !S.obs ? `<div class="sub" id="obsbody">OBS no está abierto o su conexión está desactivada en el PC.</div>`
      : `<div id="obsbody" class="col" style="gap:8px">
        <div class="row" style="gap:8px;flex-wrap:wrap"><span class="chip ${o.streaming ? 'err' : 'off'}">Emisión: ${o.streaming ? 'en directo' : 'inactiva'}</span><span class="chip ${o.recording ? 'err' : 'off'}">Grabación: ${o.recording ? J.hms(o.recSecs) : 'inactiva'}</span></div>
        <div><div class="up" style="margin-bottom:4px">Escena: <span style="color:var(--text)">${esc(o.scene)}</span></div><div class="row" style="flex-wrap:wrap;gap:6px">${o.scenes.map((s) => `<button class="pill sm ${s === o.scene ? 'on' : ''}" data-act="scene:${s}">${esc(s)}</button>`).join('')}</div></div>
        <div><div class="up" style="margin-bottom:4px">Audio aprobado de OBS</div><div class="row" style="flex-wrap:wrap;gap:6px">${o.mics.map((x) => `<button class="pill sm ${x.m ? 'mute' : ''}" data-act="mic:${x.n}" aria-pressed="${x.m}">${ic(x.m ? 'mic-off' : 'mic', 'sm')}${esc(x.n)} · ${x.m ? 'silenciada' : 'activa'}</button>`).join('')}</div><div class="note" style="margin-top:4px">Silencio solo en OBS: no afecta al micrófono de Windows.</div></div></div>`;
    const obs = `<div class="card obs ${open ? 'xp' : ''}" style="${open ? '' : 'flex:none'}">${obsHead}${obsBody}</div>`;

    const outDev = m.outs.find((d) => d.id === m.out);
    const master = `<div class="card"><div class="card-h">${ic('volume-2', 'sm')}<span class="t">Salida de audio · Windows</span><span class="r"><span class="chip ${m.muted ? 'err' : 'ok'}">${m.muted ? 'Silenciada' : 'Activa'}</span></span></div>
      <div class="row" style="gap:10px"><button class="iconbtn ${m.muted ? 'muted-on' : ''}" style="background:${m.muted ? '' : 'var(--elevated)'}" data-act="mute" aria-pressed="${m.muted}" aria-label="${m.muted ? 'Activar sonido' : 'Silenciar salida'}">${ic(m.muted ? 'volume-x' : 'volume-2')}</button><input class="range" type="range" min="0" max="100" value="${m.vol}" data-act="vol" style="--p:${m.vol}%" aria-label="Volumen general"><b class="big mono-num" style="width:60px;text-align:right;font-size:20px">${m.vol}%</b></div>
      <div class="up">Dispositivo en uso · ★ predeterminado</div>${devList(m.outs, m.out, m.outDefault, 'out', 'monitor')}</div>`;

    const mixer = `<div class="card grow-card"><div class="card-h">${ic('layers', 'sm')}<span class="t">Mezclador por aplicación</span><span class="r muted" style="font-size:12px">${m.apps.length} apps</span></div><div class="mixlist">${m.apps.map((a) => `<div class="mix"><span class="mn">${a.brand ? logo(a.brand, 26) : `<span class="logo" style="--sz:26px">${ic('volume-2', 'sm')}</span>`}<span class="nowrap">${esc(a.n)}</span></span><input class="range" type="range" min="0" max="100" value="${a.v}" data-act="appvol:${a.id}" style="--p:${a.v}%" aria-label="Volumen ${esc(a.n)}"><span class="mono-num sub" style="width:40px;text-align:right">${a.v}%</span><button class="iconbtn" style="width:40px;color:${a.m ? 'var(--err)' : 'var(--text-2)'}" data-act="appmute:${a.id}" aria-pressed="${a.m}" aria-label="Silenciar ${esc(a.n)}">${ic(a.m ? 'volume-x' : 'volume-2', 'sm')}</button></div>`).join('')}</div></div>`;

    const inDev = m.ins.find((d) => d.id === m.inp);
    const mic = `<div class="card grow-card ${m.inMuted ? 'muted-card' : ''}" style="gap:10px"><div class="card-h">${ic(m.inMuted ? 'mic-off' : 'mic', 'sm')}<span class="t">Entrada de audio · micrófono</span><span class="r"><span class="chip ${m.inMuted ? 'err' : 'ok'}">${m.inMuted ? 'Silenciado' : 'Activo'}</span></span></div>
      ${m.inMuted ? `<div class="mutebanner" role="status">${ic('mic-off')}Micrófono silenciado · nadie te oye</div>` : ''}
      <button class="btn bigmute ${m.inMuted ? 'primary' : ''}" data-act="inmute" aria-pressed="${m.inMuted}">${ic(m.inMuted ? 'mic' : 'mic-off')}${m.inMuted ? 'Activar micrófono' : 'Silenciar micrófono'}</button>
      <div><div class="row up"><span>Nivel de entrada</span><span class="spacer"></span><span class="chip off nodot">simulado</span></div><span class="meter ${m.inMuted ? 'off' : ''}" style="margin-top:6px;height:22px" role="meter" aria-label="Nivel de entrada simulado"><i data-meter style="width:${m.inMuted ? 0 : 46}%"></i></span><div class="row note" style="justify-content:space-between;margin-top:4px"><span>-60</span><span>-30</span><span>-12</span><span>0 dB</span></div><div class="note">No se accede al micrófono real: el medidor es una animación independiente del volumen.</div></div>
      <div><div class="up">Volumen de entrada</div><div class="row" style="gap:10px"><input class="range" type="range" min="0" max="100" value="${m.inVol}" data-act="invol" style="--p:${m.inVol}%" aria-label="Volumen del micrófono"><b class="mono-num" style="width:56px;text-align:right">${m.inVol}%</b></div></div>
      <div class="up">Dispositivo en uso · ★ predeterminado</div>${devList(m.ins, m.inp, m.inDefault, 'in', 'mic')}
      <div class="note" style="margin-top:auto">Medidor y estados simulados. Requiere integración futura con las API de audio de Windows.</div></div>`;

    return `<div class="media"><div class="mcol">${sp}${obs}</div><div class="mcol">${master}${mixer}</div><div class="mcol">${mic}</div></div>`;
  }
  J.media = { screen };
})();
