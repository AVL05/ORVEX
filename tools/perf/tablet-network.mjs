const list = await (await fetch('http://127.0.0.1:39222/json/list')).json();
const ws = new WebSocket(list.find(t => t.type === 'page').webSocketDebuggerUrl);
await new Promise(r => ws.onopen = r);
let id = 0; const pend = new Map(); const reqs = new Map(); const stats = {};
ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); return; }
  if (m.method === 'Network.requestWillBeSent') reqs.set(m.params.requestId, m.params.request.url.replace(/https?:\/\/[^/]+/, '').replace(/[?#].*/, ''));
  if (m.method === 'Network.responseReceived') { const u = reqs.get(m.params.requestId) || '?'; const k = u + ' -> ' + m.params.response.status; stats[k] = (stats[k] || 0) + 1; }
  if (m.method === 'Network.loadingFailed') { const u = reqs.get(m.params.requestId) || '?'; const k = u + ' -> FAILED ' + m.params.errorText; stats[k] = (stats[k] || 0) + 1; } };
const send = (method, params = {}) => new Promise(r => { const i = ++id; pend.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
await send('Network.enable');
const secs = +process.argv[2] || 30; await new Promise(r => setTimeout(r, secs * 1000));
await send('Network.disable');
console.log('requests over', secs, 's'); Object.entries(stats).sort((a, b) => b[1] - a[1]).forEach(([k, v]) => console.log(String(v).padStart(4), k));
ws.close(); process.exit(0);
