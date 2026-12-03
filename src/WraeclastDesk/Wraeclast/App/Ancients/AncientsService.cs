using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wraeclast.App.Platform;
using Wraeclast.App.Web;
using Wraeclast.Core;
using Wraeclast.Core.Config;
using Wraeclast.Core.Market;

namespace Wraeclast.App.Ancients;

internal sealed record AncientsPatch(
	string? OcrLanguage,
	bool? AutoDetectAtlas,
	bool? RumoursEnabled,
	bool? RitualEnabled,
	string? RitualSoundPath,
	int? OverlayXOffset,
	string? ToggleHotkey,
	string? CalibrateHotkey,
	string? RitualHotkey,
	string? DebugHotkey);

internal sealed class AncientsService : IDisposable
{
	private sealed class RowSlot
	{
		public int Y;
		public OverlayPriceRow Latest = default!;
		public bool Locked;
		public OverlayPriceRow LockedRow = default!;
		public string? PendingName;
		public int PendingCount;
		public int Unseen;
	}

	private static readonly Regex RitualPattern = new Regex("(\\d)\\s*[/1IL|7\\\\]\\s*(\\d)", RegexOptions.Compiled);
	private static readonly string[] RumourHeaders = new[] { "island rumours", "uncharted waters", "слухи островов", "неизведанные воды" };
	private static readonly string[] RumourFooters = new[] { "expedition logbook", "requires", "журнал экспедиции", "требуется" };

	private readonly SettingsStore _settings;
	private readonly GameWatcher _games;
	private readonly Events _events;
	private readonly SynchronizationContext _ui;
	private readonly OcrEngineService _ocr = new OcrEngineService();
	private readonly AncientsPriceIndex _prices;
	private readonly List<RumourEntry> _rumours;
	private readonly Dictionary<string, RumourEntry> _rumoursByKey;
	private readonly PriceListOverlayForm _priceOverlay = new PriceListOverlayForm();
	private readonly RumourOverlayForm _rumourOverlay = new RumourOverlayForm();

	private CancellationTokenSource? _priceCts;
	private Task? _priceTask;
	private CancellationTokenSource? _bgCts;
	private Task? _bgTask;

	private volatile bool _debugBoxes;
	private volatile bool _scanRunning;
	private bool _ritualArmed = true;
	private int _ritualFullStreak;
	private string _lastRitualReading = "—";
	private IReadOnlyList<OverlayPriceRow> _lastScanRows = Array.Empty<OverlayPriceRow>();

	public bool IsScanning => _scanRunning;

	public event Action? SettingsChanged;

	public AncientsService(SettingsStore settings, NinjaClient ninja, GameWatcher games, Events events, Rpc rpc, SynchronizationContext ui)
	{
		_settings = settings;
		_games = games;
		_events = events;
		_ui = ui;
		_prices = new AncientsPriceIndex(ninja);
		_ocr.SetLanguage(_settings.Current.Ancients.OcrLanguage);
		(_rumours, _rumoursByKey) = LoadRumours();
		_ = Task.Run(async delegate
		{
			_ocr.WarmUp();
			try
			{
				string? lg = _settings.Current.For(Game.Poe2).League ?? ClientConfig.ReadLeague(Game.Poe2);
				await _prices.EnsureLoadedAsync(Game.Poe2, lg, force: false, CancellationToken.None).ConfigureAwait(false);
			}
			catch
			{
			}
		});

		rpc.On("ancients.state", () => BuildState());
		rpc.On("ancients.rumours", () => (object)_rumours);
		rpc.On("ancients.toggleScan", () =>
		{
			ToggleScan();
			return (object)BuildState();
		});
		rpc.On("ancients.toggleDebug", () =>
		{
			ToggleDebug();
			return (object)BuildState();
		});
		rpc.On("ancients.testChime", () =>
		{
			PlayChime();
			return (object)true;
		});
		rpc.On("ancients.refreshPrices", async (Game g) =>
		{
			await _prices.EnsureLoadedAsync(g, _settings.Current.For(g).League, force: true, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true);
			EmitState();
			return (object)BuildState();
		});
		rpc.On("ancients.calibrate", (string target) =>
		{
			Calibrate(target);
			return Task.FromResult<object?>(BuildState());
		});
		rpc.On("ancients.clearRegion", (string target) =>
		{
			ClearRegion(target);
			return Task.FromResult<object?>(BuildState());
		});
		rpc.On("ancients.pickSound", () =>
		{
			PickSoundFile();
			return (object)BuildState();
		});
		rpc.On("ancients.update", (AncientsPatch patch) =>
		{
			ApplyPatch(patch);
			return Task.FromResult<object?>(BuildState());
		});

		EnsureBackgroundLoop();
	}

