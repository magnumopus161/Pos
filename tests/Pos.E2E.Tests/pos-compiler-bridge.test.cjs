const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

function bridge() {
  const html = fs.readFileSync(path.resolve(__dirname, '../../src/Pos.App/wwwroot/index.html'), 'utf8');
  const script = html.match(/<script>\s*\/\/ The WebView's[\s\S]*?<\/script>/)?.[0];
  assert.ok(script, 'The actual POS compiler bridge script must be exercised');
  const calls = { hello: [], destroy: [] };
  let observer;
  class Element {
    constructor(parentElement = null, connected = true) {
      this.nodeType = 1;
      this.parentElement = parentElement;
      this.isConnected = connected;
    }
  }
  const body = new Element();
  vm.runInNewContext(script.replace(/<\/?script>/g, ''), {
    document: { body },
    up: { hello: node => calls.hello.push(node), destroy: node => calls.destroy.push(node) },
    addEventListener: (name, callback) => { assert.equal(name, 'DOMContentLoaded'); callback(); },
    MutationObserver: class {
      constructor(callback) { observer = callback; }
      observe(node, options) { assert.equal(node, body); assert.equal(options.subtree, true); }
    }
  });
  assert.deepEqual(calls.hello, [body], 'Initial document compilation remains intact');
  calls.hello.length = 0;
  return { Element, body, calls, mutate: records => observer(records) };
}

test('a render batch containing a calendar and 500 descendants scans only its live root', () => {
  const { Element, body, calls, mutate } = bridge();
  const root = new Element(body);
  const children = Array.from({ length: 500 }, () => new Element(root));
  mutate([{ addedNodes: [root], removedNodes: [] }, ...children.map(node => ({ addedNodes: [node], removedNodes: [] }))]);
  assert.deepEqual(calls.hello, [root]);
});

test('nested added nodes are covered even when the descendant record arrives first', () => {
  const { Element, body, calls, mutate } = bridge();
  const root = new Element(body);
  const child = new Element(root);
  mutate([{ addedNodes: [child, root, child], removedNodes: [] }]);
  assert.deepEqual(calls.hello, [root]);
});

test('an element removed before observer delivery is never compiled', () => {
  const { Element, calls, mutate } = bridge();
  const removed = new Element(null, false);
  mutate([{ addedNodes: [removed], removedNodes: [removed] }]);
  assert.deepEqual(calls.hello, []);
  assert.deepEqual(calls.destroy, [removed]);
});

test('moving an already connected element compiles it without tearing down its state', () => {
  const { Element, body, calls, mutate } = bridge();
  const moved = new Element(body);
  mutate([{ addedNodes: [moved], removedNodes: [moved] }]);
  assert.deepEqual(calls.hello, [moved]);
  assert.deepEqual(calls.destroy, []);
});

test('independent roots each compile while text nodes are ignored', () => {
  const { Element, body, calls, mutate } = bridge();
  const a = new Element(body), b = new Element(body);
  mutate([{ addedNodes: [a, { nodeType: 3 }, b], removedNodes: [{ nodeType: 3 }] }]);
  assert.deepEqual(calls.hello, [a, b]);
  assert.deepEqual(calls.destroy, []);
});
