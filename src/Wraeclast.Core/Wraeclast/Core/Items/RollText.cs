using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wraeclast.Core.Items;

internal static partial class RollText
{
	[GeneratedRegex("(?<v>[+-]?\\d+(?:[.,]\\d+)?)(?:\\((?<min>[+-]?\\d+(?:[.,]\\d+)?)-(?<max>[+-]?\\d+(?:[.,]\\d+)?)\\))?", RegexOptions.CultureInvariant)]
	private static partial Regex NumberWithRange();

	[GeneratedRegex("[+-]?\\d+(?:[.,]\\d+)?", RegexOptions.CultureInvariant)]
	private static partial Regex PlainNumber();

	[GeneratedRegex("[+-]?(?:#|\\d+(?:[.,]\\d+)?)", RegexOptions.CultureInvariant)]
	private static partial Regex Slot();

	public static string Key(string text)
	{
		return Slot().Replace(Clean(text), "#");
	}

	public static string Clean(string text)
	{
		return text.Replace("\u200b", "", StringComparison.Ordinal);
	}

	public static IReadOnlyList<string> Slots(string text)
	{
		return (from m in Slot().Matches(text)
			select m.Value).ToArray();
	}

	public static ModLine Parse(string line)
	{
		List<Roll> rolls = new List<Roll>();
		string template = NumberWithRange().Replace(line, delegate(Match m)
		{
			rolls.Add(new Roll(Number(m.Groups["v"].Value), Optional(m.Groups["min"]), Optional(m.Groups["max"])));
			return "#";
		});
		return new ModLine(NumberWithRange().Replace(line, (Match m) => m.Groups["v"].Value), template, rolls);
	}

	public static decimal Number(string value)
	{
		return decimal.Parse(value.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
	}

	public static decimal? FirstNumber(string text)
	{
		Match match = PlainNumber().Match(text);
		if (!match.Success)
		{
			return null;
		}
		return Number(match.Value);
	}

	public static IReadOnlyList<decimal> Numbers(string text)
	{
		return (from m in PlainNumber().Matches(text)
			select Number(m.Value)).ToArray();
	}

	private static decimal? Optional(Group group)
	{
		if (!group.Success)
		{
			return null;
		}
		return Number(group.Value);
	}
}
