import { call, on } from '../bridge.js';
import { h, mount } from '../dom.js';

const KIND_META = {
  passive: { label: 'Passives', cls: 'k-passive' },
  spirit: { label: 'Spirit', cls: 'k-spirit' },
  bonus: { label: 'Bonus', cls: 'k-bonus' },
  trial: { label: 'Trial', cls: 'k-trial' },
  story: { label: 'Story', cls: 'k-story' },
};

const ACT_COLORS = {
  '1': '#3b2410',
  '2': '#3b2410',
  '3': '#3b2410',
  '4': '#3b2410',
  '5': '#3b2410',
  '6': '#3b2410',
  '7': '#3b2410',
  '8': '#3b2410',
  '9': '#3b2410',
  '10': '#3b2410',
};

function actColor(id) {
  return ACT_COLORS[String(id)] ?? '#3b2410';
}

function matchesArea(step, area) {
  if (!area || !Array.isArray(step.zones) || !step.zones.length) return false;
  const a = area.trim().toLowerCase();
  return step.zones.some((z) => {
    const zl = z.toLowerCase();
    return a === zl || a.includes(zl) || zl.includes(a);
  });
}

export function render(root, { game }) {
  const st = {
    guide: null,
    done: new Set(),
    skipped: new Set(),
    goals: [],
    area: null,
    hudEnabled: false,
    zoneHintsEnabled: true,
    autoTrackEnabled: true,
    layoutCompassEnabled: true,
    autoPassivesEnabled: true,
    hudOpacity: 78,
    hudHotkey: 'Alt+C',
    layoutHotkey: 'Alt+L',
    passivesHotkey: 'Alt+P',
    missingOpen: localStorage.getItem('campaign.missingOpen') !== '0',
    checkingPassives: false,
    tab: localStorage.getItem('campaign.tab') ?? 'guide',
    act: localStorage.getItem(`campaign.act.${game}`),
    filter: localStorage.getItem(`campaign.filter.${game}`) ?? 'all',
    query: '',
    confirmReset: false,
    syncing: false,
    syncMsg: null,
    syncOk: true,
    suggestAll: false,
    autoSynced: false,
  };
  let alive = true;
  const leftCol = h('div.book-col.book-col-left');
  const rightCol = h('div.book-col.book-col-right');
  const page = h('div.book-spread.campaign-page', leftCol, rightCol);
  mount(root, page);

  const isClosed = (id) => st.done.has(id) || st.skipped.has(id);

  async function load(initial = false) {
    try {
      const [guide, state] = await Promise.all([
        st.guide ? Promise.resolve(st.guide) : fetch(`data/campaign-${game}.json`).then((r) => r.json()),
        call('campaign.state', game),
      ]);
      if (!alive) return;
      st.guide = guide;
      st.done = new Set(state.done ?? []);
      st.skipped = new Set(state.skipped ?? []);
      st.goals = state.goals ?? [];
      st.area = state.area ?? null;
      st.hudEnabled = Boolean(state.hudEnabled);
      st.zoneHintsEnabled = state.zoneHintsEnabled !== false;
      st.autoTrackEnabled = state.autoTrackEnabled !== false;
      st.layoutCompassEnabled = state.layoutCompassEnabled !== false;
      st.autoPassivesEnabled = state.autoPassivesEnabled !== false;
      st.hudOpacity = typeof state.hudOpacity === 'number' ? state.hudOpacity : 78;
      st.hudHotkey = state.hudHotkey ?? 'Alt+C';
      st.layoutHotkey = state.layoutHotkey ?? 'Alt+L';
      st.passivesHotkey = state.passivesHotkey ?? 'Alt+P';

      if (initial) {
        const liveAct = st.area
          ? guide.acts.find((a) => a.steps.some((s) => !isClosed(s.id) && matchesArea(s, st.area)))
            ?? guide.acts.find((a) => a.steps.some((s) => matchesArea(s, st.area)))
          : null;
        if (liveAct) {
          st.act = liveAct.id;
        } else if (!guide.acts.some((a) => a.id === st.act)) {
          st.act = (guide.acts.find((a) => a.steps.some((s) => !isClosed(s.id))) ?? guide.acts[0]).id;
        }
      }
      draw();
      if (initial && !st.autoSynced && st.done.size === 0 && st.skipped.size === 0) {
        st.autoSynced = true;
        runSync(true);
      }
    } catch {
      // ignore transient reload failures
    }
  }

  async function runSync(silent = false) {
    if (st.syncing) return;
    st.syncing = true;
    if (!silent) draw();
    try {
      const res = await call('campaign.syncLog', game);
      if (!alive) return;
      if (silent && (!res?.ok || !res.newlyDone)) {
        st.suggestAll = Boolean(res?.suggestCompleteAll);
        return;
      }
      st.syncOk = Boolean(res?.ok);
      st.syncMsg = res?.message ?? null;
      st.suggestAll = Boolean(res?.suggestCompleteAll);
    } catch (e) {
      if (!silent) {
        st.syncOk = false;
        st.syncMsg = String(e?.message ?? e);
      }
    } finally {
      st.syncing = false;
      if (alive) await load(false);
    }
  }

  async function runPassivesCheck() {
    if (st.checkingPassives) return;
    st.checkingPassives = true;
    draw();
    try {
      const res = await call('campaign.checkPassives', game);
      if (!alive) return;
      st.syncOk = Boolean(res?.ok);
      st.syncMsg = res?.message ?? null;
      st.suggestAll = Boolean(res?.suggestCompleteAll);
      st.missingOpen = true;
      localStorage.setItem('campaign.missingOpen', '1');
    } catch (e) {
      if (alive) {
        st.syncOk = false;
        st.syncMsg = String(e?.message ?? e);
      }
    } finally {
      st.checkingPassives = false;
      if (alive) await load(false);
    }
  }

  function missingPanel() {
    const missing = [];
    let missingPts = 0;
    let missingSpirit = 0;
    for (const a of st.guide.acts) {
      for (const s of a.steps) {
        if (st.done.has(s.id)) continue;
        if (s.passives > 0 || s.spirit > 0 || s.kind === 'bonus' || s.kind === 'trial') {
          missing.push({ act: a, step: s });
          missingPts += s.passives ?? 0;
          missingSpirit += s.spirit ?? 0;
        }
      }
    }

    if (!missing.length) {
      return h('div.card.missing-card.all-clear',
        h('span.missing-title', '✓ All campaign passive points, spirit & permanent bonuses collected!'),
      );
    }

    const summaryParts = [];
    if (missingPts > 0) summaryParts.push(`+${missingPts} Passives`);
    if (missingSpirit > 0) summaryParts.push(`+${missingSpirit} Spirit`);
    const otherCnt = missing.filter((x) => !(x.step.passives > 0) && !(x.step.spirit > 0)).length;
    if (otherCnt > 0) summaryParts.push(`${otherCnt} Bonuses/Trials`);

    return h('div.card.missing-card',
      h('div.missing-head',
        h('div.missing-head-left',
          h('span.missing-title', `Uncollected Rewards (${missing.length})`),
          h('span.missing-summary', summaryParts.join(' · ')),
        ),
        h('div.row',
          h('button.btn.primary', {
            type: 'button',
            disabled: st.checkingPassives,
            title: `Automatically type /passives in game chat and refresh missing list (${st.passivesHotkey})`,
            onclick: () => runPassivesCheck(),
          }, st.checkingPassives ? 'Running /passives…' : `Check /passives (${st.passivesHotkey})`),
          h('button.btn.ghost', {
            type: 'button',
            onclick: () => {
              st.missingOpen = !st.missingOpen;
              localStorage.setItem('campaign.missingOpen', st.missingOpen ? '1' : '0');
              draw();
            },
          }, st.missingOpen ? 'Hide' : 'Show'),
        ),
      ),
      st.missingOpen ? h('div.missing-list', missing.map(({ act, step }) => {
        const col = actColor(act.id);
        const km = KIND_META[step.kind] ?? KIND_META.story;
        return h('div.missing-row',
          h('span.act-tag-pill', { style: { color: col, borderColor: `${col}66`, background: `${col}1c` } }, act.name),
          h(`span.reward-pill.${km.cls}`, step.reward ?? km.label),
          h('span.missing-zone', step.zone ?? step.title),
          step.npc ? h('span.meta-pill.npc-pill', `NPC: ${step.npc}`) : null,
          h('span.grow'),
          h('button.btn.ghost.missing-done-btn', {
            type: 'button',
            title: 'Mark as collected',
            onclick: () => {
              st.done.add(step.id);
              st.skipped.delete(step.id);
              call('campaign.toggle', { game, id: step.id, done: true });
              draw();
            },
          }, '✓ Done'),
        );
      })) : null,
    );
  }

  function syncBanner() {
    const showAll = st.suggestAll;
    if (!st.syncMsg && !showAll) return null;
    return h(`div.card.sync-banner${st.syncOk ? '' : '.bad'}`,
      h('div.sync-text',
        st.syncMsg ? h('div', st.syncMsg) : null,
        showAll ? h('div.muted', 'Looks like this character is already in endgame (maps in log or all quest passives claimed). You can mark the entire campaign done.') : null,
      ),
      showAll ? h('button.btn.primary', {
        type: 'button',
        onclick: async () => {
          await call('campaign.completeAll', game);
          st.suggestAll = false;
          st.syncMsg = 'All campaign checkpoints marked completed.';
          st.syncOk = true;
          await load(false);
        },
      }, 'Complete Entire Campaign') : null,
      h('button.btn.icon.ghost', {
        type: 'button',
        title: 'Dismiss',
        onclick: () => {
          st.syncMsg = null;
          st.suggestAll = false;
          draw();
        },
      }, '✕'),
    );
  }

  load(true);

  const offCampaign = on('campaign.changed', () => load(false));
  const offMaps = on('maps.changed', (g) => {
    if (!g || g === game) load(false);
  });

  function computeTotals() {
    const allSteps = st.guide.acts.flatMap((a) => a.steps);
    const totalSteps = allSteps.length;
    const doneSteps = allSteps.filter((s) => st.done.has(s.id)).length;
    const skippedSteps = allSteps.filter((s) => st.skipped.has(s.id)).length;
    const totalPassives = st.guide.totals?.passives ?? allSteps.reduce((acc, s) => acc + (s.passives ?? 0), 0);
    const gotPassives = allSteps.filter((s) => st.done.has(s.id)).reduce((acc, s) => acc + (s.passives ?? 0), 0);
    const totalSpirit = st.guide.totals?.spirit ?? allSteps.reduce((acc, s) => acc + (s.spirit ?? 0), 0);
    const gotSpirit = allSteps.filter((s) => st.done.has(s.id)).reduce((acc, s) => acc + (s.spirit ?? 0), 0);
    const totalTrials = st.guide.totals?.trials ?? allSteps.filter((s) => s.trial).length;
    const gotTrials = allSteps.filter((s) => s.trial && st.done.has(s.id)).length;
    const totalBonuses = allSteps.filter((s) => s.kind === 'bonus').length;
    const gotBonuses = allSteps.filter((s) => s.kind === 'bonus' && st.done.has(s.id)).length;
    return { totalSteps, doneSteps, skippedSteps, totalPassives, gotPassives, totalSpirit, gotSpirit, totalTrials, gotTrials, totalBonuses, gotBonuses };
  }

  function topToolbar() {
    const tabBtn = (key, text) => h(`button${st.tab === key ? '.on' : ''}`, {
      type: 'button',
      onclick: () => {
        st.tab = key;
        localStorage.setItem('campaign.tab', key);
        draw();
      },
    }, text);

    const hudBtn = h(`button.btn.hud-btn${st.hudEnabled ? '.hud-on' : ''}`, {
      type: 'button',
      title: `Toggle compact in-game Campaign HUD (${st.hudHotkey})`,
      onclick: async () => {
        const res = await call('campaign.hudToggle');
        st.hudEnabled = Boolean(res?.enabled);
        draw();
      },
    },
      h('span.hud-dot'),
      `HUD (${st.hudHotkey})`);

    const zoneOcrBtn = h(`button.btn.hud-btn${st.zoneHintsEnabled ? '.hud-on' : ''}`, {
      type: 'button',
      title: 'Show reward plaques (+2 Passives / +Spirit) directly above zone entrance labels on screen',
      onclick: async () => {
        const res = await call('campaign.hudConfig', { zoneHintsEnabled: !st.zoneHintsEnabled });
        st.zoneHintsEnabled = Boolean(res?.zoneHintsEnabled);
        draw();
      },
    },
      h('span.hud-dot'),
      'Zone Hints (OCR)');

    const layoutBtn = h(`button.btn.hud-btn${st.layoutCompassEnabled ? '.hud-on' : ''}`, {
      type: 'button',
      title: `Show directional zone layout radar (rotate/flip to match rolled seed) (${st.layoutHotkey})`,
      onclick: async () => {
        const res = await call('campaign.hudConfig', { layoutCompassEnabled: !st.layoutCompassEnabled });
        st.layoutCompassEnabled = Boolean(res?.layoutCompassEnabled);
        draw();
      },
    },
      h('span.hud-dot'),
      `Layout Radar (${st.layoutHotkey})`);

    const opVal = h('span.opacity-val', `${st.hudOpacity}%`);
    const opSlider = h('input.opacity-slider', {
      type: 'range',
      min: 35,
      max: 100,
      step: 1,
      value: st.hudOpacity,
      title: 'Overlay opacity for Campaign HUD & Layout Radar',
      oninput: (e) => {
        const v = Number(e.target.value);
        st.hudOpacity = v;
        opVal.textContent = `${v}%`;
        call('campaign.hudOpacity', v);
      },
      onchange: (e) => {
        const v = Number(e.target.value);
        st.hudOpacity = v;
        opVal.textContent = `${v}%`;
        call('campaign.hudConfig', { opacity: v });
      },
    });
    const opControl = h('div.opacity-control', h('span.muted', 'Opacity'), opSlider, opVal);

    const checkPassivesBtn = h('button.btn', {
      type: 'button',
      disabled: st.checkingPassives,
      title: `Manually send /passives once in game chat and parse Client.txt (also available via ${st.passivesHotkey})`,
      onclick: () => runPassivesCheck(),
    }, st.checkingPassives ? 'Checking /passives…' : `Check /passives (${st.passivesHotkey})`);

    const autoBtn = h(`button.btn.hud-btn${st.autoTrackEnabled ? '.hud-on' : ''}`, {
      type: 'button',
      title: 'Automatically advance story steps from Client.txt and detect rewards on screen',
      onclick: async () => {
        const res = await call('campaign.hudConfig', { autoTrackEnabled: !st.autoTrackEnabled });
        st.autoTrackEnabled = Boolean(res?.autoTrackEnabled);
        draw();
      },
    },
      h('span.hud-dot'),
      'Auto-Track');

    const resetBtn = st.confirmReset
      ? h('button.btn.danger', {
          type: 'button',
          onclick: async () => {
            st.confirmReset = false;
            await call('campaign.clear', game);
            st.done.clear();
            st.skipped.clear();
            draw();
          },
        }, 'Confirm Reset?')
      : h('button.btn.ghost', {
          type: 'button',
          title: 'Reset campaign progress for a new character',
          onclick: () => {
            st.confirmReset = true;
            draw();
            setTimeout(() => {
              if (alive && st.confirmReset) {
                st.confirmReset = false;
                draw();
              }
            }, 3500);
          },
        }, 'Reset');

    return [
      h('div.toolbar.campaign-toolbar',
        h('div.segmented', tabBtn('guide', 'Act Checkpoints'), tabBtn('goals', `My Goals (${st.goals.filter((g) => !g.done).length})`)),
        h('div.grow'),
        st.area ? h('div.live-area-pill', h('span.live-dot'), h('span', st.area)) : null,
        h('button.btn', {
          type: 'button',
          disabled: st.syncing,
          title: 'Scan Client.txt for /passives quests and visited zones',
          onclick: () => runSync(false),
        }, st.syncing ? 'Reading log…' : 'Sync Log'),
        st.tab === 'guide' ? resetBtn : null,
      ),
      st.tab === 'guide' ? h('div.card.overlay-bar',
        h('span.overlay-bar-label', 'In-Game Overlays'),
        hudBtn,
        layoutBtn,
        zoneOcrBtn,
        autoBtn,
        checkPassivesBtn,
        h('div.grow'),
        opControl,
      ) : null,
    ];
  }

  function kpiRow() {
    const t = computeTotals();
    const pct = t.totalSteps ? Math.round(((t.doneSteps + t.skippedSteps) / t.totalSteps) * 100) : 0;

    const thirdCard = game === 'poe2'
      ? h('div.card.stat.kpi-spirit',
          h('div.label', 'Permanent Spirit'),
          h('div.value', `+${t.gotSpirit} / +${t.totalSpirit}`),
          h('div.hint', 'Act 1 · Act 3 · Interlude 3'))
      : h('div.card.stat.kpi-trial',
          h('div.label', 'Labyrinth Trials'),
          h('div.value', `${t.gotTrials} / ${t.totalTrials}`),
          h('div.hint', '6 Normal + 3 Cruel + 3 Merciless'));

    return h('div.stats.campaign-stats',
      h('div.card.stat',
        h('div.label', 'Campaign Progress'),
        h('div.value', `${pct}%`),
        h('div.hint', `Done ${t.doneSteps}${t.skippedSteps ? ` · skipped ${t.skippedSteps}` : ''} of ${t.totalSteps}`)),
      h('div.card.stat.kpi-passive',
        h('div.label', 'Passive Skill Points'),
        h('div.value', `+${t.gotPassives} / +${t.totalPassives}`),
        h('div.hint', 'Type /passives in game chat to sync')),
      thirdCard,
      h('div.card.stat.kpi-bonus',
        h('div.label', 'Permanent Bonuses'),
        h('div.value', `${t.gotBonuses} / ${t.totalBonuses}`),
        h('div.hint', game === 'poe2' ? 'Resistances, Life, Tattoos, Benches' : 'Quicksilver, Lilly Shop, Pantheon')),
    );
  }

  function actPills() {
    return h('div.act-strip', st.guide.acts.map((a) => {
      const closed = a.steps.filter((s) => isClosed(s.id)).length;
      const allDone = closed === a.steps.length && a.steps.length > 0;
      const isLive = st.area && a.steps.some((s) => matchesArea(s, st.area));
      const active = a.id === st.act;
      const col = actColor(a.id);
      return h(`button.act-pill${active ? '.on' : ''}${allDone ? '.all-done' : ''}${isLive ? '.live-act' : ''}`, {
        type: 'button',
        style: { '--act-color': col },
        onclick: () => {
          st.act = a.id;
          localStorage.setItem(`campaign.act.${game}`, a.id);
          draw();
        },
      },
        h('span.act-pill-top',
          h('span.act-color-dot', { style: { background: col } }),
          isLive ? h('span.live-dot', { title: 'You are currently in this act' }) : null,
          h('span.act-pill-name', a.name),
        ),
        h('span.act-pill-count', allDone ? '✓ Done' : `${closed}/${a.steps.length}`),
      );
    }));
  }

  function filterBar(act) {
    const filters = game === 'poe2'
      ? [
          ['all', 'All Steps'],
          ['rewards', 'Rewards Only'],
          ['passive', '+Passives'],
          ['spirit', '+Spirit'],
          ['bonus', 'Res / Bonuses'],
          ['trial', 'Ascendancy'],
        ]
      : [
          ['all', 'All Steps'],
          ['rewards', 'Rewards Only'],
          ['passive', '+Passives'],
          ['trial', 'Labyrinth'],
          ['bonus', 'Bonuses / Flasks'],
        ];

    const searchInput = h('input.input.search', {
      placeholder: 'Search zone, NPC, boss...',
      value: st.query,
      oninput: (e) => {
        st.query = e.target.value;
        drawStepListOnly();
      },
    });

    const actClosed = act.steps.filter((s) => isClosed(s.id)).length;
    const allActClosed = actClosed === act.steps.length;
    const markAllBtn = h('button.btn.ghost', {
      type: 'button',
      onclick: async () => {
        const nextState = !allActClosed;
        for (const s of act.steps) {
          if (nextState) {
            st.done.add(s.id);
            st.skipped.delete(s.id);
          } else {
            st.done.delete(s.id);
            st.skipped.delete(s.id);
          }
          await call('campaign.toggle', { game, id: s.id, done: nextState });
          if (!nextState) await call('campaign.skip', { game, id: s.id, skipped: false });
        }
        draw();
      },
    }, allActClosed ? 'Clear Act' : 'Complete Act');

    return h('div.campaign-filters',
      h('div.filter-chips', filters.map(([key, label]) => h(`button.chip-btn${st.filter === key ? '.on' : ''}`, {
        type: 'button',
        onclick: () => {
          st.filter = key;
          localStorage.setItem(`campaign.filter.${game}`, key);
          draw();
        },
      }, label))),
      h('div.grow'),
      searchInput,
      markAllBtn,
    );
  }

  let stepsContainer = null;

  function renderSteps(act) {
    const q = st.query.trim().toLowerCase();
    const filtered = act.steps.filter((s) => {
      if (st.filter === 'rewards' && s.kind === 'story') return false;
      if (st.filter !== 'all' && st.filter !== 'rewards' && s.kind !== st.filter) return false;
      if (q) {
        const hay = `${s.title} ${s.zone ?? ''} ${s.npc ?? ''} ${s.reward ?? ''} ${s.action ?? ''} ${(s.zones ?? []).join(' ')}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    if (!filtered.length) {
      return h('div.empty', 'No checkpoints match this filter — switch back to "All Steps".');
    }

    const col = actColor(act.id);

    return filtered.map((s) => {
      const done = st.done.has(s.id);
      const skipped = st.skipped.has(s.id);
      const isHere = matchesArea(s, st.area);
      const km = KIND_META[s.kind] ?? KIND_META.story;
      const check = h('input.check', { type: 'checkbox', checked: done, tabIndex: -1 });

      const skipBtn = h(`button.btn.skip-btn${skipped ? '.is-skipped' : ''}`, {
        type: 'button',
        title: skipped ? 'Restore step to active HUD queue' : 'Skip step (hide from HUD without counting rewards)',
        onclick: (e) => {
          e.stopPropagation();
          const next = !skipped;
          if (next) {
            st.skipped.add(s.id);
            st.done.delete(s.id);
          } else {
            st.skipped.delete(s.id);
          }
          call('campaign.skip', { game, id: s.id, skipped: next });
          draw();
        },
      }, skipped ? 'Restore' : 'Skip »');

      return h(`div.card.step.step-v2.${km.cls}${done ? '.done' : ''}${skipped ? '.skipped' : ''}${isHere ? '.here' : ''}`, {
        onclick: () => {
          const next = !done;
          if (next) {
            st.done.add(s.id);
            st.skipped.delete(s.id);
          } else {
            st.done.delete(s.id);
          }
          call('campaign.toggle', { game, id: s.id, done: next });
          draw();
        },
      },
        check,
        h('div.step-body',
          h('div.step-head',
            h('span.act-tag-pill', { style: { color: col, borderColor: `${col}66`, background: `${col}1c` } }, act.name),
            h('h3', s.title),
            s.reward ? h(`span.reward-pill.${km.cls}`, s.reward) : null,
            skipped ? h('span.skipped-pill', 'Skipped') : null,
            isHere ? h('span.here-pill', '● You are here') : null,
          ),
          (s.npc || s.zone) ? h('div.step-meta',
            s.zone ? h('span.meta-pill.zone-pill', `Zone: ${s.zone}`) : null,
            s.npc ? h('span.meta-pill.npc-pill', `NPC: ${s.npc}`) : null,
          ) : null,
          h('p.step-action', s.action ?? s.text ?? ''),
        ),
        skipBtn,
      );
    });
  }

  function drawStepListOnly() {
    if (!stepsContainer || !st.guide) return;
    const act = st.guide.acts.find((a) => a.id === st.act) ?? st.guide.acts[0];
    mount(stepsContainer, renderSteps(act));
  }

  function guideView() {
    const act = st.guide.acts.find((a) => a.id === st.act) ?? st.guide.acts[0];
    const closed = act.steps.filter((s) => isClosed(s.id)).length;
    const col = actColor(act.id);
    stepsContainer = h('div.steps-list', renderSteps(act));

    return [
      syncBanner(),
      kpiRow(),
      missingPanel(),
      actPills(),
      h('div.card.act-banner', { style: { borderLeft: `3px solid ${col}` } },
        h('div.act-banner-left',
          h('h2', { style: { color: col } }, act.name),
          act.summary ? h('div.act-summary', act.summary) : null,
        ),
        h('div.progress',
          h('span', `${closed} / ${act.steps.length}`),
          h('div.bar', h('div', { style: { width: `${act.steps.length ? (closed / act.steps.length) * 100 : 0}%`, background: col } })),
        ),
      ),
      filterBar(act),
      stepsContainer,
    ];
  }

  function saveGoals() {
    call('campaign.goals', { game, goals: st.goals });
    draw();
  }

  function goalsView() {
    const input = h('input.input.grow', { placeholder: 'New goal — e.g. "cap 75% resists before Act 5"', maxLength: 300 });
    const add = () => {
      const text = input.value.trim();
      if (!text) return;
      st.goals.push({ text, done: false });
      saveGoals();
    };
    input.addEventListener('keydown', (e) => {
      if (e.key === 'Enter') add();
    });
    return [
      st.goals.length ? st.goals.map((g, i) => h(`div.card.goal${g.done ? '.done' : ''}`,
        h('input.check', {
          type: 'checkbox',
          checked: g.done,
          onchange: () => {
            g.done = !g.done;
            saveGoals();
          },
        }),
        h('span.text.grow', g.text),
        h('button.btn.icon.ghost', {
          type: 'button',
          title: 'Delete goal',
          onclick: () => {
            st.goals.splice(i, 1);
            saveGoals();
          },
        }, '✕'))) : h('div.empty', 'Keep your personal league or leveling goals here'),
      h('div.add', input, h('button.btn.primary', { type: 'button', onclick: add }, 'Add')),
    ];
  }

  function draw() {
    if (!st.guide) {
      mount(leftCol, h('div.ch-title', 'Campaign Guide'), h('div.empty', 'Loading campaign route...'));
      mount(rightCol, h('div.ch-title', 'Act Chronicle'));
      return;
    }

    const act = st.guide.acts.find((a) => a.id === st.act) ?? st.guide.acts[0];
    const closed = act.steps.filter((s) => isClosed(s.id)).length;

    mount(leftCol,
      h('div.ch-title', 'Campaign Guide'),
      h('div.book-col-scroll',
        topToolbar(),
        syncBanner(),
        kpiRow(),
        actPills(),
        missingPanel()));

    if (st.tab === 'guide') {
      stepsContainer = h('div.steps-list.book-col-scroll', renderSteps(act));
      mount(rightCol,
        h('div.ch-title', `${act.name} · Chronicle`),
        h('div.row', { style: { justifyContent: 'space-between', marginBottom: '6px' } },
          h('span.ch-sub', act.summary ?? ''),
          h('span', { style: { fontSize: 'calc(12.5px * var(--ui-font-scale, 1.12))', color: '#2b180a', whiteSpace: 'nowrap' } }, `${closed} / ${act.steps.length} Done`)),
        filterBar(act),
        stepsContainer);
    } else {
      mount(rightCol,
        h('div.ch-title', 'Personal Goals'),
        h('div.book-col-scroll', goalsView()));
    }
  }

  return () => {
    alive = false;
    offCampaign?.();
    offMaps?.();
  };
}
