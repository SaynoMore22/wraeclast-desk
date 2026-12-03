using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wraeclast.App.Ancients;
using Wraeclast.App.Native;
using Wraeclast.App.Platform;
using Wraeclast.App.Services;
using Wraeclast.App.Web;
using Wraeclast.App.Windows;
using Wraeclast.Core.Config;
using Wraeclast.Core.Data;
using Wraeclast.Core.Market;
using Wraeclast.Core.Net;
using Wraeclast.Core.Trade;

namespace Wraeclast.App;

internal sealed class AppHost : ApplicationContext
{
	private static readonly TimeSpan KeepPriceWindow = TimeSpan.FromSeconds(30.0);

	private readonly SynchronizationContext _ui;

	private readonly SettingsStore _settings;

	private readonly HttpClient _http = Http.Create();

	private readonly NinjaClient _ninja;

	private readonly WebEnvironment _web;

	private readonly Rpc _rpc = new Rpc();

	private readonly Events _events;

	private readonly GameWatcher _games;

	private readonly Hotkeys _hotkeys = new Hotkeys();

	private readonly Sessions _sessions;

	private readonly PriceCheck _price;

	private readonly AncientsService _ancients;

	private readonly CampaignHudService _campaignHud;

	private readonly Tray _tray;

	private readonly System.Windows.Forms.Timer _release = new System.Windows.Forms.Timer();

	private readonly System.Windows.Forms.Timer _hotkeyRetry = new System.Windows.Forms.Timer
	{
		Interval = 300
	};

	private int _hotkeyRetries;

	private string? _registeredSignature;

	private bool _wasGameRunning;

	private PriceWindow? _priceWindow;

	private MainWindow? _main;

	public AppHost(string folder, SingleInstance instance, bool startInTray)
	{
		_ui = SynchronizationContext.Current!;
		_settings = new SettingsStore(folder);
		_events = new Events(_ui);
		_games = new GameWatcher();
		_web = new WebEnvironment(Path.Combine(folder, "WebView2"));
		_ninja = new NinjaClient(_http);
		TradeClient trade = new TradeClient(_http, new RateLimiter());
		_sessions = new Sessions(folder, _events, _rpc);
		_price = new PriceCheck(_settings, trade, _rpc, EnsurePriceWindow);
		_ancients = new AncientsService(_settings, _ninja, _games, _events, _rpc, _ui);
		_campaignHud = new CampaignHudService(_settings, _games, _sessions, _events, _rpc, _ui);
		Desk.Register(_rpc, _ninja, _settings, _sessions, OnSettingsChanged, _campaignHud.Refresh);
		_rpc.On("app.state", State);
		_rpc.On("link.open", (string url) => Task.FromResult((object)Links.Open(url)));
		_rpc.On("window.drag", delegate(JsonElement _, Bridge caller)
		{
			Win32.BeginDrag(caller.Owner.Handle);
			return Task.FromResult<object>(null!);
		});
		_tray = new Tray(() => ShowMain(activate: true), base.ExitThread, () => Autostart.Enabled, delegate(bool on)
		{
			Autostart.Enabled = on;
		});
		_games.FocusChanged += UpdateHotkeys;
		_games.FocusChanged += _campaignHud.SyncVisibility;
		_games.RunningChanged += OnRunningChanged;
		_ancients.SettingsChanged += delegate
		{
			_campaignHud.SyncOcrLanguage();
			UpdateHotkeys();
		};
		_campaignHud.Changed += UpdateHotkeys;
		_release.Interval = (int)KeepPriceWindow.TotalMilliseconds;
		_release.Tick += delegate
		{
			ReleasePriceWindow();
		};
		_hotkeyRetry.Tick += delegate
		{
			_hotkeyRetry.Stop();
			UpdateHotkeys(retrying: true);
		};
		instance.OnSignal(delegate
		{
			_ui.Post(delegate
			{
				ShowMain(activate: true);
			}, null);
		});
		_wasGameRunning = (object?)_games.Running != null;
		OnRunningChanged();
		UpdateHotkeys();
		if (!startInTray)
		{
			ShowMain(activate: true);
		}
	}

	private object State()
	{
		return new
		{
			running = _games.Running?.Game,
			hotkeys = new
			{
				poe1 = _settings.Current.Poe1.Hotkey,
				poe2 = _settings.Current.Poe2.Hotkey
			}
		};
	}

	private GameWindow? ActiveHotkeyGame()
	{
		if ((object?)_games.Focused != null)
		{
			return _games.Focused;
		}
		if (_priceWindow != null && !_priceWindow.IsDisposed && _priceWindow.IsForeground())
		{
			GameWindow? active = _priceWindow.ActiveGame;
			if ((object?)active != null && Win32.IsWindow(active.Handle))
			{
				return active;
			}
		}
		return null;
	}

	private void UpdateHotkeys()
	{
		_hotkeyRetries = 0;
		UpdateHotkeys(retrying: false);
	}