	public void ToggleScan()
	{
		if (_scanRunning)
		{
			StopScan();
		}
		else
		{
			StartScan();
		}
		EmitState();
	}

	public void ToggleDebug()
	{
		_debugBoxes = !_debugBoxes;
		EmitState();
	}

	public void Calibrate(string target)
	{
		AncientsSettings cfg = _settings.Current.Ancients;
		ScreenRect? existing = target switch
		{
			"ritual" => cfg.RitualRegion,
			"world" => cfg.WorldRegion,
			_ => cfg.PanelRegion
		};
		string title = target switch
		{
			"ritual" => "Calibrate Ritual Counter (drag over N/M counter, e.g. 4/4)",
			"world" => "Calibrate Atlas Header (drag over WORLD at the top of the Atlas)",
			_ => "Calibrate Item List (drag over currency exchange / reward list panel)"
		};
		Rectangle? existingRect = (existing != null && existing.IsValid)
			? new Rectangle(existing.X, existing.Y, existing.Width, existing.Height)
			: null;

		Rectangle? picked = RegionCalibrator.Capture(title, existingRect);
		if (!picked.HasValue) return;
		ScreenRect saved = new ScreenRect
		{
			X = picked.Value.X,
			Y = picked.Value.Y,
			Width = picked.Value.Width,
			Height = picked.Value.Height
		};
		_settings.Update(delegate(Settings s)
		{
			switch (target)
			{
				case "ritual": s.Ancients.RitualRegion = saved; break;
				case "world": s.Ancients.WorldRegion = saved; s.Ancients.AutoDetectAtlas = false; break;
				default: s.Ancients.PanelRegion = saved; break;
			}
		});
		EmitState();
	}

	private void ClearRegion(string target)
	{
		_settings.Update(delegate(Settings s)
		{
			switch (target)
			{
				case "ritual": s.Ancients.RitualRegion = null; break;
				case "world": s.Ancients.WorldRegion = null; s.Ancients.AutoDetectAtlas = true; break;
				default: s.Ancients.PanelRegion = null; break;
			}
		});
		EmitState();
	}

	private void PickSoundFile()
	{
		using OpenFileDialog dlg = new OpenFileDialog
		{
			Title = "Choose Ritual Chime Sound",
			Filter = "WAV audio (*.wav)|*.wav|All files (*.*)|*.*"
		};
		if (dlg.ShowDialog() == DialogResult.OK)
		{
			_settings.Update(delegate(Settings s)
			{
				s.Ancients.RitualSoundPath = dlg.FileName;
			});
			EmitState();
		}
	}

