using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Wraeclast.Core.Market;

public sealed class NinjaClient : IDisposable
{
	private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5.0);

	private const string Cdn = "https://web.poecdn.com";

	private readonly HttpClient _http;

	private readonly Dictionary<string, (DateTimeOffset At, object Value)> _cache = new Dictionary<string, (DateTimeOffset, object)>();

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	public NinjaClient(HttpClient http)
	{
		_http = http;
	}

	public void Dispose()
	{
		_gate.Dispose();
	}

	public static IReadOnlyList<string> ExchangeCategories(Game game)
	{
		if (game == Game.Poe2)
		{
			return new string[14]
			{
				"Currency", "Fragments", "Runes", "Essences", "SoulCores", "Expedition", "Ritual", "Delirium", "Breach", "Abyss",
				"UncutGems", "LineageSupportGems", "Idols", "Verisium"
			};
		}
		return new string[13]
		{
			"Currency", "Fragment", "Essence", "Oil", "DivinationCard", "Fossil", "DeliriumOrb", "Tattoo", "Omen", "Runegraft",
			"AllflameEmber", "Resonator", "Artifact"
		};
	}

	public Task<IReadOnlyList<string>> LeaguesAsync(Game game, CancellationToken ct)
	{
		return Cached($"{game}|leagues", (Func<Task<IReadOnlyList<string>>>)async delegate
		{
			using JsonDocument jsonDocument = await GetAsync("https://poe.ninja/" + game.Key() + "/api/economy/leagues", ct).ConfigureAwait(continueOnCapturedContext: false);
			return (from l in jsonDocument.RootElement.EnumerateArray()
				select l.GetProperty("id").GetString()).ToArray();
		});
	}

	public Task<MarketSnapshot> ExchangeAsync(Game game, string league, string type, CancellationToken ct)
	{
		return Cached($"{game}|{league}|{type}", async delegate
		{
			string url = $"https://poe.ninja/{game.Key()}/api/economy/exchange/current/overview?league={Uri.EscapeDataString(league)}&type={type}";
			using JsonDocument jsonDocument = await GetAsync(url, ct).ConfigureAwait(continueOnCapturedContext: false);
			return ReadExchange(jsonDocument.RootElement);
		});
	}

	public Task<IReadOnlyList<UniquePrice>> UniquesAsync(Game game, string league, string type, CancellationToken ct)
	{
		return Cached($"{game}|{league}|{type}", (Func<Task<IReadOnlyList<UniquePrice>>>)async delegate
		{
			string url = $"https://poe.ninja/{game.Key()}/api/economy/stash/current/item/overview?league={Uri.EscapeDataString(league)}&type={type}";
			using JsonDocument jsonDocument = await GetAsync(url, ct).ConfigureAwait(continueOnCapturedContext: false);
			JsonElement value;
			JsonElement value2;
			JsonElement value3;
			JsonElement value4;
			return (from l in jsonDocument.RootElement.GetProperty("lines").EnumerateArray()
				select new UniquePrice(l.GetProperty("name").GetString() ?? "", l.TryGetProperty("baseType", out value) ? (value.GetString() ?? "") : "", l.TryGetProperty("variant", out value2) ? value2.GetString() : null, (l.TryGetProperty("links", out value3) && value3.ValueKind == JsonValueKind.Number) ? value3.GetInt32() : 0, Number(l, "chaosValue"), Number(l, "divineValue"), (l.TryGetProperty("listingCount", out value4) && value4.ValueKind == JsonValueKind.Number) ? value4.GetInt32() : 0)).ToArray();
		});
	}

	private static MarketSnapshot ReadExchange(JsonElement root)
	{
		JsonElement property = root.GetProperty("core");
		string text = property.GetProperty("primary").GetString() ?? "chaos";
		List<MarketUnit> list = new List<MarketUnit>();
		if (property.TryGetProperty("items", out var value))
		{
			JsonElement value2;
			JsonElement jsonElement = (property.TryGetProperty("rates", out value2) ? value2 : default(JsonElement));
			foreach (JsonElement item in value.EnumerateArray())
			{
				string text2 = item.GetProperty("id").GetString();
				JsonElement value3;
				decimal num = ((text2 == text) ? 1m : ((jsonElement.ValueKind == JsonValueKind.Object && jsonElement.TryGetProperty(text2, out value3)) ? value3.GetDecimal() : 0m));
				if (num > 0m)
				{
					list.Add(new MarketUnit(text2, item.GetProperty("name").GetString() ?? text2, Image(item), num));
				}
			}
		}
		Dictionary<string, JsonElement> dictionary = root.GetProperty("items").EnumerateArray().ToDictionary((JsonElement i) => i.GetProperty("id").GetString(), (JsonElement i) => i);
		List<MarketLine> list2 = new List<MarketLine>();
		foreach (JsonElement item2 in root.GetProperty("lines").EnumerateArray())
		{
			string text3 = item2.GetProperty("id").GetString();
			if (dictionary.TryGetValue(text3, out var value4))
			{
				JsonElement value5;
				JsonElement value6;
				decimal?[] trend = ((item2.TryGetProperty("sparkline", out value5) && value5.TryGetProperty("data", out value6)) ? (from d in value6.EnumerateArray()
					select (d.ValueKind != JsonValueKind.Number) ? ((decimal?)null) : new decimal?(d.GetDecimal())).ToArray() : Array.Empty<decimal?>());
				JsonElement value7;
				decimal? change = ((value5.ValueKind == JsonValueKind.Object && value5.TryGetProperty("totalChange", out value7) && value7.ValueKind == JsonValueKind.Number) ? new decimal?(value7.GetDecimal()) : ((decimal?)null));
				list2.Add(new MarketLine(text3, value4.GetProperty("name").GetString() ?? text3, Image(value4), value4.TryGetProperty("category", out var value8) ? value8.GetString() : null, Number(item2, "primaryValue"), Number(item2, "volumePrimaryValue"), change, trend));
			}
		}
		return new MarketSnapshot(text, list, DateTimeOffset.UtcNow, list2);
	}

	private static string? Image(JsonElement item)
	{
		JsonElement value;
		string text = (item.TryGetProperty("image", out value) ? value.GetString() : null);
		if (text != null)
		{
			if (!text.StartsWith("http", StringComparison.Ordinal))
			{
				return "https://web.poecdn.com" + text;
			}
			return text;
		}
		return null;
	}

	private static decimal Number(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return 0m;
		}
		return value.GetDecimal();
	}

	private async Task<JsonDocument> GetAsync(string url, CancellationToken ct)
	{
		using HttpResponseMessage response = await _http.GetAsync(url, ct).ConfigureAwait(continueOnCapturedContext: false);
		response.EnsureSuccessStatusCode();
		JsonDocument result;
		await using (Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false))
		{
			result = await JsonDocument.ParseAsync(stream, default(JsonDocumentOptions), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		return result;
	}

	private async Task<T> Cached<T>(string key, Func<Task<T>> load)
	{
		await _gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (_cache.TryGetValue(key, out (DateTimeOffset, object) value) && DateTimeOffset.UtcNow - value.Item1 < CacheFor)
			{
				return (T)value.Item2;
			}
			T val = await load().ConfigureAwait(continueOnCapturedContext: false);
			_cache[key] = (DateTimeOffset.UtcNow, val);
			return val;
		}
		finally
		{
			_gate.Release();
		}
	}
}
