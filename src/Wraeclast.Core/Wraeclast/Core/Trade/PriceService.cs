using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Wraeclast.Core.Trade;

public sealed class PriceService
{
	private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1.0);

	private readonly TradeClient _trade;

	private readonly Dictionary<string, (DateTimeOffset At, PriceResult Result)> _cache = new Dictionary<string, (DateTimeOffset, PriceResult)>();

	private readonly object _gate = new object();

	public PriceService(TradeClient trade)
	{
		_trade = trade;
	}

	public async Task<PriceResult> CheckAsync(PriceFilters filters, CancellationToken ct)
	{
		JsonObject jsonObject = QueryBuilder.Build(filters);
		string key = $"{filters.Game}|{filters.League}|{jsonObject.ToJsonString()}";
		lock (_gate)
		{
			if (_cache.TryGetValue(key, out (DateTimeOffset, PriceResult) value) && DateTimeOffset.UtcNow - value.Item1 < CacheFor)
			{
				return value.Item2;
			}
		}
		SearchResult search = await _trade.SearchAsync(filters.Game, filters.League, jsonObject, ct).ConfigureAwait(continueOnCapturedContext: false);
		IReadOnlyList<Listing> listings = await _trade.FetchAsync(filters.Game, search.Id, search.Hashes, ct).ConfigureAwait(continueOnCapturedContext: false);
		PriceResult priceResult = new PriceResult(search.Total, search.Id, TradeSite.BrowserUrl(filters.Game, filters.League, search.Id, filters.Language), listings);
		lock (_gate)
		{
			if (_cache.Count > 64)
			{
				_cache.Remove(_cache.MinBy<KeyValuePair<string, (DateTimeOffset, PriceResult)>, DateTimeOffset>((KeyValuePair<string, (DateTimeOffset At, PriceResult Result)> kv) => kv.Value.At).Key);
			}
			_cache[key] = (DateTimeOffset.UtcNow, priceResult);
		}
		return priceResult;
	}
}
