import { call } from '../bridge.js';
import { h, mount, dropdown } from '../dom.js';
import { fixed2, int, num, clockTime } from '../format.js';
import { sparkline, chart } from '../chart.js';

const CATEGORY = {
  Currency: 'Currency', Fragment: 'Fragments', Fragments: 'Fragments', Essence: 'Essences', Essences: 'Essences', Oil: 'Oils',
  DivinationCard: 'Divination Cards', Fossil: 'Fossils', DeliriumOrb: 'Delirium Orbs', Tattoo: 'Tattoos', Omen: 'Omens',
  Runegraft: 'Runegrafts', AllflameEmber: 'Allflame Embers', Resonator: 'Resonators', Artifact: 'Artifacts', Runes: 'Runes',
  SoulCores: 'Soul Cores', Expedition: 'Expedition', Ritual: 'Ritual', Delirium: 'Delirium', Breach: 'Breach', Abyss: 'Abyss',
  UncutGems: 'Uncut Gems', LineageSupportGems: 'Lineage Support Gems', Idols: 'Idols', Verisium: 'Verisium',
};
const UNIT = { chaos: 'Chaos', divine: 'Divine', exalted: 'Exalted' };
const DAYS = ['6d ago', '5d ago', '4d ago', '3d ago', '2d ago', 'yesterday', 'today'];

