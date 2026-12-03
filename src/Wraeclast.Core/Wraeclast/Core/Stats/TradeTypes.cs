using System;
using System.Collections.Generic;
using System.Linq;
using Wraeclast.Core.Data;
using Wraeclast.Core.Items;

namespace Wraeclast.Core.Stats;

internal static class TradeTypes
{
	private static readonly string[] GlobalKinds = new string[2] { "implicit", "enchant" };

	public static string Of(ModKind kind)
	{
		return kind switch
		{
			ModKind.Implicit => "implicit", 
			ModKind.Crafted => "crafted", 
			ModKind.Fractured => "fractured", 
			ModKind.Enchant => "enchant", 
			ModKind.Rune => "rune", 
			ModKind.Desecrated => "desecrated", 
			ModKind.Veiled => "veiled", 
			ModKind.Scourge => "scourge", 
			ModKind.Crucible => "crucible", 
			_ => "explicit", 
		};
	}

	public static (string? Id, bool Approximate) PickId(IReadOnlyDictionary<string, string[]> ids, string type, string? categoryClass, GameData data)
	{
		if (ids.TryGetValue(type, out string[] value) && value.Length != 0)
		{
			return (Id: Choose(value, ids, categoryClass, data), Approximate: false);
		}
		if (type != "explicit" && ids.TryGetValue("explicit", out string[] value2) && value2.Length != 0)
		{
			return (Id: Choose(value2, ids, categoryClass, data), Approximate: true);
		}
		if (ids.TryGetValue("skill", out string[] value3) && value3.Length != 0)
		{
			return (Id: value3[0], Approximate: false);
		}
		return (Id: null, Approximate: false);
	}

	private static string Choose(string[] ids, IReadOnlyDictionary<string, string[]> all, string? categoryClass, GameData data)
	{
		if (ids.Length == 1)
		{
			return ids[0];
		}
		if (ids.Any((string id) => data.IsLocal(SplitOption(id).Id)))
		{
			return ids.FirstOrDefault(delegate(string id)
			{
				string text = data.LocalText(SplitOption(id).Id);
				return text != null && LocalRule.Fits(categoryClass, text);
			}) ?? ids.FirstOrDefault((string id) => !data.IsLocal(SplitOption(id).Id)) ?? ids[0];
		}
		HashSet<string> global = new HashSet<string>(StringComparer.Ordinal);
		string[] globalKinds = GlobalKinds;
		foreach (string key in globalKinds)
		{
			if (all.TryGetValue(key, out string[] value))
			{
				global.UnionWith(value.Select(Number));
			}
		}
		if (global.Count == 0)
		{
			return ids[0];
		}
		return ((categoryClass == "WEAPON") ? ids.FirstOrDefault((string id) => !global.Contains(Number(id))) : ids.FirstOrDefault((string id) => global.Contains(Number(id)))) ?? ids[0];
	}

	private static string Number(string id)
	{
		string item;
		int num = (item = SplitOption(id).Id).IndexOf('.', StringComparison.Ordinal) + 1;
		return item.Substring(num, item.Length - num);
	}

	public static (string Id, int? Option) SplitOption(string id)
	{
		int num = id.IndexOf('|');
		if (num >= 0)
		{
			string item = id.Substring(0, num);
			int num2 = num + 1;
			int result;
			return (Id: item, Option: int.TryParse(id.Substring(num2, id.Length - num2), out result) ? new int?(result) : ((int?)null));
		}
		return (Id: id, Option: null);
	}
}
