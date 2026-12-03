using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Wraeclast.Core;
using Wraeclast.Core.Market;

namespace Wraeclast.App.Ancients;

internal sealed record IndexedPrice(string Name, decimal DivineValue, decimal SecondaryValue, string SecondaryUnit);

internal sealed record PriceLookupResult(IndexedPrice Entry, bool Exact);

internal sealed class AncientsPriceIndex
{
	private sealed class Snapshot
	{
		public Game Game { get; init; }
		public string League { get; init; } = "";
		public DateTimeOffset LoadedAt { get; init; }
		public Dictionary<string, IndexedPrice> Entries { get; } = new Dictionary<string, IndexedPrice>(StringComparer.Ordinal);
		public Dictionary<int, List<string>> KeysByLength { get; } = new Dictionary<int, List<string>>();
	}

	private static readonly TimeSpan RefreshPeriod = TimeSpan.FromMinutes(30.0);
	private readonly NinjaClient _ninja;
	private readonly SemaphoreSlim _loadGate = new SemaphoreSlim(1, 1);
	private volatile Snapshot? _current;

	public int ItemCount => _current?.Entries.Count ?? 0;
	public string ActiveLeague => _current?.League ?? "";
	public Game ActiveGame => _current?.Game ?? Game.Poe2;
	public DateTimeOffset? LoadedAt => _current?.LoadedAt;

	public AncientsPriceIndex(NinjaClient ninja)
	{
		_ninja = ninja;
	}

	public async Task EnsureLoadedAsync(Game game, string? preferredLeague, bool force, CancellationToken ct)
	{
		Snapshot? cur = _current;
		if (!force && cur != null && cur.Game == game && (string.IsNullOrEmpty(preferredLeague) || cur.League == preferredLeague) && DateTimeOffset.UtcNow - cur.LoadedAt < RefreshPeriod)
		{
			return;
		}
		await _loadGate.WaitAsync(ct).ConfigureAwait(false);
		try
		{
			cur = _current;
			if (!force && cur != null && cur.Game == game && (string.IsNullOrEmpty(preferredLeague) || cur.League == preferredLeague) && DateTimeOffset.UtcNow - cur.LoadedAt < RefreshPeriod)
			{
				return;
			}
			IReadOnlyList<string> leagues = await _ninja.LeaguesAsync(game, ct).ConfigureAwait(false);
			string league = (!string.IsNullOrWhiteSpace(preferredLeague) && leagues.Contains(preferredLeague))
				? preferredLeague!
				: (leagues.FirstOrDefault() ?? "Standard");

			Snapshot next = new Snapshot
			{
				Game = game,
				League = league,
				LoadedAt = DateTimeOffset.UtcNow
			};
			string secondaryId = (game == Game.Poe2) ? "exalted" : "chaos";
			string secondaryLabel = (game == Game.Poe2) ? "ex" : "c";

			foreach (string category in NinjaClient.ExchangeCategories(game))
			{
				ct.ThrowIfCancellationRequested();
				try
				{
					MarketSnapshot snap = await _ninja.ExchangeAsync(game, league, category, ct).ConfigureAwait(false);
					decimal divRate = snap.Units.FirstOrDefault((MarketUnit u) => u.Id == "divine")?.Rate ?? 0m;
					decimal secRate = snap.Units.FirstOrDefault((MarketUnit u) => u.Id == secondaryId)?.Rate
						?? snap.Units.FirstOrDefault((MarketUnit u) => u.Id == "chaos")?.Rate
						?? 1m;
					foreach (MarketLine line in snap.Lines)
					{
						string key = NameMatcher.Normalize(line.Name);
						if (key.Length == 0) continue;
						decimal divVal = (divRate > 0m) ? line.Value * divRate : 0m;
						decimal secVal = (secRate > 0m) ? line.Value * secRate : line.Value;
						next.Entries[key] = new IndexedPrice(line.Name, divVal, secVal, secondaryLabel);
					}
				}
				catch
				{
				}
			}
			foreach (string k in next.Entries.Keys)
			{
				if (!next.KeysByLength.TryGetValue(k.Length, out List<string>? bucket))
				{
					bucket = (next.KeysByLength[k.Length] = new List<string>());
				}
				bucket.Add(k);
			}
			_current = next;
		}
		finally
		{
			_loadGate.Release();
		}
	}

	public PriceLookupResult? Lookup(string normalizedOcr)
	{
		Snapshot? snap = _current;
		if (snap == null || string.IsNullOrEmpty(normalizedOcr)) return null;

		string translated = NameMatcher.TranslateToEnglish(normalizedOcr);
		if (NameMatcher.TryResolveUncutGemKey(translated, out string? gemKey))
		{
			if (gemKey != null && snap.Entries.TryGetValue(gemKey, out IndexedPrice? gemEntry))
			{
				return new PriceLookupResult(gemEntry, Exact: true);
			}
			return null;
		}

		if (snap.Entries.TryGetValue(translated, out IndexedPrice? exact))
		{
			return new PriceLookupResult(exact, Exact: true);
		}
		string folded = translated.Any(char.IsDigit) ? NameMatcher.DigitFold(translated) : translated;
		if (folded != translated && snap.Entries.TryGetValue(folded, out IndexedPrice? foldedMatch))
		{
			return new PriceLookupResult(foldedMatch, Exact: true);
		}
		if (folded.Length >= 9)
		{
			string? pref = snap.Entries.Keys.Where((string k) => k.StartsWith(folded, StringComparison.Ordinal)).MinBy((string k) => k.Length);
			if (pref != null)
			{
				return new PriceLookupResult(snap.Entries[pref], Exact: false);
			}
		}
		if (folded.Length >= 5)
		{
			string? bestKey = null;
			double bestScore = 0.84;
			for (int len = Math.Max(1, folded.Length - 3); len <= folded.Length + 3; len++)
			{
				if (!snap.KeysByLength.TryGetValue(len, out List<string>? list)) continue;
				foreach (string cand in list)
				{
					double score = NameMatcher.Similarity(folded, cand);
					if (score > bestScore)
					{
						bestScore = score;
						bestKey = cand;
					}
				}
			}
			if (bestKey != null)
			{
				return new PriceLookupResult(snap.Entries[bestKey], Exact: bestScore >= 0.92);
			}
		}
		return null;
	}

	public static (string Text, bool HighValue) FormatPrice(IndexedPrice p, int multiplier)
	{
		bool useDiv = p.DivineValue >= 0.85m || (p.DivineValue * multiplier >= 1.0m);
		decimal unit = useDiv ? p.DivineValue : p.SecondaryValue;
		string suffix = useDiv ? "div" : p.SecondaryUnit;
		decimal total = unit * multiplier;
		string totalStr = FormatNumber(total);
		if (multiplier > 1)
		{
			return ($"{totalStr} {suffix} ({FormatNumber(unit)} ×{multiplier})", useDiv || total >= 50m);
		}
		return ($"{totalStr} {suffix}", useDiv || total >= 50m);
	}

	private static string FormatNumber(decimal v)
	{
		if (v >= 100m) return Math.Round(v, 0).ToString("0", CultureInfo.InvariantCulture);
		if (v >= 10m) return Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);
		return Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
	}
}
