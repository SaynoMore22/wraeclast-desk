import { call, on } from './bridge.js';
import { h, mount } from './dom.js';
import { createGrimoire } from './grimoire.js';
import { VALID_LEAGUE_IDS, resolveActiveLeagueSkin, syncAutoInstallLeague } from './league-themes.js';
import * as market from './views/market.js';
import * as campaign from './views/campaign.js';
import * as maps from './views/maps.js';
import * as scanner from './views/scanner.js';
import * as settings from './views/settings.js';

const VIEWS = {
  market: { title: 'Currency Market', module: market },
  campaign: { title: 'Campaign Guide', module: campaign },
  maps: { title: 'Map Tracker', module: maps },
  scanner: { title: 'Price Scanner & Ritual', module: scanner },
  settings: { title: 'Settings', module: settings },
};

const side = document.getElementById('side');
const gameStatus = document.getElementById('game-status');
const title = document.getElementById('title');
const gameBox = document.getElementById('game');
const viewBox = document.getElementById('view');
const state = {
  view: localStorage.getItem('view') in VIEWS ? localStorage.getItem('view') : 'market',
  game: localStorage.getItem('game') === 'poe2' ? 'poe2' : 'poe1',
};
let cleanup = null;

const LEAGUE_CACHE = {};

async function applyLeagueTheme(game = state.game, { fromGameSwitch = false } = {}) {
  const savedLeague = localStorage.getItem(`league.${game}`);
  const cached = LEAGUE_CACHE[game];
  const initialList = cached ?? (savedLeague ? [savedLeague] : []);

  // Auto-install newly launched league visual as default on launch day (for this & every future league)
  const active = syncAutoInstallLeague(game, initialList);

  let skin = localStorage.getItem('ui.skin') || 'league';
  // If user is NOT on Standard and switched between PoE 1 <-> PoE 2, switch automatically to the target game's active league skin
  if (fromGameSwitch && skin !== 'standard') {
    skin = 'league';
    localStorage.setItem('ui.skin', 'league');
  }

  document.body.dataset.skin = skin;
  document.body.dataset.game = game;

  if (skin === 'standard') {
    document.body.dataset.leagueTheme = 'standard';
  } else if (VALID_LEAGUE_IDS.has(skin)) {
    document.body.dataset.leagueTheme = skin;
  } else {
    document.body.dataset.leagueTheme = active?.id ?? 'standard';
  }

  // Confirm against live poe.ninja leagues once per game (handles exact launch-day rollout)
  if (!cached) {
    try {
      const live = await call('market.leagues', game);
      if (Array.isArray(live) && live.length) {
        LEAGUE_CACHE[game] = live;
        const liveActive = syncAutoInstallLeague(game, live);
        const curSkin = localStorage.getItem('ui.skin') || 'league';
        if (curSkin === 'league' && state.game === game && liveActive) {
          document.body.dataset.leagueTheme = liveActive.id;
        }
      }
    } catch {
      // Schedule-based fallback already applied
    }
  }
}

// Apply saved adaptive font scale & book skin on startup
function applySavedAppearance() {
  const savedScale = parseFloat(localStorage.getItem('ui.fontScale'));
  const scale = Number.isFinite(savedScale) ? Math.max(0.9, Math.min(1.35, savedScale)) : 1.12;
  document.documentElement.style.setProperty('--ui-font-scale', scale.toFixed(2));
  applyLeagueTheme(state.game);
  // Preload photorealistic league desk textures silently so skin transitions never flicker
  for (const src of ['img/desk-rites.webp', 'img/desk-umbra.webp', 'img/desk-conquerors.webp']) {
    const im = new Image();
    im.src = src;
  }
}
applySavedAppearance();
window.addEventListener('wraeclast:skin-changed', () => applyLeagueTheme(state.game));

function updateGameStatus(running) {
  if (!gameStatus) return;
  const text = gameStatus.querySelector('.status-text');
  if (running === 'poe1' || running === 'poe2') {
    gameStatus.classList.add('live');
    if (text) text.textContent = running === 'poe2' ? 'PoE 2 Live' : 'PoE 1 Live';
    gameStatus.title = running === 'poe2' ? 'Path of Exile 2 is running' : 'Path of Exile is running';
  } else {
    gameStatus.classList.remove('live');
    if (text) text.textContent = 'Idle';
    gameStatus.title = 'Game is not running — low resource mode';
  }
}

