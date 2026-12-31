// The month calendar of the Home section. It lives entirely on the tablet: it asks the PC for nothing, so it adds no route
// to the agent and keeps working while it is off.
import { h, icon, setText } from '../main.js';
import { weekStartDay } from './time.js';

const es = () => /^es/i.test(document.documentElement.lang || navigator.language || '');
const text = () => (es() ? { prev: 'Mes anterior', next: 'Mes siguiente', today: 'Volver a hoy' } : { prev: 'Previous month', next: 'Next month', today: 'Back to today' });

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
