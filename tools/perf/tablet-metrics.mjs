const list = await (await fetch('http://127.0.0.1:39222/json/list')).json();
const ws = new WebSocket(list.find(t => t.type === 'page').webSocketDebuggerUrl);
await new Promise(r => ws.onopen = r);
let id = 0; const pend = new Map();
ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } };
const send = (method, params = {}) => new Promise(r => { const i = ++id; pend.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
const sleep = ms => new Promise(r => setTimeout(r, ms));
await send('Performance.enable');
const get = async () => Object.fromEntries((await send('Performance.getMetrics')).result.metrics.map(m => [m.name, m.value]));
const n = +process.argv[2] || 12, every = +process.argv[3] || 10000;
let prev = await get(); const first = prev;
console.log('t  Nodes Listeners Heap(MiB) dLayout dStyle dTask(s) dThread(s) dScript(s) dProc(s)');
for (let i = 1; i <= n; i++) { await sleep(every); const c = await get();
  console.log(String(i * every / 1000).padStart(3), c.Nodes, c.JSEventListeners, (c.JSHeapUsedSize / 1048576).toFixed(2), c.LayoutCount - prev.LayoutCount, c.RecalcStyleCount - prev.RecalcStyleCount, (c.TaskDuration - prev.TaskDuration).toFixed(3), (c.ThreadTime - prev.ThreadTime).toFixed(3), (c.ScriptDuration - prev.ScriptDuration).toFixed(3), (c.ProcessTime - prev.ProcessTime).toFixed(3)); prev = c; }
ws.close(); process.exit(0);
