(() => {
  const S = window.__pf = { t0: performance.now(), stream: {}, rc: {}, fetch: {}, timers: {}, raf: {}, orig: [] };
  const top = () => (new Error().stack || '').split('\n').slice(3, 5).map(x => x.trim().replace(/^at /, '').replace(/https?:\/\/[^\/]+\/assets\/www\//, '')).join(' < ');
  const hook = (obj, name, fn) => { S.orig.push([obj, name, obj[name]]); obj[name] = fn(obj[name]); };
  const bump = (m, k, add) => { const e = m[k] || (m[k] = { n: 0, nodes: 0 }); e.n++; e.nodes += add; };
  if (typeof window.onAgentStream === 'function') hook(window, 'onAgentStream', o => function (ev, data) { let sz = 0; try { sz = typeof data === 'string' ? data.length : JSON.stringify(data).length; } catch (x) {} bump(S.stream, String(ev), sz); return o.call(this, ev, data); });
  for (const m of ['replaceChildren', 'append', 'prepend']) hook(Element.prototype, m, o => function (...a) { bump(S.rc, m + ' ' + top(), a.length); return o.apply(this, a); });
  const d = Object.getOwnPropertyDescriptor(Element.prototype, 'innerHTML'); S.ihd = d;
  Object.defineProperty(Element.prototype, 'innerHTML', { configurable: true, enumerable: d.enumerable, get: d.get, set(v) { bump(S.rc, 'innerHTML= ' + top(), String(v).length); return d.set.call(this, v); } });
  hook(window, 'fetch', o => function (u, ...r) { const k = String(typeof u === 'string' ? u : u.url).replace(/[?#].*/, '').replace(/https?:\/\/[^\/]+/, ''); bump(S.fetch, k, 0); return o.call(this, u, ...r); });
  hook(window, 'setTimeout', o => function (f, ms, ...r) { bump(S.timers, 'T' + (ms | 0) + ' ' + top(), 0); return o.call(this, f, ms, ...r); });
  hook(window, 'requestAnimationFrame', o => function (f) { bump(S.raf, top(), 0); return o.call(this, f); });
  return 'ok';
})()
