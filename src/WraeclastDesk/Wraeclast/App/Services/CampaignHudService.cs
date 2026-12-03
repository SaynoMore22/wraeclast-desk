using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wraeclast.App.Ancients;
using Wraeclast.App.Platform;
using Wraeclast.App.Web;
using Wraeclast.App.Windows;
using Wraeclast.Core;
using Wraeclast.Core.Config;

namespace Wraeclast.App.Services;

internal sealed record CampaignHudPatch(bool? ZoneHintsEnabled, bool? AutoTrackEnabled, bool? LayoutCompassEnabled, bool? AutoPassivesEnabled, int? Opacity);

internal sealed class CampaignHudService : IDisposable
{
	private sealed record StepData(
		string Id,
		string ActId,
		string ActName,
		string Kind,
		string Tag,
		string Title,
		string? Zone,
		string[] Zones,
		string? Npc,
		string? Reward,
		int Passives,
		int Spirit,
		bool Trial,
		string Action,
		string[] Quests);

	private sealed record ActData(string Id, string Name, List<StepData> Steps);

	private sealed record GuideData(
		int TotalPassives,
		int TotalSpirit,
		int TotalTrials,
		List<ActData> Acts,
		Dictionary<string, List<StepData>> RewardZonesByKey);

	// Town zones excluded from floating boss/reward zone-door labels so towns never falsely show reward badges
	private static readonly HashSet<string> TownZones = new HashSet<string>(StringComparer.Ordinal)
	{
		"lioneye s watch", "застава львиного глаза", "the forest encampment", "лесной лагерь",
		"the sarn encampment", "лагерь сарна", "highgate", "высокие врата", "overseer s tower",
		"башня надзирателя", "the bridge encampment", "лагерь у моста", "oriath docks", "пристань ориата",
		"clearfell encampment", "лагерь клирфелл", "the ardura caravan", "караван ардуры",
		"ziggurat encampment", "лагерь зиккурата", "kingsmarch", "кингсмарш"
	};

	private readonly SettingsStore _settings;
	private readonly GameWatcher _games;
	private readonly Sessions _sessions;
	private readonly Events _events;
	private readonly SynchronizationContext _ui;
	private readonly OcrEngineService _ocr = new OcrEngineService();
	private readonly Dictionary<Game, GuideData> _guides = new Dictionary<Game, GuideData>();
	private readonly Dictionary<Game, List<ZoneLayoutData>> _layouts = new Dictionary<Game, List<ZoneLayoutData>>();
	private readonly ZoneTagOverlayForm _zoneOverlay = new ZoneTagOverlayForm();
	private CampaignHudForm? _form;
	private LayoutCompassForm? _compass;
	private CancellationTokenSource? _ocrCts;
	private Task? _ocrTask;
	private readonly Dictionary<Game, bool> _wasInCombatZone = new Dictionary<Game, bool>();
	private readonly Dictionary<Game, DateTime> _lastPassivesRun = new Dictionary<Game, DateTime>();
	private readonly Dictionary<Game, string> _currentAreaName = new Dictionary<Game, string>();
	private readonly Dictionary<Game, string> _previousAreaName = new Dictionary<Game, string>();
	private bool _passivesBusy;

	public event Action? Changed;

	public CampaignHudService(SettingsStore settings, GameWatcher games, Sessions sessions, Events events, Rpc rpc, SynchronizationContext ui)
	{
		_settings = settings;
		_games = games;
		_sessions = sessions;
		_events = events;
		_ui = ui;

		_ocr.SetLanguage(_settings.Current.Ancients.OcrLanguage);
		_ = Task.Run(() => _ocr.WarmUp());
		_guides[Game.Poe1] = LoadGuide("ui/data/campaign-poe1.json");
		_guides[Game.Poe2] = LoadGuide("ui/data/campaign-poe2.json");
		_layouts[Game.Poe1] = LoadLayouts("ui/data/layouts-poe1.json");
		_layouts[Game.Poe2] = LoadLayouts("ui/data/layouts-poe2.json");

		_sessions.AreaChanged += OnAreaChanged;
		_sessions.LineReceived += OnLogLine;

		rpc.On("campaign.syncLog", (Game g) => Task.FromResult<object?>(SyncFromLog(g)));
		rpc.On("campaign.checkPassives", async (Game g) => await RunPassivesCheckAsync(g, focusGame: true).ConfigureAwait(continueOnCapturedContext: true));
		rpc.On("campaign.completeAll", (Game g) =>
		{
			CompleteAll(g);
			return Task.FromResult<object?>(null);
		});
		rpc.On("campaign.hudToggle", () =>
		{
			Toggle();
			return (object)HudState();
		});
		rpc.On("campaign.hudState", () => (object)HudState());
		rpc.On("campaign.hudSet", (bool enabled) =>
		{
			SetEnabled(enabled);
			return Task.FromResult<object?>(HudState());
		});
		rpc.On("campaign.hudOpacity", (int opacity) =>
		{
			int clamped = Math.Clamp(opacity, 35, 100);
			_ui.Post(delegate
			{
				if (_form != null && !_form.IsDisposed) _form.ApplyOpacity(clamped);
				if (_compass != null && !_compass.IsDisposed) _compass.ApplyOpacity(clamped);
			}, null);
			return Task.FromResult<object?>(clamped);
		});
		rpc.On("campaign.hudConfig", (CampaignHudPatch patch) =>
		{
			_settings.Update(delegate(Settings s)
			{
				if (patch.ZoneHintsEnabled.HasValue) s.CampaignHud.ZoneHintsEnabled = patch.ZoneHintsEnabled.Value;
				if (patch.AutoTrackEnabled.HasValue) s.CampaignHud.AutoTrackEnabled = patch.AutoTrackEnabled.Value;
				if (patch.LayoutCompassEnabled.HasValue) s.CampaignHud.LayoutCompassEnabled = patch.LayoutCompassEnabled.Value;
				if (patch.AutoPassivesEnabled.HasValue) s.CampaignHud.AutoPassivesEnabled = patch.AutoPassivesEnabled.Value;
				if (patch.Opacity.HasValue) s.CampaignHud.Opacity = Math.Clamp(patch.Opacity.Value, 35, 100);
			});
			EnsureOcrLoop();
			Refresh();
			_events.Emit("campaign.changed", null);
			return Task.FromResult<object?>(HudState());
		});

		EnsureOcrLoop();
	}

	public object HudState()
	{
		CampaignHudSettings cfg = _settings.Current.CampaignHud;
		return new
		{
			enabled = cfg.Enabled,
			zoneHintsEnabled = cfg.ZoneHintsEnabled,
			autoTrackEnabled = cfg.AutoTrackEnabled,
			layoutCompassEnabled = cfg.LayoutCompassEnabled,
			autoPassivesEnabled = cfg.AutoPassivesEnabled,
			opacity = cfg.Opacity,
			hotkey = cfg.ToggleHotkey,
			layoutHotkey = cfg.LayoutHotkey,
			passivesHotkey = cfg.PassivesHotkey
		};
	}

	public void ToggleCompass()
	{
		_settings.Update(delegate(Settings s)
		{
			s.CampaignHud.LayoutCompassEnabled = !s.CampaignHud.LayoutCompassEnabled;
		});
		Refresh();
		Changed?.Invoke();
		_events.Emit("campaign.changed", null);
	}

