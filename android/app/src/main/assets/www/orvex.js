// The built-in dashboard: six sections (Home, System, Agents, Gaming, Multimedia, Deck) made of the widgets the pilot already
// serves, on a 12 x 8 grid (the tablet grid; 1920 x 1200 is 1.6:1). Data only: no imports but the build flag, so main.js
// can use it while it is still loading. Nothing here asks the agent for more than state, work, procs and config.
import { DASHBOARD } from './build-flags.js';

const KINDS = ['orvex', 'custom'];
const flag = () => {
  try { return new URLSearchParams(location.search).get('dashboard') || localStorage.getItem('orvex-dashboard') || ''; } catch (_) { return ''; }
};
/** The agent's display.dashboard wins, then this device's choice, then what the build opens with. The settings preview never. */
export const orvexOn = (display, preview = false) =>
  !preview && (KINDS.find((k) => k === display?.dashboard) || KINDS.find((k) => k === flag()) || DASHBOARD) === 'orvex';

/** The product name on the rail: display.productName, else this device's own, else ORVEX. */
export const orvexName = (display) => {
  let own = '';
  try { own = localStorage.getItem('orvex-product-name') || ''; } catch (_) {}
  const s = String(display?.productName || own || '').trim().slice(0, 14);
  return s || 'ORVEX';
};

const TXT = {
  en: { home: 'Home', system: 'System', ai: 'Agents', gaming: 'Gaming', media: 'Multimedia', deck: 'Deck' },
  es: { home: 'Inicio', system: 'Sistema', ai: 'Agentes', gaming: 'Gaming', media: 'Multimedia', deck: 'Deck' },
};
const wid = (id, type, x, y, w, h, options = {}) => ({ id, type, x, y, w, h, options });
const stat = (id, metric, x, y, w, h) => wid(id, 'stat', x, y, w, h, { metric });

/** @param {boolean} es Spanish titles. */
export function orvexPages(es) {
  const T = es ? TXT.es : TXT.en;
  return [
    { id: 'ox-home', title: T.home, icon: '🏠', enabled: true, widgets: [
      wid('home', 'ox-home', 0, 0, 12, 8),
    ] },
    { id: 'ox-system', title: T.system, icon: '🖥', enabled: true, widgets: [
      stat('cpu', 'cpu', 0, 0, 3, 2), stat('gpu', 'gpu', 3, 0, 3, 2), stat('ram', 'ram', 6, 0, 3, 2), stat('vram', 'vram', 9, 0, 3, 2),
      wid('load', 'chart', 0, 2, 4, 3, { metrics: ['cpu', 'gpu'] }),
      wid('temps', 'chart', 4, 2, 4, 3, { metrics: ['cputemp', 'gputemp'] }),
      wid('net', 'chart', 8, 2, 4, 3, { metrics: ['down', 'up'] }),
      wid('mem', 'meters', 0, 5, 4, 3),
      wid('topcpu', 'topprocs', 4, 5, 4, 3, { sort: 'cpu' }),
      wid('topmem', 'topprocs', 8, 5, 4, 3, { sort: 'mem' }),
    ] },
    { id: 'ox-ai', title: T.ai, icon: '🤖', enabled: true, widgets: [
      wid('ai', 'ox-ai', 0, 0, 12, 8),
    ] },
    { id: 'ox-gaming', title: T.gaming, icon: '🎮', enabled: true, widgets: [
      wid('game', 'ox-game', 0, 0, 12, 8),
    ] },
    { id: 'ox-media', title: T.media, icon: '🎵', enabled: true, widgets: [
      wid('media', 'ox-media', 0, 0, 12, 8),
    ] },
    { id: 'ox-deck', title: T.deck, icon: '⌨', enabled: true, widgets: [
      wid('deck', 'ox-deck', 0, 0, 12, 8),
    ] },
  ];
}
