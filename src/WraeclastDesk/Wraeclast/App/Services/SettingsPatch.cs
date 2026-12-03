namespace Wraeclast.App.Services;

internal sealed record SettingsPatch(string? Poe1Hotkey, string? Poe2Hotkey, string? TradeStatus, int? DefaultPercent, string? PriceUnit, bool? Autostart, bool? OpenMainOnGameStart);
