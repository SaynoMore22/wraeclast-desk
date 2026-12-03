using System;
using System.Collections.Generic;

namespace Wraeclast.Core.Trade;

public static class TradeSite
{
	private const string Api = "https://www.pathofexile.com";

	public static string SearchUrl(Game game, string league)
	{
		if (game != Game.Poe2)
		{
			return "https://www.pathofexile.com/api/trade/search/" + Uri.EscapeDataString(league);
		}
		return "https://www.pathofexile.com/api/trade2/search/poe2/" + Uri.EscapeDataString(league);
	}

	public static string LeaguesUrl(Game game)
	{
		if (game != Game.Poe2)
		{
			return "https://www.pathofexile.com/api/trade/data/leagues";
		}
		return "https://www.pathofexile.com/api/trade2/data/leagues";
	}

	public static string FetchUrl(Game game, string searchId, IEnumerable<string> hashes)
	{
		if (game == Game.Poe2)
		{
			return $"{"https://www.pathofexile.com"}/api/trade2/fetch/{string.Join(',', hashes)}?query={searchId}&realm=poe2";
		}
		return $"{"https://www.pathofexile.com"}/api/trade/fetch/{string.Join(',', hashes)}?query={searchId}";
	}

	public static string BrowserUrl(Game game, string league, string searchId, string language)
	{
		string value = ((language == "ru") ? "https://ru.pathofexile.com" : "https://www.pathofexile.com");
		if (game == Game.Poe2)
		{
			return $"{value}/trade2/search/poe2/{Uri.EscapeDataString(league)}/{searchId}";
		}
		return $"{value}/trade/search/{Uri.EscapeDataString(league)}/{searchId}";
	}
}
