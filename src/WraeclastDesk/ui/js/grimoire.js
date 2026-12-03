// Atlas of the Worlds — Animated Grimoire Intro, Exact Concept Engravings & Curved Parchment Page-Turn

const CONSTELLATIONS = [
  { view: 'campaign', page: 'left',  roman: 'CHAPTER I',   label: 'Campaign', sub: 'Acts, Passives & Layouts' },
  { view: 'market',   page: 'left',  roman: 'CHAPTER II',  label: 'Market',   sub: 'Economy & Live Prices' },
  { view: 'scanner',  page: 'right', roman: 'CHAPTER III', label: 'Scanner',  sub: 'Runes, Ritual & Rumours' },
  { view: 'maps',     page: 'right', roman: 'CHAPTER IV',  label: 'Maps',     sub: 'Tracker & History' },
  { view: 'settings', page: 'right', roman: 'CHAPTER V',   label: 'Settings', sub: 'Hotkeys & Overlays' },
];

const LORE_PAGES = [
  {
    art: 1,
    header: 'FOLIO I · THE ATLAS',
    title: 'THE SHAPER\'S ASTROLABE',
    body: 'Beyond the waking shores of Wraeclast lie uncharted realms shaped from memory and madness. Each map stone opens a fragile corridor through the Void.',
  },
  {
    art: 2,
    header: 'FOLIO II · THE INSATIABLE',
    title: 'AWAKENING OF KITAVA',
    body: 'When the Black Spirit broke his chains beneath Oriath, the sky bled ash. Neither faith nor steel could sate a hunger older than the gods themselves.',
  },
  {
    art: 3,
    header: 'FOLIO III · ORIATH',
    title: 'SPIRE OF THE TEMPLARS',
    body: 'High above the slave pens of Oriath stood the Courts of Innocence, where purity was weighed in fire and every exile\'s sentence began.',
  },
  {
    art: 4,
    header: 'FOLIO IV · THE VOID',
    title: 'GAZE OF THE ELDER',
    body: 'In the silent spaces between stars, ancient appetites watch the Atlas turn. Those who linger too long among its spheres forget the sun.',
  },
  {
    art: 5,
    header: 'FOLIO V · UTZAAL',
    title: 'ZIGGURAT OF THE VAAL',
    body: 'Beneath the canopy of the ancient jungle, blood-forged masonry still hums with thaumaturgic fire—a monument to an empire that dared eclipse the sun.',
  },
  {
    art: 6,
    header: 'FOLIO VI · OGHAM',
    title: 'THE HANGING CLIFF',
    body: 'Along the mist-choked coast of Ogham, Count Geonor\'s gallows creak in the salt wind while the corruption of the Seed spreads through the manor.',
  },
  {
    art: 7,
    header: 'FOLIO VII · VASTIRI',
    title: 'THE ARDURA CARAVAN',
    body: 'Across oceans of shifting bone-white sand rolls the Maraketh dreadnought, its iron wheels grinding past buried Djinn shrines and forgotten waterwells.',
  },
  {
    art: 8,
    header: 'FOLIO VIII · NGAMAKANUI',
    title: 'VOYAGE FROM KINGSMARCH',
    body: 'Kalguuran longships brave the jagged archipelago of the Karui seas, guided by storm-lit beacons and rune-carved compasses toward the frontier.',
  },
];

// Preload parchment, cover & lore sepia engravings so turning pages are richly illustrated immediately
const pageSheetImg = new Image();
pageSheetImg.src = 'img/page-sheet.webp';

const loreImages = {};
for (const p of LORE_PAGES) {
  const im = new Image();
  im.src = `img/lore-${p.art}.png`;
  loreImages[p.art] = im;
}

