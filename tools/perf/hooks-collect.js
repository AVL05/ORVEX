(() => { const S = window.__pf; const secs = (performance.now() - S.t0) / 1000;
  for (const [obj, name, f] of S.orig) obj[name] = f;
  Object.defineProperty(Element.prototype, 'innerHTML', S.ihd);
  const top = (o, k) => Object.entries(o).sort((a, b) => b[1].n - a[1].n).slice(0, k).map(([a, b]) => b.n + 'x/' + b.nodes + ' ' + a);
  const out = JSON.stringify({ secs: +secs.toFixed(1), stream: S.stream, dom: top(S.rc, 12), fetch: top(S.fetch, 10), timers: top(S.timers, 14), raf: top(S.raf, 8) });
  delete window.__pf; return out; })()