	private void ApplyPatch(AncientsPatch p)
	{
		foreach (string? hk in new[] { p.ToggleHotkey, p.CalibrateHotkey, p.RitualHotkey, p.DebugHotkey })
		{
			if (hk != null && !HotkeyChord.TryParse(hk, out _))
			{
				throw new RpcException("bad", $"Invalid hotkey \"{hk}\"");
			}
		}
		_settings.Update(delegate(Settings s)
		{
			AncientsSettings a = s.Ancients;
			if (!string.IsNullOrWhiteSpace(p.OcrLanguage)) a.OcrLanguage = p.OcrLanguage;
			if (p.AutoDetectAtlas.HasValue) a.AutoDetectAtlas = p.AutoDetectAtlas.Value;
			if (p.RumoursEnabled.HasValue) a.RumoursEnabled = p.RumoursEnabled.Value;
			if (p.RitualEnabled.HasValue) a.RitualEnabled = p.RitualEnabled.Value;
			if (p.RitualSoundPath != null) a.RitualSoundPath = string.IsNullOrWhiteSpace(p.RitualSoundPath) ? null : p.RitualSoundPath;
			if (p.OverlayXOffset.HasValue) a.OverlayXOffset = Math.Clamp(p.OverlayXOffset.Value, -120, 240);
			if (p.ToggleHotkey != null && HotkeyChord.TryParse(p.ToggleHotkey, out var c1)) a.ToggleHotkey = c1.ToString();
			if (p.CalibrateHotkey != null && HotkeyChord.TryParse(p.CalibrateHotkey, out var c2)) a.CalibrateHotkey = c2.ToString();
			if (p.RitualHotkey != null && HotkeyChord.TryParse(p.RitualHotkey, out var c3)) a.RitualHotkey = c3.ToString();
			if (p.DebugHotkey != null && HotkeyChord.TryParse(p.DebugHotkey, out var c4)) a.DebugHotkey = c4.ToString();
		});
		_ocr.SetLanguage(_settings.Current.Ancients.OcrLanguage);
		EnsureBackgroundLoop();
		SettingsChanged?.Invoke();
		EmitState();
	}

	private void StartScan()
	{
		if (_scanRunning) return;
		_scanRunning = true;
		_priceCts?.Dispose();
		_priceCts = new CancellationTokenSource();
		CancellationToken ct = _priceCts.Token;
		_priceTask = Task.Run(() => PriceScanLoopAsync(ct), ct);
	}

	private void StopScan()
	{
		_scanRunning = false;
		_priceCts?.Cancel();
		_lastScanRows = Array.Empty<OverlayPriceRow>();
		_ui.Post(delegate { _priceOverlay.Hide(); }, null);
	}

