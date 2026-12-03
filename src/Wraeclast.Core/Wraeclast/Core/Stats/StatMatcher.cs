using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using Wraeclast.Core.Data;
using Wraeclast.Core.Items;

namespace Wraeclast.Core.Stats;

public sealed class StatMatcher
{
	private const int MaxLinesPerStat = 3;

	private static readonly SearchValues<char> NumberStart = SearchValues.Create("0123456789#");

	private readonly GameData _data;

	public StatMatcher(GameData data)
	{
		_data = data;
	}

	public IReadOnlyList<MatchedStat> Match(ParsedItem item)
	{
		List<MatchedStat> list = new List<MatchedStat>();
		IReadOnlyList<ItemModifier> modifiers = item.Modifiers;
		for (int i = 0; i < modifiers.Count; i++)
		{
			ItemModifier itemModifier = modifiers[i];
			if (!itemModifier.Advanced)
			{
				i += MatchPlain(item, modifiers, i, list) - 1;
				continue;
			}
			IReadOnlyList<ModLine> lines = itemModifier.Lines;
			int num;
			for (int j = 0; j < lines.Count; j += num)
			{
				MatchedStat matchedStat = null;
				num = 1;
				int num2 = Math.Min(3, lines.Count - j);
				while (num2 >= 1 && (object)matchedStat == null)
				{
					matchedStat = TryMatch(item, itemModifier, lines.Skip(j).Take(num2).ToArray());
					if ((object)matchedStat != null)
					{
						num = num2;
					}
					num2--;
				}
				list.Add(matchedStat ?? Unmatched(itemModifier, lines[j]));
			}
		}
		return list;
	}

	private int MatchPlain(ParsedItem item, IReadOnlyList<ItemModifier> modifiers, int at, List<MatchedStat> result)
	{
		ItemModifier itemModifier = modifiers[at];
		List<ModLine> list = new List<ModLine>();
		List<int> list2 = new List<int>();
		for (int i = at; i < modifiers.Count && !modifiers[i].Advanced && modifiers[i].Kind == itemModifier.Kind && list.Count + modifiers[i].Lines.Count <= 3; i++)
		{
			list.AddRange(modifiers[i].Lines);
			list2.AddRange(Enumerable.Repeat(i, modifiers[i].Lines.Count));
		}
		for (int num = list.Count; num >= 1; num--)
		{
			if (num >= list.Count || list2[num] != list2[num - 1])
			{
				MatchedStat matchedStat = TryMatch(item, itemModifier, list.Take(num).ToArray());
				if ((object)matchedStat != null)
				{
					result.Add(matchedStat);
					return list2[num - 1] - at + 1;
				}
			}
		}
		return 1;
	}

	private MatchedStat? TryMatch(ParsedItem item, ItemModifier modifier, IReadOnlyList<ModLine> slice)
	{
		string text = string.Join('\n', slice.Select((ModLine l) => l.Text));
		string text2 = string.Join('\n', slice.Select((ModLine l) => l.Template));
		if (slice.Count == 1)
		{
			MatchedStat matchedStat = VeiledStat(item, modifier, text) ?? OptionStat(modifier, text);
			if ((object)matchedStat != null)
			{
				return matchedStat;
			}
		}
		IReadOnlyList<StatMatcherRecord> readOnlyList = _data.Matchers(text);
		if (readOnlyList.Count == 0)
		{
			readOnlyList = _data.Matchers(text2);
		}
		Roll[] rolls = slice.SelectMany((ModLine l) => l.Rolls).ToArray();
		if (readOnlyList.Count == 0)
		{
			readOnlyList = (from c in _data.MatchersWithFixedNumbers(text2)
				where FixedNumbersAgree(c.Text, rolls)
				select c).ToArray();
			if (readOnlyList.Count > 0)
			{
				rolls = RolledOnly(readOnlyList[0].Text, rolls);
			}
		}
		if (readOnlyList.Count > 0)
		{
			MatchedStat matchedStat2 = Resolve(item, modifier, text, text2, rolls, readOnlyList);
			if (matchedStat2.TradeId != null || slice.Count != 1)
			{
				return matchedStat2;
			}
			return SkillWithoutLevel(item, modifier, text) ?? matchedStat2;
		}
		if (slice.Count != 1)
		{
			return null;
		}
		return FromFallback(item, modifier, text, text2, rolls);
	}

