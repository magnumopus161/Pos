// Decisive experiment: does a full-document navigation (what forceLoad does) double-inject the
// native bridge, and does a plain reload not? Captures full exception details.
import { readFile } from 'node:fs/promises';

const devtoolsUrl = process.argv[2];
const mode = process.argv[3] ?? 'navigate'; // navigate | reload

const targets = await (await fetch(`${devtoolsUrl}/json`)).json();
const page = targets.find(t => t.type === 'page');
if (!page) { console.log(JSON.stringify({ error: 'no page target' })); process.exit(2); }

const socket = new WebSocket(page.webSocketDebuggerUrl);
const pending = new Map();
let nextId = 1;
const events = [];

const send = (method, params = {}) => new Promise(resolve => {
  const id = nextId++;
  pending.set(id, resolve);
  socket.send(JSON.stringify({ id, method, params }));
});

socket.addEventListener('message', event => {
  const message = JSON.parse(event.data);
  if (message.id && pending.has(message.id)) { pending.get(message.id)(message); pending.delete(message.id); return; }
  if (message.method === 'Runtime.exceptionThrown') {
    const d = message.params.exceptionDetails ?? {};
    events.push({
      kind: 'exception',
      text: d.exception?.description || d.text,
      scriptId: d.scriptId,
      url: d.url,
      lineNumber: d.lineNumber,
      columnNumber: d.columnNumber
    });
  }
  if (message.method === 'Runtime.consoleAPICalled' && message.params.type === 'error') {
    events.push({ kind: 'console.error', text: (message.params.args ?? []).map(a => a.value ?? a.description ?? a.type).join(' ') });
  }
  if (message.method === 'Page.frameNavigated') {
    events.push({ kind: 'frameNavigated', url: message.params.frame?.url, loaderId: message.params.frame?.loaderId });
  }
});

await new Promise(resolve => socket.addEventListener('open', resolve));
await send('Page.enable');
await send('Runtime.enable');

const target = mode === 'reload' ? 'location.reload()' : "location.href='https://0.0.0.1/settings'";
await send('Runtime.evaluate', { expression: target });
await new Promise(r => setTimeout(r, 9000));

console.log(JSON.stringify({ mode, startUrl: page.url, events }, null, 2));
socket.close();