async function syncAppState() {
  try {
    const app = await call('app.state');
    updateGameStatus(app?.running ?? null);
    return app;
  } catch {
    return null;
  }
}

function returnToAtlasWithTurn(afterSwap) {
  if (turningDesk) return;
  turningDesk = true;
  viewBox.classList.add('turning-out');
  grimoire.playDirectionalTurn(deskTurnCanvas, {
    direction: 'backward',
    durationMs: 1320,
    targetView: null,
    onMidSwap: () => {
      afterSwap?.();
    },
    onReveal: () => {
      grimoire.showSpreadInstant();
      viewBox.classList.remove('turning-out');
    },
    onComplete: () => {
      turningDesk = false;
    },
  });
}

function renderGame() {
  mount(gameBox, h('div.desk-game-switch', ['poe1', 'poe2'].map((g) => h(`button.grimoire-foot-btn${state.game === g ? '.on' : ''}`, {
    type: 'button',
    onclick: () => {
      if (state.game === g || turningDesk) return;
      state.game = g;
      localStorage.setItem('game', g);
      renderGame();
      grimoire.syncGameBtns();
      // Return smoothly to Atlas Main Menu on game switch so active league desk & lighting load cleanly
      returnToAtlasWithTurn(() => {
        applyLeagueTheme(g, { fromGameSwitch: true });
        show(state.view);
      });
    },
  }, g === 'poe1' ? 'Path of Exile' : 'Path of Exile 2'))));
}

function show(view) {
  state.view = view;
  localStorage.setItem('view', view);
  for (const b of side.querySelectorAll('button[data-view]')) {
    b.classList.toggle('on', b.dataset.view === view);
  }
  if (title) title.textContent = VIEWS[view].title;
  cleanup?.();
  const root = h('div.view-root');
  mount(viewBox, root);
  cleanup = VIEWS[view].module.render(root, { game: state.game }) ?? null;
}

const grimoire = createGrimoire({
  getGame: () => state.game,
  onSelectView: (view) => show(view),
  onSelectGame: (g) => {
    if (state.game === g) return;
    state.game = g;
    localStorage.setItem('game', g);
    applyLeagueTheme(g, { fromGameSwitch: true });
    renderGame();
    show(state.view);
  },
});

const TAB_ORDER = { atlas: 0, campaign: 1, market: 2, scanner: 3, maps: 4, settings: 5 };
const deskTurnCanvas = document.getElementById('desk-turn-canvas');
let turningDesk = false;

side.addEventListener('click', (e) => {
  if (turningDesk) return;
  if (e.target.closest('button[data-home]')) {
    returnToAtlasWithTurn();
    return;
  }
  const button = e.target.closest('button[data-view]');
  if (button && button.dataset.view !== state.view) {
    const nextView = button.dataset.view;
    const direction = (TAB_ORDER[nextView] ?? 0) > (TAB_ORDER[state.view] ?? 0) ? 'forward' : 'backward';
    turningDesk = true;
    for (const b of side.querySelectorAll('button[data-view]')) {
      b.classList.toggle('on', b.dataset.view === nextView);
    }
    // Fade out old page content gently before turning, swap underneath, then animate ink reveal after page lands
    viewBox.classList.remove('revealing');
    viewBox.classList.add('turning-out');
    grimoire.playDirectionalTurn(deskTurnCanvas, {
      direction,
      durationMs: 1350,
      targetView: nextView,
      onMidSwap: () => show(nextView),
      onReveal: () => {
        viewBox.classList.remove('turning-out');
        void viewBox.offsetWidth;
        viewBox.classList.add('revealing');
      },
      onComplete: () => {
        viewBox.classList.remove('turning-out');
        turningDesk = false;
        setTimeout(() => viewBox.classList.remove('revealing'), 760);
      },
    });
  }
});

async function start() {
  const app = await syncAppState();
  if (app?.running && !localStorage.getItem('game')) state.game = app.running;
  applyLeagueTheme(state.game);
  renderGame();
  show(state.view);
  grimoire.openWithAnimation();
}

on('ui.opened', () => {
  grimoire.openWithAnimation();
});

on('app.changed', async () => {
  await syncAppState();
  if (state.view === 'settings') show('settings');
});

start();