export function render(root, { game }) {
  const st = {
    leagues: [],
    league: localStorage.getItem(`market.league.${game}`),
    categories: [],
    category: localStorage.getItem(`market.category.${game}`) ?? 'Currency',
    unit: localStorage.getItem(`market.unit.${game}`) ?? 'auto',
    query: '',
    sort: 'price',
    desc: true,
    snapshot: null,
    pick: null,
    error: null,
  };
  let alive = true;

  const leftCol = h('div.book-col.book-col-left');
  const rightCol = h('div.book-col.book-col-right');
  const spread = h('div.book-spread', leftCol, rightCol);
  mount(root, spread);

  const cats = h('nav.cats');
  const rowsWrap = h('div.market-rows-wrap');
  const toolbarBox = h('div');

  mount(leftCol,
    h('div.ch-title', 'Currency Market'),
    toolbarBox,
    h('div.market-left-grid', cats, rowsWrap));

  const unitOf = (id) => st.snapshot?.units.find((u) => u.id === id);
  const price = (value) => {
    const units = st.snapshot.units;
    const primary = unitOf(st.snapshot.primary) ?? { id: st.snapshot.primary, rate: 1 };
    let unit = st.unit === 'auto' ? null : unitOf(st.unit);
    if (!unit) {
      const divine = unitOf('divine');
      unit = divine && value * divine.rate >= 1 ? divine : unitOf('chaos') ?? primary;
    }
    return { amount: value * unit.rate, unit: units.includes(unit) ? unit : primary };
  };
  const priceNode = (value, cls = 'price-cell') => {
    const p = price(value);
    return h(`span.${cls}`, fixed2(p.amount), p.unit.icon ? h('img', { src: p.unit.icon, alt: '', title: UNIT[p.unit.id] ?? p.unit.name }) : ` ${p.unit.id}`);
  };
  const volumeNode = (value) => {
    const p = price(value);
    return h('span.price-cell', int(p.amount), p.unit.icon ? h('img', { src: p.unit.icon, alt: '' }) : ` ${p.unit.id}`);
  };

  async function start() {
    try {
      const [leagues, categories] = await Promise.all([call('market.leagues', game), call('market.categories', game)]);
      if (!alive) return;
      st.leagues = leagues;
      st.categories = categories;
      if (!leagues.includes(st.league)) st.league = leagues[0];
      if (!categories.includes(st.category)) st.category = categories[0];
      renderCats();
      await load();
    } catch (error) {
      st.error = error.message;
      renderLeft();
      renderDetail();
    }
  }

  async function load() {
    st.snapshot = null;
    st.pick = null;
    st.error = null;
    renderLeft();
    renderDetail();
    try {
      const snapshot = await call('market.snapshot', { game, league: st.league, category: st.category });
      if (!alive) return;
      st.snapshot = snapshot;
      // Auto-select top item so right page immediately displays a rich analytical chronicle!
      if (snapshot?.lines?.length) {
        const sorted = [...snapshot.lines].sort((a, b) => b.value - a.value);
        st.pick = sorted[0];
      }
    } catch (error) {
      st.error = error.message;
    }
    renderLeft();
    renderDetail();
  }

  function renderCats() {
    mount(cats, st.categories.map((c) => h(`button${c === st.category ? '.on' : ''}`, {
      type: 'button',
      onclick: () => {
        st.category = c;
        localStorage.setItem(`market.category.${game}`, c);
        renderCats();
        load();
      },
    }, CATEGORY[c] ?? c)));
  }

  function renderToolbar() {
    const league = dropdown(st.leagues.map((l) => ({ value: l, label: l })), st.league, (value) => {
      st.league = value;
      localStorage.setItem(`market.league.${game}`, value);
      load();
    }, { label: 'League' });
    const search = h('input.input.search', { placeholder: 'Filter…', value: st.query });
    search.addEventListener('input', () => {
      st.query = search.value.trim().toLowerCase();
      renderRows();
    });
    const units = [{ id: 'auto', name: 'Auto' }, ...(st.snapshot?.units ?? []).map((u) => ({ id: u.id, name: UNIT[u.id] ?? u.name }))];
    const unit = h('div.segmented', units.map((u) => h(`button${st.unit === u.id ? '.on' : ''}`, {
      type: 'button',
      title: u.id === 'auto' ? 'Under 1 Divine shown in Chaos' : '',
      onclick: () => {
        st.unit = u.id;
        localStorage.setItem(`market.unit.${game}`, u.id);
        renderLeft();
        renderDetail();
      },
    }, u.name)));
    mount(toolbarBox, h('div.market-toolbar', league, search, unit));
  }

  function renderLeft() {
    renderToolbar();
    if (st.error) return mount(rowsWrap, h('div.empty.bad', st.error));
    if (!st.snapshot) return mount(rowsWrap, h('div.empty', h('div.spinner', { style: { margin: '0 auto' } })));
    renderRows();
  }

  function sortBy(key) {
    st.desc = st.sort === key ? !st.desc : key !== 'name';
    st.sort = key;
    renderRows();
  }

  function renderRows() {
    if (!st.snapshot) return;
    const lines = st.snapshot.lines.filter((l) => !st.query || l.name.toLowerCase().includes(st.query));
    const dir = st.desc ? -1 : 1;
    lines.sort((a, b) => dir * (st.sort === 'name' ? a.name.localeCompare(b.name)
      : st.sort === 'change' ? (a.change ?? 0) - (b.change ?? 0) : a.value - b.value));
    const th = (key, text, cls = '') => h(`th.sort${cls}`, { onclick: () => sortBy(key) }, text, st.sort === key ? (st.desc ? ' ↓' : ' ↑') : '');
    mount(rowsWrap, h('table.table',
      h('thead', h('tr', h('th', ''), th('name', 'Name'), th('price', 'Price', '.num'), th('change', '7d', '.num'), h('th', 'Trend'))),
      h('tbody', lines.map((l) => h(`tr.pick${st.pick?.id === l.id ? '.on' : ''}`, {
        onclick: () => {
          st.pick = l;
          renderRows();
          renderDetail();
        },
      },
      h('td', { style: { width: '32px' } }, l.icon ? h('img.icon', { src: l.icon, alt: '', loading: 'lazy' }) : null),
      h('td', l.name),
      h('td.num', priceNode(l.value)),
      h(`td.num.${(l.change ?? 0) >= 0 ? 'good' : 'bad'}`, l.change === null || l.change === undefined ? '—' : `${l.change > 0 ? '+' : ''}${num(l.change)}%`),
      h('td', sparkline(l.trend)))))));
  }

  function renderDetail() {
    if (!st.snapshot || !st.pick) {
      return mount(rightCol,
        h('div.ch-title', 'Item Chronicle'),
        h('div.empty', st.error ? st.error : 'Select an item from the ledger on the left page.'));
    }
    const s = st.snapshot;
    const l = st.pick;
    const finite = l.trend.filter((d) => Number.isFinite(d));
    const last = finite.at(-1) ?? 0;
    const points = l.trend.map((d, i) => ({
      label: DAYS[i + DAYS.length - l.trend.length] ?? '',
      value: Number.isFinite(d) ? (l.value * (1 + d / 100)) / (1 + last / 100) : null,
    }));
    const other = s.units.filter((u) => u.id !== price(l.value).unit.id && u.id in UNIT);
    const divine = unitOf('divine');
    const chaos = unitOf('chaos');

    mount(rightCol,
      h('div.ch-title', `${l.name} · Chronicle`),
      h('div.market-detail-head',
        h('div.row',
          l.icon ? h('img', { src: l.icon, alt: '' }) : null,
          h('div',
            h('div', { style: { fontSize: 'calc(16px * var(--ui-font-scale, 1.12))', color: '#140903' } }, l.name),
            h('div.muted', { style: { fontSize: 'calc(12px * var(--ui-font-scale, 1.12))' } }, `poe.ninja · Updated ${clockTime(s.at)}`))),
        h('div', { style: { textAlign: 'right' } },
          h('div', { style: { fontSize: 'calc(18px * var(--ui-font-scale, 1.12))', color: '#3d2104' } }, priceNode(l.value, 'price-cell')),
          h('div.muted', { style: { fontSize: 'calc(12px * var(--ui-font-scale, 1.12))' } },
            other.slice(0, 2).map((u) => `= ${fixed2(l.value * u.rate)} ${UNIT[u.id] ?? u.name}`).join(' · ')))),
      finite.length > 1
        ? chart(points, (v) => priceNode(v))
        : h('div.empty', 'No 7-day history available'),
      h('div.book-kpi-grid', { style: { marginTop: '10px', marginBottom: 0 } },
        divine && chaos
          ? h('div.book-kpi-cell',
            h('div.label', 'Divine Rate'),
            h('div.value', fixed2(chaos.rate / divine.rate), chaos.icon ? h('img', { src: chaos.icon, alt: '', style: { width: '18px', height: '18px', marginLeft: '5px', verticalAlign: '-3px' } }) : ' c'),
            h('div.hint', 'chaos per divine'))
          : h('div.book-kpi-cell', h('div.label', 'Category'), h('div.value', int(s.lines.length)), h('div.hint', CATEGORY[st.category] ?? st.category)),
        h('div.book-kpi-cell',
          h('div.label', '24h Volume'),
          h('div.value', volumeNode(l.volume)),
          h('div.hint', `${int(s.lines.length)} items in ${CATEGORY[st.category] ?? st.category}`))));
  }

  start();
  return () => {
    alive = false;
  };
}