	private void UpdateHotkeys(bool retrying)
	{
		_hotkeyRetry.Stop();
		GameWindow? priceGame = ActiveHotkeyGame();
		GameWindow? focusedGame = _games.Focused;

		HotkeyChord priceChord = default;
		bool hasPriceChord = (object?)priceGame != null && HotkeyChord.TryParse(_settings.Current.For(priceGame.Game).Hotkey, out priceChord);

		AncientsSettings anc = _settings.Current.Ancients;
		CampaignHudSettings hud = _settings.Current.CampaignHud;
		string signature = (object?)priceGame == null && (object?)focusedGame == null
			? ""
			: $"{priceGame?.Handle}|{priceChord}|{focusedGame?.Handle}|{anc.ToggleHotkey}|{anc.CalibrateHotkey}|{anc.RitualHotkey}|{anc.DebugHotkey}|{hud.ToggleHotkey}|{hud.LayoutHotkey}|{hud.PassivesHotkey}";

		if (string.IsNullOrEmpty(signature))
		{
			_hotkeys.Clear();
			_registeredSignature = null;
			return;
		}
		if (!retrying && _registeredSignature == signature)
		{
			return;
		}

		_hotkeys.Clear();
		_registeredSignature = null;

		bool priceOk = true;
		if (hasPriceChord && (object?)priceGame != null)
		{
			priceOk = _hotkeys.Register(priceChord, delegate
			{
				Run(priceGame);
			});
		}

		if ((object?)focusedGame != null)
		{
			RegisterExtra(anc.ToggleHotkey, priceChord, hasPriceChord, _ancients.ToggleScan);
			RegisterExtra(anc.CalibrateHotkey, priceChord, hasPriceChord, () => _ancients.Calibrate("panel"));
			RegisterExtra(anc.RitualHotkey, priceChord, hasPriceChord, () => _ancients.Calibrate("ritual"));
			RegisterExtra(anc.DebugHotkey, priceChord, hasPriceChord, _ancients.ToggleDebug);
			RegisterExtra(hud.ToggleHotkey, priceChord, hasPriceChord, _campaignHud.Toggle);
			RegisterExtra(hud.LayoutHotkey, priceChord, hasPriceChord, _campaignHud.ToggleCompass);
			RegisterExtra(hud.PassivesHotkey, priceChord, hasPriceChord, _campaignHud.TriggerPassivesFromHotkey);
		}

		if (priceOk)
		{
			_registeredSignature = signature;
			_hotkeyRetries = 0;
			return;
		}
		if (_hotkeyRetries < 5)
		{
			_hotkeyRetries++;
			_hotkeyRetry.Start();
			return;
		}
		if (!retrying || _hotkeyRetries == 5)
		{
			Log.Info($"hotkey {priceChord} is taken by another program");
		}
	}

	private void RegisterExtra(string? spec, HotkeyChord priceChord, bool hasPriceChord, Action action)
	{
		if (string.IsNullOrWhiteSpace(spec) || !HotkeyChord.TryParse(spec, out HotkeyChord chord))
		{
			return;
		}
		if (hasPriceChord && chord == priceChord)
		{
			return;
		}
		_hotkeys.Register(chord, action);
	}

	private async void Run(GameWindow game)
	{
		try
		{
			await _price.RunAsync(game).ConfigureAwait(continueOnCapturedContext: true);
		}
		catch (Exception ex)
		{
			Log.Error("price check", ex);
		}
	}

	private void OnRunningChanged()
	{
		GameWindow? running = _games.Running;
		bool isRunning = (object?)running != null;
		bool justStarted = isRunning && !_wasGameRunning;
		_wasGameRunning = isRunning;
		_sessions.Watch(running);
		_events.Emit("app.changed", null);
		if (!isRunning)
		{
			_release.Start();
			return;
		}
		_release.Stop();
		GameDataStore.GetAsync(running!.Game);
		_ = EnsurePriceWindow().Ready;
		if (justStarted && _settings.Current.OpenMainOnGameStart && (_main == null || _main.IsDisposed || !_main.Visible))
		{
			ShowMain(activate: false);
		}
	}

	private void OnSettingsChanged()
	{
		UpdateHotkeys();
		_events.Emit("app.changed", null);
	}

	private PriceWindow EnsurePriceWindow()
	{
		PriceWindow priceWindow = _priceWindow;
		if (priceWindow != null && !priceWindow.IsDisposed)
		{
			return _priceWindow;
		}
		_priceWindow = new PriceWindow(_web, _rpc, _events);
		_priceWindow.StateChanged += UpdateHotkeys;
		return _priceWindow;
	}

	private void ReleasePriceWindow()
	{
		_release.Stop();
		if (_priceWindow != null && !_priceWindow.Visible && (object)_games.Running == null)
		{
			_priceWindow.Dispose();
			_priceWindow = null;
		}
	}

	private void ShowMain(bool activate = true)
	{
		if (_main == null || _main.IsDisposed)
		{
			_main = new MainWindow(_web, _rpc, _events, _settings);
			_main.FormClosed += delegate
			{
				_main?.Dispose();
				_main = null;
				if (!_settings.Current.TrayHintShown)
				{
					_settings.Update(delegate(Settings s)
					{
						s.TrayHintShown = true;
					});
					_tray.Hint("Running in tray — press your hotkey in-game to price check.");
				}
			};
			_ = _main.Ready;
		}
		_main.Bring(activate);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_hotkeys.Dispose();
			_ancients.Dispose();
			_campaignHud.Dispose();
			_games.Dispose();
			_sessions.Dispose();
			_release.Dispose();
			_hotkeyRetry.Dispose();
			_priceWindow?.Dispose();
			_main?.Dispose();
			_tray.Dispose();
			_price.Dispose();
			_ninja.Dispose();
			_http.Dispose();
		}
		base.Dispose(disposing);
	}
}
