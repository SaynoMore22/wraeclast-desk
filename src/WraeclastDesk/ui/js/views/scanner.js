import { call, on } from '../bridge.js';
import { h, mount, dropdown } from '../dom.js';

function formatRect(r) {
  if (!r || r.width <= 10 || r.height <= 10) return 'Not set';
  return `${r.x}, ${r.y} · ${r.width}×${r.height}`;
}

function tierClass(rating) {
  const r = (rating ?? '').toUpperCase().trim();
  if (r === 'S+' || r === 'S') return 'tier-s';
  if (r === 'A') return 'tier-a';
  if (r === 'B') return 'tier-b';
  if (r === 'C') return 'tier-c';
  return 'tier-low';
}

export function render(root, { game }) {
  const st = {
    data: null,
    rumours: [],
    rumourQuery: '',
    refreshing: false,
    rumoursOpen: localStorage.getItem('scanner.rumoursOpen') !== '0',
  };
  let alive = true;
  const leftCol = h('div.book-col.book-col-left');
  const rightCol = h('div.book-col.book-col-right');
  mount(root, h('div.book-spread.scanner-page', leftCol, rightCol));

  async function load() {
    try {
      const [data, rumours] = await Promise.all([
        call('ancients.state'),
        st.rumours.length ? Promise.resolve(st.rumours) : call('ancients.rumours'),
      ]);
      if (!alive) return;
      st.data = data;
      st.rumours = Array.isArray(rumours) ? rumours : [];
      draw();
    } catch {
      // ignore
    }
  }

  load();
  const off = on('ancients.changed', () => load());

  async function patch(p) {
    st.data = await call('ancients.update', p);
    draw();
  }

  function heroBar(cfg) {
    const updated = st.data.priceUpdatedAt
      ? new Date(st.data.priceUpdatedAt).toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', hour12: false })
      : null;

    return h('div.card.scanner-hero',
      h('div.scanner-hero-info',
        h('div.scanner-hero-title',
          h('span', 'OCR Price Scanner, Island Rumours & Ritual Chime'),
          st.data.scanning ? h('span.live-pill-badge', '● Scanner Active') : null,
        ),
        h('div.scanner-hotkeys',
          h('span.hk-chip', h('kbd', cfg.toggleHotkey), 'Start / Stop Scanner'),
          h('span.hk-chip', h('kbd', cfg.calibrateHotkey), 'Panel Region'),
          h('span.hk-chip', h('kbd', cfg.ritualHotkey), 'Ritual Counter'),
          h('span.hk-chip', h('kbd', cfg.debugHotkey), 'Debug Boxes'),
        ),
      ),
      h('div.scanner-hero-prices',
        h('div.price-index-meta',
          h('strong', st.data.priceCount > 0 ? `${st.data.priceCount} items` : 'Price index not loaded'),
          h('span.muted', st.data.priceLeague ? `${st.data.priceLeague}${updated ? ` · ${updated}` : ''}` : 'poe.ninja (loads on scan)'),
        ),
        h('button.btn', {
          type: 'button',
          disabled: st.refreshing,
          onclick: async () => {
            st.refreshing = true;
            draw();
            try {
              st.data = await call('ancients.refreshPrices', game);
            } finally {
              st.refreshing = false;
              if (alive) draw();
            }
          },
        }, st.refreshing ? 'Loading...' : 'Refresh Prices'),
      ),
    );
  }

  function priceScannerCard(cfg) {
    const langOptions = [
      { value: 'auto', label: 'Auto (Windows language)' },
      { value: 'en', label: 'English (en)' },
      { value: 'ru', label: 'Russian (ru)' },
    ];

    const langPicker = dropdown(langOptions, cfg.ocrLanguage ?? 'auto', (value) => {
      patch({ ocrLanguage: value });
    });

    const offsetSlider = h('input.range-input', {
      type: 'range',
      min: -120,
      max: 240,
      step: 4,
      value: cfg.overlayXOffset ?? 12,
      onchange: (e) => patch({ overlayXOffset: Number(e.target.value) }),
    });

    const rows = st.data.lastRows ?? [];

    return h('div.card.scanner-card',
      h('div.scanner-card-head',
        h('div',
          h('h2', 'Reward & Currency List OCR Scanner'),
          h('p.muted', 'Reads item rows inside the calibrated region (Ritual, Currency Exchange, Ultimatum, Uncut Gems) and draws poe.ninja prices on screen.'),
        ),
        h(`button.btn${st.data.scanning ? '.danger' : '.primary'}`, {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.toggleScan');
            draw();
          },
        }, st.data.scanning ? `Stop (${cfg.toggleHotkey})` : `Start (${cfg.toggleHotkey})`),
      ),

      h('div.scanner-controls',
        h('button.btn', {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.calibrate', 'panel');
            draw();
          },
        }, `Calibrate Panel (${cfg.calibrateHotkey})`),
        cfg.panelRegion?.isValid ? h('button.btn.ghost', {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.clearRegion', 'panel');
            draw();
          },
        }, 'Clear') : null,
        h(`button.btn${st.data.debug ? '.primary' : '.ghost'}`, {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.toggleDebug');
            draw();
          },
        }, st.data.debug ? `Debug Boxes: ON (${cfg.debugHotkey})` : `Debug (${cfg.debugHotkey})`),
        h('span.region-badge', `Region: ${formatRect(cfg.panelRegion)}`),
      ),

      h('div.scanner-grid-2',
        h('div.scanner-field',
          h('span.field-label', 'OCR Language (WinRT)'),
          langPicker,
          h('span.field-hint', st.data.ocrLanguageActive ? `Active: ${st.data.ocrLanguageActive}` : 'Check installed Windows OCR language packs'),
        ),
        h('div.scanner-field',
          h('span.field-label', `Price Overlay X-Offset: ${cfg.overlayXOffset ?? 12} px`),
          offsetSlider,
          h('span.field-hint', 'Shifts the price pills left or right relative to the calibrated panel'),
        ),
      ),

      rows.length ? h('div.ocr-preview',
        h('div.ocr-preview-title', 'Last Recognized Rows'),
        h('div.ocr-rows', rows.map((r) => h(`div.ocr-row${r.highValue ? '.high' : ''}${!r.hasPrice ? '.miss' : ''}`,
          h('span.ocr-name', r.name),
          h('span.ocr-price', r.priceText),
        ))),
      ) : null,
    );
  }

  function ritualCard(cfg) {
    const soundLabel = cfg.ritualSoundPath ? cfg.ritualSoundPath.split(/[\\/]/).pop() : 'Built-in chime (ritual_chime.wav)';

    return h('div.card.scanner-card',
      h('div.scanner-card-head',
        h('div',
          h('h2', 'Ritual Chime (N/M Counter)'),
          h('p.muted', 'Watches the Ritual altar counter (e.g. 4/4). Arms on 0/M and plays a chime once when all altars are completed.'),
        ),
        h('label.switch-wrap',
          h('span.muted', cfg.ritualEnabled ? 'Enabled' : 'Disabled'),
          h('input.toggle', {
            type: 'checkbox',
            checked: Boolean(cfg.ritualEnabled),
            onchange: (e) => patch({ ritualEnabled: e.target.checked }),
          }),
        ),
      ),

      h('div.scanner-controls',
        h('button.btn', {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.calibrate', 'ritual');
            draw();
          },
        }, `Calibrate N/M (${cfg.ritualHotkey})`),
        cfg.ritualRegion?.isValid ? h('button.btn.ghost', {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.clearRegion', 'ritual');
            draw();
          },
        }, 'Clear') : null,
        h('button.btn.ghost', {
          type: 'button',
          onclick: () => call('ancients.testChime'),
        }, 'Test Sound'),
        h('button.btn.ghost', {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.pickSound');
            draw();
          },
        }, 'Choose .wav'),
        cfg.ritualSoundPath ? h('button.btn.ghost', {
          type: 'button',
          onclick: () => patch({ ritualSoundPath: '' }),
        }, 'Default') : null,
      ),

      h('div.ritual-status-row',
        h('span.region-badge', `Region: ${formatRect(cfg.ritualRegion)}`),
        h('span.region-badge', `Sound: ${soundLabel}`),
        h('span.region-badge', `Last read: ${st.data.lastRitual ?? '—'} · ${st.data.ritualArmed ? 'Armed' : 'Triggered'}`),
      ),
    );
  }

  function rumoursCard(cfg) {
    const tbody = h('tbody');
    const renderRows = () => {
      const q = st.rumourQuery.trim().toLowerCase();
      const list = st.rumours.filter((r) => !q || `${r.rumor} ${r.mapType} ${r.mods} ${r.rating}`.toLowerCase().includes(q));
      mount(tbody, list.map((r) => h('tr',
        h('td', h(`span.tier-pill.${tierClass(r.rating)}`, r.rating)),
        h('td.rumour-name', r.rumor),
        h('td.muted', r.mapType),
        h('td.rumour-mods', r.mods),
      )));
    };
    renderRows();

    return h('div.card.scanner-card',
      h('div.scanner-card-head',
        h('div',
          h('h2', 'Island Rumours — PoE 2 Atlas'),
          h('p.muted', 'When the Atlas (WORLD header) and Island Rumours / Uncharted Waters panel are open, displays S+..F tier badges and mods beside the panel.'),
        ),
        h('label.switch-wrap',
          h('span.muted', cfg.rumoursEnabled ? 'Enabled' : 'Disabled'),
          h('input.toggle', {
            type: 'checkbox',
            checked: Boolean(cfg.rumoursEnabled),
            onchange: (e) => patch({ rumoursEnabled: e.target.checked }),
          }),
        ),
      ),

      h('div.scanner-controls',
        h('label.inline-check',
          h('input.check', {
            type: 'checkbox',
            checked: Boolean(cfg.autoDetectAtlas),
            onchange: (e) => patch({ autoDetectAtlas: e.target.checked }),
          }),
          h('span', 'Auto-detect WORLD header at top of screen'),
        ),
        !cfg.autoDetectAtlas ? h('button.btn', {
          type: 'button',
          onclick: async () => {
            st.data = await call('ancients.calibrate', 'world');
            draw();
          },
        }, 'Calibrate WORLD') : null,
        !cfg.autoDetectAtlas ? h('span.region-badge', `WORLD: ${formatRect(cfg.worldRegion)}`) : null,
        h('div.grow'),
        h('button.btn.ghost', {
          type: 'button',
          onclick: () => {
            st.rumoursOpen = !st.rumoursOpen;
            localStorage.setItem('scanner.rumoursOpen', st.rumoursOpen ? '1' : '0');
            draw();
          },
        }, st.rumoursOpen ? `Hide Reference (${st.rumours.length})` : `Show Reference (${st.rumours.length})`),
      ),

      st.rumoursOpen ? h('div.rumours-box',
        h('div.rumours-search',
          h('input.input', {
            placeholder: 'Search rumours, map types, or mods (e.g. Breach, Ritual, Strongbox)...',
            value: st.rumourQuery,
            oninput: (e) => {
              st.rumourQuery = e.target.value;
              renderRows();
            },
          }),
        ),
        h('div.rumours-table-wrap',
          h('table.table.rumours-table',
            h('thead', h('tr',
              h('th', { style: { width: '58px' } }, 'Tier'),
              h('th', 'Rumour'),
              h('th', 'Map Type'),
              h('th', 'Bonuses / Mods'),
            )),
            tbody,
          ),
        ),
      ) : null,
    );
  }

  function draw() {
    if (!st.data) {
      mount(leftCol, h('div.ch-title', 'OCR & Ritual'), h('div.empty', 'Loading scanner modules...'));
      mount(rightCol, h('div.ch-title', 'Island Rumours'));
      return;
    }
    const cfg = st.data.settings;
    mount(leftCol,
      h('div.ch-title', 'OCR & Ritual'),
      h('div.book-col-scroll', heroBar(cfg), priceScannerCard(cfg), ritualCard(cfg)));
    mount(rightCol,
      h('div.ch-title', 'Island Rumours'),
      h('div.book-col-scroll', rumoursCard(cfg)));
  }

  return () => {
    alive = false;
    off?.();
  };
}
