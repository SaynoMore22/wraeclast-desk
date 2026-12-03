using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Wraeclast.Core.Items;

namespace Wraeclast.Core.Data;

public sealed class GameData
{
	private readonly Dictionary<string, ItemRecord> _itemsByName = new Dictionary<string, ItemRecord>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, ItemRecord> _uniquesByName = new Dictionary<string, ItemRecord>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, ItemRecord> _basesByName = new Dictionary<string, ItemRecord>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, List<StatMatcherRecord>> _matchers = new Dictionary<string, List<StatMatcherRecord>>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, List<StatMatcherRecord>> _matchersWithFixedNumbers = new Dictionary<string, List<StatMatcherRecord>>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, List<FallbackStatRecord>> _fallback = new Dictionary<string, List<FallbackStatRecord>>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, CurrencyRecord> _currencies = new Dictionary<string, CurrencyRecord>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, CurrencyRecord> _currenciesByName = new Dictionary<string, CurrencyRecord>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, string> _localTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, List<LocalStatRecord>> _localByText = new Dictionary<string, List<LocalStatRecord>>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, AreaRecord> _areasByName = new Dictionary<string, AreaRecord>(StringComparer.OrdinalIgnoreCase);

	public Game Game { get; }

	public IReadOnlyList<StatRecord> Stats { get; }

	public IReadOnlyList<StatGroup> Groups { get; }

	public IReadOnlyDictionary<string, Lexicon> Lexicons { get; }

	internal IReadOnlyList<string> BaseNamesLongestFirst { get; }

	internal GameData(Game game, GameDataFile file)
	{
		Game = game;
		Stats = file.Stats;
		Groups = file.Groups;
		ItemRecord[] items = file.Items;
		foreach (ItemRecord itemRecord in items)
		{
			string[] names = itemRecord.Names;
			foreach (string text in names)
			{
				if (!string.IsNullOrEmpty(text))
				{
					((itemRecord.Kind == "unique") ? _uniquesByName : _itemsByName).TryAdd(text, itemRecord);
					if (itemRecord.IsBase)
					{
						_basesByName.TryAdd(text, itemRecord);
					}
				}
			}
		}
		BaseNamesLongestFirst = _basesByName.Keys.OrderByDescending((string n) => n.Length).ToArray();
		StatMatcherRecord[] matchers = file.Matchers;
		foreach (StatMatcherRecord statMatcherRecord in matchers)
		{
			Add(_matchers, RollText.Clean(statMatcherRecord.Text), statMatcherRecord);
			if (statMatcherRecord.Text.Any(char.IsAsciiDigit))
			{
				Add(_matchersWithFixedNumbers, RollText.Key(statMatcherRecord.Text), statMatcherRecord);
			}
		}
		FallbackStatRecord[] fallbackStats = file.FallbackStats;
		foreach (FallbackStatRecord fallbackStatRecord in fallbackStats)
		{
			Add(_fallback, RollText.Key(fallbackStatRecord.Text), fallbackStatRecord);
		}
		CurrencyRecord[] currencies = file.Currencies;
		foreach (CurrencyRecord currencyRecord in currencies)
		{
			_currencies.TryAdd(currencyRecord.Id, currencyRecord);
			string[] names = currencyRecord.Names;
			foreach (string key in names)
			{
				_currenciesByName.TryAdd(key, currencyRecord);
			}
		}
		AreaRecord[] areas = file.Areas;
		foreach (AreaRecord areaRecord in areas)
		{
			_areasByName.TryAdd(areaRecord.Ref, areaRecord);
			_areasByName.TryAdd(areaRecord.Ru, areaRecord);
		}
		LocalStatRecord[] localStats = file.LocalStats;
		foreach (LocalStatRecord localStatRecord in localStats)
		{
			_localTexts.TryAdd(localStatRecord.Id, localStatRecord.Text);
			Add(_localByText, RollText.Key(localStatRecord.Text), localStatRecord);
		}
		Lexicons = file.Lexicon.ToDictionary<KeyValuePair<string, Dictionary<string, JsonElement>>, string, Lexicon>((KeyValuePair<string, Dictionary<string, JsonElement>> kv) => kv.Key, (KeyValuePair<string, Dictionary<string, JsonElement>> kv) => new Lexicon(kv.Key, kv.Value));
	}

	public ItemRecord? FindItem(string name)
	{
		return _itemsByName.GetValueOrDefault(name);
	}

	public ItemRecord? FindUnique(string name)
	{
		return _uniquesByName.GetValueOrDefault(name);
	}

	public ItemRecord? FindBase(string name)
	{
		return _basesByName.GetValueOrDefault(name);
	}

	public CurrencyRecord? Currency(string tradeId)
	{
		return _currencies.GetValueOrDefault(tradeId);
	}

	public CurrencyRecord? CurrencyByName(string name)
	{
		return _currenciesByName.GetValueOrDefault(name);
	}

	public AreaRecord? Area(string name)
	{
		return _areasByName.GetValueOrDefault(name);
	}

	public bool IsLocal(string tradeId)
	{
		return _localTexts.ContainsKey(tradeId);
	}

	public string? LocalText(string tradeId)
	{
		return _localTexts.GetValueOrDefault(tradeId);
	}

	public IReadOnlyList<StatMatcherRecord> Matchers(string text)
	{
		if (!_matchers.TryGetValue(RollText.Clean(text), out List<StatMatcherRecord> value))
		{
			return Array.Empty<StatMatcherRecord>();
		}
		return value;
	}

	public IReadOnlyList<StatMatcherRecord> MatchersWithFixedNumbers(string template)
	{
		if (!_matchersWithFixedNumbers.TryGetValue(RollText.Key(template), out List<StatMatcherRecord> value))
		{
			return Array.Empty<StatMatcherRecord>();
		}
		return value;
	}

	public IReadOnlyList<LocalStatRecord> LocalStats(string text)
	{
		if (!_localByText.TryGetValue(RollText.Key(text), out List<LocalStatRecord> value))
		{
			return Array.Empty<LocalStatRecord>();
		}
		return value;
	}

	public IReadOnlyList<FallbackStatRecord> Fallback(string text)
	{
		if (!_fallback.TryGetValue(RollText.Key(text), out List<FallbackStatRecord> value))
		{
			return Array.Empty<FallbackStatRecord>();
		}
		return value;
	}

	private static void Add<T>(Dictionary<string, List<T>> index, string key, T value)
	{
		if (!index.TryGetValue(key, out List<T> value2))
		{
			value2 = (index[key] = new List<T>(1));
		}
		value2.Add(value);
	}
}