	private MatchedStat? SkillWithoutLevel(ParsedItem item, ItemModifier modifier, string text)
	{
		string text2 = item.Lexicon.Text("GRANTS_SKILL");
		if (item.Lexicon.Language != "en" || text2.Length == 0 || !text.StartsWith(text2, StringComparison.Ordinal))
		{
			return null;
		}
		GameData data = _data;
		int length = text2.Length;
		IReadOnlyList<StatMatcherRecord> readOnlyList = data.Matchers(text2 + "Level # " + text.Substring(length, text.Length - length));
		if (readOnlyList.Count != 0)
		{
			MatchedStat matchedStat = Resolve(item, modifier, text, text, Array.Empty<Roll>(), readOnlyList);
			if ((object)matchedStat == null || matchedStat.TradeId == null)
			{
				return null;
			}
			return matchedStat;
		}
		return null;
	}

	private MatchedStat Resolve(ParsedItem item, ItemModifier modifier, string text, string template, Roll[] rolls, IReadOnlyList<StatMatcherRecord> candidates)
	{
		string type = TradeTypes.Of(modifier.Kind);
		StatMatcherRecord[] array = Order(item, candidates, Signed(text)).ToArray();
		bool[] array2 = new bool[2] { true, false };
		foreach (bool flag in array2)
		{
			StatMatcherRecord[] array3 = array;
			foreach (StatMatcherRecord statMatcherRecord in array3)
			{
				StatRecord statRecord = _data.Stats[statMatcherRecord.Stat];
				var (text2, flag2) = TradeTypes.PickId(statRecord.Ids, type, item.CategoryClass, _data);
				if (text2 != null && !(flag && flag2))
				{
					(decimal? Value, decimal? Min, decimal? Max) tuple2 = Values(RolledOnly(statRecord.Ref, rolls), statMatcherRecord);
					decimal? item2 = tuple2.Value;
					decimal? item3 = tuple2.Min;
					decimal? item4 = tuple2.Max;
					(string Id, int? Option) tuple3 = TradeTypes.SplitOption(text2);
					string item5 = tuple3.Id;
					int? item6 = tuple3.Option;
					item5 = LocalVariant(item, type, template, item5);
					return new MatchedStat(modifier, text, statRecord, item5, item6, item2, item3, item4, statRecord.Better, statRecord.Inverted, flag2, Alternatives(item, statMatcherRecord.Stat, type, item5));
				}
			}
		}
		StatRecord statRecord2 = _data.Stats[candidates[0].Stat];
		var (value, rollMin, rollMax) = Values(RolledOnly(statRecord2.Ref, rolls), candidates[0]);
		return new MatchedStat(modifier, text, statRecord2, null, null, value, rollMin, rollMax, statRecord2.Better, statRecord2.Inverted, Approximate: false);
	}

	private IEnumerable<StatMatcherRecord> Order(ParsedItem item, IReadOnlyList<StatMatcherRecord> candidates, bool signed)
	{
		HashSet<int> preferred = new HashSet<int>();
		foreach (StatMatcherRecord candidate in candidates)
		{
			int? num = _data.Stats[candidate.Stat].Group;
			if (!num.HasValue)
			{
				continue;
			}
			int valueOrDefault = num.GetValueOrDefault();
			StatGroup statGroup = _data.Groups[valueOrDefault];
			if (!(statGroup.Strategy != "select") && statGroup.Test != null)
			{
				int? num2 = SelectMember(statGroup, item);
				if (num2.HasValue)
				{
					preferred.Add(num2.Value);
				}
			}
		}
		return from c in candidates
			orderby (!preferred.Contains(c.Stat)) ? ((preferred.Count <= 0 || !IsInSelectGroup(c)) ? 1 : 2) : 0, (Signed(_data.Stats[c.Stat].Ref) != signed) ? 1 : 0
			select c;
	}

