import { h } from './dom.js';
import { num } from './format.js';

const KIND = {
  prefix: 'pref', suffix: 'suff', implicit: 'implicit', crafted: 'crafted', fractured: 'fract', enchant: 'enchant',
  rune: 'rune', desecrated: 'corrupt', veiled: 'veiled', scourge: 'scourge', crucible: 'crucible',
};

const PROPERTY = {
  pdps: 'Physical DPS', edps: 'Elemental DPS', dps: 'Total DPS', aps: 'Attacks per Second',
  crit: 'Critical Strike Chance', ar: 'Armour', ev: 'Evasion', es: 'Energy Shield', ward: 'Ward', block: 'Block Chance',
  ilvl: 'Item Level', links: 'Linked Sockets', gem_level: 'Gem Level', quality: 'Quality',
};

const FIXED_RANGE = { ilvl: [1, 100], links: [1, 6], gem_level: [1, 21], quality: [0, 30] };

const LIMIT = 999999;

const decimals = (...values) => Math.min(2, Math.max(0, ...values.filter((v) => v !== null && v !== undefined)
  .map((v) => (String(v).split('.')[1] ?? '').length)));

const round = (v, d) => Math.round(v * 10 ** d) / 10 ** d;

function row({ head, filter, value, lo, hi, better, note, onChange }) {
  const d = decimals(value, lo, hi, filter.threshold);
  const step = d ? 10 ** -d : 1;
  const el = h(`div.frow${filter.enabled ? '.on' : ''}`);
  const check = h('input.check', { type: 'checkbox', checked: filter.enabled });
  const toggle = (on) => {
    filter.enabled = on;
    check.checked = on;
    el.classList.toggle('on', on);
  };
  check.addEventListener('change', () => {
    toggle(check.checked);
    onChange();
  });
  el.append(h('label.fhead', check, head));
  if (note) el.append(h('div.note', note));
  if (value === null || value === undefined) return el;

  const min = Math.min(lo, value, filter.threshold ?? value);
  const max = Math.max(hi, value, filter.threshold ?? value);
  const slider = h('input', { type: 'range', min, max: max === min ? min + step : max, step, value: filter.threshold ?? value });
  const input = h('input.input.num', { type: 'number', step, min: -LIMIT, max: LIMIT, value: round(filter.threshold ?? value, d) });
  const paint = () => {
    const t = Number(slider.value);
    const at = ((t - min) / (Number(slider.max) - min)) * 100;
    slider.style.setProperty('--track', better < 0
      ? `linear-gradient(90deg, var(--gold) ${at}%, var(--line-2) ${at}%)`
      : `linear-gradient(90deg, var(--line-2) ${at}%, var(--gold) ${at}%)`);
  };
  const set = (v, from) => {
    filter.threshold = v;
    if (from !== slider) slider.value = v;
    if (from !== input) input.value = round(v, d);
    paint();
    if (!filter.enabled) toggle(true);
    onChange();
  };
  slider.addEventListener('input', () => set(Number(slider.value), slider));
  input.addEventListener('input', () => {
    const typed = Number(input.value);
    if (input.value === '' || !Number.isFinite(typed)) return;
    const v = Math.max(-LIMIT, Math.min(LIMIT, typed));
    if (v !== typed) input.value = String(v);
    set(v, input);
  });
  input.addEventListener('focus', () => input.select());
  const markAt = ((value - min) / (Number(slider.max) - min)) * 100;
  el.append(h('div.fctl',
    h('div.range', slider, h('div.mark', { style: { left: `${markAt}%` }, title: `Item roll: ${num(value)}` }),
      h('div.ends', h('span', num(round(min, d))), h('span', num(round(max, d))))),
    h('span.op', better < 0 ? '≤' : '≥'),
    input));
  paint();
  return el;
}

export function statRow(stat, onChange) {
  const affix = stat.kind === 'explicit' ? stat.affix : stat.kind;
  const label = KIND[affix] ?? (stat.kind === 'explicit' && !stat.affix ? null : KIND[stat.kind]);
  const head = [
    label ? h(`span.badge.k-${affix || stat.kind}`, label) : null,
    stat.tier ? h('span.tier', `T${stat.tier}`) : null,
    h('span.ftext', stat.text),
  ];
  const value = stat.value;
  let lo = stat.rollMin;
  let hi = stat.rollMax;
  if (value !== null && value !== undefined && (lo === null || lo === undefined || hi === null || hi === undefined || lo === hi)) {
    lo = value >= 0 ? Math.floor(value * 0.5) : Math.ceil(value * 1.5);
    hi = value >= 0 ? Math.ceil(value * 1.5) : Math.floor(value * 0.5);
    if (lo === hi) hi = lo + 1;
  }
  const note = stat.approximate ? 'Searched as an explicit mod — no dedicated filter on trade site' : null;
  return row({ head, filter: stat, value, lo, hi, better: stat.better, note, onChange });
}

export function numberRow(filter, onChange) {
  const fixed = FIXED_RANGE[filter.key];
  const v = filter.value;
  const d = decimals(v);
  const [lo, hi] = fixed ?? (d ? [round(v * 0.6, d), round(v * 1.25, d)] : [Math.floor(v * 0.6), Math.ceil(v * 1.25)]);
  const head = [h('span.ftext', PROPERTY[filter.key] ?? filter.label), h('span.gold', num(v))];
  return row({ head, filter, value: v, lo, hi, better: 1, onChange });
}

export function corruptedRow(flag, onChange) {
  const state = () => (!flag.enabled ? 'any' : flag.value ? 'yes' : 'no');
  const options = [['any', 'Any'], ['yes', 'Corrupted'], ['no', 'Uncorrupted']];
  const group = h('div.segmented');
  const render = () => group.replaceChildren(...options.map(([key, text]) => h(`button${state() === key ? '.on' : ''}`, {
    type: 'button',
    onclick: () => {
      flag.enabled = key !== 'any';
      flag.value = key === 'yes';
      render();
      onChange();
    },
  }, text)));
  render();
  return h('div.frow', h('div.row', h('span.ftext.grow', 'Corrupted'), group));
}
