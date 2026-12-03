import { h } from './dom.js';

const NS = 'http://www.w3.org/2000/svg';
const svg = (tag, attrs) => {
  const el = document.createElementNS(NS, tag);
  for (const [k, v] of Object.entries(attrs)) el.setAttribute(k, v);
  return el;
};

function path(values, width, height, pad) {
  const finite = values.filter((v) => Number.isFinite(v));
  const lo = Math.min(...finite);
  const hi = Math.max(...finite);
  const span = hi - lo || 1;
  const step = values.length > 1 ? width / (values.length - 1) : 0;
  const points = values.map((v, i) => (Number.isFinite(v) ? [i * step, pad + (height - 2 * pad) * (1 - (v - lo) / span)] : null));
  return { points, d: points.filter(Boolean).map(([x, y], i) => `${i ? 'L' : 'M'}${x.toFixed(1)},${y.toFixed(1)}`).join('') };
}

/** A small trend line for a table row; gold when rising, red when falling. */
export function sparkline(values) {
  const el = svg('svg', { class: 'spark', viewBox: '0 0 90 24', preserveAspectRatio: 'none' });
  if (values.filter((v) => Number.isFinite(v)).length < 2) return el;
  const { d } = path(values, 90, 24, 3);
  const rising = values.at(-1) >= values.find((v) => Number.isFinite(v));
  el.append(svg('path', { d, fill: 'none', stroke: rising ? 'var(--gold)' : 'var(--bad)', 'stroke-width': 1.5, 'vector-effect': 'non-scaling-stroke' }));
  return el;
}

/** A price chart; the price under the mouse is shown in a tip. points: [{label, value}]. */
export function chart(points, format) {
  const width = 300;
  const height = 160;
  const values = points.map((p) => p.value);
  const box = h('div.chart');
  const el = svg('svg', { viewBox: `0 0 ${width} ${height}`, preserveAspectRatio: 'none' });
  const { points: xy, d } = path(values, width, height, 10);
  const area = `${d}L${width},${height}L0,${height}Z`;
  const gradient = svg('linearGradient', { id: 'fade', x1: 0, x2: 0, y1: 0, y2: 1 });
  gradient.append(svg('stop', { offset: '0', 'stop-color': '#c9a466', 'stop-opacity': '.28' }), svg('stop', { offset: '1', 'stop-color': '#c9a466', 'stop-opacity': '0' }));
  const defs = svg('defs', {});
  defs.append(gradient);
  const cursor = svg('line', { y1: 0, y2: height, stroke: 'var(--line-2)', 'stroke-dasharray': '3 3', visibility: 'hidden', 'vector-effect': 'non-scaling-stroke' });
  el.append(defs, svg('path', { d: area, fill: 'url(#fade)' }),
    svg('path', { d, fill: 'none', stroke: 'var(--gold)', 'stroke-width': 2, 'vector-effect': 'non-scaling-stroke' }), cursor);
  const tip = h('div.tip', { hidden: true });
  const dot = h('div.pt', { hidden: true });
  box.append(el, dot, tip, h('div.axis', h('span', points[0]?.label ?? ''), h('span', points.at(-1)?.label ?? '')));
  el.addEventListener('mousemove', (e) => {
    const rect = el.getBoundingClientRect();
    const i = Math.round(((e.clientX - rect.left) / rect.width) * (points.length - 1));
    const at = xy[Math.max(0, Math.min(points.length - 1, i))];
    if (!at) return;
    const p = points[xy.indexOf(at)];
    cursor.setAttribute('visibility', 'visible');
    cursor.setAttribute('x1', at[0]);
    cursor.setAttribute('x2', at[0]);
    dot.hidden = false;
    dot.style.left = `${(at[0] / width) * 100}%`;
    dot.style.top = `${(at[1] / height) * rect.height}px`;
    tip.hidden = false;
    tip.replaceChildren(h('span.muted', `${p.label}: `), format(p.value));
    // Centred over the point, but never past the chart's edges: the panel next to it would cover the overflow.
    const half = tip.offsetWidth / 2;
    const x = (at[0] / width) * rect.width;
    tip.style.left = `${Math.min(Math.max(x, half), Math.max(half, rect.width - half))}px`;
    tip.style.top = `${(at[1] / height) * rect.height - 8}px`;
  });
  el.addEventListener('mouseleave', () => {
    cursor.setAttribute('visibility', 'hidden');
    dot.hidden = true;
    tip.hidden = true;
  });
  return box;
}
