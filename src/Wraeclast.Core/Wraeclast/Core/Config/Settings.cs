namespace Wraeclast.Core.Config;

public sealed class WindowBounds
{
	public int X { get; set; }

	public int Y { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }

	public bool Maximized { get; set; }
}

public sealed class ScreenRect
{
	public int X { get; set; }

	public int Y { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }

	public bool IsValid => Width > 10 && Height > 10;
}

public sealed class AncientsSettings
{
	public ScreenRect? PanelRegion { get; set; }

	public ScreenRect? RitualRegion { get; set; }

	public ScreenRect? WorldRegion { get; set; }

	public bool AutoDetectAtlas { get; set; } = true;

	public string OcrLanguage { get; set; } = "auto";

	public bool RumoursEnabled { get; set; }

	public bool RitualEnabled { get; set; }

	public string? RitualSoundPath { get; set; }

	public int OverlayXOffset { get; set; } = 12;

	public string ToggleHotkey { get; set; } = "F5";

	public string CalibrateHotkey { get; set; } = "F4";

	public string RitualHotkey { get; set; } = "F6";

	public string DebugHotkey { get; set; } = "F3";
}

public sealed class CampaignHudSettings
{
	public bool Enabled { get; set; }

	public bool ZoneHintsEnabled { get; set; } = true;

	public bool AutoTrackEnabled { get; set; } = true;

	public bool LayoutCompassEnabled { get; set; } = true;

	// Kept false for config backwards-compatibility; /passives is strictly user-triggered (Alt+P / button) per GGG ToS.
	public bool AutoPassivesEnabled { get; set; } = false;

	public int Opacity { get; set; } = 78;

	public int X { get; set; } = 24;

	public int Y { get; set; } = 90;

	public int CompassX { get; set; } = 24;

	public int CompassY { get; set; } = 360;

	public string ToggleHotkey { get; set; } = "Alt+C";

	public string LayoutHotkey { get; set; } = "Alt+L";

	public string PassivesHotkey { get; set; } = "Alt+P";
}

public sealed class Settings
{
	public GameSettings Poe1 { get; set; } = new GameSettings
	{
		Hotkey = "Alt+D"
	};

	public GameSettings Poe2 { get; set; } = new GameSettings
	{
		Hotkey = "Alt+E"
	};

	public string TradeStatus { get; set; } = "securable";

	public int DefaultPercent { get; set; } = 100;

	public string PriceUnit { get; set; } = "auto";

	public bool TrayHintShown { get; set; }

	public bool OpenMainOnGameStart { get; set; } = true;

	public WindowBounds? MainWindow { get; set; }

	public AncientsSettings Ancients { get; set; } = new AncientsSettings();

	public CampaignHudSettings CampaignHud { get; set; } = new CampaignHudSettings();

	public GameSettings For(Game game)
	{
		if (game != Game.Poe2)
		{
			return Poe1;
		}
		return Poe2;
	}
}