// Chaotic non-harmonic living candlelight engine (illuminates the entire scene organically!)
let candleEngineStarted = false;
function startLivingCandlelight() {
  if (candleEngineStarted) return;
  candleEngineStarted = true;

  const root = document.documentElement;
  let curInt = 0.92;
  let targetInt = 0.94;
  let nextGustMs = 0;
  let curTilt = 0;
  let targetTilt = 0;
  let lastFrame = 0;

  function step(now) {
    requestAnimationFrame(step);
    if (document.hidden) return;
    // Smooth ~30fps update for ultra-low CPU usage
    if (now - lastFrame < 32) return;
    lastFrame = now;

    const t = now * 0.001;
    if (now >= nextGustMs) {
      // Occasional subtle breeze dip (15% chance) vs normal warm flame dance
      const isDraft = Math.random() < 0.16;
      targetInt = isDraft
        ? 0.64 + Math.random() * 0.14
        : 0.84 + Math.random() * 0.28;
      targetTilt = (Math.random() - 0.5) * (isDraft ? 8.5 : 4.2);
      nextGustMs = now + 85 + Math.random() * 320;
    }

    // Blend smoothed random gust with irrational-ratio harmonic waves (zero rhythmic repetition)
    curInt += (targetInt - curInt) * 0.14;
    curTilt += (targetTilt - curTilt) * 0.16;

    const wave =
      0.045 * Math.sin(t * 1.73) +
      0.032 * Math.sin(t * 4.19 + 1.2) +
      0.022 * Math.sin(t * 8.67 + 2.7);
    const intensity = Math.max(0.58, Math.min(1.18, curInt + wave));
    const cx = 92.6 + Math.sin(t * 2.13) * 1.1 + curTilt * 0.14;
    const cy = 6.8 + Math.cos(t * 1.61) * 0.8;
    const sx = 0.94 + (intensity - 0.85) * 0.34;
    const sy = 0.92 + (intensity - 0.85) * 0.52;

    root.style.setProperty('--candle-int', intensity.toFixed(3));
    root.style.setProperty('--candle-x', `${cx.toFixed(2)}%`);
    root.style.setProperty('--candle-y', `${cy.toFixed(2)}%`);
    root.style.setProperty('--flame-tilt', `${curTilt.toFixed(2)}deg`);
    root.style.setProperty('--flame-sx', sx.toFixed(3));
    root.style.setProperty('--flame-sy', sy.toFixed(3));
  }

  requestAnimationFrame(step);
}

function preloadAssets() {
  const urls = [
    'img/book-cover.webp',
    'img/book-spread.webp',
    'img/page-sheet.webp',
    'img/oak-desk.webp',
    'img/candle.png',
    'img/const-campaign.png',
    'img/const-market.png',
    'img/const-scanner.png',
    'img/const-maps.png',
    'img/const-settings.png',
  ];
  const imgPromises = urls.map((u) => new Promise((resolve) => {
    const im = new Image();
    im.onload = resolve;
    im.onerror = resolve;
    im.src = u;
  }));
  const fontPromise = document.fonts ? document.fonts.ready.catch(() => {}) : Promise.resolve();
  const timeout = new Promise((resolve) => setTimeout(resolve, 650));
  return Promise.race([Promise.all([...imgPromises, fontPromise]), timeout]);
}

// Clip a convex polygon against half-plane (p - m) · n >= 0
function clipHalfPlane(poly, mx, my, nx, ny) {
  const out = [];
  const len = poly.length;
  for (let i = 0; i < len; i++) {
    const a = poly[i];
    const b = poly[(i + 1) % len];
    const da = (a[0] - mx) * nx + (a[1] - my) * ny;
    const db = (b[0] - mx) * nx + (b[1] - my) * ny;
    if (da >= 0) out.push(a);
    if ((da >= 0) !== (db >= 0)) {
      const t = da / (da - db);
      out.push([a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]);
    }
  }
  return out;
}

function easeInOutCubic(t) {
  return t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
}

function buildConstellationNode(item, interactive) {
  const el = document.createElement(interactive ? 'button' : 'div');
  if (interactive) el.type = 'button';
  el.className = 'constellation-item';
  el.dataset.view = item.view;

  const artWrap = document.createElement('div');
  artWrap.className = 'constellation-art-wrap';
  const art = document.createElement('div');
  art.className = 'constellation-art';
  artWrap.appendChild(art);
  el.appendChild(artWrap);

  const title = document.createElement('div');
  title.className = 'constellation-label';
  title.textContent = item.label;
  el.appendChild(title);

  const sub = document.createElement('div');
  sub.className = 'constellation-sub';
  sub.textContent = item.sub;
  el.appendChild(sub);

  return el;
}

