// Measures renderer/bridge errors per navigation style on the Android WebView. Read-only: it never
// edits app state. Modes: href (full load, like forceLoad) | reload | spa (in-app anchor click).
const devtoolsUrl = process.argv[2];
const mode = process.argv[3] ?? 'href';
const cycles = Number(process.argv[4] ?? 12);
const settle = Number(process.argv[5] ?? 3500);

const targets = await (await fetch(`${devtoolsUrl}/json`)).json();
const page = targets.find(t => t.type === 'page');
if (!page) { console.log(JSON.stringify({ error: 'no page target' })); process.exit(2); }

const socket = new WebSocket(page.webSocketDebuggerUrl);
const pending = new Map();
let nextId = 1;
let events = [];

const send = (method, params = {}) => new Promise(resolve => {
  const id = nextId++;
  pending.set(id, resolve);
  socket.send(JSON.stringify({ id, method, params }));
});

socket.addEventListener('message', event => {
  const m = JSON.parse(event.data);
  if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); return; }
  if (m.method === 'Runtime.exceptionThrown') {
    const d = m.params.exceptionDetails ?? {};
    events.push((d.exception?.description || d.text || '').split('\n')[0]);
  }
  if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error')
    events.push(((m.params.args ?? []).map(a => a.value ?? a.description ?? '').join(' ')).split('\n')[0]);
});

await new Promise(r => socket.addEventListener('open', r));
await send('Runtime.enable');
await send('Page.enable');

const evalValue = async expression => (await send('Runtime.evaluate', { expression, returnByValue: true })).result?.result?.value;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const routes = ['/settings', '/history'];
const summary = { mode, cycles, perCycle: [] };

for (let i = 0; i < cycles; i++) {
  events = [];
  const target = routes[i % routes.length];
  if (mode === 'href') await send('Runtime.evaluate', { expression: `location.href='https://0.0.0.1${target}'` });
  else if (mode === 'reload') await send('Runtime.evaluate', { expression: 'location.reload()' });
  else await send('Runtime.evaluate', { expression: `(()=>{const a=document.querySelector('a[href="${target}"]'); if(a) a.click(); return !!a})()` });
  // Wait for the new document to actually render (poll up to 15s) instead of a fixed settle time.
  const started = Date.now();
  let parsed = { url: '?', h1: '', errorUi: null };
  while (Date.now() - started < 15000) {
    await sleep(400);
    let raw;
    try { raw = await evalValue(`JSON.stringify({url:location.pathname,h1:(document.querySelector('h1')?.textContent||'').trim().slice(0,40),errorUi:(()=>{const e=document.getElementById('blazor-error-ui');return !!e && getComputedStyle(e).display==='block'})()})`); } catch { raw = null; }
    if (raw) { parsed = JSON.parse(raw); if (parsed.h1 || parsed.errorUi) break; }
  }
  await sleep(settle);
  const loadMs = Date.now() - started - settle;
  summary.perCycle.push({
    i, target, loadMs, url: parsed.url, rendered: parsed.h1.length > 0, errorUi: parsed.errorUi,
    channel: events.filter(e => e.includes("'channel'")).length,
    blazorStarted: events.filter(e => e.includes('already started')).length,
    noRenderer: events.filter(e => e.includes('no browser renderer')).length,
    other: events.filter(e => !e.includes("'channel'") && !e.includes('already started') && !e.includes('no browser renderer') && !e.includes('unpoly')).slice(0, 2)
  });
}

const total = k => summary.perCycle.reduce((a, c) => a + c[k], 0);
summary.totals = {
  cyclesWithChannelError: summary.perCycle.filter(c => c.channel > 0).length,
  cyclesWithNoRenderer: summary.perCycle.filter(c => c.noRenderer > 0).length,
  cyclesWithErrorUi: summary.perCycle.filter(c => c.errorUi).length,
  cyclesNotRendered: summary.perCycle.filter(c => !c.rendered).length,
  noRendererTotal: total('noRenderer')
};
console.log(JSON.stringify(summary, null, 1));
socket.close();

