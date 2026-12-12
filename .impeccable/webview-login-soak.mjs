// Repeats the exact flow that fails in the Windows E2E: /logout (forceLoad) -> /login (1s clock)
// -> submit (forceLoad). Submit delay is jittered so the clock tick lands at different points of
// the navigation window. Counts "no browser renderer" errors and error UI. Test credentials only.
const devtoolsUrl = process.argv[2];
const cycles = Number(process.argv[3] ?? 10);
const user = process.env.SOAK_USER ?? 'owner';
const pass = process.env.SOAK_PASS ?? '';
const delays = (process.env.SOAK_DELAYS ?? '300,900,1500,2100,600,1200,1800,2400,450,1050,1650,2250').split(',').map(Number);
const errorUiExpr = "(()=>{const e=document.getElementById('blazor-error-ui');return !!e && getComputedStyle(e).display==='block'})()";

const targets = await (await fetch(`${devtoolsUrl}/json`)).json();
const page = targets.find(t => t.type === 'page');
const socket = new WebSocket(page.webSocketDebuggerUrl);
const pending = new Map();
let nextId = 1;
let events = [];
const send = (method, params = {}) => new Promise(resolve => { const id = nextId++; pending.set(id, resolve); socket.send(JSON.stringify({ id, method, params })); });
socket.addEventListener('message', e => {
  const m = JSON.parse(e.data);
  if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); return; }
  if (m.method === 'Runtime.exceptionThrown') { const d = m.params.exceptionDetails ?? {}; events.push((d.exception?.description || d.text || '').split('\n')[0]); }
  if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') events.push(((m.params.args ?? []).map(a => a.value ?? a.description ?? '').join(' ')).split('\n')[0]);
});
await new Promise(r => socket.addEventListener('open', r));
await send('Runtime.enable'); await send('Page.enable');
const sleep = ms => new Promise(r => setTimeout(r, ms));
const ev = async expr => { try { return (await send('Runtime.evaluate', { expression: expr, returnByValue: true })).result?.result?.value; } catch { return undefined; } };
const waitFor = async (expr, ms) => { const t = Date.now(); while (Date.now() - t < ms) { if (await ev(expr)) return Date.now() - t; await sleep(350); } return -1; };

const results = [];
for (let i = 0; i < cycles; i++) {
  events = [];
  const row = { i, submitDelay: delays[i % delays.length] };
  await send('Runtime.evaluate', { expression: "location.href='https://0.0.0.1/logout'" });
  row.loginShownMs = await waitFor("location.pathname==='/login' && !!document.getElementById('username')", 90000);
  if (row.loginShownMs < 0) { row.outcome = 'login-page-not-shown'; row.noRenderer = events.filter(e => e.includes('no browser renderer')).length; results.push(row); continue; }
  await sleep(row.submitDelay);
  await ev(`(()=>{const s=(id,v)=>{const el=document.getElementById(id);el.focus();el.value=v;el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}))};s('username',${JSON.stringify(user)});s('password',${JSON.stringify(pass)});const b=[...document.querySelectorAll('button')].find(x=>(x.textContent||'').trim()==='Đăng nhập');if(b)b.click();return !!b})()`);
  row.afterLoginMs = await waitFor(`(location.pathname!=='/login' && !!document.querySelector('h1')) || ${errorUiExpr}`, 90000);
  await sleep(1500);
  row.noRenderer = events.filter(e => e.includes('no browser renderer')).length;
  row.errorUi = !!(await ev("(()=>{const e=document.getElementById('blazor-error-ui');return !!e && getComputedStyle(e).display==='block'})()"));
  row.finalPath = await ev('location.pathname');
  row.outcome = (row.noRenderer || row.errorUi) ? 'RENDERER-ERROR' : (row.afterLoginMs < 0 ? 'login-did-not-complete' : 'ok');
  results.push(row);
}
const bad = results.filter(r => r.outcome !== 'ok');
console.log(JSON.stringify({ cycles, ok: results.length - bad.length, failed: bad.length, rendererErrors: results.filter(r => r.outcome === 'RENDERER-ERROR').length, results }, null, 1));
socket.close();
