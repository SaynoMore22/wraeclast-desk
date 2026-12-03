import { call, on } from '../bridge.js';
import { h, mount } from '../dom.js';
import { duration, clockTime, dayLabel, int } from '../format.js';

export function render(root, { game }) {
  let state = null;
  let loadedAt = 0;
  let alive = true;
  const leftCol = h('div.book-col.book-col-left');
  const rightCol = h('div.book-col.book-col-right');
  mount(root, h('div.book-spread', leftCol, rightCol));

  async function load() {
    state = await call('maps.state', game);
    loadedAt = Date.now();
    if (alive) draw();
  }

  const timer = h('div.timer');
  const tick = () => {
    if (!state?.current) return;
    const extra = state.running ? (Date.now() - loadedAt) / 1000 : 0;
    timer.textContent = duration(state.current.seconds + extra);
  };

  function draw() {
    const today = new Date().toDateString();
    const todays = state.history.filter((r) => new Date(r.started).toDateString() === today);
    const avg = todays.length ? todays.reduce((s, r) => s + r.seconds, 0) / todays.length : 0;
    const c = state.current;
    const ch = state.character;
    mount(leftCol,
      h('div.ch-title', 'Map Tracker'),
      h('div.book-col-scroll',
        c ? h('div.card.now',
          h('div', h('div.muted', state.running ? [h('span.live'), 'Currently in map'] : 'Last map (paused)'),
            h('h2', c.name || c.areaId),
            h('div.chips', h('span', `Area Level ${c.level}`), h('span', `Deaths: ${c.deaths}`), h('span', `Level ups: ${c.levelUps}`))),
          timer)
          : h('div.card.now', h('div.muted', state.watching ? 'Enter a map — the timer starts automatically' : 'Launch the game — tracker reads Client.txt'), h('div')),
        h('div.book-kpi-grid', { style: { marginTop: '10px' } },
          stat('Maps today', int(todays.length), 'from game log'),
          stat('Average time', todays.length ? duration(avg) : '—', 'today'),
          stat('Deaths today', int(todays.reduce((s, r) => s + r.deaths, 0)), ''),
          stat('Character', ch ? `${ch.level}` : '—', ch ? `${ch.name} · ${ch.class}` : 'level appears after first level up'))));

    mount(rightCol,
      h('div.ch-title', 'Expedition Ledger'),
      h('div.book-col-scroll',
        state.history.length ? h('table.table',
          h('thead', h('tr', h('th', 'When'), h('th', 'Map'), h('th.num', 'Lvl'), h('th.num', 'Time'), h('th.num', 'Deaths'))),
          h('tbody', state.history.map((r) => h('tr',
            h('td.muted', `${dayLabel(r.started)}, ${clockTime(r.started)}`),
            h('td', r.name || r.areaId),
            h('td.num', r.level),
            h('td.num.gold', duration(r.seconds)),
            h(`td.num${r.deaths ? '.bad' : ''}`, r.deaths)))))
          : h('div.empty', 'Completed maps will appear here')));
    tick();
  }

  function stat(label, value, hint) {
    return h('div.book-kpi-cell', h('div.label', label), h('div.value', value), h('div.hint', hint));
  }

  const off = on('maps.changed', (g) => {
    if (g === game) load();
  });
  const interval = setInterval(tick, 1000);
  load();
  return () => {
    alive = false;
    off();
    clearInterval(interval);
  };
}
