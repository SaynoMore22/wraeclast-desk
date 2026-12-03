using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Wraeclast.Core.Net;

namespace Wraeclast.Core.Trade;

public sealed class TradeClient
{
	private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(12.0);

	private static readonly TimeSpan LeaguesFor = TimeSpan.FromHours(1.0);

	private readonly HttpClient _http;

	private readonly RateLimiter _limiter;

	private readonly Dictionary<Game, (DateTimeOffset At, IReadOnlyList<League> List)> _leagues = new Dictionary<Game, (DateTimeOffset, IReadOnlyList<League>)>();

	public TradeClient(HttpClient http, RateLimiter limiter)
	{
		_http = http;
		_limiter = limiter;
	}

	public async Task<IReadOnlyList<League>> LeaguesAsync(Game game, CancellationToken ct)
	{
		lock (_leagues)
		{
			if (_leagues.TryGetValue(game, out (DateTimeOffset, IReadOnlyList<League>) value) && DateTimeOffset.UtcNow - value.Item1 < LeaguesFor)
			{
				return value.Item2;
			}
		}
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, TradeSite.LeaguesUrl(game));
		using JsonDocument jsonDocument = await SendAsync("leagues", request, ct).ConfigureAwait(continueOnCapturedContext: false);
		string realm = ((game == Game.Poe2) ? "poe2" : "pc");
		JsonElement value2;
		IReadOnlyList<League> readOnlyList = (from l in jsonDocument.RootElement.GetProperty("result").EnumerateArray()
			where l.TryGetProperty("realm", out value2) && value2.GetString() == realm
			select new League(l.GetProperty("id").GetString(), l.TryGetProperty("text", out value2) ? (value2.GetString() ?? "") : "")).ToArray();
		lock (_leagues)
		{
			_leagues[game] = (DateTimeOffset.UtcNow, readOnlyList);
		}
		return readOnlyList;
	}

	public async Task<SearchResult> SearchAsync(Game game, string league, JsonObject body, CancellationToken ct)
	{
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, TradeSite.SearchUrl(game, league))
		{
			Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
		};
		using JsonDocument jsonDocument = await SendAsync("search", request, ct).ConfigureAwait(continueOnCapturedContext: false);
		JsonElement rootElement = jsonDocument.RootElement;
		JsonElement value;
		string[] array = (rootElement.TryGetProperty("result", out value) ? (from x in value.EnumerateArray()
			select x.GetString()).ToArray() : Array.Empty<string>());
		JsonElement value2;
		return new SearchResult(rootElement.GetProperty("id").GetString(), rootElement.TryGetProperty("total", out value2) ? value2.GetInt32() : array.Length, array);
	}

	public async Task<IReadOnlyList<Listing>> FetchAsync(Game game, string searchId, IReadOnlyList<string> hashes, CancellationToken ct)
	{
		if (hashes.Count == 0)
		{
			return Array.Empty<Listing>();
		}
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, TradeSite.FetchUrl(game, searchId, hashes.Take(10)));
		using JsonDocument jsonDocument = await SendAsync("fetch", request, ct).ConfigureAwait(continueOnCapturedContext: false);
		return Listing.ReadAll(jsonDocument.RootElement);
	}

	private async Task<JsonDocument> SendAsync(string key, HttpRequestMessage request, CancellationToken ct)
	{
		TimeSpan timeSpan = _limiter.WaitTime(key);
		if (timeSpan > MaxWait)
		{
			throw new RateLimitedException(timeSpan);
		}
		if (timeSpan > TimeSpan.Zero)
		{
			await Task.Delay(timeSpan, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		_limiter.Record(key);
		using HttpResponseMessage response = await _http.SendAsync(request, ct).ConfigureAwait(continueOnCapturedContext: false);
		_limiter.Update(key, response.Headers, (int)response.StatusCode);
		string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		if (response.StatusCode == HttpStatusCode.TooManyRequests)
		{
			TimeSpan wait = _limiter.WaitTime(key);
			TimeSpan retry = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60.0);
			throw new RateLimitedException((wait > retry) ? wait : retry);
		}
		if (!response.IsSuccessStatusCode)
		{
			throw new TradeException(ErrorMessage(text, response.StatusCode), response.StatusCode);
		}
		return JsonDocument.Parse(text);
	}

	private static string ErrorMessage(string body, HttpStatusCode status)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(body);
			if (jsonDocument.RootElement.TryGetProperty("error", out var value) && value.TryGetProperty("message", out var value2))
			{
				return value2.GetString() ?? status.ToString();
			}
		}
		catch (JsonException)
		{
		}
		if (status != HttpStatusCode.Forbidden)
		{
			return $"Trade site answered {status}";
		}
		return "Trade site refused the request (403)";
	}
}
