// Photorealistic league desk & lighting registry.
// Adding a future league only requires appending an entry with its game, regex match, and launch date (UTC).
// On or after startsAt (or as soon as poe.ninja lists the league), the new visual auto-installs as default.

export const LEAGUE_SKINS = [
  {
    id: 'umbra',
    game: 'poe1',
    name: 'Covens of Umbra',
    label: 'PoE 1 · Covens of Umbra',
    match: /umbra|coven/i,
    startsAt: '2026-10-01T00:00:00Z',
  },
  {
    id: 'rites',
    game: 'poe2',
    name: 'The Forbidden Rites',
    label: 'PoE 2 · The Forbidden Rites',
    match: /rites|forbidden/i,
    startsAt: '2026-08-01T00:00:00Z',
  },
  {
    id: 'conquerors',
    game: 'poe2',
    name: 'Conquerors of Wraeclast',
    label: 'PoE 2 1.0 · Conquerors of Wraeclast',
    match: /conqueror/i,
    startsAt: '2026-12-11T00:00:00Z',
  },
];

export const VALID_LEAGUE_IDS = new Set(LEAGUE_SKINS.map((s) => s.id));

/**
 * Resolves the currently active league skin for a given game ('poe1' | 'poe2')
 * using both the known league launch schedule (startsAt <= now) and live poe.ninja leagues.
 */
export function resolveActiveLeagueSkin(game, liveLeagues = [], now = new Date()) {
  const candidates = LEAGUE_SKINS.filter((s) => s.game === game);
  if (!candidates.length) return null;

  // 1. Live poe.ninja challenge league match (handles early/exact launch-hour rollout)
  const list = (Array.isArray(liveLeagues) ? liveLeagues : []).filter((n) => typeof n === 'string' && n.trim());
  const challenge = list.find((n) => !/^(standard|hardcore|ruthless|ssf)/i.test(n.trim())) ?? '';
  if (challenge) {
    const liveMatch = candidates.find((s) => s.match.test(challenge));
    if (liveMatch) return liveMatch;
  }

  // 2. Latest scheduled league whose launch date has been reached (startsAt <= now)
  const nowMs = now.getTime();
  const launched = candidates
    .filter((s) => Date.parse(s.startsAt) <= nowMs)
    .sort((a, b) => Date.parse(b.startsAt) - Date.parse(a.startsAt));

  return launched[0] ?? candidates[0];
}

/**
 * Auto-installs a newly launched league skin as the default once per league launch per game.
 * If the user later switches back to Standard during the same league, their choice is respected
 * until the NEXT league launches.
 */
export function syncAutoInstallLeague(game, liveLeagues = [], now = new Date()) {
  const active = resolveActiveLeagueSkin(game, liveLeagues, now);
  if (!active) return null;

  const key = `ui.skin.autoApplied.${game}`;
  const lastApplied = localStorage.getItem(key);

  if (lastApplied !== active.id) {
    localStorage.setItem(key, active.id);
    // Automatically set league-adaptive mode as default on each new league launch (or first run)
    if (!localStorage.getItem('ui.skin') || lastApplied !== null) {
      localStorage.setItem('ui.skin', 'league');
    }
  }
  return active;
}
