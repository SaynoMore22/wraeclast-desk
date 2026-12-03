// h('div.card.row', {onclick}, child, 'text') -> element. Attributes starting with "on" become listeners.
export function h(spec, props, ...children) {
  const [tag, ...classes] = spec.split('.');
  const el = document.createElement(tag || 'div');
  if (classes.length) el.className = classes.join(' ');
  if (props !== null && props !== undefined && (typeof props !== 'object' || props instanceof Node || Array.isArray(props))) {
    children.unshift(props);
    props = null;
  }
  for (const [key, value] of Object.entries(props ?? {})) {
    if (value === undefined || value === null || value === false) continue;
    if (key.startsWith('on')) el.addEventListener(key.slice(2), value);
    else if (key === 'class') el.className += ` ${value}`;
    else if (key === 'style' && typeof value === 'object') Object.assign(el.style, value);
    else if (key in el && key !== 'list') el[key] = value;
    else el.setAttribute(key, value === true ? '' : value);
  }
  append(el, children);
  return el;
}

function append(el, children) {
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    el.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
}

export function mount(el, ...children) {
  el.replaceChildren();
  append(el, children);
  return el;
}

export const $ = (selector, root = document) => root.querySelector(selector);

export function debounce(fn, ms) {
  let timer = 0;
  const run = (...args) => {
    clearTimeout(timer);
    timer = setTimeout(() => fn(...args), ms);
  };
  run.now = (...args) => {
    clearTimeout(timer);
    fn(...args);
  };
  return run;
}

// A dropdown that stays inside the page (native <select> popups would take focus from the price window).
export function dropdown(options, value, onChange, { label } = {}) {
  const root = h('div.dropdown');
  const button = h('button', { type: 'button' });
  const list = h('ul', { hidden: true });
  const render = () => {
    const current = options.find((o) => o.value === value);
    mount(button, label ? h('span.muted', label) : null, h('span.ellipsis', current?.label ?? value ?? '—'));
    mount(list, options.map((o) => h(`li${o.value === value ? '.on' : ''}`, {
      onclick: (e) => {
        e.stopPropagation();
        close();
        if (o.value === value) return;
        value = o.value;
        render();
        onChange(value);
      },
    }, o.label)));
  };
  const close = () => {
    list.hidden = true;
    root.classList.remove('open');
    document.removeEventListener('click', close);
  };
  button.addEventListener('click', (e) => {
    e.stopPropagation();
    if (!list.hidden) return close();
    list.hidden = false;
    root.classList.add('open');
    list.querySelector('.on')?.scrollIntoView({ block: 'nearest' });
    document.addEventListener('click', close);
  });
  root.set = (next, nextOptions) => {
    value = next;
    if (nextOptions) options = nextOptions;
    render();
  };
  render();
  root.append(button, list);
  return root;
}
