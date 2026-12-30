// Everyday Home widgets that live entirely on the tablet: a countdown timer and a month calendar. Neither asks the PC for
// anything, so they add no route to the agent and keep working while it is off.
import { h, icon, setText, chime, haptic, store } from '../main.js';
import { weekStartDay } from './time.js';

export const TIMER_KEY = 'orvex.timer.v1';
const RING_EVERY = 3000, RING_TIMES = 20, STALE = 3_600_000, MAX = 24 * 3_600_000;
const es = () => /^es/i.test(document.documentElement.lang || navigator.language || '');
const text = () => (es()
  ? { title: 'Temporizador', ready: 'Elige una duración', running: 'En marcha', paused: 'En pausa', pause: 'Pausar', resume: 'Seguir', cancel: 'Cancelar', done: 'Tiempo terminado', stop: 'Detener', more: '+1 min', prev: 'Mes anterior', next: 'Mes siguiente', today: 'Volver a hoy' }
  : { title: 'Timer', ready: 'Pick a duration', running: 'Running', paused: 'Paused', pause: 'Pause', resume: 'Resume', cancel: 'Cancel', done: "Time's up", stop: 'Stop', more: '+1 min', prev: 'Previous month', next: 'Next month', today: 'Back to today' });

// ---- the countdown: { end } while running, { left } while paused, nothing when idle. It survives a reload. ----
const read = () => {
  const v = store.get(TIMER_KEY, null);
  if (v && Number.isFinite(v.end) && v.end - Date.now() <= MAX) return { end: v.end };
  return v && Number.isFinite(v.left) && v.left > 0 && v.left <= MAX ? { left: v.left } : {};
};
let timer = {}, loop = 0, ringing = 0, alarm = null;
const remaining = () => (timer.end ? Math.max(0, timer.end - Date.now()) : timer.left || 0);
const fmt = (ms) => { const s = Math.ceil(ms / 1000), m = Math.floor(s / 60) % 60, hh = Math.floor(s / 3600); const two = (n) => String(n).padStart(2, '0'); return (hh ? hh + ':' + two(m) : two(m)) + ':' + two(s % 60); };
const paintAll = () => { for (const el of document.querySelectorAll('.hm-timerw')) el.paint?.(); };
const set = (v) => { timer = v; store.set(TIMER_KEY, v); tick(); };
export const startTimer = (ms) => { silence(); set({ end: Date.now() + Math.min(MAX, ms) }); };

function silence() {
  clearInterval(ringing); ringing = 0;
  alarm?.remove(); alarm = null;
}
function ring() {
  if (alarm) return;
  const T = text();
  const stop = h('button', 'hm-tb primary', T.stop), more = h('button', 'hm-tb', T.more); stop.type = more.type = 'button';
  stop.onclick = silence; more.onclick = () => startTimer(60_000);
  alarm = h('div', 'hm-alarm', h('div', 'hm-alarm-box', icon('timer'), h('b', null, T.done), h('div', 'hm-alarm-row', more, stop)));
  alarm.setAttribute('role', 'alertdialog'); alarm.setAttribute('aria-label', T.done);
  document.body.append(alarm);
  let n = 0;
  const beep = () => { if (n++ >= RING_TIMES) { clearInterval(ringing); ringing = 0; return; } chime(80, false); haptic(); };
  beep(); ringing = setInterval(beep, RING_EVERY);
}
function tick() {
  clearTimeout(loop); loop = 0;
  if (timer.end) {
    const left = timer.end - Date.now();
    if (left <= 0) { timer = {}; store.set(TIMER_KEY, timer); if (left > -STALE) ring(); }
    else loop = setTimeout(tick, Math.min(left, left % 1000 || 1000));
  }
  paintAll();
}

export function buildTimer(body) {
  const T = text();
  const time = h('b', 'hm-count'), state = h('small', 'hm-state'), row = h('div', 'hm-trow');
  const el = h('div', 'hm-timerw', h('div', 'hm-wh', icon('timer'), h('b', null, T.title), state), time, row);
  body.append(el);
  const btn = (label, fn, cls) => { const b = h('button', 'hm-chip ' + (cls || ''), label); b.type = 'button'; b.onclick = () => { haptic(); fn(); }; return b; };
  let mode = '';
  el.paint = () => {
    const m = timer.end ? 'run' : timer.left ? 'pause' : 'idle';
    setText(time, m === 'idle' ? '00:00' : fmt(remaining()));
    setText(state, m === 'run' ? T.running : m === 'pause' ? T.paused : T.ready);
    el.dataset.state = m;
    if (m === mode) return;
    mode = m;
    row.replaceChildren(...(m === 'idle'
      ? [1, 5, 10, 25].map((n) => btn(n + ' min', () => startTimer(n * 60_000)))
      : [m === 'run' ? btn(T.pause, () => set({ left: remaining() })) : btn(T.resume, () => startTimer(timer.left)),
        btn(T.more, () => (m === 'run' ? set({ end: Math.min(Date.now() + MAX, timer.end + 60_000) }) : set({ left: Math.min(MAX, timer.left + 60_000) }))),
        btn(T.cancel, () => set({}))]));
  };
  return el.paint;
}

// ---- month calendar ----
export function buildCalendar(body) {
  const T = text(), lang = es() ? 'es' : 'en';
  const nav = (ic, label, step) => { const b = h('button', 'hm-btn sm', icon(ic)); b.type = 'button'; b.setAttribute('aria-label', label); b.onclick = () => { offset += step; paint(); }; return b; };
  const title = h('button', 'hm-mtitle'); title.type = 'button'; title.setAttribute('aria-label', T.today);
  const names = h('div', 'hm-week'), days = h('div', 'hm-days');
  body.append(h('div', 'hm-calw', h('div', 'hm-mhead', nav('chevron-left', T.prev, -1), title, nav('chevron-right', T.next, 1)), names, days));
  let offset = 0, sig = '';
  title.onclick = () => { offset = 0; paint(); };
  const paint = () => {
    const now = new Date(), first = weekStartDay(), key = now.toDateString() + ':' + offset + ':' + first;
    if (key === sig) return;
    sig = key;
    const month = new Date(now.getFullYear(), now.getMonth() + offset, 1);
    setText(title, month.toLocaleDateString(lang, { month: 'long', year: 'numeric' }));
    // 4 January 1970 was a Sunday: a fixed week to take the day names from
    names.replaceChildren(...Array.from({ length: 7 }, (_, i) => h('span', null, new Date(1970, 0, 4 + ((first + i) % 7)).toLocaleDateString(lang, { weekday: 'narrow' }))));
    const lead = (month.getDay() - first + 7) % 7, length = new Date(month.getFullYear(), month.getMonth() + 1, 0).getDate();
    const cells = Math.ceil((lead + length) / 7) * 7;
    days.replaceChildren(...Array.from({ length: cells }, (_, i) => {
      const d = i - lead + 1, inMonth = d >= 1 && d <= length;
      return h('span', inMonth && offset === 0 && d === now.getDate() ? 'today' : '', inMonth ? String(d) : '');
    }));
  };
  return paint;
}

// resume a countdown that was running before a reload; deferred because main.js imports this file before it defines `store`
setTimeout(() => { timer = read(); tick(); }, 0);
