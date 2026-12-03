using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Wraeclast.App.Native;
using Wraeclast.App.Platform;
using Wraeclast.App.Web;
using Wraeclast.App.Windows;
using Wraeclast.Core;
using Wraeclast.Core.Config;
using Wraeclast.Core.Data;
using Wraeclast.Core.Items;
using Wraeclast.Core.Net;
using Wraeclast.Core.Stats;
using Wraeclast.Core.Trade;

namespace Wraeclast.App.Services;

internal sealed class PriceCheck : IDisposable
{
	private readonly SettingsStore _settings;

	private readonly TradeClient _trade;

	private readonly PriceService _prices;

	private readonly Func<PriceWindow> _window;

	private CancellationTokenSource? _search;

	private bool _busy;

	public PriceCheck(SettingsStore settings, TradeClient trade, Rpc rpc, Func<PriceWindow> window)
	{
		_settings = settings;
		_trade = trade;
		_prices = new PriceService(trade);
		_window = window;
		rpc.On("price.search", async (PriceFilters f) => await SearchAsync(f).ConfigureAwait(continueOnCapturedContext: true));
		rpc.On("price.prefs", delegate(PricePrefs p)
		{
			_settings.Update(delegate(Settings s)
			{
				s.For(p.Game).League = (string.IsNullOrWhiteSpace(p.League) ? null : p.League);
				bool flag;
				switch (p.Status)
				{
				case "securable":
				case "available":
				case "online":
				case "any":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					s.TradeStatus = p.Status;
				}
			});
			return Task.FromResult<object>(null);
		});
		rpc.On("price.close", delegate(JsonElement _, Bridge caller)
		{
			(caller.Owner as PriceWindow)?.Dismiss(returnFocus: true);
			return Task.FromResult<object>(null);
		});
	}

	public async Task RunAsync(GameWindow game)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			PriceWindow window = _window();
			if (window.Visible)
			{
				if (_search != null)
				{
					await _search.CancelAsync().ConfigureAwait(continueOnCapturedContext: true);
				}
				window.Dismiss(returnFocus: true);
				if (Win32.IsWindow(game.Handle))
				{
					Win32.SetForegroundWindow(game.Handle);
					long deadline = Environment.TickCount64 + 200;
					while (Win32.GetForegroundWindow() != game.Handle && Environment.TickCount64 < deadline)
					{
						await Task.Delay(10).ConfigureAwait(continueOnCapturedContext: true);
					}
					await Task.Delay(25).ConfigureAwait(continueOnCapturedContext: true);
				}
			}
			string? text = await ItemCopier.CopyAsync().ConfigureAwait(continueOnCapturedContext: true);
			PriceView view = await BuildAsync(game.Game, text).ConfigureAwait(continueOnCapturedContext: true);
			await window.ShowAsync(view, game).ConfigureAwait(continueOnCapturedContext: true);
		}
		finally
		{
			_busy = false;
		}
	}

	public async Task<PriceView> BuildAsync(Game game, string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return Fail(game, "Could not copy item. Hover an item in-game and press the hotkey again.");
		}
		GameData data = await GameDataStore.GetAsync(game).ConfigureAwait(continueOnCapturedContext: true);
		ParsedItem item = new ItemParser(data).Parse(text);
		if ((object)item == null)
		{
			return Fail(game, "Clipboard does not contain a Path of Exile item.");
		}
		IReadOnlyList<MatchedStat> stats = new StatMatcher(data).Match(item);
		IReadOnlyList<string> readOnlyList = await LeaguesAsync(game).ConfigureAwait(continueOnCapturedContext: true);
		Settings current = _settings.Current;
		string text2 = current.For(game).League ?? ClientConfig.ReadLeague(game) ?? ((readOnlyList.Count > 0) ? readOnlyList[0] : null) ?? "Standard";
		PriceFilters filters = new FilterFactory(data).Create(item, stats, text2, current.TradeStatus, current.DefaultPercent);
		if (!readOnlyList.Contains(text2))
		{
			readOnlyList = readOnlyList.Prepend(text2).ToArray();
		}
		string[] unmatched = (from st in stats
			where !st.Searchable
			select st.Text).ToArray();
		return new PriceView(game, null, ItemCard.From(item), filters, readOnlyList, current.For(game).League == null, unmatched);
	}

	public void Dispose()
	{
		_search?.Dispose();
	}

	private PriceView Fail(Game game, string message)
	{
		return new PriceView(game, message, null, null, Array.Empty<string>(), _settings.Current.For(game).League == null, Array.Empty<string>());
	}

	private async Task<IReadOnlyList<string>> LeaguesAsync(Game game)
	{
		try
		{
			return (await _trade.LeaguesAsync(game, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: true)).Select((League l) => l.Id).ToArray();
		}
		catch (HttpRequestException)
		{
			return Array.Empty<string>();
		}
		catch (TradeException)
		{
			return Array.Empty<string>();
		}
		catch (RateLimitedException)
		{
			return Array.Empty<string>();
		}
		catch (TaskCanceledException)
		{
			return Array.Empty<string>();
		}
	}

	private async Task<PriceAnswer> SearchAsync(PriceFilters filters)
	{
		if (_search != null)
		{
			await _search.CancelAsync().ConfigureAwait(continueOnCapturedContext: true);
		}
		_search?.Dispose();
		CancellationTokenSource cts = (_search = new CancellationTokenSource());
		GameData data = await GameDataStore.GetAsync(filters.Game).ConfigureAwait(continueOnCapturedContext: true);
		PriceResult priceResult = await _prices.CheckAsync(filters, cts.Token).ConfigureAwait(continueOnCapturedContext: true);
		bool ru = filters.Language == "ru";
		return new PriceAnswer(priceResult.Total, priceResult.BrowserUrl, priceResult.Listings.Select(delegate(Listing l)
		{
			CurrencyRecord currencyRecord = ((l.Currency == null) ? null : data.Currency(l.Currency));
			string currencyName = (((object)currencyRecord == null) ? l.Currency : ((ru && currencyRecord.Names.Length > 1) ? currencyRecord.Names[1] : currencyRecord.Names[0]));
			return new ListingView(l.Amount, l.Currency, currencyName, currencyRecord?.Icon, l.Seller, l.Online, l.Indexed, l.ItemLevel, l.Corrupted);
		}).ToArray());
	}
}
