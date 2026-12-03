# Path of Exile 2 — Version 1.0 Rapid Patch Playbook

**Announced Launch Date:** December 11, 2026 (PST) — Free-to-Play full release
**Challenge League:** *Conquerors of Wraeclast*

When the user says **"патч 1.0 вышел"** (or asks to update Wraeclast Desk for PoE 2 1.0), follow this checklist in order so every module is updated quickly and completely.

---

## 1. Announced 1.0 Changes & Affected App Modules

| Announced 1.0 Feature | Impact on Wraeclast Desk | Files to Update |
|---|---|---|
| **Acts 5 & 6** (24 new zones, 18 unique bosses, 20+ champion rares; return to ravaged Oriath; **replaces Interludes**) | Replace Interlude acts/steps with real Act 5 & Act 6 progression (passives, Spirit, permanent buffs, trials, town hubs) | `src/WraeclastDesk/ui/data/campaign-poe2.json` |
| **24 New Zones (Acts 5 & 6)** | Add Act 5 & Act 6 zone entries, entrances, boss/exit markers, and vectorized mini-layouts | `src/WraeclastDesk/ui/data/layouts-poe2.json`, `src/WraeclastDesk/ui/data/layouts-poe2-vectors.json` |
| **New Towns / Endgame Hub** | Update safe towns list & post-campaign endgame hub detection for auto `/passives` | `src/WraeclastDesk/Wraeclast/App/Services/CampaignHudService.cs` (`TownZones`, `IsSafeTownOrHideout`, `IsEndgameHub`) |
| **2 New Classes & Weapons:** Shadow (Daggers, Traps, Stealth/Darkness; Assassin / Infiltrator) & Duelist (Swords, Stances, Squire/Banner; Knight / Master-at-Arms) | Verify `ItemParser` / `TradeTypes.cs` item classes for Daggers, Swords, Traps, and new weapon/skill mods | `src/Wraeclast.Core/Wraeclast/Core/Stats/TradeTypes.cs`, `src/Wraeclast.Core/data.poe2.json.gz` |
| **40+ New Uniques, 70+ Reworked Uniques, New Crafting Materials, Passive Tree Rework** | Refresh embedded PoE 2 trade item/stat/currency dictionary | `src/Wraeclast.Core/data.poe2.json.gz` |
| **Conquerors of Wraeclast League & Atlas Overhaul** | Update league detection, poe.ninja price index categories (new league crafting/fortification currencies), and Atlas/Rumours overlays if Atlas UI changed | `src/WraeclastDesk/Wraeclast/App/Ancients/AncientsPriceIndex.cs`, `src/WraeclastDesk/data/ancients/rumours.json`, `src/WraeclastDesk/Wraeclast/App/Ancients/AncientsService.cs` |

---

## 2. Upstream Data Sources to Fetch on Launch Day

1. **Official PoE 2 Trade API (items, stats, currencies, leagues):**
   - `https://www.pathofexile.com/api/trade2/data/leagues`
   - `https://www.pathofexile.com/api/trade2/data/items`
   - `https://www.pathofexile.com/api/trade2/data/stats`
   - `https://www.pathofexile.com/api/trade2/data/static`
2. **Campaign Quests, Passives, Spirit & Permanent Buffs (Acts 5 & 6):**
   - `https://poe2db.tw/us/` (Act 5 & Act 6 quests, `/passives` quest names, Spirit bosses, permanent resistance/stat bonuses)
   - `https://www.poe2wiki.net/wiki/Act_5` & `Act_6`
3. **Campaign Layout Maps (Acts 5 & 6):**
   - `https://github.com/nicolasbagatello/poe2-helper` (`images/` & `data/zones.json`)
   - Mobalytics / Campaign Codex Act 5 & Act 6 layout guides
   - Run `python tools/vectorize_layouts.py <input_png_dir>` to convert new Act 5 & Act 6 layout images directly into `layouts-poe2-vectors.json`!
4. **Live Economy & New League Currencies:**
   - `https://poe.ninja/poe2/api/economy/exchange/current/overview?league=<League>&type=Currency` (plus Runes, Soul Cores, Catalysts, and new 1.0 crafting categories)

---

## 3. Rapid Patch Execution Steps

1. Pull latest trade2 static/items/stats & rebuild `src/Wraeclast.Core/data.poe2.json.gz`.
2. Update `src/WraeclastDesk/ui/data/campaign-poe2.json` — replace Interludes with Act 5 & Act 6 (keep generic English tags `Boss`, `Quest`, `Trial`, `Shrine`, `Bench`, `Altar`, and include Russian zone aliases in `zones`).
3. Add Act 5 & Act 6 towns/endgame hubs to `CampaignHudService.cs` (`TownZones`, `IsEndgameHub`) so auto `/passives` triggers only after Act 6 completion.
4. Add Act 5 & Act 6 zones to `layouts-poe2.json`, download new community layout maps, and vectorize them with:
   ```bash
   python G:/DEV/wraeclast-desk/tools/vectorize_layouts.py <folder_with_a5_a6_images>
   ```
5. Update `tests/Wraeclast.Core.Tests/Program.cs` (change Act 1–4 assertion to Act 1–6!), then build, test, and publish:
   ```bash
   export DOTNET_ROOT="G:/dotnet"
   export PATH="/g/dotnet:/g/dotnet/tools:$PATH"
   export NUGET_PACKAGES="G:/dotnet/nuget-packages"
   cd G:/DEV/wraeclast-desk
   dotnet build WraeclastDesk.sln -c Release --nologo
   dotnet run --project tests/Wraeclast.Core.Tests/Wraeclast.Core.Tests.csproj -c Release --no-build
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File G:/DEV/wraeclast-desk/publish.ps1
   ```
