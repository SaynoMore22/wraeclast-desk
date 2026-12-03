using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Wraeclast.Core.Data;

namespace Wraeclast.Core.Items;

public sealed class ItemParser
{
	private const string Separator = "--------";

	private readonly GameData _data;

	public ItemParser(GameData data)
	{
		_data = data;
	}

	public ParsedItem? Parse(string? text)
	{
		if (string.IsNullOrWhiteSpace(text) || text.Length > 64000)
		{
			return null;
		}
		List<List<string>> list = Split(text);
		if (list.Count < 2)
		{
			return null;
		}
		List<string> list2 = list[0];
		Lexicon lex = DetectLexicon(list2);
		if (lex == null)
		{
			return null;
		}
		string text2 = list2.Select((string l) => lex.After(l, "ITEM_CLASS")).FirstOrDefault((string v) => v != null) ?? "";
		string text3 = list2.Select((string l) => lex.After(l, "RARITY")).FirstOrDefault((string v) => v != null);
		if (text3 == null)
		{
			return null;
		}
		Rarity rarity = RarityOf(lex, text3.Trim());
		string[] array = list2.Where((string l) => lex.After(l, "ITEM_CLASS") == null && lex.After(l, "RARITY") == null).ToArray();
		int num = array.Length;
		if ((num > 2 || num == 0) ? true : false)
		{
			return null;
		}
		PropertyReader props = new PropertyReader(lex);
		ModifierReader modifierReader = new ModifierReader(lex);
		List<ItemModifier> list3 = new List<ItemModifier>();
		bool isGem = rarity == Rarity.Gem;
		bool flag = (uint)(rarity - 1) <= 3u;
		bool flag2 = flag;
		int i;
		for (i = 1; i < list.Count; i++)
		{
			List<string> list4 = list[i];
			if (IsRequirements(lex, list4))
			{
				continue;
			}
			if (ModifierReader.IsAdvanced(list4))
			{
				list3.AddRange(modifierReader.ReadAdvanced(list4));
				continue;
			}
			string[] array2 = list4.Where((string line) => !props.Read(line, i == 1, isGem)).ToArray();
			if (array2.Length != 0 && array2.Length == list4.Count && flag2 && i > 1)
			{
				list3.AddRange(modifierReader.ReadPlain(array2, rarity == Rarity.Unique));
			}
		}
		var (name, baseType, itemRecord, uniqueRecord, foulborn) = ResolveNames(lex, rarity, array, props.Unidentified);
		return new ParsedItem
		{
			Game = _data.Game,
			Lexicon = lex,
			ItemClass = text2.Trim(),
			Rarity = rarity,
			Name = name,
			BaseType = baseType,
			Base = itemRecord,
			UniqueRecord = uniqueRecord,
			Identified = !props.Unidentified,
			Corrupted = props.Corrupted,
			Mirrored = props.Mirrored,
			Foulborn = foulborn,
			ItemLevel = props.ItemLevel,
			Quality = props.Quality,
			GemLevel = props.GemLevel,
			StackSize = props.StackSize,
			Sockets = props.Sockets,
			Links = props.Links,
			Weapon = props.Weapon,
			Armour = props.Armour,
			Modifiers = list3,
			Raw = text.Trim()
		};
	}

