// The page's line to the app: call(method, args) -> Promise, on(event, handler).
// Outside the app (a plain browser while developing) the dev mock answers instead.
const host = window.chrome?.webview;
const pending = new Map();
const listeners = new Map();
let nextId = 1;
let mock = null;

if (host) {
  host.addEventListener('message', (e) => receive(e.data));
} else {
  mock = import('../dev/mock.js').then((m) => {
    m.install(receive);
    return m;
  });
}

function receive(message) {
  if (message.event) {
    for (const handler of listeners.get(message.event) ?? []) handler(message.data);
    return;
  }
  const waiter = pending.get(message.id);
  if (!waiter) return;
  pending.delete(message.id);
  if (message.error) waiter.reject(Object.assign(new Error(message.error.message), message.error));
  else waiter.resolve(message.result);
}

export function call(method, args) {
  const id = nextId++;
  return new Promise((resolve, reject) => {
    pending.set(id, { resolve, reject });
    if (host) host.postMessage({ id, method, args });
    else mock.then((m) => m.send({ id, method, args }));
  });
}

export function on(event, handler) {
  if (!listeners.has(event)) listeners.set(event, new Set());
  listeners.get(event).add(handler);
  return () => listeners.get(event).delete(handler);
}
