import { call } from '../bridge.js';
import { h, mount, dropdown } from '../dom.js';
import { LEAGUE_SKINS, resolveActiveLeagueSkin } from '../league-themes.js';

const STATUS = [
  { value: 'securable', label: 'Instant Buyout' },
  { value: 'available', label: 'Buyout or In-Person' },
  { value: 'online', label: 'Online Only' },
  { value: 'any', label: 'Any Listing' },
];
const KEY_NAME = (code) => (code.startsWith('Key') ? code.slice(3) : code.startsWith('Digit') ? code.slice(5) : /^F\d+$/.test(code) ? code : null);

export function render(root) {
  let alive = true;
  const leftCol = h('div.book-col.book-col-left');
  const rightCol = h('div.book-col.book-col-right');
  mount(root, h('div.book-spread', leftCol, rightCol));

  async function update(patch) {
    try {
      draw(await call('settings.update', patch));
    } catch (error) {
      toast(error.message, true);
    }
  }

  function hotkey(value, onSet) {
    const input = h('input.input.hotkey', { value, readOnly: true, title: 'Click and press a key combination' });
    input.addEventListener('focus', () => {
      input.classList.add('listening');
      input.value = 'Press hotkey…';
    });
    input.addEventListener('blur', () => {
      input.classList.remove('listening');
      input.value = value;
    });
    input.addEventListener('keydown', (e) => {
      e.preventDefault();
      if (e.key === 'Escape') return input.blur();
      const key = KEY_NAME(e.code);
      if (!key || (!e.altKey && !e.ctrlKey && !e.shiftKey && !key.startsWith('F'))) return;
      const combo = [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', key].filter(Boolean).join('+');
      value = combo;
      input.blur();
      onSet(combo);
    });
    return input;
  }

  function draw({ settings, autostart, version }) {
    if (!alive) return;
    const percent = h('input', { type: 'range', min: 50, max: 100, step: 5, value: settings.defaultPercent, style: { width: '200px' } });
    const percentLabel = h('span.gold', `${settings.defaultPercent}%`);
    percent.addEventListener('input', () => {
      percentLabel.textContent = `${percent.value}%`;
    });
    percent.addEventListener('change', () => update({ defaultPercent: Number(percent.value) }));
    const start = h('input.toggle', { type: 'checkbox', checked: autostart, onchange: (e) => update({ autostart: e.target.checked }) });
    const openWithGame = h('input.toggle', { type: 'checkbox', checked: Boolean(settings.openMainOnGameStart), onchange: (e) => update({ openMainOnGameStart: e.target.checked }) });

    // Appearance controls: Adaptive Font Size + Grimoire Skin / League-Adaptive toggle
    const savedScale = parseFloat(localStorage.getItem('ui.fontScale'));
    const curPct = Math.round((Number.isFinite(savedScale) ? savedScale : 1.12) * 100);
    const fontSlider = h('input', { type: 'range', min: 90, max: 135, step: 5, value: curPct, style: { width: '175px' } });
    const fontLabel = h('span.gold', `${curPct}%`);
    fontSlider.addEventListener('input', () => {
      const pct = Number(fontSlider.value);
      fontLabel.textContent = `${pct}%`;
      const scale = pct / 100;
      localStorage.setItem('ui.fontScale', scale.toFixed(2));
      document.documentElement.style.setProperty('--ui-font-scale', scale.toFixed(2));
    });

    const currentGame = document.body.dataset.game === 'poe2' ? 'poe2' : 'poe1';
    const activeForGame = resolveActiveLeagueSkin(currentGame);
    const SKIN_OPTIONS = [
      { value: 'league', label: `Auto by Active League${activeForGame ? ` (${activeForGame.name})` : ''}` },
      { value: 'standard', label: 'Standard (Oak Desk)' },
      ...LEAGUE_SKINS.map((s) => ({ value: s.id, label: s.label })),
    ];
    const savedSkin = localStorage.getItem('ui.skin') || 'league';
    const skinPicker = dropdown(SKIN_OPTIONS, savedSkin, (nextSkin) => {
      localStorage.setItem('ui.skin', nextSkin);
      window.dispatchEvent(new CustomEvent('wraeclast:skin-changed', { detail: nextSkin }));
      const label = SKIN_OPTIONS.find((o) => o.value === nextSkin)?.label ?? nextSkin;
      toast(`Desk theme: ${label}`);
    });
    mount(leftCol,
      h('div.ch-title', 'Settings · Controls'),
      h('div.book-col-scroll', h('div.settings',
        h('div.card.section', h('h2', 'Price Check'),
          h('div.field', h('span', 'Path of Exile'), hotkey(settings.poe1.hotkey, (v) => update({ poe1Hotkey: v }))),
          h('div.field', h('span', 'Path of Exile 2'), hotkey(settings.poe2.hotkey, (v) => update({ poe2Hotkey: v }))),
          h('div.hint.faint', 'Active only while the game window is focused. Hover an item and press the hotkey.'),
          h('div.field', h('span', 'Listing Type'), dropdown(STATUS, settings.tradeStatus, (v) => update({ tradeStatus: v }))),
          h('div.field', h('span', 'Mod Roll Threshold'), h('div.row', percent, percentLabel)),
          h('div.hint.faint', '100% searches for items at least as good as yours. Lower values widen the search.')),
        h('div.card.section', h('h2', 'In-Game Overlays'),
          h('div.scanner-hotkeys',
            h('span.hk-chip', h('kbd', settings.campaignHud?.toggleHotkey ?? 'Alt+C'), 'Campaign HUD'),
            h('span.hk-chip', h('kbd', settings.campaignHud?.layoutHotkey ?? 'Alt+L'), 'Layout Radar'),
            h('span.hk-chip', h('kbd', settings.campaignHud?.passivesHotkey ?? 'Alt+P'), 'Run /passives'),
            h('span.hk-chip', h('kbd', settings.ancients?.toggleHotkey ?? 'F5'), 'OCR Price Scanner'),
            h('span.hk-chip', h('kbd', settings.ancients?.calibrateHotkey ?? 'F4'), 'Calibrate Panel'),
            h('span.hk-chip', h('kbd', settings.ancients?.ritualHotkey ?? 'F6'), 'Ritual Counter'),
            h('span.hk-chip', h('kbd', settings.ancients?.debugHotkey ?? 'F3'), 'Debug Boxes'),
          ),
          h('p.faint', { style: { marginTop: '10px', marginBottom: 0 } }, 'All overlay hotkeys are active only while Path of Exile is focused.')))));

    mount(rightCol,
      h('div.ch-title', 'Appearance & System'),
      h('div.book-col-scroll', h('div.settings',
        h('div.card.section', h('h2', 'Grimoire Appearance'),
          h('div.field', h('span', 'Font Size'), h('div.row', fontSlider, fontLabel)),
          h('div.hint.faint', 'Scales typography across all book pages adaptively for 1080p, 2K, and 4K displays.'),
          h('div.field', h('span', 'Desk & League Skin'), skinPicker),
          h('div.hint.faint', 'Auto-switches between active PoE 1 / PoE 2 league desks when changing games, and automatically activates new league visuals on launch day (e.g. Conquerors of Wraeclast on Dec 11). Choose "Standard" to keep the classic oak desk.')),
        h('div.card.section', h('h2', 'System'),
          h('div.field', h('span', 'Start with Windows'), h('div', start)),
          h('div.hint.faint', 'Starts minimized to tray and uses minimal resources while the game is closed.'),
          h('div.field', h('span', 'Open window when game starts'), h('div', openWithGame)),
          h('div.hint.faint', 'Automatically restores the main window at its last saved position when Path of Exile launches.')),
        h('div.card.section', h('h2', 'About'),
          h('p.muted', `Wraeclast Desk ${version}. Prices from pathofexile.com trade and poe.ninja. Modifier data from Awakened PoE Trade and Exiled Exchange 2 (MIT).`),
          h('p.faint', 'Does not read game memory or modify game files — uses clipboard, screen OCR, and Client.txt only.')))));
  }

  function toast(text, error) {
    const el = h(`div.toast${error ? '.error' : ''}`, text);
    document.body.append(el);
    setTimeout(() => el.remove(), 3500);
  }

  call('settings.get').then(draw);
  return () => {
    alive = false;
  };
}