export function createGrimoire({ getGame, onSelectView, onSelectGame }) {
  const stage = document.createElement('div');
  stage.className = 'grimoire-stage state-closed';

  // Always-framed top-right candle with living flame & flickering light aura
  const candleWrap = document.createElement('div');
  candleWrap.className = 'grimoire-candle-wrap';
  const candle = document.createElement('img');
  candle.className = 'grimoire-candle';
  candle.src = 'img/candle.png';
  candle.alt = '';
  candle.draggable = false;
  const candleFlame = document.createElement('span');
  candleFlame.className = 'grimoire-candle-flame';
  candleWrap.append(candle, candleFlame);
  stage.appendChild(candleWrap);

  const candleGlow = document.createElement('div');
  candleGlow.className = 'grimoire-candle-glow';
  stage.appendChild(candleGlow);

  const motesWrap = document.createElement('div');
  motesWrap.className = 'grimoire-motes';
  // [left%, top%, sizePx, durationS, delayS, peakOpacity, blurPx, dx1, dy1, dx2, dy2, dx3, dy3]
  const moteSpecs = [
    // Warm rising embers drifting gently around the top-right candle
    [89, 20, 4.2, 12.5, -1.2, 0.90, 0.3, -16, -28,  10, -58, -12, -92],
    [93, 26, 3.0, 14.0, -5.4, 0.78, 0.0, -22, -32,  -6, -68, -24, -104],
    [84, 16, 2.6, 11.8, -3.1, 0.72, 0.0,  14, -22,  -8, -48,   8, -76],
    [87, 34, 4.8, 16.5, -8.0, 0.65, 0.8, -26, -38,  14, -76, -16, -118],
    [95, 38, 3.2, 13.4, -2.5, 0.74, 0.2, -18, -30,  -4, -64, -20, -98],
    [79, 24, 2.4, 15.2, -9.8, 0.58, 0.0,  18, -24, -12, -52,   6, -84],
    // Soft floating golden dust motes along the left & bottom-left desk
    [6,  72, 3.8, 17.0, -2.0, 0.68, 0.4,  22, -26,  -8, -56,  16, -88],
    [12, 86, 4.6, 19.5, -7.2, 0.72, 0.8,  28, -34,  10, -72,  32, -112],
    [4,  48, 2.5, 15.8, -11.0, 0.56, 0.0, 18, -20,  -6, -46,  12, -74],
    [9,  28, 3.2, 16.4, -4.5, 0.60, 0.2,  16, -24,  26, -54,  10, -82],
    [16, 93, 3.4, 14.6, -0.8, 0.74, 0.3, -14, -30,  18, -62,  -6, -96],
    [22, 88, 2.6, 18.2, -12.4, 0.62, 0.0, 20, -26,  -12, -58, 14, -90],
    [8,  60, 5.2, 21.0, -6.1, 0.48, 1.2,  30, -36,  -10, -78, 22, -120],
    // Right & bottom-right desk dust motes catching candlelight
    [88, 76, 4.0, 16.2, -3.7, 0.74, 0.5, -24, -30,   8, -64, -18, -98],
    [94, 62, 3.0, 14.8, -8.9, 0.66, 0.2, -20, -28, -10, -58, -26, -92],
    [82, 90, 4.5, 18.8, -1.5, 0.70, 0.7, -18, -34,  16, -70,  -8, -108],
    [91, 88, 2.8, 13.6, -6.4, 0.76, 0.0, -26, -26,  -4, -56, -20, -88],
    [76, 94, 3.2, 17.4, -10.2, 0.64, 0.3, 16, -30, -14, -62,   8, -94],
    [96, 50, 2.4, 15.0, -4.1, 0.58, 0.0, -16, -24,   6, -50, -14, -80],
    // Subtle deep-air motes near top & bottom center
    [34, 92, 2.8, 16.8, -5.2, 0.56, 0.2,  14, -28, -10, -58,  12, -88],
    [64, 93, 3.0, 15.6, -11.8, 0.60, 0.2, -16, -28, 12, -58, -10, -86],
    [28, 12, 2.6, 17.6, -7.8, 0.46, 0.2,  18, -18,  -8, -42,  14, -68],
    [68, 10, 3.4, 14.4, -2.9, 0.58, 0.4, -14, -22,  10, -48, -12, -74],
    [50, 95, 3.6, 19.0, -9.1, 0.52, 0.6, -12, -32,  18, -66,  -6, -100],
  ];
  for (const [left, top, sz, dur, delay, peak, blur, dx1, dy1, dx2, dy2, dx3, dy3] of moteSpecs) {
    const m = document.createElement('span');
    m.className = 'grimoire-mote';
    m.style.left = `${left}%`;
    m.style.top = `${top}%`;
    m.style.setProperty('--sz', `${sz}px`);
    m.style.setProperty('--dur', `${dur}s`);
    m.style.setProperty('--peak', `${peak}`);
    m.style.setProperty('--blur', `${blur}px`);
    m.style.setProperty('--dx1', `${dx1}px`);
    m.style.setProperty('--dy1', `${dy1}px`);
    m.style.setProperty('--dx2', `${dx2}px`);
    m.style.setProperty('--dy2', `${dy2}px`);
    m.style.setProperty('--dx3', `${dx3}px`);
    m.style.setProperty('--dy3', `${dy3}px`);
    m.style.animationDelay = `${delay}s`;
    motesWrap.appendChild(m);
  }
  stage.appendChild(motesWrap);

  const scene = document.createElement('div');
  scene.className = 'grimoire-scene';
  const book = document.createElement('div');
  book.className = 'grimoire-book';

  const spread = document.createElement('div');
  spread.className = 'grimoire-spread';

  const coverShadow = document.createElement('div');
  coverShadow.className = 'grimoire-cover-shadow';
  spread.appendChild(coverShadow);

  const leftPage = document.createElement('div');
  leftPage.className = 'grimoire-page grimoire-page-left';
  const rightPage = document.createElement('div');
  rightPage.className = 'grimoire-page grimoire-page-right';

  // Curved diagonal parchment page-turn canvas (renders flexible curved paper with candlelight shading)
  const turnCanvas = document.createElement('canvas');
  turnCanvas.className = 'grimoire-turn-canvas';

  const activeTimers = new Set();
  let turnRaf = null;
  let navigating = false;
  let lastOpenMs = 0;
  let openGen = 0;

  function schedule(fn, ms) {
    const id = setTimeout(() => {
      activeTimers.delete(id);
      fn();
    }, ms);
    activeTimers.add(id);
    return id;
  }

  function stopPageTurn() {
    if (turnRaf) {
      cancelAnimationFrame(turnRaf);
      turnRaf = null;
    }
    turnCanvas.classList.remove('active');
    const ctx = turnCanvas.getContext('2d');
    if (ctx) ctx.clearRect(0, 0, turnCanvas.width, turnCanvas.height);
  }

  function clearAllTimers() {
    openGen++;
    for (const id of activeTimers) clearTimeout(id);
    activeTimers.clear();
    stopPageTurn();
    navigating = false;
    for (const b of spread.querySelectorAll('.constellation-item.igniting')) {
      b.classList.remove('igniting');
    }
  }

  function wrapLines(ctx, text, maxW) {
    const words = text.split(' ');
    const lines = [];
    let cur = '';
    for (const w of words) {
      const test = cur ? `${cur} ${w}` : w;
      if (ctx.measureText(test).width > maxW && cur) {
        lines.push(cur);
        cur = w;
      } else {
        cur = test;
      }
    }
    if (cur) lines.push(cur);
    return lines;
  }

  function drawLorePage(ctx, pageX, pageW, H, lore, chapterBanner = null) {
    if (!lore) return;
    const cx = pageX + pageW * 0.5;
    ctx.save();
    ctx.textAlign = 'center';

    // Top folio / chapter header
    ctx.fillStyle = 'rgba(78, 50, 22, 0.78)';
    ctx.font = `400 ${Math.max(11, Math.round(H * 0.020))}px TemplarsOath, Cinzel, Georgia, serif`;
    ctx.fillText(chapterBanner ? `${chapterBanner.roman} · ${chapterBanner.label.toUpperCase()}` : lore.header, cx, H * 0.125);

    // Ornate title
    ctx.fillStyle = '#1c0e05';
    ctx.font = `400 ${Math.max(16, Math.round(H * 0.032))}px TemplarsOath, Cinzel, Georgia, serif`;
    ctx.fillText(lore.title, cx, H * 0.18);

    // Decorative ink divider with diamond
    const ruleY = H * 0.21;
    const ruleHalf = pageW * 0.28;
    ctx.strokeStyle = 'rgba(78, 50, 24, 0.45)';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(cx - ruleHalf, ruleY);
    ctx.lineTo(cx - 7, ruleY);
    ctx.moveTo(cx + 7, ruleY);
    ctx.lineTo(cx + ruleHalf, ruleY);
    ctx.stroke();
    ctx.fillStyle = 'rgba(116, 74, 24, 0.75)';
    ctx.beginPath();
    ctx.moveTo(cx, ruleY - 3.5);
    ctx.lineTo(cx + 3.5, ruleY);
    ctx.lineTo(cx, ruleY + 3.5);
    ctx.lineTo(cx - 3.5, ruleY);
    ctx.closePath();
    ctx.fill();

    // Sepia woodcut engraving illustration in center
    const img = loreImages[lore.art];
    if (img && img.complete && img.naturalWidth > 0) {
      const maxW = pageW * 0.64;
      const maxH = H * 0.40;
      const scale = Math.min(maxW / img.naturalWidth, maxH / img.naturalHeight);
      const iw = img.naturalWidth * scale;
      const ih = img.naturalHeight * scale;
      ctx.globalAlpha = 0.88;
      ctx.drawImage(img, cx - iw * 0.5, H * 0.245 + (maxH - ih) * 0.5, iw, ih);
      ctx.globalAlpha = 1;
    }

    // Authentic atmospheric lore chronicle paragraph below the engraving
    const fontSize = Math.max(12, Math.round(H * 0.022));
    ctx.fillStyle = 'rgba(42, 24, 10, 0.90)';
    ctx.font = `400 ${fontSize}px TemplarsOath, Georgia, serif`;
    const lines = wrapLines(ctx, lore.body, pageW * 0.72);
    const lineH = fontSize * 1.48;
    let ty = H * 0.70;
    for (const ln of lines) {
      ctx.fillText(ln, cx, ty);
      ty += lineH;
    }

    ctx.restore();
  }

  function renderPageCurlFrame(ctx, W, H, u, targetItem, leftLore, rightLore) {
    ctx.clearRect(0, 0, W, H);
    if (u <= 0.002) return;

    const pageW = W / 2;
    const cx = W;
    const cy = H;

    // Corner travels gracefully from bottom-right (W, H) in a gentle upward arc over the spine to (0, H)
    const arcLift = Math.sin(Math.PI * u);
    let px = W * (1 - u);
    let py = H - H * 0.25 * arcLift * (1 - 0.14 * u);

    // Constrain corner to physical spine radii so the page NEVER stretches or detaches from the binding
    const dxB = px - pageW;
    const dyB = py - H;
    const dB = Math.hypot(dxB, dyB);
    if (dB > pageW) {
      px = pageW + (dxB / dB) * pageW;
      py = H + (dyB / dB) * pageW;
    }
    const maxTop = Math.hypot(pageW, H);
    const dxT = px - pageW;
    const dyT = py;
    const dT = Math.hypot(dxT, dyT);
    if (dT > maxTop) {
      px = pageW + (dxT / dT) * maxTop;
      py = (dyT / dT) * maxTop;
    }

    const dx = cx - px;
    const dy = cy - py;
    const dist = Math.hypot(dx, dy);
    if (dist < 1.5) return;

    // Fold line L: perpendicular bisector of C -> P, normal n pointing toward peeled-off corner C
    const mx = (cx + px) * 0.5;
    const my = (cy + py) * 0.5;
    const nx = dx / dist;
    const ny = dy / dist;

    // Right page rectangle clipped to the peeled side (s >= 0)
    const rightRect = [[pageW, 0], [W, 0], [W, H], [pageW, H]];
    const peeled = clipHalfPlane(rightRect, mx, my, nx, ny);
    if (peeled.length < 3) return;

    // Reflect peeled polygon across fold line L to form the curled underside of the sheet
    const back = peeled.map(([x, y]) => {
      const s = (x - mx) * nx + (y - my) * ny;
      return [x - 2 * s * nx, y - 2 * s * ny];
    });

    const tracePoly = (pts) => {
      ctx.beginPath();
      ctx.moveTo(pts[0][0], pts[0][1]);
      for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i][0], pts[i][1]);
      ctx.closePath();
    };

    // 1. Newly revealed illustrated RIGHT page underneath the turning sheet
    ctx.save();
    tracePoly(peeled);
    ctx.clip();
    if (pageSheetImg.complete && pageSheetImg.naturalWidth > 0) {
      ctx.drawImage(pageSheetImg, pageW, 0, pageW, H);
    } else {
      ctx.fillStyle = '#d8c8a8';
      ctx.fillRect(pageW, 0, pageW, H);
    }
    drawLorePage(ctx, pageW, pageW, H, rightLore, targetItem);
    // Soft fold-crease shadow cast onto the newly revealed parchment
    const underShadowW = Math.min(dist * 0.65, 58 + 38 * arcLift);
    const gUnder = ctx.createLinearGradient(mx, my, mx + nx * underShadowW, my + ny * underShadowW);
    gUnder.addColorStop(0, `rgba(18, 10, 4, ${0.52 * (0.35 + 0.65 * arcLift)})`);
    gUnder.addColorStop(0.35, `rgba(24, 14, 6, ${0.22 * (0.35 + 0.65 * arcLift)})`);
    gUnder.addColorStop(1, 'rgba(24, 14, 6, 0)');
    ctx.fillStyle = gUnder;
    ctx.fillRect(pageW, 0, pageW, H);
    ctx.restore();

    // 2. Soft floating drop shadow cast by the elevated curled page onto the rest of the spread
    if (arcLift > 0.02) {
      ctx.save();
      const spreadRect = [[0, 0], [W, 0], [W, H], [0, H]];
      const unpeeled = clipHalfPlane(spreadRect, mx, my, -nx, -ny);
      if (unpeeled.length >= 3) {
        tracePoly(unpeeled);
        ctx.clip();
        ctx.shadowColor = `rgba(10, 5, 2, ${0.46 * arcLift})`;
        ctx.shadowBlur = 14 + 30 * arcLift;
        ctx.shadowOffsetX = -nx * (8 + 16 * arcLift);
        ctx.shadowOffsetY = -ny * (8 + 12 * arcLift) + 6 * arcLift;
        ctx.fillStyle = 'rgba(18, 10, 4, 0.22)';
        tracePoly(back);
        ctx.fill();
      }
      ctx.restore();
    }

    // 3. Curved flexible parchment underside (landing on LEFT page — richly illustrated & right-reading!)
    ctx.save();
    tracePoly(back);
    ctx.clip();

    // Exact 2D reflection matrix across fold line L: x' = x - 2((x-m)·n)n
    const m00 = 1 - 2 * nx * nx;
    const m01 = -2 * nx * ny;
    const m10 = -2 * nx * ny;
    const m11 = 1 - 2 * ny * ny;
    const dot = mx * nx + my * ny;
    const tx = 2 * dot * nx;
    const ty = 2 * dot * ny;

    ctx.save();
    ctx.transform(m00, m10, m01, m11, tx, ty);
    if (pageSheetImg.complete && pageSheetImg.naturalWidth > 0) {
      ctx.drawImage(pageSheetImg, pageW, 0, pageW, H);
    } else {
      ctx.fillStyle = '#d8c8a8';
      ctx.fillRect(pageW, 0, pageW, H);
    }
    // Pre-mirror locally around the right-page center so the reflection across L makes text & art 100% right-reading!
    ctx.save();
    ctx.translate(W, 0);
    ctx.scale(-1, 1);
    drawLorePage(ctx, 0, pageW, H, leftLore, null);
    ctx.restore();
    ctx.restore();

    // Cylindrical paper arch shading along -n (crease -> bright curved crest -> warm underside shadow)
    let maxBackDist = 1;
    for (const [bx, by] of back) {
      const d = (mx - bx) * nx + (my - by) * ny;
      if (d > maxBackDist) maxBackDist = d;
    }
    const gCurve = ctx.createLinearGradient(mx, my, mx - nx * maxBackDist, my - ny * maxBackDist);
    gCurve.addColorStop(0.00, `rgba(34, 20, 9, ${0.38 * (0.25 + 0.75 * arcLift)})`);
    gCurve.addColorStop(0.11, `rgba(255, 240, 204, ${0.08 * arcLift})`);
    gCurve.addColorStop(0.24, `rgba(255, 248, 226, ${0.38 * arcLift})`);
    gCurve.addColorStop(0.46, `rgba(82, 54, 26, ${0.10 * arcLift})`);
    gCurve.addColorStop(0.82, `rgba(42, 26, 12, ${0.18 * arcLift})`);
    gCurve.addColorStop(1.00, `rgba(26, 15, 7, ${0.28 * arcLift})`);
    ctx.fillStyle = gCurve;
    tracePoly(back);
    ctx.fill();

    // Delicate parchment paper edge highlight along the curled sheet
    ctx.strokeStyle = `rgba(255, 238, 206, ${0.36 * arcLift})`;
    ctx.lineWidth = 1.4;
    tracePoly(back);
    ctx.stroke();
    ctx.restore();

    // 4. Subtle book spine gutter shadow so the page visibly hugs the binding
    const gSpine = ctx.createLinearGradient(pageW - 22, 0, pageW + 22, 0);
    gSpine.addColorStop(0, 'rgba(20, 11, 5, 0)');
    gSpine.addColorStop(0.5, 'rgba(20, 11, 5, 0.34)');
    gSpine.addColorStop(1, 'rgba(20, 11, 5, 0)');
    ctx.fillStyle = gSpine;
    ctx.fillRect(pageW - 22, 0, 44, H);
  }

  function playCurvedPageTurn(durationMs, targetItem, onSettleStart, onComplete) {
    stopPageTurn();
    turnCanvas.classList.add('active');
    const rect = turnCanvas.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const cssW = Math.max(100, Math.round(rect.width));
    const cssH = Math.max(100, Math.round(rect.height));
    turnCanvas.width = Math.round(cssW * dpr);
    turnCanvas.height = Math.round(cssH * dpr);
    const ctx = turnCanvas.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    // Pick 2 distinct random PoE 1 & PoE 2 lore chronicles so BOTH left and right turning pages are richly illustrated!
    const idxL = Math.floor(Math.random() * LORE_PAGES.length);
    const idxR = (idxL + 1 + Math.floor(Math.random() * (LORE_PAGES.length - 1))) % LORE_PAGES.length;
    const leftLore = LORE_PAGES[idxL];
    const rightLore = LORE_PAGES[idxR];

    const startTime = performance.now();
    let settledFired = false;

    function tick(now) {
      const t = Math.min(1, (now - startTime) / durationMs);
      const u = easeInOutCubic(t);
      renderPageCurlFrame(ctx, cssW, cssH, u, targetItem, leftLore, rightLore);

      if (!settledFired && t >= 0.78) {
        settledFired = true;
        onSettleStart?.();
      }
      if (t < 1) {
        turnRaf = requestAnimationFrame(tick);
      } else {
        turnRaf = null;
        onComplete?.();
      }
    }

    turnRaf = requestAnimationFrame(tick);
  }

  for (const item of CONSTELLATIONS) {
    const btn = buildConstellationNode(item, true);

    btn.addEventListener('click', () => {
      if (navigating || !stage.classList.contains('state-open')) return;
      navigating = true;

      // 1. Luminous starburst ignition on clicked constellation (380ms)
      btn.classList.add('igniting');

      schedule(() => {
        // Pre-render target view onto the zoomed open book underneath while the page turns
        onSelectView(item.view);

        // 2. Smooth 1.32s curved diagonal parchment page-turn revealing illustrated chapter title
        playCurvedPageTurn(
          1320,
          item,
          () => {
            // 3. Camera smoothly zooms into the open book (leaving minimal oak desk rim)
            document.body.classList.remove('book-zooming');
            void document.body.offsetWidth;
            document.body.classList.add('book-zooming');
            stage.classList.add('hidden');
          },
          () => {
            schedule(() => {
              stopPageTurn();
              btn.classList.remove('igniting');
              navigating = false;
            }, 520);
          }
        );
      }, 380);
    });

    (item.page === 'left' ? leftPage : rightPage).appendChild(btn);
  }

  spread.appendChild(leftPage);
  spread.appendChild(rightPage);

  // 3D Leather Cover: its inside (coverBack) mirrors the left page constellations so they ride down seamlessly!
  const cover = document.createElement('div');
  cover.className = 'grimoire-cover';
  const coverFront = document.createElement('div');
  coverFront.className = 'grimoire-cover-front';
  const coverBack = document.createElement('div');
  coverBack.className = 'grimoire-cover-back';

  const leftMirror = document.createElement('div');
  leftMirror.className = 'grimoire-page-left-mirror';
  for (const item of CONSTELLATIONS) {
    if (item.page === 'left') {
      leftMirror.appendChild(buildConstellationNode(item, false));
    }
  }
  coverBack.appendChild(leftMirror);

  cover.appendChild(coverFront);
  cover.appendChild(coverBack);

  book.appendChild(spread);
  book.appendChild(turnCanvas);
  book.appendChild(cover);
  scene.appendChild(book);
  stage.appendChild(scene);

  const footer = document.createElement('div');
  footer.className = 'grimoire-footer';

  const poe1Btn = document.createElement('button');
  poe1Btn.type = 'button';
  poe1Btn.className = 'grimoire-foot-btn';
  poe1Btn.textContent = 'Path of Exile';

  const poe2Btn = document.createElement('button');
  poe2Btn.type = 'button';
  poe2Btn.className = 'grimoire-foot-btn';
  poe2Btn.textContent = 'Path of Exile 2';

  const sep = document.createElement('span');
  sep.className = 'grimoire-foot-sep';

  const replayBtn = document.createElement('button');
  replayBtn.type = 'button';
  replayBtn.className = 'grimoire-foot-btn';
  replayBtn.textContent = '↻ Replay Intro';

  function syncGameBtns() {
    const g = getGame();
    poe1Btn.classList.toggle('on', g === 'poe1');
    poe2Btn.classList.toggle('on', g === 'poe2');
  }

  poe1Btn.addEventListener('click', () => { onSelectGame('poe1'); syncGameBtns(); });
  poe2Btn.addEventListener('click', () => { onSelectGame('poe2'); syncGameBtns(); });
  replayBtn.addEventListener('click', () => openWithAnimation(true));

  footer.append(poe1Btn, poe2Btn, sep, replayBtn);
  stage.appendChild(footer);

  function finishOpenNow() {
    clearAllTimers();
    stage.classList.remove('no-transition', 'state-closed', 'state-opening');
    stage.classList.add('state-open');
  }

  cover.addEventListener('click', finishOpenNow);

  async function openWithAnimation(force = false) {
    const now = performance.now();
    if (!force && now - lastOpenMs < 950 && !stage.classList.contains('hidden')) {
      return;
    }
    lastOpenMs = now;
    clearAllTimers();
    const gen = openGen;
    syncGameBtns();

    // Snap cleanly to 100% closed state before preloading/animating
    stage.classList.add('no-transition');
    stage.classList.remove('hidden', 'state-opening', 'state-open');
    stage.classList.add('state-closed');
    void stage.offsetWidth;

    if (!force) {
      await preloadAssets();
      if (gen !== openGen) return;
    }

    stage.classList.remove('no-transition');
    void stage.offsetWidth;

    // Admire the closed gold-leaf cover for 720ms, then swing open smoothly over 2.2s
    schedule(() => {
      stage.classList.remove('state-closed');
      stage.classList.add('state-opening');
      schedule(() => {
        stage.classList.remove('state-opening');
        stage.classList.add('state-open');
      }, 2240);
    }, 720);
  }

  function showSpreadInstant() {
    clearAllTimers();
    syncGameBtns();
    stage.classList.remove('no-transition', 'hidden', 'state-closed', 'state-opening');
    stage.classList.add('state-open');
  }

  document.addEventListener('visibilitychange', () => {
    stage.classList.toggle('paused', document.hidden);
  });

  // Reusable directional curved page-turn for bookmark switches & returning to Atlas Main Menu
  let externalTurnRaf = null;
  function playDirectionalTurn(canvasEl, { direction = 'forward', durationMs = 1350, targetView = null, onMidSwap, onReveal, onComplete } = {}) {
    if (!canvasEl) {
      onMidSwap?.();
      onReveal?.();
      onComplete?.();
      return;
    }
    if (externalTurnRaf) {
      cancelAnimationFrame(externalTurnRaf);
      externalTurnRaf = null;
    }
    canvasEl.style.opacity = '1';
    canvasEl.classList.add('active');
    const rect = canvasEl.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const cssW = Math.max(100, Math.round(rect.width));
    const cssH = Math.max(100, Math.round(rect.height));
    canvasEl.width = Math.round(cssW * dpr);
    canvasEl.height = Math.round(cssH * dpr);
    const ctx = canvasEl.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    const targetItem = CONSTELLATIONS.find((c) => c.view === targetView) ?? null;
    const idxL = Math.floor(Math.random() * LORE_PAGES.length);
    const idxR = (idxL + 1 + Math.floor(Math.random() * (LORE_PAGES.length - 1))) % LORE_PAGES.length;
    const leftLore = LORE_PAGES[idxL];
    const rightLore = LORE_PAGES[idxR];

    const startTime = performance.now();
    let swapped = false;
    let revealed = false;

    function tick(now) {
      const t = Math.min(1, (now - startTime) / durationMs);
      const u = easeInOutCubic(t);
      ctx.save();
      if (direction === 'backward') {
        // Mirror horizontally so the page peels from bottom-LEFT across the spine to the RIGHT
        ctx.translate(cssW, 0);
        ctx.scale(-1, 1);
      }
      renderPageCurlFrame(ctx, cssW, cssH, u, direction === 'backward' ? null : targetItem, leftLore, rightLore);
      ctx.restore();

      // Gently dissolve the turning sheet over the final 16% so it merges smoothly into the open book
      if (t >= 0.84) {
        canvasEl.style.opacity = String(Math.max(0, 1 - (t - 0.84) / 0.16));
      }

      if (!swapped && t >= 0.48) {
        swapped = true;
        onMidSwap?.();
      }
      if (!revealed && t >= 0.90) {
        revealed = true;
        onReveal?.();
      }
      if (t < 1) {
        externalTurnRaf = requestAnimationFrame(tick);
      } else {
        externalTurnRaf = null;
        canvasEl.classList.remove('active');
        canvasEl.style.opacity = '';
        ctx.clearRect(0, 0, cssW, cssH);
        onComplete?.();
      }
    }

    externalTurnRaf = requestAnimationFrame(tick);
  }

  document.body.appendChild(stage);
  startLivingCandlelight();
  return { openWithAnimation, showSpreadInstant, syncGameBtns, playDirectionalTurn };
}