	private async Task PriceScanLoopAsync(CancellationToken ct)
	{
		List<RowSlot> slots = new List<RowSlot>();
		ulong lastHash = 0UL;
		string? cachedLeague = null;
		Game? cachedLeagueGame = null;
		while (!ct.IsCancellationRequested)
		{
			try
			{
				AncientsSettings cfg = _settings.Current.Ancients;
				ScreenRect? reg = cfg.PanelRegion;
				GameWindow? focused = _games.Focused;
				if (reg == null || !reg.IsValid || (object?)focused == null)
				{
					lastHash = 0UL;
					if (slots.Count > 0 || _lastScanRows.Count > 0)
					{
						slots.Clear();
						_lastScanRows = Array.Empty<OverlayPriceRow>();
						_ui.Post(delegate { _priceOverlay.Hide(); }, null);
					}
					await Task.Delay(220, ct).ConfigureAwait(false);
					continue;
				}

				if (cachedLeagueGame != focused.Game || string.IsNullOrWhiteSpace(cachedLeague))
				{
					cachedLeagueGame = focused.Game;
					cachedLeague = _settings.Current.For(focused.Game).League ?? ClientConfig.ReadLeague(focused.Game);
				}
				await _prices.EnsureLoadedAsync(focused.Game, cachedLeague, force: false, ct).ConfigureAwait(false);

				Rectangle rect = new Rectangle(reg.X, reg.Y, reg.Width, reg.Height);
				IReadOnlyList<OcrItemRow>? ocrRows = null;
				using (Bitmap bmp = OcrEngineService.CaptureRegion(rect))
				{
					ulong hash = OcrEngineService.ComputeFastHash(bmp);
					if (hash != lastHash || slots.Count == 0)
					{
						lastHash = hash;
						ocrRows = _ocr.ScanPriceRows(bmp);
					}
				}

				if (ocrRows != null)
				{
					List<OverlayPriceRow> reads = new List<OverlayPriceRow>(ocrRows.Count);
					foreach (OcrItemRow row in ocrRows)
					{
						PriceLookupResult? hit = _prices.Lookup(row.NormalizedName);
						if (hit != null)
						{
							(string txt, bool high) = AncientsPriceIndex.FormatPrice(hit.Entry, row.Multiplier);
							reads.Add(new OverlayPriceRow(row.CenterY, hit.Entry.Name, txt, HasPrice: true, HighValue: high));
						}
						else
						{
							reads.Add(new OverlayPriceRow(row.CenterY, row.RawText, "?", HasPrice: false, HighValue: false));
						}
					}

					IReadOnlyList<OverlayPriceRow> stabilized = StabilizeSlots(slots, reads, DateTime.UtcNow);
					_lastScanRows = stabilized;
					bool dbg = _debugBoxes;
					int xOff = cfg.OverlayXOffset;
					_ui.Post(delegate
					{
						if (_scanRunning && !_priceOverlay.IsDisposed)
						{
							_priceOverlay.UpdateData(rect, xOff, stabilized, dbg);
						}
					}, null);
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex)
			{
				Log.Error("ancients price scan", ex);
			}
			try { await Task.Delay(55, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
		}
		_ui.Post(delegate { if (!_priceOverlay.IsDisposed) _priceOverlay.Hide(); }, null);
	}

	private static IReadOnlyList<OverlayPriceRow> StabilizeSlots(List<RowSlot> slots, IReadOnlyList<OverlayPriceRow> reads, DateTime nowUtc)
	{
		List<RowSlot> changed = new List<RowSlot>();
		foreach (OverlayPriceRow r in reads)
		{
			if (!r.HasPrice) continue;
			RowSlot? match = slots.FirstOrDefault((RowSlot s) => s.Locked && Math.Abs(s.Y - r.CenterY) <= 22);
			if (match != null && match.LockedRow.Name != r.Name) changed.Add(match);
		}
		if (changed.Count >= 2)
		{
			foreach (RowSlot s in changed) slots.Remove(s);
		}

		HashSet<RowSlot> seen = new HashSet<RowSlot>();
		foreach (OverlayPriceRow r in reads)
		{
			RowSlot? best = null;
			int bestDist = int.MaxValue;
			foreach (RowSlot s in slots)
			{
				if (seen.Contains(s)) continue;
				int d = Math.Abs(s.Y - r.CenterY);
				if (d <= 22 && d < bestDist)
				{
					bestDist = d;
					best = s;
				}
			}
			if (best == null)
			{
				best = new RowSlot { Y = r.CenterY };
				slots.Add(best);
			}
			seen.Add(best);
			best.Unseen = 0;
			best.Latest = r;
			if (!r.HasPrice) continue;
			if (best.PendingName == r.Name) best.PendingCount++;
			else { best.PendingName = r.Name; best.PendingCount = 1; }
			if (best.PendingCount >= 1)
			{
				best.Locked = true;
				best.LockedRow = r with { CenterY = best.Y };
			}
		}
		for (int i = slots.Count - 1; i >= 0; i--)
		{
			if (!seen.Contains(slots[i]) && ++slots[i].Unseen > 1)
			{
				slots.RemoveAt(i);
			}
		}
		return slots.OrderBy((RowSlot s) => s.Y)
			.Select((RowSlot s) => s.Locked ? s.LockedRow : s.Latest with { CenterY = s.Y })
			.ToArray();
	}

	private void EnsureBackgroundLoop()
	{
		AncientsSettings cfg = _settings.Current.Ancients;
		bool needBg = cfg.RumoursEnabled || cfg.RitualEnabled;
		if (!needBg)
		{
			_bgCts?.Cancel();
			_ui.Post(delegate { if (!_rumourOverlay.IsDisposed) _rumourOverlay.Hide(); }, null);
			return;
		}
		if (_bgTask != null && !_bgTask.IsCompleted) return;
		_bgCts?.Dispose();
		_bgCts = new CancellationTokenSource();
		CancellationToken ct = _bgCts.Token;
		_bgTask = Task.Run(() => BackgroundMonitorsLoopAsync(ct), ct);
	}

	private async Task BackgroundMonitorsLoopAsync(CancellationToken ct)
	{
		DateTime lastRumourCheck = DateTime.MinValue;
		bool onAtlasCached = false;
		ulong lastRitualHash = 0UL;
		ulong lastAtlasHash = 0UL;
		while (!ct.IsCancellationRequested)
		{
			int nextDelayMs = 220;
			try
			{
				AncientsSettings cfg = _settings.Current.Ancients;
				GameWindow? focused = _games.Focused;
				if ((object?)focused == null)
				{
					onAtlasCached = false;
					lastRitualHash = 0UL;
					lastAtlasHash = 0UL;
					_ui.Post(delegate { if (!_rumourOverlay.IsDisposed) _rumourOverlay.Hide(); }, null);
					await Task.Delay(450, ct).ConfigureAwait(false);
					continue;
				}

				// 1. Ritual Chime (every 220ms with instant hash skip when counter unchanged)
				if (cfg.RitualEnabled && cfg.RitualRegion != null && cfg.RitualRegion.IsValid)
				{
					Rectangle rr = new Rectangle(cfg.RitualRegion.X, cfg.RitualRegion.Y, cfg.RitualRegion.Width, cfg.RitualRegion.Height);
					string? text = null;
					using (Bitmap bmp = OcrEngineService.CaptureRegion(rr))
					{
						ulong h = OcrEngineService.ComputeFastHash(bmp);
						if (h != lastRitualHash)
						{
							lastRitualHash = h;
							text = _ocr.ReadRawText(bmp, invert: true, upscale: 2);
						}
					}
					if (text != null)
					{
						if (TryParseRitual(text, out int n, out int m))
						{
							_lastRitualReading = $"{n}/{m}";
							if (n == 0)
							{
								_ritualArmed = true;
								_ritualFullStreak = 0;
							}
							else if (n >= m)
							{
								if (++_ritualFullStreak >= 2 && _ritualArmed)
								{
									_ritualArmed = false;
									PlayChime();
								}
							}
							else
							{
								_ritualFullStreak = 0;
							}
						}
						else
						{
							_ritualFullStreak = 0;
						}
					}
				}

				// 2. Island Rumours (130ms fast polling while on Atlas, 400ms lightweight header check otherwise)
				double rumourIntervalMs = onAtlasCached ? 130.0 : 400.0;
				if (cfg.RumoursEnabled && (DateTime.UtcNow - lastRumourCheck).TotalMilliseconds >= rumourIntervalMs)
				{
					lastRumourCheck = DateTime.UtcNow;
					Rectangle screen = Screen.FromHandle(focused.Handle).Bounds;
					Rectangle gate = (!cfg.AutoDetectAtlas && cfg.WorldRegion != null && cfg.WorldRegion.IsValid)
						? new Rectangle(cfg.WorldRegion.X, cfg.WorldRegion.Y, cfg.WorldRegion.Width, cfg.WorldRegion.Height)
						: new Rectangle(screen.X + (int)(screen.Width * 0.35), screen.Y, (int)(screen.Width * 0.30), (int)(screen.Height * 0.12));

					bool onAtlas;
					using (Bitmap gbmp = OcrEngineService.CaptureRegion(gate))
					{
						string gtxt = _ocr.ReadRawText(gbmp, invert: true, upscale: 1).ToLowerInvariant();
						onAtlas = gtxt.Contains("world") || gtxt.Contains("мир");
					}
					onAtlasCached = onAtlas;

					if (onAtlas)
					{
						nextDelayMs = 130;
						IReadOnlyList<OcrTextLine>? lines = null;
						using (Bitmap sbmp = OcrEngineService.CaptureRegion(screen))
						{
							ulong sh = OcrEngineService.ComputeFastHash(sbmp);
							if (sh != lastAtlasHash)
							{
								lastAtlasHash = sh;
								lines = _ocr.RecognizeLines(sbmp, invert: true, upscale: 1, maxDimension: 1440)
									.Select((OcrTextLine l) => l with { Bounds = new Rectangle(l.Bounds.X + screen.X, l.Bounds.Y + screen.Y, l.Bounds.Width, l.Bounds.Height) })
									.ToList();
							}
						}
						if (lines != null)
						{
							(Rectangle panelBounds, List<OverlayRumourRow> rows) = DetectRumourPanel(lines);
							_ui.Post(delegate
							{
								if (!_rumourOverlay.IsDisposed) _rumourOverlay.UpdateData(panelBounds, rows);
							}, null);
						}
					}
					else
					{
						lastAtlasHash = 0UL;
						_ui.Post(delegate { if (!_rumourOverlay.IsDisposed) _rumourOverlay.Hide(); }, null);
					}
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex)
			{
				Log.Error("ancients monitor", ex);
			}
			try { await Task.Delay(nextDelayMs, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
		}
		_ui.Post(delegate { if (!_rumourOverlay.IsDisposed) _rumourOverlay.Hide(); }, null);
	}

	internal static bool TryParseRitual(string? text, out int n, out int m)
	{
		n = 0; m = 0;
		if (string.IsNullOrWhiteSpace(text)) return false;
		string norm = text.ToUpperInvariant().Replace('O', '0');
		foreach (Match match in RitualPattern.Matches(norm))
		{
			int a = match.Groups[1].Value[0] - '0';
			int b = match.Groups[2].Value[0] - '0';
			if (b >= 1 && b <= 9 && a <= b)
			{
				n = a; m = b;
				return true;
			}
		}
		return false;
	}

	private (Rectangle PanelBounds, List<OverlayRumourRow> Rows) DetectRumourPanel(IReadOnlyList<OcrTextLine> lines)
	{
		List<OcrTextLine> headers = lines.Where((OcrTextLine l) => MatchesAny(l.Text, RumourHeaders)).ToList();
		if (headers.Count == 0) return (Rectangle.Empty, new List<OverlayRumourRow>());

		List<OcrTextLine> footers = lines.Where((OcrTextLine l) => MatchesAny(l.Text, RumourFooters)).ToList();
		int topY = headers.Max((OcrTextLine l) => l.Bounds.Bottom);
		int botY = footers.Where((OcrTextLine l) => l.Bounds.Top >= topY).Select((OcrTextLine l) => l.Bounds.Top).DefaultIfEmpty(int.MaxValue).Min();
		List<OcrTextLine> anchors = headers.Concat(footers).ToList();
		int leftX = anchors.Min((OcrTextLine l) => l.Bounds.Left);
		int rightX = anchors.Max((OcrTextLine l) => l.Bounds.Right);
		int pad = (rightX - leftX) / 3;
		leftX -= pad;
		rightX += pad;

		List<OcrTextLine> body = new List<OcrTextLine>();
		foreach (OcrTextLine line in lines)
		{
			int cy = line.Bounds.Top + line.Bounds.Height / 2;
			if (cy < topY || cy > botY) continue;
			if (MatchesAny(line.Text, RumourHeaders) || MatchesAny(line.Text, RumourFooters)) continue;
			int overlap = Math.Min(line.Bounds.Right, rightX) - Math.Max(line.Bounds.Left, leftX);
			if (overlap < line.Bounds.Width * 0.4) continue;
			string trimmed = line.Text.Trim();
			if (trimmed.Length >= 3 && trimmed.Any(char.IsLetter)) body.Add(line);
		}
		if (body.Count == 0) return (Rectangle.Empty, new List<OverlayRumourRow>());
		body.Sort((OcrTextLine a, OcrTextLine b) => a.Bounds.Top.CompareTo(b.Bounds.Top));

		Rectangle panel = anchors.Concat(body).Select((OcrTextLine l) => l.Bounds).Aggregate(Rectangle.Union);
		List<OverlayRumourRow> rows = body.Select((OcrTextLine l) => new OverlayRumourRow(l.Text.Trim(), ResolveRumour(l.Text))).ToList();
		return (panel, rows);
	}

	internal RumourEntry? ResolveRumour(string text)
	{
		string norm = NameMatcher.Normalize(text);
		if (norm.Length == 0) return null;
		if (_rumoursByKey.TryGetValue(norm, out RumourEntry? exact)) return exact;
		string? best = null;
		double bestScore = 0.72;
		string skel = NameMatcher.Skeleton(norm);
		foreach (string k in _rumoursByKey.Keys)
		{
			double s = Math.Max(NameMatcher.Similarity(norm, k), NameMatcher.Similarity(skel, NameMatcher.Skeleton(k)));
			if (s > bestScore)
			{
				bestScore = s;
				best = k;
			}
		}
		return best != null ? _rumoursByKey[best] : null;
	}

	private static bool MatchesAny(string text, string[] sigs)
	{
		string norm = NameMatcher.Normalize(text);
		if (norm.Length == 0) return false;
		foreach (string s in sigs)
		{
			if (norm.Contains(s, StringComparison.Ordinal) || NameMatcher.Similarity(norm, s) >= 0.72) return true;
		}
		return false;
	}

	public void PlayChime()
	{
		Task.Run(delegate
		{
			try
			{
				string? custom = _settings.Current.Ancients.RitualSoundPath;
				if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom))
				{
					using SoundPlayer sp = new SoundPlayer(custom);
					sp.PlaySync();
					return;
				}
				using Stream? stream = typeof(AncientsService).Assembly.GetManifestResourceStream("ancients/ritual_chime.wav");
				if (stream != null)
				{
					using SoundPlayer sp = new SoundPlayer(stream);
					sp.PlaySync();
				}
			}
			catch (Exception ex)
			{
				Log.Error("ritual chime", ex);
			}
		});
	}

	private static (List<RumourEntry>, Dictionary<string, RumourEntry>) LoadRumours()
	{
		List<RumourEntry> list = new List<RumourEntry>();
		Dictionary<string, RumourEntry> byKey = new Dictionary<string, RumourEntry>(StringComparer.Ordinal);
		try
		{
			using Stream? stream = typeof(AncientsService).Assembly.GetManifestResourceStream("ancients/rumours.json");
			if (stream != null)
			{
				using JsonDocument doc = JsonDocument.Parse(stream);
				foreach (JsonElement el in doc.RootElement.EnumerateArray())
				{
					RumourEntry entry = new RumourEntry(
						el.GetProperty("rumor").GetString() ?? "",
						el.GetProperty("mapType").GetString() ?? "",
						el.GetProperty("mods").GetString() ?? "",
						el.GetProperty("rating").GetString() ?? "");
					list.Add(entry);
					string key = NameMatcher.Normalize(entry.Rumor);
					if (key.Length > 0) byKey[key] = entry;
				}
			}
		}
		catch
		{
		}
		return (list, byKey);
	}

	private object BuildState()
	{
		AncientsSettings cfg = _settings.Current.Ancients;
		return new
		{
			settings = cfg,
			scanning = _scanRunning,
			debug = _debugBoxes,
			ocrLanguageActive = _ocr.ActiveLanguage,
			availableOcrLanguages = OcrEngineService.AvailableLanguages,
			priceCount = _prices.ItemCount,
			priceLeague = _prices.ActiveLeague,
			priceUpdatedAt = _prices.LoadedAt,
			lastRitual = _lastRitualReading,
			ritualArmed = _ritualArmed,
			lastRows = _lastScanRows.Take(12).Select((OverlayPriceRow r) => new { r.Name, r.PriceText, r.HasPrice, r.HighValue }).ToArray()
		};
	}

	private void EmitState()
	{
		_events.Emit("ancients.changed", null);
	}

	public void Dispose()
	{
		_priceCts?.Cancel();
		_bgCts?.Cancel();
		_priceCts?.Dispose();
		_bgCts?.Dispose();
		_priceOverlay.Dispose();
		_rumourOverlay.Dispose();
	}
}
