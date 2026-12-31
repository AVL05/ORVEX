// The per-application deck (D-14). The list of profiles and buttons is the agent's; a tap names one by two ids and the PC
// sends the keys it has compiled for them. Nothing typed here reaches the PC, and an old agent or a switch that is off
// leaves only a message.
import { h, icon, api, pilotPost, setText, haptic } from '../main.js';
import { W } from '../registry.js';

const TXT = {
  en: { title: 'Deck', loading: 'Waiting for data from the PC…', off: 'The deck is off', offD: 'Turn it on in ORVEX settings on the PC.',
    absent: 'Deck unavailable', absentD: 'The PC agent does not offer it. Update the agent.', denied: 'This tablet has no permission', deniedD: 'Give it the «Deck» permission in ORVEX settings on the PC. If that option is not there, update the PC agent.',
    front: (n) => `Bring ${n} to the front on the PC to use these buttons.`, global: 'Work whatever is in front.', discord: 'Assign these combinations once in Discord › Keybinds: Ctrl+Alt+Shift+F9, F10 and F11.',
    sent: 'Sent', notFront: 'That app is no longer in front', fail: 'The PC did not accept it' },
  es: { title: 'Deck', loading: 'Esperando datos del PC…', off: 'El Deck está desactivado', offD: 'Actívalo en los ajustes de ORVEX del PC.',
    absent: 'Deck no disponible', absentD: 'El agente del PC no lo ofrece. Actualiza el agente.', denied: 'Esta tablet no tiene permiso', deniedD: 'Dale el permiso «Deck» en los ajustes de ORVEX del PC. Si no aparece esa opción, actualiza el agente del PC.',
    front: (n) => `Pon ${n} delante en el PC para usar estos botones.`, global: 'Funcionan con cualquier aplicación delante.', discord: 'Asigna estas combinaciones una vez en Discord › Atajos de teclado: Ctrl+Alt+Mayús+F9, F10 y F11.',
    sent: 'Enviado', notFront: 'Esa aplicación ya no está delante', fail: 'El PC no lo ha aceptado' },
};

W['ox-deck'] = {
  needs: ['tick'],
  create(box) {
    const es = /^es/i.test(document.documentElement.lang || navigator.language || '');
    const T = es ? TXT.es : TXT.en;
    box.classList.add('ox-deck');
    const tabs = h('div', 'dk-tabs'); tabs.setAttribute('role', 'tablist');
    const note = h('span', 'dk-note'), flashEl = h('span', 'dk-flash'); flashEl.setAttribute('role', 'status');
    const grid = h('div', 'dk-grid');
    const empty = h('div', 'dk-empty');
    box.append(h('div', 'dk-head', h('b', null, T.title), tabs), h('div', 'dk-sub', note, flashEl), grid, empty);

    let deck = null, problem = 'loading', sel = null, front = null, sig = '', inflight = false, last = 0, flashT = 0;
    const flash = (t) => { setText(flashEl, t); clearTimeout(flashT); flashT = setTimeout(() => setText(flashEl, ''), 2000); };
    const poll = (force) => {
      if (inflight || (!force && Date.now() - last < 1200)) return;
      inflight = true; last = Date.now();
      api('/deck', 'GET', 2500).then((d) => { deck = d; problem = d.enabled ? '' : 'off'; },
        (e) => { deck = null; problem = e?.status === 403 ? 'denied' : 'absent'; })
        .finally(() => { inflight = false; paint(); });
    };
    const press = async (profile, button) => {
      haptic();
      const code = await pilotPost('/deck/press', { profile, button });
      flash(code === 200 ? T.sent : code === 409 ? T.notFront : T.fail);
      if (code !== 200) poll(true);
    };

    const paint = () => {
      empty.hidden = !problem; grid.hidden = tabs.hidden = note.hidden = !!problem;
      if (problem) {
        if (sig === problem) return;
        sig = problem;
        const msg = { loading: [T.loading, ''], off: [T.off, T.offD], absent: [T.absent, T.absentD], denied: [T.denied, T.deniedD] }[problem];
        empty.replaceChildren(icon('keyboard'), h('b', null, msg[0]), h('span', null, msg[1]));
        return;
      }
      // follow the application that comes to the front; a tab picked by hand holds until that changes
      if (deck.active !== front) { front = deck.active; if (front) sel = front; }
      if (!deck.profiles.some((p) => p.id === sel)) sel = front || 'discord';
      const p = deck.profiles.find((x) => x.id === sel) || deck.profiles[0];
      if (!p) return;
      const next = JSON.stringify([deck.profiles, deck.active, p.id]);
      if (next === sig) return;
      sig = next;
      tabs.replaceChildren(...deck.profiles.map((x) => {
        const b = h('button', 'dk-tab' + (x.id === p.id ? ' cur' : '') + (x.id === deck.active ? ' front' : ''), x.name); b.type = 'button';
        b.setAttribute('role', 'tab'); b.setAttribute('aria-selected', String(x.id === p.id));
        b.onclick = () => { sel = x.id; paint(); };
        return b;
      }));
      setText(note, !p.ready ? T.front(p.name) : p.id === 'discord' ? T.discord : p.id === 'game' ? T.global : '');
      grid.replaceChildren(...p.buttons.map((k) => {
        const b = h('button', 'dk-btn', icon(k.icon), h('span', null, es ? k.es : k.en)); b.type = 'button';
        b.dataset.id = k.id; b.disabled = !p.ready; b.onclick = () => press(p.id, k.id);
        return b;
      }));
    };
    paint();
    return { update(kind) { if (kind === 'tick') poll(); paint(); } };
  },
};
