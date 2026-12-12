// Read-only diagnostic: inspect the POS WebView document through the Chrome DevTools Protocol.
import { readFile } from 'node:fs/promises';

const devtoolsUrl = process.argv[2];
const expressionFile = process.argv[3];
const expression = await readFile(expressionFile, 'utf8');

const targets = await (await fetch(`${devtoolsUrl}/json`)).json();
const page = targets.find(t => t.type === 'page');
if (!page) { console.log(JSON.stringify({ error: 'no page target', targets }, null, 2)); process.exit(2); }

const socket = new WebSocket(page.webSocketDebuggerUrl);
const pending = new Map();
let nextId = 1;
const consoleEntries = [];

const send = (method, params = {}) => new Promise(resolve => {
  const id = nextId++;
  pending.set(id, resolve);
  socket.send(JSON.stringify({ id, method, params }));
});

socket.addEventListener('message', event => {
  const message = JSON.parse(event.data);
  if (message.id && pending.has(message.id)) { pending.get(message.id)(message); pending.delete(message.id); return; }
  if (message.method === 'Runtime.consoleAPICalled')
    consoleEntries.push({ kind: 'console.' + message.params.type, text: (message.params.args ?? []).map(a => a.value ?? a.description ?? a.type).join(' ') });
  if (message.method === 'Runtime.exceptionThrown')
    consoleEntries.push({ kind: 'exception', text: message.params.exceptionDetails?.exception?.description ?? message.params.exceptionDetails?.text });
});

await new Promise(resolve => socket.addEventListener('open', resolve));
await send('Runtime.enable');

const result = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
await new Promise(r => setTimeout(r, 800));

console.log(JSON.stringify({
  pageUrl: page.url,
  value: result.result?.result?.value ?? null,
  evaluationError: result.result?.exceptionDetails?.exception?.description ?? null,
  console: consoleEntries
}, null, 2));
socket.close();
