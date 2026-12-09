const list = await (await fetch('http://127.0.0.1:39222/json/list')).json();
const ws = new WebSocket(list.find(t => t.type === 'page').webSocketDebuggerUrl);
await new Promise(r => ws.onopen = r);
let id = 0; const pend = new Map();
ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } };
const send = (method, params = {}) => new Promise(r => { const i = ++id; pend.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
const ev = async (expression) => (await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true })).result;
const secs = +process.argv[2] || 20;
import fs from 'node:fs';
const install = fs.readFileSync(new URL('hooks-inject.js', import.meta.url),'utf8'), collect = fs.readFileSync(new URL('hooks-collect.js', import.meta.url),'utf8');
{ const r0 = await ev(install); console.log(r0.exceptionDetails ? JSON.stringify(r0.exceptionDetails).slice(0,300) : r0.result.value); }
await new Promise(r => setTimeout(r, secs * 1000));
const r = await ev(collect);
if (r.exceptionDetails) console.log(JSON.stringify(r.exceptionDetails).slice(0, 400)); else { const o = JSON.parse(r.result.value); console.log('secs', o.secs); for (const [k,v] of Object.entries(o.stream)) console.log('  stream', k, v.n+'x', v.nodes+' chars'); for (const k of ['dom', 'fetch', 'timers', 'raf']) { console.log('--', k); o[k].forEach(x => console.log('  ', x)); } }
ws.close(); process.exit(0);