	public void SyncOcrLanguage()
	{
		_ocr.SetLanguage(_settings.Current.Ancients.OcrLanguage);
		_ = Task.Run(() => _ocr.WarmUp());
	}

	public void Toggle()
	{
		SetEnabled(!_settings.Current.CampaignHud.Enabled);
	}

	public void SetEnabled(bool enabled)
	{
		_settings.Update(delegate(Settings s)
		{
			s.CampaignHud.Enabled = enabled;
		});
		EnsureOcrLoop();
		Refresh();
		Changed?.Invoke();
		_events.Emit("campaign.changed", null);
	}

	public void SyncVisibility()
	{
		Refresh();
		if ((object?)_games.Focused == null)
		{
			_ui.Post(delegate
			{
				if (!_zoneOverlay.IsDisposed && _zoneOverlay.Visible) _zoneOverlay.Hide();
			}, null);
		}
	}

	public void Refresh()
	{
		_ui.Post(delegate { RenderOnUi(); }, null);
	}

	public async void TriggerPassivesFromHotkey()
	{
		GameWindow? focused = _games.Focused;
		if ((object?)focused == null) return;
		try
		{
			await RunPassivesCheckAsync(focused.Game, focusGame: false).ConfigureAwait(continueOnCapturedContext: true);
		}
		catch (Exception ex)
		{
			Log.Error("passives hotkey", ex);
		}
	}

	private static bool IsSafeTownOrHideout(string? area)
	{
		if (string.IsNullOrWhiteSpace(area)) return false;
		string norm = NormalizeZoneKey(area);
		if (TownZones.Contains(norm)) return true;
		return norm.Contains("hideout", StringComparison.Ordinal)
			|| norm.Contains("убежищ", StringComparison.Ordinal)
			|| norm.Contains("encampment", StringComparison.Ordinal)
			|| norm.Contains("caravan", StringComparison.Ordinal)
			|| norm.Contains("refuge", StringComparison.Ordinal)
			|| norm.Contains("karui shores", StringComparison.Ordinal);
	}

	private static bool IsEndgameHub(string? area)
	{
		if (string.IsNullOrWhiteSpace(area)) return false;
		string norm = NormalizeZoneKey(area);
		return norm.Contains("hideout", StringComparison.Ordinal)
			|| norm.Contains("убежищ", StringComparison.Ordinal)
			|| norm.Contains("ziggurat refuge", StringComparison.Ordinal)
			|| norm.Contains("karui shores", StringComparison.Ordinal)
			|| norm.Contains("берега каруи", StringComparison.Ordinal)
			|| norm.Contains("epilogue", StringComparison.Ordinal);
	}

	private bool IsCampaignCompleted(Game game)
	{
		if (!_guides.TryGetValue(game, out GuideData? guide) || guide.Acts.Count == 0) return false;
		ActData lastAct = guide.Acts[guide.Acts.Count - 1];
		if (lastAct.Steps.Count == 0) return false;
		string lastStepId = lastAct.Steps[lastAct.Steps.Count - 1].Id;
		return _settings.Read(s => s.For(game).CampaignDone.Contains(lastStepId));
	}

	private async Task<object> RunPassivesCheckAsync(Game game, bool focusGame)
	{
		if (_passivesBusy)
		{
			return new { ok = false, message = "A /passives check is already running." };
		}
		GameWindow? target = _games.Focused?.Game == game
			? _games.Focused
			: (_games.Running?.Game == game ? _games.Running : null);
		if ((object?)target == null)
		{
			return new { ok = false, message = "Launch the game first to run /passives in chat." };
		}

		_passivesBusy = true;
		try
		{
			bool sent = await ChatCommandSender.SendAsync(target, "/passives", focusGame).ConfigureAwait(continueOnCapturedContext: true);
			if (!sent)
			{
				return new { ok = false, message = "Could not send /passives to the game window. Make sure Path of Exile is open." };
			}
			_lastPassivesRun[game] = DateTime.UtcNow;
			// Wait briefly for Client.txt to flush the /passives response
			await Task.Delay(700).ConfigureAwait(continueOnCapturedContext: true);
			return SyncFromLog(game);
		}
		finally
		{
			_passivesBusy = false;
		}
	}

	private void OnAreaChanged(Game game, string? area)
	{
		if (!string.IsNullOrWhiteSpace(area))
		{
			if (_currentAreaName.TryGetValue(game, out string? prev)
				&& !string.Equals(prev, area, StringComparison.OrdinalIgnoreCase))
			{
				_previousAreaName[game] = prev;
			}
			_currentAreaName[game] = area;

			if (_settings.Current.CampaignHud.AutoTrackEnabled)
			{
				TryAutoAdvanceStoryFromArea(game, area);
			}

			if (_settings.Current.CampaignHud.LayoutCompassEnabled)
			{
				ZoneLayoutData? layout = FindLayout(game, area);
				if (layout != null)
				{
					ScheduleLayoutAutoDetect(game, area, layout);
				}
			}

			// Note: /passives is strictly user-initiated only (manual Alt+P hotkey or Check /passives button)
			// to comply with Grinding Gear Games' 1-keypress = 1-server-action third-party tool policy.
		}
		_events.Emit("campaign.changed", game);
		Refresh();
	}

	private void TryAutoAdvanceStoryFromArea(Game game, string area)
	{
		if (!_guides.TryGetValue(game, out GuideData? guide)) return;

		int matchedActIdx = -1;
		int matchedStepIdx = -1;
		for (int a = 0; a < guide.Acts.Count; a++)
		{
			List<StepData> steps = guide.Acts[a].Steps;
			for (int s = 0; s < steps.Count; s++)
			{
				if (MatchesArea(steps[s], area))
				{
					matchedActIdx = a;
					matchedStepIdx = s;
					break;
				}
			}
			if (matchedActIdx >= 0) break;
		}
		if (matchedActIdx < 0) return;

		// Only auto-complete earlier pure-story travel steps (never optional passive/spirit/bonus/trial steps)
		List<string> toComplete = new List<string>();
		GameSettings gs = _settings.Current.For(game);
		for (int a = 0; a <= matchedActIdx; a++)
		{
			List<StepData> steps = guide.Acts[a].Steps;
			int limit = (a < matchedActIdx) ? steps.Count : matchedStepIdx;
			for (int s = 0; s < limit; s++)
			{
				StepData st = steps[s];
				if (st.Kind == "story" && !gs.CampaignDone.Contains(st.Id) && !gs.CampaignSkipped.Contains(st.Id))
				{
					toComplete.Add(st.Id);
				}
			}
		}

		if (toComplete.Count > 0)
		{
			_settings.Update(delegate(Settings s)
			{
				GameSettings target = s.For(game);
				foreach (string id in toComplete)
				{
					target.CampaignDone.Add(id);
				}
			});
		}
	}

	private void EnsureOcrLoop()
	{
		CampaignHudSettings cfg = _settings.Current.CampaignHud;
		bool need = cfg.ZoneHintsEnabled || cfg.AutoTrackEnabled;
		if (!need)
		{
			_ocrCts?.Cancel();
			_ui.Post(delegate
			{
				if (!_zoneOverlay.IsDisposed) _zoneOverlay.Hide();
			}, null);
			return;
		}
		if (_ocrTask != null && !_ocrTask.IsCompleted) return;
		_ocrCts?.Dispose();
		_ocrCts = new CancellationTokenSource();
		CancellationToken ct = _ocrCts.Token;
		_ocrTask = Task.Run(() => ZoneOcrLoopAsync(ct), ct);
	}

