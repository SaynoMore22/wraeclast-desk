# Wraeclast Desk

A standalone Windows desktop companion application for **Path of Exile** and **Path of Exile 2**, built with .NET 8 and WebView2 in an *Atlas of the Worlds* animated grimoire interface.

## Features
- **Price Check Overlay (`Alt+D` PoE 1 / `Alt+E` PoE 2):** User-triggered clipboard item parsing with `pathofexile.com` Trade API lookups, strict `X-Rate-Limit-*` compliance, and request caching.
- **Currency Market:** Live `poe.ninja` economy browser with 7-day interactive price charts and unit conversions.
- **Campaign Guide & In-Game HUD (`Alt+C` / `Alt+L` / `Alt+P`):** Act-by-act progression checklist, passive skill point & permanent bonus tracking via `Client.txt`, optional static layout compass, and manual 1-click `/passives` check.
- **OCR Price Scanner, Island Rumours & Ritual Chime (`F3`–`F6`):** Passive WinRT screen OCR for Ritual/Currency Exchange reward panels and Ritual altar completion audio chime.
- **Map Tracker:** Automatic map run timer and expedition history parsed from `Client.txt`.
- **Photorealistic League-Adaptive Desk Themes:** Automatic desk & candlelight themes for active PoE 1 and PoE 2 leagues (*The Forbidden Rites*, *Covens of Umbra*, *Conquerors of Wraeclast*) plus `Standard` mode and adaptive font scaling (`90%–135%`).

## Grinding Gear Games ToS & API Compliance
- **Zero memory reading or game modification:** Wraeclast Desk never reads game process memory (`ReadProcessMemory` is not used), never injects DLLs, and never modifies game files.
- **Strict 1-hardware-action = 1-server-action rule:** No unattended macros or automated gameplay/chat commands. All hotkeys (`Alt+D`, `Alt+E`, `Alt+P`) are strictly manual and user-initiated.
- **Rate-Limit Respect:** All requests to `pathofexile.com` pass through a centralized `RateLimiter` honoring `X-Rate-Limit-Rules` and `X-Rate-Limit-*-State` headers.

## Building from Source
Requires Windows 10/11 x64 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```bash
dotnet test tests/Wraeclast.Core.Tests/Wraeclast.Core.Tests.csproj
dotnet publish src/WraeclastDesk/WraeclastDesk.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64
```

## Credits & Data Sources
- Economy & market prices from [pathofexile.com](https://www.pathofexile.com) Trade API and [poe.ninja](https://poe.ninja).
- Modifier & item schema references adapted from Awakened PoE Trade and Exiled Exchange 2 (MIT).
- Not affiliated with or endorsed by Grinding Gear Games.
