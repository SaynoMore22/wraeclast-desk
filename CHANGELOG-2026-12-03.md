# Changelog — Session 2026-12-03 (`v0.2.0`)

## Version
- Bumped **Wraeclast Desk** and **Wraeclast.Core** from `0.1.0` to **`0.2.0`** (*Atlas of the Worlds — Animated Grimoire Edition*).

## Visual Overhaul & Book Workspace
- **Pre-redesign safety backup**: Saved full snapshot of previous UI assets and executable under `backups/ui-backup-2026-12-02/`.
- **Atlas of the Worlds Open-Book Workspace**: Redesigned all 5 application views (`Campaign`, `Market`, `Scanner`, `Maps`, `Settings`) into authentic two-page aged-parchment spreads strictly bounded inside the book's filigree frame.
- **Custom Bilingual Typography (`TemplarsOath`)**: Embedded `Templars-Oath-Regular.woff2` (full Latin + Cyrillic) across all book pages, bookmarks, and Price Check overlay; removed CSS 3D `rotateY` rasterization blur and stroke artifacts for crisp DirectWrite/ClearType rendering.
- **Realistic Draped Silk Bookmarks**: Replaced flat tabs with 5-behind / 1-front woven crimson silk ribbons featuring gold-thread embroidered constellation icons (`const-*-emb.png`) and smooth `ribbonDrapeIn` unfold animation.
- **Directional Curved Page-Turn & Ink Reveal**: Implemented curved diagonal `<canvas>` page turns (`1.35s`, forward Right-to-Left / backward Left-to-Right depending on tab order, including returning to the `Atlas` main menu and switching between PoE 1 and PoE 2) paired with 8 custom sepia woodcut lore illustrations and a staggered left/right ink-settling reveal animation (`bookPageInkReveal`) after each turn.
- **Living Candlelight & Desk Polish**: Cleaned `oak-desk.webp`, `book-cover.webp`, and `book-spread.webp`; separated the top-right brass candle into an independent overlay with chaotic non-harmonic full-scene lighting and 24 drifting dust motes.
- **Price Check Parchment Scroll**: Restyled the Alt+D / Alt+E Price Check overlay (`price.html` / `price.css`) as an unrolling medieval parchment scroll with wooden/brass rollers and `TemplarsOath` ink typography.

## Readability, Hand-Drawn Ink Styling & Bug Fixes
- **Monochrome Scholar's Ink**: Unified Campaign Guide colors into dark ink + oxblood accents; completed steps use faded sepia ink with a **hand-drawn quill cross-out stroke** (`--ink-strike`) instead of a straight digital line.
- **Hand-Drawn Ink Dividers**: Replaced sterile straight `1px` CSS lines and double borders with organic tapered quill-ink SVG strokes (`--ink-rule`, `--ink-flourish`, `--ink-vrule`) and removed all semi-transparent panel/card boxes and opaque table-header rectangles across every view.
- **Adaptive Font Size Slider (`90%–135%`) & Photorealistic League Desk Skins**: Added **Grimoire Appearance** in `Settings` with a live font-scale slider (`--ui-font-scale`, default `112%`) and **Desk & League Skin** selector (`Standard`, `Auto by Active League`, or manual selection of any league desk).
  - **PoE 2 (0.5.5) — *The Forbidden Rites*** (`desk-rites.webp`): Photorealistic charred oak desk with carved smoldering ritual circles, forged-iron & bone dagger, melted crimson wax seal, and warm crimson-amber candlelight & embers.
  - **PoE 1 (3.30) — *Covens of Umbra*** (`desk-umbra.webp`): Photorealistic ebony-stained oak desk with tarnished silver moon phases & coven sigils, raven feather, silver threads, moonstone amulet, and cool lunar candlelight.
  - **PoE 2 (1.0) — *Conquerors of Wraeclast*** (`desk-conquerors.webp`): Photorealistic oiled walnut war-room desk with inlaid tarnished brass compass rose, antique brass dividers, royal-navy imperial wax seal with silk ribbon, brass map weight, and warm bronze lantern light.
  - Book pages, font, and burgundy bookmarks remain strictly `Standard` across all skins for consistent readability; switching between PoE 1 and PoE 2 returns smoothly to the `Atlas` main menu and updates the active league desk and lighting automatically.
- **Market Chart Tooltip Fix**: Fixed `.chart .tip` selector so 7-day price chart hover tooltips render as high-contrast aged-vellum notes with dark sepia ink instead of dark-on-dark text.
- **Full 135% Max-Scale Layout Audit & Fixes**:
  - Replaced fixed pixel heights on `.btn`, `.input`, `select.input`, `.dropdown > button`, `.skip-btn`, `.chip-btn`, `.filter-chip`, `.ov-pill`, `.book-act-tab`, `.act-chip`, `.hk-chip`, and `.region-badge` with flexible `height: auto; min-height` so labels like `Start (F5)` never overflow their borders at `135%`.
  - Fixed responsive `.field` grids, removed the oversized `244px` `.section > .hint` indent in `Settings`, widened the `Market` category column proportionally (`minmax(105px, 28%)`), and scaled previously static text (`Campaign` filter chips `button.chip-btn`, `IN-GAME OVERLAYS`, `Opacity`, `Maps` `.chips span`, `Scanner` `h2`, inline `Campaign`/`Market` spans).