	private async Task ZoneOcrLoopAsync(CancellationToken ct)
	{
		Rectangle? trackingRoi = null;
		int trackingTicks = 0;
		int missedInRoi = 0;
		ulong lastFullHash = 0UL;
		ulong lastRoiHash = 0UL;

		while (!ct.IsCancellationRequested)
		{
			int nextDelayMs = 75;
			try
			{
				CampaignHudSettings cfg = _settings.Current.CampaignHud;
				GameWindow? focused = _games.Focused;
				if ((object?)focused == null || (!cfg.ZoneHintsEnabled && !cfg.AutoTrackEnabled))
				{
					trackingRoi = null;
					trackingTicks = 0;
					missedInRoi = 0;
					lastFullHash = 0UL;
					lastRoiHash = 0UL;
					_ui.Post(delegate
					{
						if (!_zoneOverlay.IsDisposed && _zoneOverlay.Visible) _zoneOverlay.Hide();
					}, null);
					await Task.Delay(320, ct).ConfigureAwait(false);
					continue;
				}

				Rectangle screen = Screen.FromHandle(focused.Handle).Bounds;
				// Playfield crop avoids bottom skill bar & very top strip for faster discovery OCR
				Rectangle playfield = new Rectangle(
					screen.X,
					screen.Y + (int)(screen.Height * 0.04),
					screen.Width,
					(int)(screen.Height * 0.84));

				bool useRoi = cfg.ZoneHintsEnabled && trackingRoi.HasValue && trackingTicks < 18;
				Rectangle captureRect = useRoi ? trackingRoi!.Value : playfield;

				IReadOnlyList<OcrTextLine> lines;
				using (Bitmap bmp = OcrEngineService.CaptureRegion(captureRect))
				{
					ulong frameHash = OcrEngineService.ComputeFastHash(bmp);
					if (useRoi && frameHash == lastRoiHash)
					{
						trackingTicks++;
						await Task.Delay(18, ct).ConfigureAwait(false);
						continue;
					}
					if (!useRoi && !trackingRoi.HasValue && frameHash == lastFullHash)
					{
						await Task.Delay(75, ct).ConfigureAwait(false);
						continue;
					}
					if (useRoi) lastRoiHash = frameHash;
					else lastFullHash = frameHash;

					// Downscale full-playfield discovery frames to 1360px (~2.5x faster WinRT OCR)
					lines = _ocr.RecognizeLines(bmp, invert: true, upscale: 1, maxDimension: useRoi ? 0 : 1360);
				}

				Game game = focused.Game;
				GuideData guide = _guides[game];
				(HashSet<string> doneSnap, HashSet<string> skipSnap) = _settings.Read(delegate(Settings s)
				{
					GameSettings gs = s.For(game);
					return (new HashSet<string>(gs.CampaignDone, StringComparer.Ordinal), new HashSet<string>(gs.CampaignSkipped, StringComparer.Ordinal));
				});
				Rectangle hudRect = _form?.CurrentBounds ?? Rectangle.Empty;
				Rectangle compassRect = _compass?.CurrentBounds ?? Rectangle.Empty;
				Rectangle excludeRect = hudRect.IsEmpty ? compassRect : (compassRect.IsEmpty ? hudRect : Rectangle.Union(hudRect, compassRect));

				if (cfg.ZoneHintsEnabled)
				{
					List<ZoneTagAnchor> anchors = MatchZoneTags(lines, captureRect, screen, excludeRect, guide, doneSnap, skipSnap);
					if (anchors.Count > 0)
					{
						missedInRoi = 0;
						trackingTicks = useRoi ? trackingTicks + 1 : 1;
						Rectangle union = anchors.Select((ZoneTagAnchor a) => a.ScreenLabelBounds).Aggregate(Rectangle.Union);
						union.Inflate(320, 200);
						union.Intersect(screen);
						trackingRoi = (union.Width >= 80 && union.Height >= 60) ? union : null;
						nextDelayMs = 18; // ~40-50 FPS smooth plaque tracking while visible
						_ui.Post(delegate
						{
							if (!_zoneOverlay.IsDisposed)
							{
								if ((object?)_games.Focused != null && _settings.Current.CampaignHud.ZoneHintsEnabled)
								{
									_zoneOverlay.UpdateTags(screen, anchors);
								}
								else if (_zoneOverlay.Visible)
								{
									_zoneOverlay.Hide();
								}
							}
						}, null);
					}
					else if (useRoi && ++missedInRoi == 1)
					{
						// Immediately fall back to full playfield scan on next tick to catch fast camera pans
						trackingRoi = null;
						trackingTicks = 0;
						lastRoiHash = 0UL;
						nextDelayMs = 16;
					}
					else
					{
						trackingRoi = null;
						trackingTicks = 0;
						missedInRoi = 0;
						lastRoiHash = 0UL;
						nextDelayMs = 75; // ~12 Hz discovery scan
						_ui.Post(delegate
						{
							if (!_zoneOverlay.IsDisposed && _zoneOverlay.Visible) _zoneOverlay.Hide();
						}, null);
					}
				}
				else
				{
					trackingRoi = null;
					nextDelayMs = 450;
					_ui.Post(delegate
					{
						if (!_zoneOverlay.IsDisposed && _zoneOverlay.Visible) _zoneOverlay.Hide();
					}, null);
				}

				// Auto-detect reward popups / pickups while inside a reward step's zone (on full playfield frames)
				if (cfg.AutoTrackEnabled && !useRoi)
				{
					string? liveArea = _sessions.CurrentArea(game);
					if (!string.IsNullOrWhiteSpace(liveArea))
					{
						CheckScreenRewardCompletion(game, guide, liveArea, lines);
					}
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex)
			{
				Log.Error("campaign zone ocr", ex);
				nextDelayMs = 400;
			}

			try { await Task.Delay(nextDelayMs, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
		}

		_ui.Post(delegate
		{
			if (!_zoneOverlay.IsDisposed) _zoneOverlay.Hide();
		}, null);
	}

	private static List<ZoneTagAnchor> MatchZoneTags(
		IReadOnlyList<OcrTextLine> lines,
		Rectangle captureRect,
		Rectangle screen,
		Rectangle hudRect,
		GuideData guide,
		HashSet<string> done,
		HashSet<string> skipped)
	{
		List<ZoneTagAnchor> anchors = new List<ZoneTagAnchor>();
		HashSet<string> matchedZoneKeys = new HashSet<string>(StringComparer.Ordinal);

		Rectangle minimapCorner = new Rectangle(screen.Right - (int)(screen.Width * 0.26), screen.Top, (int)(screen.Width * 0.26), (int)(screen.Height * 0.14));
		Rectangle chatCorner = new Rectangle(screen.Left, screen.Bottom - (int)(screen.Height * 0.26), (int)(screen.Width * 0.30), (int)(screen.Height * 0.26));

		foreach (OcrTextLine line in lines)
		{
			if (string.IsNullOrWhiteSpace(line.Text) || line.Text.Trim().Length < 4) continue;
			Rectangle screenRect = new Rectangle(line.Bounds.X + captureRect.X, line.Bounds.Y + captureRect.Y, line.Bounds.Width, line.Bounds.Height);
			if (!hudRect.IsEmpty && hudRect.IntersectsWith(screenRect)) continue;
			if (minimapCorner.IntersectsWith(screenRect) || chatCorner.IntersectsWith(screenRect)) continue;

			if (!TryResolveRewardZone(guide.RewardZonesByKey, line.Text, out string key, out List<StepData>? steps) || steps == null)
			{
				continue;
			}
			if (!matchedZoneKeys.Add(key)) continue;

			List<ZoneTagBadge> badges = new List<ZoneTagBadge>();
			foreach (StepData st in steps)
			{
				if (skipped.Contains(st.Id)) continue;
				bool isDone = done.Contains(st.Id);
				string reward = !string.IsNullOrWhiteSpace(st.Reward) ? st.Reward : st.Tag;
				string genericLabel = isDone ? "Done" : GenericTagFor(st);
				badges.Add(new ZoneTagBadge(st.Kind, reward, genericLabel, isDone));
			}

			if (badges.Count > 0)
			{
				StepData first = steps[0];
				anchors.Add(new ZoneTagAnchor(screenRect, first.ActName, first.ActId, badges));
				if (anchors.Count >= 4) break;
			}
		}
		return anchors;
	}

	private static bool TryResolveRewardZone(Dictionary<string, List<StepData>> index, string ocrText, out string matchedKey, out List<StepData>? steps)
	{
		matchedKey = string.Empty;
		steps = null;

		string norm = NormalizeZoneKey(ocrText);
		if (norm.Length < 4 || TownZones.Contains(norm)) return false;

		if (index.TryGetValue(norm, out steps))
		{
			matchedKey = norm;
			return true;
		}

		// Strip leading "the "
		string noThe = StripThe(norm);
		if (noThe != norm && index.TryGetValue(noThe, out steps))
		{
			matchedKey = noThe;
			return true;
		}

		// Fuzzy match for slightly noisy OCR on labels >= 6 chars (e.g. FREYTH0RN -> freythorn)
		if (noThe.Length < 6) return false;

		string? bestKey = null;
		double bestScore = 0.84;
		foreach (string candidate in index.Keys)
		{
			if (candidate.Length < 5 || Math.Abs(candidate.Length - noThe.Length) > 3) continue;
			double sim = NameMatcher.Similarity(noThe, candidate);
			if (sim > bestScore)
			{
				bestScore = sim;
				bestKey = candidate;
			}
		}

		if (bestKey != null)
		{
			matchedKey = bestKey;
			steps = index[bestKey];
			return true;
		}
		return false;
	}

	private void CheckScreenRewardCompletion(Game game, GuideData guide, string liveArea, IReadOnlyList<OcrTextLine> lines)
	{
		(HashSet<string> doneSnap, HashSet<string> skipSnap) = _settings.Read(delegate(Settings s)
		{
			GameSettings gs = s.For(game);
			return (new HashSet<string>(gs.CampaignDone, StringComparer.Ordinal), new HashSet<string>(gs.CampaignSkipped, StringComparer.Ordinal));
		});
		List<StepData> candidates = guide.Acts
			.SelectMany((ActData a) => a.Steps)
			.Where((StepData s) => s.Kind != "story" && !doneSnap.Contains(s.Id) && !skipSnap.Contains(s.Id) && MatchesArea(s, liveArea))
			.ToList();
		if (candidates.Count == 0) return;

		string allText = string.Join(" ", lines.Select((OcrTextLine l) => l.Text)).ToLowerInvariant();
		if (allText.Length < 6) return;

		List<string> newlyDone = new List<string>();
		foreach (StepData st in candidates)
		{
			bool matched = st.Kind switch
			{
				"passive" => (allText.Contains("book of specialisation") || allText.Contains("книга специализ") || allText.Contains("book of skill") || allText.Contains("книга умений"))
					|| ((allText.Contains("+2") || allText.Contains("+1")) && (allText.Contains("passive") || allText.Contains("skill point") || allText.Contains("очк") || allText.Contains("умени"))),
				"spirit" => allText.Contains("gembloom skull")
					|| ((allText.Contains("+30") || allText.Contains("+40")) && (allText.Contains("spirit") || allText.Contains("дух"))),
				"bonus" => MatchBonusRewardText(st, allText),
				"trial" => (allText.Contains("ascendancy") || allText.Contains("возвышен") || allText.Contains("labyrinth") || allText.Contains("лабиринт"))
					&& (allText.Contains("complete") || allText.Contains("пройден") || allText.Contains("выполнен")),
				_ => false
			};
			if (matched)
			{
				newlyDone.Add(st.Id);
			}
		}

		if (newlyDone.Count > 0)
		{
			_settings.Update(delegate(Settings s)
			{
				GameSettings target = s.For(game);
				foreach (string id in newlyDone)
				{
					target.CampaignDone.Add(id);
				}
			});
			Refresh();
			_events.Emit("campaign.changed", game);
		}
	}

	private static bool MatchBonusRewardText(StepData st, string allText)
	{
		string rw = (st.Reward ?? "").ToLowerInvariant();
		if ((rw.Contains("cold") || rw.Contains("холод")) && allText.Contains("10%") && (allText.Contains("cold") || allText.Contains("холод"))) return true;
		if ((rw.Contains("fire") || rw.Contains("огн")) && allText.Contains("10%") && (allText.Contains("fire") || allText.Contains("огн"))) return true;
		if ((rw.Contains("light") || rw.Contains("молни")) && allText.Contains("10%") && (allText.Contains("lightning") || allText.Contains("молни"))) return true;
		if (rw.Contains("+20") && allText.Contains("+20") && (allText.Contains("maximum life") || allText.Contains("здоровь"))) return true;
		return false;
	}

	private static string GenericTagFor(StepData st)
	{
		if (!string.IsNullOrWhiteSpace(st.Tag)) return st.Tag;
		return st.Kind switch
		{
			"trial" => "Trial",
			"spirit" => "Boss",
			"passive" => "Quest",
			"bonus" => "Bonus",
			_ => "Story"
		};
	}

	private void RenderOnUi()
	{
		CampaignHudSettings cfg = _settings.Current.CampaignHud;
		GameWindow? focused = _games.Focused;
		if ((object?)focused == null)
		{
			if (_form != null && !_form.IsDisposed && _form.Visible) _form.Hide();
			if (_compass != null && !_compass.IsDisposed && _compass.Visible) _compass.Hide();
			return;
		}

		if (cfg.Enabled)
		{
			CampaignHudForm form = EnsureForm();
			form.ApplyOpacity(cfg.Opacity);
			CampaignHudSnapshot snapshot = BuildSnapshot(focused.Game);
			form.UpdateSnapshot(snapshot);
		}
		else if (_form != null && !_form.IsDisposed && _form.Visible)
		{
			_form.Hide();
		}

		if (cfg.LayoutCompassEnabled)
		{
			string? liveArea = _sessions.CurrentArea(focused.Game);
			ZoneLayoutData? layout = FindLayout(focused.Game, liveArea);
			if (layout != null)
			{
				Rectangle screenWa = Screen.FromHandle(focused.Handle).WorkingArea;
				LayoutCompassForm compass = EnsureCompass(screenWa);
				bool wasHidden = !compass.Visible;
				compass.ApplyOpacity(cfg.Opacity);
				compass.SetZone(layout);
				if (wasHidden && !string.IsNullOrWhiteSpace(liveArea))
				{
					ScheduleLayoutAutoDetect(focused.Game, liveArea, layout);
				}
			}
			else if (_compass != null && !_compass.IsDisposed && _compass.Visible)
			{
				_compass.Hide();
			}
		}
		else if (_compass != null && !_compass.IsDisposed && _compass.Visible)
		{
			_compass.Hide();
		}
	}

	private LayoutCompassForm EnsureCompass(Rectangle screenWa)
	{
		if (_compass != null && !_compass.IsDisposed) return _compass;
		CampaignHudSettings cfg = _settings.Current.CampaignHud;
		_compass = new LayoutCompassForm();
		_compass.ApplyLocation(cfg.CompassX, cfg.CompassY, screenWa);
		_compass.ApplyOpacity(cfg.Opacity);
		_compass.HideRequested += delegate
		{
			_settings.Update(delegate(Settings s) { s.CampaignHud.LayoutCompassEnabled = false; });
			Refresh();
			_events.Emit("campaign.changed", null);
		};
		_compass.PositionChanged += delegate(Point pt)
		{
			_settings.Update(delegate(Settings s)
			{
				s.CampaignHud.CompassX = pt.X;
				s.CampaignHud.CompassY = pt.Y;
			});
		};
		return _compass;
	}

	private void ScheduleLayoutAutoDetect(Game game, string enteredArea, ZoneLayoutData layout)
	{
		_ = Task.Run(async delegate
		{
			int[] delaysMs = { 1200, 2200, 3000 };
			foreach (int delay in delaysMs)
			{
				await Task.Delay(delay).ConfigureAwait(false);
				GameWindow? focused = _games.Focused;
				if ((object?)focused == null || focused.Game != game) return;
				if (!_settings.Current.CampaignHud.LayoutCompassEnabled) return;
				if (!string.Equals(_sessions.CurrentArea(game), enteredArea, StringComparison.OrdinalIgnoreCase)) return;
				if (_compass != null && !_compass.IsDisposed && _compass.HasManualOverride) return;

				try
				{
					Rectangle screen = Screen.FromHandle(focused.Handle).Bounds;
					Rectangle? overlayBounds = _compass != null && !_compass.IsDisposed ? _compass.CurrentBounds : null;
					VectorLayoutSeed? activeSeed = _compass != null && !_compass.IsDisposed ? _compass.CurrentVectorSeed : null;
					_previousAreaName.TryGetValue(game, out string? prevArea);
					LayoutOrientation? detected = LayoutAutoDetector.DetectBest(_ocr, screen, layout, prevArea, overlayBounds, activeSeed);
					if (detected != null)
					{
						_ui.Post(delegate
						{
							if (_compass != null && !_compass.IsDisposed && !_compass.HasManualOverride
								&& string.Equals(_sessions.CurrentArea(game), enteredArea, StringComparison.OrdinalIgnoreCase))
							{
								_compass.ApplyAutoOrientation(detected.VariantIndex, detected.RotationSteps, detected.FlipH, detected.FlipV);
							}
						}, null);
					}
				}
				catch (Exception ex)
				{
					Log.Error("layout auto detect", ex);
				}
			}
		});
	}

	private ZoneLayoutData? FindLayout(Game game, string? area)
	{
		if (string.IsNullOrWhiteSpace(area) || !_layouts.TryGetValue(game, out List<ZoneLayoutData>? list)) return null;
		string a = area.Trim();
		foreach (ZoneLayoutData z in list)
		{
			foreach (string alias in z.Aliases)
			{
				if (string.Equals(a, alias, StringComparison.OrdinalIgnoreCase)
					|| a.Contains(alias, StringComparison.OrdinalIgnoreCase)
					|| alias.Contains(a, StringComparison.OrdinalIgnoreCase))
				{
					return z;
				}
			}
		}
		return null;
	}

	private static List<ZoneLayoutData> LoadLayouts(string resourceName)
	{
		List<ZoneLayoutData> result = new List<ZoneLayoutData>();
		Dictionary<string, List<VectorLayoutSeed>> vectorsByZone = LoadVectorSeeds(
			resourceName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
				? resourceName[..^5] + "-vectors.json"
				: resourceName + "-vectors.json");
		try
		{
			using Stream? stream = typeof(CampaignHudService).Assembly.GetManifestResourceStream(resourceName);
			if (stream == null) return result;
			using JsonDocument doc = JsonDocument.Parse(stream);
			if (!doc.RootElement.TryGetProperty("zones", out JsonElement zonesEl)) return result;
			foreach (JsonElement z in zonesEl.EnumerateArray())
			{
				string name = z.GetProperty("name").GetString() ?? "";
				string[] aliases = z.GetProperty("aliases").EnumerateArray().Select((JsonElement x) => x.GetString() ?? "").Where((string x) => x.Length > 0).ToArray();
				string actId = z.TryGetProperty("act", out JsonElement aEl) ? (aEl.GetString() ?? "1") : "1";
				string tip = z.TryGetProperty("tip", out JsonElement tEl) ? (tEl.GetString() ?? "") : "";
				List<PointF> outline = new List<PointF>();
				if (z.TryGetProperty("outline", out JsonElement outEl))
				{
					foreach (JsonElement pt in outEl.EnumerateArray())
					{
						if (pt.GetArrayLength() >= 2)
						{
							outline.Add(new PointF(pt[0].GetSingle(), pt[1].GetSingle()));
						}
					}
				}
				List<LayoutVariant> vars = new List<LayoutVariant>();
				foreach (JsonElement v in z.GetProperty("variants").EnumerateArray())
				{
					string vLabel = v.TryGetProperty("label", out JsonElement vl) ? (vl.GetString() ?? "") : "";
					JsonElement ent = v.GetProperty("entrance");
					float ex = ent[0].GetSingle();
					float ey = ent[1].GetSingle();
					List<LayoutMarker> markers = new List<LayoutMarker>();
					foreach (JsonElement m in v.GetProperty("markers").EnumerateArray())
					{
						markers.Add(new LayoutMarker(
							m.GetProperty("x").GetSingle(),
							m.GetProperty("y").GetSingle(),
							m.TryGetProperty("kind", out JsonElement mk) ? (mk.GetString() ?? "exit") : "exit",
							m.TryGetProperty("label", out JsonElement ml) ? (ml.GetString() ?? "") : "",
							m.TryGetProperty("tag", out JsonElement mt) ? (mt.GetString() ?? "") : ""));
					}
					vars.Add(new LayoutVariant(vLabel, ex, ey, markers));
				}
				List<VectorLayoutSeed> seeds = vectorsByZone.TryGetValue(name, out List<VectorLayoutSeed>? foundSeeds)
					? foundSeeds
					: new List<VectorLayoutSeed>();
				if (vars.Count > 0 || seeds.Count > 0)
				{
					result.Add(new ZoneLayoutData(name, aliases, actId, tip, outline, vars, seeds));
				}
			}
		}
		catch
		{
		}
		return result;
	}

	private static Dictionary<string, List<VectorLayoutSeed>> LoadVectorSeeds(string resourceName)
	{
		Dictionary<string, List<VectorLayoutSeed>> map = new Dictionary<string, List<VectorLayoutSeed>>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using Stream? stream = typeof(CampaignHudService).Assembly.GetManifestResourceStream(resourceName);
			if (stream == null) return map;
			using JsonDocument doc = JsonDocument.Parse(stream);
			foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
			{
				List<VectorLayoutSeed> seeds = new List<VectorLayoutSeed>();
				foreach (JsonElement sEl in prop.Value.EnumerateArray())
				{
					List<PointF[]> outers = ParsePolyList(sEl, "outers");
					List<PointF[]> holes = ParsePolyList(sEl, "holes");
					PointF? entrance = null;
					if (sEl.TryGetProperty("entrance", out JsonElement entEl) && entEl.ValueKind == JsonValueKind.Array && entEl.GetArrayLength() >= 2)
					{
						entrance = new PointF(entEl[0].GetSingle(), entEl[1].GetSingle());
					}
					List<LayoutMarker> pins = new List<LayoutMarker>();
					if (sEl.TryGetProperty("pins", out JsonElement pinsEl) && pinsEl.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement pEl in pinsEl.EnumerateArray())
						{
							pins.Add(new LayoutMarker(
								pEl.GetProperty("x").GetSingle(),
								pEl.GetProperty("y").GetSingle(),
								pEl.TryGetProperty("kind", out JsonElement pk) ? (pk.GetString() ?? "exit") : "exit",
								pEl.TryGetProperty("label", out JsonElement pl) ? (pl.GetString() ?? "") : "",
								""));
						}
					}
					if (outers.Count > 0)
					{
						seeds.Add(new VectorLayoutSeed(outers, holes, entrance, pins));
					}
				}
				if (seeds.Count > 0)
				{
					map[prop.Name] = seeds;
				}
			}
		}
		catch
		{
		}
		return map;
	}

	private static List<PointF[]> ParsePolyList(JsonElement parent, string propName)
	{
		List<PointF[]> list = new List<PointF[]>();
		if (!parent.TryGetProperty(propName, out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement polyEl in arr.EnumerateArray())
		{
			if (polyEl.ValueKind != JsonValueKind.Array) continue;
			int len = polyEl.GetArrayLength();
			if (len < 3) continue;
			PointF[] pts = new PointF[len];
			int idx = 0;
			foreach (JsonElement pt in polyEl.EnumerateArray())
			{
				if (pt.GetArrayLength() >= 2)
				{
					pts[idx++] = new PointF(pt[0].GetSingle(), pt[1].GetSingle());
				}
			}
			if (idx >= 3)
			{
				if (idx != len) Array.Resize(ref pts, idx);
				list.Add(pts);
			}
		}
		return list;
	}

	private CampaignHudForm EnsureForm()
	{
		if (_form != null && !_form.IsDisposed) return _form;
		CampaignHudSettings cfg = _settings.Current.CampaignHud;
		_form = new CampaignHudForm();
		_form.ApplyLocation(cfg.X, cfg.Y);
		_form.StepCompleted += OnHudStepCompleted;
		_form.StepSkipped += OnHudStepSkipped;
		_form.HideRequested += delegate { SetEnabled(false); };
		_form.PositionChanged += delegate(Point pt)
		{
			_settings.Update(delegate(Settings s)
			{
				s.CampaignHud.X = pt.X;
				s.CampaignHud.Y = pt.Y;
			});
		};
		return _form;
	}

	private void OnHudStepCompleted(string stepId)
	{
		Game? activeGame = _games.Focused?.Game ?? _games.Running?.Game;
		if (!activeGame.HasValue) return;
		_settings.Update(delegate(Settings s)
		{
			GameSettings gs = s.For(activeGame.Value);
			gs.CampaignDone.Add(stepId);
			gs.CampaignSkipped.Remove(stepId);
		});
		Refresh();
		_events.Emit("campaign.changed", activeGame.Value);
	}

	private void OnHudStepSkipped(string stepId)
	{
		Game? activeGame = _games.Focused?.Game ?? _games.Running?.Game;
		if (!activeGame.HasValue) return;
		_settings.Update(delegate(Settings s)
		{
			GameSettings gs = s.For(activeGame.Value);
			gs.CampaignSkipped.Add(stepId);
			gs.CampaignDone.Remove(stepId);
		});
		Refresh();
		_events.Emit("campaign.changed", activeGame.Value);
	}

	private CampaignHudSnapshot BuildSnapshot(Game game)
	{
		GuideData guide = _guides[game];
		GameSettings gs = _settings.Current.For(game);
		HashSet<string> done = gs.CampaignDone;
		HashSet<string> skipped = gs.CampaignSkipped;
		string? liveArea = _sessions.CurrentArea(game);

		bool IsClosed(StepData s) => done.Contains(s.Id) || skipped.Contains(s.Id);

		ActData? currentAct = null;
		if (!string.IsNullOrWhiteSpace(liveArea))
		{
			currentAct = guide.Acts.FirstOrDefault((ActData a) => a.Steps.Any((StepData s) => !IsClosed(s) && MatchesArea(s, liveArea)))
				?? guide.Acts.FirstOrDefault((ActData a) => a.Steps.Any((StepData s) => MatchesArea(s, liveArea)));
		}
		currentAct ??= guide.Acts.FirstOrDefault((ActData a) => a.Steps.Any((StepData s) => !IsClosed(s)))
			?? guide.Acts.LastOrDefault();

		if (currentAct == null)
		{
			return new CampaignHudSnapshot(game == Game.Poe2 ? "PoE 2" : "PoE 1", "1", "Campaign", liveArea, 0, 0, "", _settings.Current.CampaignHud.ZoneHintsEnabled, Array.Empty<CampaignHudStep>());
		}

		int actDone = currentAct.Steps.Count((StepData s) => IsClosed(s));
		int actTotal = currentAct.Steps.Count;

		List<StepData> remaining = currentAct.Steps.Where((StepData s) => !IsClosed(s)).ToList();
		List<StepData> ordered = remaining
			.OrderByDescending((StepData s) => MatchesArea(s, liveArea))
			.Take(3)
			.ToList();

		if (ordered.Count < 3)
		{
			int idx = guide.Acts.IndexOf(currentAct);
			for (int nextIdx = idx + 1; nextIdx >= 0 && nextIdx < guide.Acts.Count && ordered.Count < 3; nextIdx++)
			{
				foreach (StepData next in guide.Acts[nextIdx].Steps.Where((StepData s) => !IsClosed(s)))
				{
					ordered.Add(next);
					if (ordered.Count >= 3) break;
				}
			}
		}

		List<CampaignHudStep> hudSteps = ordered.Select((StepData s) => new CampaignHudStep(
			s.Id,
			s.ActId,
			s.ActName,
			s.Kind,
			s.Title,
			s.Zone,
			s.Npc,
			s.Reward,
			s.Action,
			MatchesArea(s, liveArea))).ToList();

		int gotPassives = guide.Acts.SelectMany((ActData a) => a.Steps).Where((StepData s) => done.Contains(s.Id)).Sum((StepData s) => s.Passives);
		string ocrTag = _settings.Current.CampaignHud.ZoneHintsEnabled ? " · OCR" : "";
		string progressLine;
		if (game == Game.Poe2)
		{
			int gotSpirit = guide.Acts.SelectMany((ActData a) => a.Steps).Where((StepData s) => done.Contains(s.Id)).Sum((StepData s) => s.Spirit);
			progressLine = $"Passives: {gotPassives}/{guide.TotalPassives} · Spirit: {gotSpirit}/{guide.TotalSpirit}{ocrTag} · {_settings.Current.CampaignHud.ToggleHotkey}";
		}
		else
		{
			int gotTrials = guide.Acts.SelectMany((ActData a) => a.Steps).Where((StepData s) => s.Trial && done.Contains(s.Id)).Count();
			progressLine = $"Passives: {gotPassives}/{guide.TotalPassives} · Trials: {gotTrials}/{guide.TotalTrials}{ocrTag} · {_settings.Current.CampaignHud.ToggleHotkey}";
		}

		return new CampaignHudSnapshot(
			game == Game.Poe2 ? "PoE 2" : "PoE 1",
			currentAct.Id,
			currentAct.Name,
			liveArea,
			actDone,
			actTotal,
			progressLine,
			_settings.Current.CampaignHud.ZoneHintsEnabled,
			hudSteps);
	}

	// ---- Client.txt synchronisation (/passives breakdown + area history) ----

	private static readonly System.Text.RegularExpressions.Regex LogBody =
		new System.Text.RegularExpressions.Regex(@"\[\w+ Client \d+\] (?<body>.*)$", System.Text.RegularExpressions.RegexOptions.Compiled);

	private static readonly System.Text.RegularExpressions.Regex QuestPointLine =
		new System.Text.RegularExpressions.Regex(@"^: \((?<n>\d+) (?:from|за|от|из) (?<q>.+?)\)\s*$", System.Text.RegularExpressions.RegexOptions.Compiled);

	private static readonly System.Text.RegularExpressions.Regex QuestHeaderLine =
		new System.Text.RegularExpressions.Regex(@"^: (?<n>\d+) .*(?:from quests|за задания|от заданий|из заданий)", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

	private void OnLogLine(Game game, string line)
	{
		if (!_settings.Current.CampaignHud.AutoTrackEnabled) return;
		string? quest = TryParseQuestLine(line, out _);
		if (quest == null) return;
		if (!_guides.TryGetValue(game, out GuideData? guide)) return;
		StepData? step = FindQuestStep(guide, quest);
		if (step == null) return;
		_ui.Post(delegate
		{
			GameSettings gs = _settings.Current.For(game);
			if (gs.CampaignDone.Contains(step.Id)) return;
			_settings.Update(delegate(Settings s)
			{
				GameSettings t = s.For(game);
				t.CampaignDone.Add(step.Id);
				t.CampaignSkipped.Remove(step.Id);
			});
			Refresh();
			_events.Emit("campaign.changed", game);
		}, null);
	}

	private static string? TryParseQuestLine(string line, out int points)
	{
		points = 0;
		System.Text.RegularExpressions.Match body = LogBody.Match(line);
		if (!body.Success) return null;
		System.Text.RegularExpressions.Match m = QuestPointLine.Match(body.Groups["body"].Value);
		if (!m.Success) return null;
		int.TryParse(m.Groups["n"].Value, out points);
		return m.Groups["q"].Value.Trim().Trim('«', '»', '"');
	}

	private static string QuestKey(string text)
	{
		System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
		foreach (char c in text.ToLowerInvariant())
		{
			if (char.IsLetterOrDigit(c)) sb.Append(c);
		}
		return sb.ToString();
	}

	private static StepData? FindQuestStep(GuideData guide, string quest)
	{
		string q = QuestKey(quest);
		if (q.Length < 3) return null;
		StepData? partial = null;
		foreach (StepData s in guide.Acts.SelectMany((ActData a) => a.Steps))
		{
			foreach (string alias in s.Quests)
			{
				string a = QuestKey(alias);
				if (a.Length == 0) continue;
				if (a == q) return s;
				if (partial == null && a.Length >= 5 && (q.Contains(a, StringComparison.Ordinal) || a.Contains(q, StringComparison.Ordinal)))
				{
					partial = s;
				}
			}
		}
		return partial;
	}

	private object SyncFromLog(Game game)
	{
		string? logPath = _sessions.LogPathFor(game);
		if (string.IsNullOrEmpty(logPath) && (object?)_games.Running != null && _games.Running.Game == game)
		{
			logPath = _games.Running.LogPath;
		}
		if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
		{
			return new { ok = false, message = "Launch the game first — Client.txt is read from the running client folder." };
		}

		GuideData guide = _guides[game];
		List<StepData> ordered = guide.Acts.SelectMany((ActData a) => a.Steps).ToList();

		List<(string Quest, int Points)>? current = null;
		List<(string Quest, int Points)>? lastBlock = null;
		int headerTotal = 0;
		int lastHeaderTotal = 0;
		int furthestAreaIdx = -1;
		bool endgame = false;

		foreach (string line in ReadLogTail(logPath, 24L * 1024 * 1024))
		{
			string? quest = TryParseQuestLine(line, out int pts);
			if (quest != null)
			{
				current?.Add((quest, pts));
				continue;
			}
			if (current != null)
			{
				lastBlock = current;
				lastHeaderTotal = headerTotal;
				current = null;
			}

			System.Text.RegularExpressions.Match body = LogBody.Match(line);
			if (body.Success)
			{
				System.Text.RegularExpressions.Match header = QuestHeaderLine.Match(body.Groups["body"].Value);
				if (header.Success)
				{
					current = new List<(string, int)>();
					int.TryParse(header.Groups["n"].Value, out headerTotal);
					continue;
				}
			}

			Wraeclast.Core.Session.LogEvent? ev = Wraeclast.Core.Session.LogParser.Parse(line);
			if (ev is Wraeclast.Core.Session.AreaEntered entered)
			{
				for (int i = ordered.Count - 1; i > furthestAreaIdx; i--)
				{
					if (MatchesArea(ordered[i], entered.Name))
					{
						furthestAreaIdx = i;
						break;
					}
				}
			}
			else if (ev is Wraeclast.Core.Session.AreaGenerated generated
				&& Wraeclast.Core.Session.LogParser.Classify(generated.AreaId) == Wraeclast.Core.Session.AreaKind.Map)
			{
				endgame = true;
			}
		}
		if (current != null)
		{
			lastBlock = current;
			lastHeaderTotal = headerTotal;
		}

		HashSet<string> toDone = new HashSet<string>(StringComparer.Ordinal);
		List<string> unmatched = new List<string>();
		int furthestQuestIdx = -1;
		if (lastBlock != null)
		{
			foreach ((string quest, int _) in lastBlock)
			{
				StepData? step = FindQuestStep(guide, quest);
				if (step == null)
				{
					unmatched.Add(quest);
					continue;
				}
				toDone.Add(step.Id);
				furthestQuestIdx = Math.Max(furthestQuestIdx, ordered.IndexOf(step));
			}
		}

		int furthest = Math.Max(furthestQuestIdx, furthestAreaIdx);
		int storyMarked = 0;
		for (int i = 0; i < furthest; i++)
		{
			if (ordered[i].Kind == "story" && toDone.Add(ordered[i].Id))
			{
				storyMarked++;
			}
		}

		GameSettings gsNow = _settings.Current.For(game);
		int newlyDone = toDone.Count((string id) => !gsNow.CampaignDone.Contains(id));
		if (toDone.Count > 0)
		{
			_settings.Update(delegate(Settings s)
			{
				GameSettings t = s.For(game);
				foreach (string id in toDone)
				{
					t.CampaignDone.Add(id);
					t.CampaignSkipped.Remove(id);
				}
			});
			Refresh();
			_events.Emit("campaign.changed", game);
		}

		int questPoints = lastBlock?.Sum(((string Quest, int Points) x) => x.Points) ?? 0;
		bool allQuestPoints = lastBlock != null && questPoints >= guide.TotalPassives;
		string message;
		if (lastBlock == null)
		{
			message = "Synced story steps from zone history. Type /passives in game chat and click Sync Log again to match quest passives.";
		}
		else
		{
			message = $"Found {lastBlock.Count} quests in /passives ({questPoints}/{Math.Max(lastHeaderTotal, questPoints)} pts), matched {toDone.Count - storyMarked}; story steps from zones: {storyMarked}. Newly marked: {newlyDone}.";
		}

		return new
		{
			ok = true,
			message,
			passivesBlock = lastBlock != null,
			questLines = lastBlock?.Count ?? 0,
			questPoints,
			unmatched,
			storyMarked,
			newlyDone,
			endgame,
			suggestCompleteAll = endgame || allQuestPoints
		};
	}

	private void CompleteAll(Game game)
	{
		GuideData guide = _guides[game];
		_settings.Update(delegate(Settings s)
		{
			GameSettings t = s.For(game);
			foreach (StepData st in guide.Acts.SelectMany((ActData a) => a.Steps))
			{
				t.CampaignDone.Add(st.Id);
			}
			t.CampaignSkipped.Clear();
		});
		Refresh();
		_events.Emit("campaign.changed", game);
	}

	private static IEnumerable<string> ReadLogTail(string path, long maxBytes)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		long start = Math.Max(0, fs.Length - maxBytes);
		fs.Seek(start, SeekOrigin.Begin);
		using StreamReader reader = new StreamReader(fs, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
		if (start > 0)
		{
			reader.ReadLine(); // drop the partial first line
		}
		string? line;
		while ((line = reader.ReadLine()) != null)
		{
			yield return line;
		}
	}

	private static bool MatchesArea(StepData step, string? area)
	{
		if (string.IsNullOrWhiteSpace(area) || step.Zones.Length == 0) return false;
		string a = area.Trim();
		foreach (string z in step.Zones)
		{
			if (string.Equals(a, z, StringComparison.OrdinalIgnoreCase)
				|| a.Contains(z, StringComparison.OrdinalIgnoreCase)
				|| z.Contains(a, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static string NormalizeZoneKey(string text)
	{
		return NameMatcher.Normalize(text);
	}

	private static string StripThe(string norm)
	{
		return norm.StartsWith("the ", StringComparison.Ordinal) ? norm.Substring(4) : norm;
	}

	private static GuideData LoadGuide(string resourceName)
	{
		List<ActData> acts = new List<ActData>();
		Dictionary<string, List<StepData>> rewardZones = new Dictionary<string, List<StepData>>(StringComparer.Ordinal);
		int totalPassives = 24;
		int totalSpirit = 0;
		int totalTrials = 0;
		try
		{
			using Stream? stream = typeof(CampaignHudService).Assembly.GetManifestResourceStream(resourceName);
			if (stream != null)
			{
				using JsonDocument doc = JsonDocument.Parse(stream);
				JsonElement root = doc.RootElement;
				if (root.TryGetProperty("totals", out JsonElement totals))
				{
					if (totals.TryGetProperty("passives", out JsonElement tp)) totalPassives = tp.GetInt32();
					if (totals.TryGetProperty("spirit", out JsonElement ts)) totalSpirit = ts.GetInt32();
					if (totals.TryGetProperty("trials", out JsonElement tt)) totalTrials = tt.GetInt32();
				}
				if (root.TryGetProperty("acts", out JsonElement actsEl))
				{
					foreach (JsonElement actEl in actsEl.EnumerateArray())
					{
						string actId = actEl.GetProperty("id").GetString() ?? "";
						string actName = actEl.GetProperty("name").GetString() ?? "";
						List<StepData> steps = new List<StepData>();
						foreach (JsonElement s in actEl.GetProperty("steps").EnumerateArray())
						{
							string[] zones = s.TryGetProperty("zones", out JsonElement zEl)
								? zEl.EnumerateArray().Select((JsonElement x) => x.GetString() ?? "").Where((string x) => x.Length > 0).ToArray()
								: Array.Empty<string>();
							StepData step = new StepData(
								s.GetProperty("id").GetString() ?? "",
								actId,
								actName,
								s.TryGetProperty("kind", out JsonElement kEl) ? (kEl.GetString() ?? "story") : "story",
								s.TryGetProperty("tag", out JsonElement tagEl) ? (tagEl.GetString() ?? "") : "",
								s.GetProperty("title").GetString() ?? "",
								s.TryGetProperty("zone", out JsonElement znEl) ? znEl.GetString() : null,
								zones,
								s.TryGetProperty("npc", out JsonElement npcEl) ? npcEl.GetString() : null,
								s.TryGetProperty("reward", out JsonElement rwEl) ? rwEl.GetString() : null,
								s.TryGetProperty("passives", out JsonElement pEl) ? pEl.GetInt32() : 0,
								s.TryGetProperty("spirit", out JsonElement spEl) ? spEl.GetInt32() : 0,
								s.TryGetProperty("trial", out JsonElement trEl) && trEl.GetBoolean(),
								s.TryGetProperty("action", out JsonElement actText) ? (actText.GetString() ?? "") : (s.TryGetProperty("text", out JsonElement txt) ? (txt.GetString() ?? "") : ""),
								s.TryGetProperty("quests", out JsonElement qEl)
									? qEl.EnumerateArray().Select((JsonElement x) => x.GetString() ?? "").Where((string x) => x.Length > 0).ToArray()
									: Array.Empty<string>());
							steps.Add(step);

							if (step.Kind != "story")
							{
								foreach (string z in zones)
								{
									string k = NormalizeZoneKey(z);
									if (k.Length < 4 || TownZones.Contains(k)) continue;
									AddZoneKey(rewardZones, k, step);
									string noThe = StripThe(k);
									if (noThe != k && noThe.Length >= 4)
									{
										AddZoneKey(rewardZones, noThe, step);
									}
								}
							}
						}
						acts.Add(new ActData(actId, actName, steps));
					}
				}
			}
		}
		catch
		{
		}
		return new GuideData(totalPassives, totalSpirit, totalTrials, acts, rewardZones);
	}

	private static void AddZoneKey(Dictionary<string, List<StepData>> dict, string key, StepData step)
	{
		if (!dict.TryGetValue(key, out List<StepData>? list))
		{
			list = new List<StepData>();
			dict[key] = list;
		}
		if (!list.Contains(step))
		{
			list.Add(step);
		}
	}

	public void Dispose()
	{
		_sessions.AreaChanged -= OnAreaChanged;
		_sessions.LineReceived -= OnLogLine;
		_ocrCts?.Cancel();
		_ocrCts?.Dispose();
		_zoneOverlay.Dispose();
		_compass?.Dispose();
		_form?.Dispose();
	}
}