	private static bool Signed(string text)
	{
		int num = text.AsSpan().IndexOfAny(NumberStart);
		bool flag = num > 0;
		if (flag)
		{
			char c = text[num - 1];
			bool flag2 = ((c == '+' || c == '-') ? true : false);
			flag = flag2;
		}
		return flag;
	}

	private string LocalVariant(ParsedItem item, string type, string template, string tradeId)
	{
		string categoryClass = item.CategoryClass;
		bool flag = ((categoryClass == "WEAPON" || categoryClass == "ARMOUR") ? true : false);
		if (!flag || _data.IsLocal(tradeId))
		{
			return tradeId;
		}
		return _data.LocalStats(template).FirstOrDefault((LocalStatRecord l) => l.Id.StartsWith(type + ".", StringComparison.Ordinal) && LocalRule.Fits(item.CategoryClass, l.Text))?.Id ?? tradeId;
	}

	private bool IsInSelectGroup(StatMatcherRecord c)
	{
		int? num = _data.Stats[c.Stat].Group;
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			return _data.Groups[valueOrDefault].Strategy == "select";
		}
		return false;
	}

	private static int? SelectMember(StatGroup group, ParsedItem item)
	{
		int? result = null;
		for (int i = 0; i < group.Test.Length && i < group.Members.Length; i++)
		{
			string text = group.Test[i];
			if (text == null)
			{
				int valueOrDefault = result.GetValueOrDefault();
				if (!result.HasValue)
				{
					valueOrDefault = group.Members[i];
					result = valueOrDefault;
				}
			}
			else if (text == item.CategoryClass || text == item.Category)
			{
				return group.Members[i];
			}
		}
		return result;
	}

	private MatchedStat? FromFallback(ParsedItem item, ItemModifier modifier, string text, string template, Roll[] rolls)
	{
		string type = TradeTypes.Of(modifier.Kind);
		FallbackStatRecord[] source = (from f in _data.Fallback(template)
			where f.Id.StartsWith(type + ".", StringComparison.Ordinal) && FixedNumbersAgree(f.Text, rolls)
			select f).ToArray();
		FallbackStatRecord fallbackStatRecord = source.FirstOrDefault((FallbackStatRecord o) => o.Local && LocalRule.Fits(item.CategoryClass, o.Text)) ?? source.FirstOrDefault((FallbackStatRecord o) => !o.Local);
		if ((object)fallbackStatRecord == null)
		{
			return null;
		}
		var (value, rollMin, rollMax) = Values(RolledOnly(fallbackStatRecord.Text, rolls), null);
		return new MatchedStat(modifier, text, null, fallbackStatRecord.Id, null, value, rollMin, rollMax, 1, Inverted: false, Approximate: true);
	}

	private List<string>? Alternatives(ParsedItem item, int statIndex, string type, string chosen)
	{
		int? num = _data.Stats[statIndex].Group;
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if (!(_data.Groups[valueOrDefault].Strategy != "trivial-merge"))
			{
				List<string> list = new List<string>();
				foreach (int item2 in _data.Groups[valueOrDefault].Members.Where((int m) => m != statIndex))
				{
					var (text, flag) = TradeTypes.PickId(_data.Stats[item2].Ids, type, item.CategoryClass, _data);
					if (!(text == null || flag) && !text.Contains('|', StringComparison.Ordinal) && !(text == chosen) && !list.Contains(text))
					{
						list.Add(text);
					}
				}
				if (list.Count <= 0)
				{
					return null;
				}
				return list;
			}
		}
		return null;
	}

	private static MatchedStat? VeiledStat(ParsedItem item, ItemModifier modifier, string text)
	{
		if (item.Game != Game.Poe1)
		{
			return null;
		}
		string text2 = ((text == item.Lexicon.Text("VEILED_PREFIX")) ? "veiled.mod_65000" : ((text == item.Lexicon.Text("VEILED_SUFFIX")) ? "veiled.mod_63099" : null));
		if (text2 != null)
		{
			return new MatchedStat(modifier, text, null, text2, null, null, null, null, 1, Inverted: false, Approximate: false);
		}
		return null;
	}

	private MatchedStat? OptionStat(ItemModifier modifier, string text)
	{
		string type = TradeTypes.Of(modifier.Kind);
		FallbackStatRecord fallbackStatRecord = _data.Fallback(text).FirstOrDefault((FallbackStatRecord f) => f.Id.Contains('|', StringComparison.Ordinal) && f.Id.StartsWith(type + ".", StringComparison.Ordinal) && string.Equals(f.Text, text, StringComparison.OrdinalIgnoreCase));
		if ((object)fallbackStatRecord == null)
		{
			return null;
		}
		var (tradeId, option) = TradeTypes.SplitOption(fallbackStatRecord.Id);
		return new MatchedStat(modifier, text, null, tradeId, option, null, null, null, 1, Inverted: false, Approximate: false);
	}

	private static bool FixedNumbersAgree(string statText, Roll[] rolls)
	{
		IReadOnlyList<string> readOnlyList = RollText.Slots(statText);
		if (readOnlyList.Count != rolls.Length)
		{
			return true;
		}
		for (int i = 0; i < readOnlyList.Count; i++)
		{
			if (!readOnlyList[i].EndsWith('#') && Math.Abs(RollText.Number(readOnlyList[i])) != Math.Abs(rolls[i].Value))
			{
				return false;
			}
		}
		return true;
	}

	private static Roll[] RolledOnly(string statText, Roll[] rolls)
	{
		IReadOnlyList<string> slots = RollText.Slots(statText);
		if (slots.Count == 0)
		{
			return Array.Empty<Roll>();
		}
		if (slots.Count == rolls.Length)
		{
			return rolls.Where((Roll _, int i) => slots[i].EndsWith('#')).ToArray();
		}
		return rolls;
	}

	private static MatchedStat Unmatched(ItemModifier modifier, ModLine line)
	{
		return new MatchedStat(modifier, line.Text, null, null, null, (line.Rolls.Count > 0) ? new decimal?(line.Rolls.Average((Roll r) => r.Value)) : ((decimal?)null), null, null, 0, Inverted: false, Approximate: false);
	}

	internal static (decimal? Value, decimal? Min, decimal? Max) Values(Roll[] rolls, StatMatcherRecord? matcher)
	{
		decimal? num = null;
		decimal? num2 = null;
		decimal? num3 = matcher?.Value;
		decimal? num4;
		if (num3.HasValue)
		{
			decimal valueOrDefault = num3.GetValueOrDefault();
			num4 = valueOrDefault;
		}
		else if (rolls.Length == 0)
		{
			num4 = null;
		}
		else
		{
			num4 = rolls.Average((Roll r) => r.Value);
			if (rolls.All((Roll r) => r.Min.HasValue && r.Max.HasValue))
			{
				num = rolls.Average((Roll r) => Math.Min(r.Min.Value, r.Max.Value));
				num2 = rolls.Average((Roll r) => Math.Max(r.Min.Value, r.Max.Value));
			}
		}
		if ((object)matcher != null && matcher.Negate)
		{
			num4 = -num4;
			decimal? num5 = -num2;
			num2 = -num;
			num = num5;
		}
		return (Value: num4, Min: num, Max: num2);
	}
}