	private (string Name, string Base, ItemRecord? BaseRecord, ItemRecord? Unique, bool Foulborn) ResolveNames(Lexicon lex, Rarity rarity, string[] names, bool unidentified)
	{
		string first = names[0];
		string text = names[^1];
		switch (rarity)
		{
		case Rarity.Unique:
		{
			Match match = lex.Pattern("FOULBORN_NAME")?.Match(first);
			string name = ((match != null && match.Success) ? match.Groups[1].Value : first);
			ItemRecord item = ((names.Length == 2) ? _data.FindUnique(name) : null);
			return (Name: first, Base: text, BaseRecord: FindBase(lex, text), Unique: item, Foulborn: match?.Success ?? false);
		}
		case Rarity.Rare:
			return (Name: first, Base: text, BaseRecord: FindBase(lex, text), Unique: null, Foulborn: false);
		case Rarity.Magic:
		{
			string text2 = _data.BaseNamesLongestFirst.FirstOrDefault((string b) => first.Contains(b, StringComparison.Ordinal));
			return (Name: first, Base: text2 ?? first, BaseRecord: (text2 == null) ? null : _data.FindBase(text2), Unique: null, Foulborn: false);
		}
		case Rarity.Normal:
			return (Name: first, Base: first, BaseRecord: FindBase(lex, first), Unique: null, Foulborn: false);
		default:
			return (Name: first, Base: text, BaseRecord: _data.FindItem(text) ?? _data.FindItem(first), Unique: null, Foulborn: false);
		}
	}

	private ItemRecord? FindBase(Lexicon lex, string name)
	{
		ItemRecord itemRecord = _data.FindBase(name) ?? _data.FindItem(name);
		if ((object)itemRecord != null)
		{
			return itemRecord;
		}
		string[] array = new string[6] { "ITEM_SUPERIOR", "ITEM_SYNTHESISED", "VESTIGIAL_NAME", "QUALITY_ANOMALOUS", "QUALITY_DIVERGENT", "QUALITY_PHANTASMAL" };
		foreach (string key in array)
		{
			Match match = lex.Pattern(key)?.Match(name);
			if (match != null && match.Success)
			{
				return _data.FindBase(match.Groups[1].Value) ?? _data.FindItem(match.Groups[1].Value);
			}
		}
		return null;
	}

	private Lexicon? DetectLexicon(IReadOnlyList<string> header)
	{
		foreach (Lexicon lex in _data.Lexicons.Values)
		{
			if (header.Any((string l) => lex.After(l, "RARITY") != null))
			{
				return lex;
			}
		}
		return null;
	}

	private static Rarity RarityOf(Lexicon lex, string value)
	{
		if (value == lex.Text("RARITY_NORMAL"))
		{
			return Rarity.Normal;
		}
		if (value == lex.Text("RARITY_MAGIC"))
		{
			return Rarity.Magic;
		}
		if (value == lex.Text("RARITY_RARE"))
		{
			return Rarity.Rare;
		}
		if (value == lex.Text("RARITY_UNIQUE"))
		{
			return Rarity.Unique;
		}
		if (value == lex.Text("RARITY_GEM"))
		{
			return Rarity.Gem;
		}
		if (value == lex.Text("RARITY_CURRENCY"))
		{
			return Rarity.Currency;
		}
		if (value == lex.Text("RARITY_DIVCARD"))
		{
			return Rarity.DivinationCard;
		}
		if (value == lex.Text("RARITY_QUEST"))
		{
			return Rarity.Quest;
		}
		return Rarity.Unknown;
	}

	private static bool IsRequirements(Lexicon lex, IReadOnlyList<string> section)
	{
		string text = section[0];
		string text2 = lex.Text("REQUIREMENTS");
		if (!text.StartsWith("Requirements", StringComparison.Ordinal) && !text.StartsWith("Требования", StringComparison.Ordinal) && (text2.Length <= 0 || !text.StartsWith(text2, StringComparison.Ordinal)))
		{
			return lex.After(text, "REQUIRES") != null;
		}
		return true;
	}

	private static List<List<string>> Split(string text)
	{
		List<List<string>> list = new List<List<string>>
		{
			new List<string>()
		};
		string[] array = text.Replace("\r", "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = RollText.Clean(array[i]).Trim();
			if (text2 == "--------")
			{
				list.Add(new List<string>());
			}
			else if (text2.Length > 0 && !text2.StartsWith("Note:", StringComparison.Ordinal))
			{
				list[list.Count - 1].Add(text2);
			}
		}
		list.RemoveAll((List<string> s) => s.Count == 0);
		return list;
	}
}
