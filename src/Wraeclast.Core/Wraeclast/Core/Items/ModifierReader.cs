using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Wraeclast.Core.Data;

namespace Wraeclast.Core.Items;

internal sealed class ModifierReader
{
	private sealed record Header(ModKind Kind, ModAffix Affix, int? Tier, string? Name, bool Unique);

	private static readonly (string Marker, ModKind Kind)[] Markers = new(string, ModKind)[15]
	{
		(" (implicit)", ModKind.Implicit),
		(" (crafted)", ModKind.Crafted),
		(" (fractured)", ModKind.Fractured),
		(" (enchant)", ModKind.Enchant),
		(" (rune)", ModKind.Rune),
		(" (desecrated)", ModKind.Desecrated),
		(" (veiled)", ModKind.Veiled),
		(" (scourge)", ModKind.Scourge),
		(" (crucible)", ModKind.Crucible),
		(" (собственное)", ModKind.Implicit),
		(" (ремесленное)", ModKind.Crafted),
		(" (мастерское)", ModKind.Crafted),
		(" (расколотое)", ModKind.Fractured),
		(" (зачарование)", ModKind.Enchant),
		(" (руна)", ModKind.Rune)
	};

	private readonly Lexicon _lex;

	public ModifierReader(Lexicon lexicon)
	{
		_lex = lexicon;
	}

	public static bool IsAdvanced(IReadOnlyList<string> section)
	{
		return section.Any((string l) => l.StartsWith('{'));
	}

	public IEnumerable<ItemModifier> ReadAdvanced(IReadOnlyList<string> section)
	{
		Header header = null;
		List<ModLine> list = new List<ModLine>();
		ModKind? modKind = null;
		foreach (string line in WithoutReminders(section))
		{
			if (line.StartsWith('{'))
			{
				if ((object)header != null && list.Count > 0)
				{
					yield return Build(header, list, modKind);
				}
				header = ParseHeader(line);
				list = new List<ModLine>();
				modKind = null;
				continue;
			}
			(string Line, ModKind? Kind) tuple = StripMarker(line);
			string item = tuple.Line;
			ModKind? item2 = tuple.Kind;
			ModKind? modKind2 = modKind;
			if (!modKind2.HasValue)
			{
				modKind = item2;
			}
			list.Add(RollText.Parse(StripUnscalable(item)));
		}
		if ((object)header != null && list.Count > 0)
		{
			yield return Build(header, list, modKind);
		}
	}

	public IEnumerable<ItemModifier> ReadPlain(IReadOnlyList<string> section, bool unique)
	{
		foreach (string item3 in WithoutReminders(section))
		{
			(string Line, ModKind? Kind) tuple = StripMarker(item3);
			string item = tuple.Line;
			ModKind? item2 = tuple.Kind;
			ModKind valueOrDefault = item2.GetValueOrDefault();
			yield return new ItemModifier(valueOrDefault, ModAffix.None, null, null, unique && valueOrDefault == ModKind.Explicit, Advanced: false, new ModLine[1] { RollText.Parse(StripUnscalable(item)) });
		}
	}

	private static ItemModifier Build(Header h, List<ModLine> lines, ModKind? marker)
	{
		return new ItemModifier(marker ?? h.Kind, h.Affix, h.Tier, h.Name, h.Unique, Advanced: true, lines);
	}

	private Header ParseHeader(string line)
	{
		string text = line.Trim().TrimStart('{').TrimEnd('}')
			.Trim();
		int num = text.IndexOf(" — ", StringComparison.Ordinal);
		if (num >= 0)
		{
			text = text.Substring(0, num).Trim();
		}
		Match match = _lex.Pattern("MODIFIER_LINE")?.Match(text);
		string type = ((match != null && match.Success) ? match.Groups["type"].Value.Trim() : text);
		string name = ((match != null && match.Success && match.Groups["name"].Success) ? match.Groups["name"].Value : null);
		int? tier = null;
		if (match != null && match.Success && match.Groups["tier"].Success)
		{
			tier = int.Parse(match.Groups["tier"].Value);
		}
		ModAffix affix = ((Has(type, "PREFIX_MODIFIER") || Has(type, "VEILED_PREFIX")) ? ModAffix.Prefix : ((Has(type, "SUFFIX_MODIFIER") || Has(type, "VEILED_SUFFIX")) ? ModAffix.Suffix : ModAffix.None));
		return new Header(KindOf(type), affix, tier, name, IsUnique(type));
	}

	private ModKind KindOf(string type)
	{
		if (Has(type, "IMPLICIT_MODIFIER") || Has(type, "CORRUPTED_IMPLICIT") || Has(type, "VESTIGIAL_IMPLICIT") || Matches(type, "EATER_IMPLICIT") || Matches(type, "EXARCH_IMPLICIT"))
		{
			return ModKind.Implicit;
		}
		if (Has(type, "ENCHANT_MODIFIER") || Has(type, "CORRUPTED_MODIFIER"))
		{
			return ModKind.Enchant;
		}
		if (Starts(type, "CRAFTED_PREFIX") || Starts(type, "CRAFTED_SUFFIX") || Has(type, "CRAFTED_MODIFIER"))
		{
			return ModKind.Crafted;
		}
		if (Starts(type, "FRACTURED_PREFIX") || Starts(type, "FRACTURED_SUFFIX") || Has(type, "FRACTURED_MODIFIER"))
		{
			return ModKind.Fractured;
		}
		if (Has(type, "DESECRATED_MODIFIER"))
		{
			return ModKind.Desecrated;
		}
		return ModKind.Explicit;
	}

	private bool IsUnique(string type)
	{
		if (!Has(type, "UNIQUE_MODIFIER") && !Has(type, "FOULBORN_MODIFIER") && !type.Contains("Unique", StringComparison.OrdinalIgnoreCase))
		{
			return type.Contains("Уникальн", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private bool Has(string type, string key)
	{
		string text = _lex.Text(key).Trim();
		if (text.Length > 0)
		{
			return type.Contains(text, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private bool Starts(string type, string key)
	{
		string text = _lex.Text(key).Trim();
		if (text.Length > 0)
		{
			return type.StartsWith(text, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private bool Matches(string type, string key)
	{
		return _lex.Pattern(key)?.IsMatch(type) ?? false;
	}

	private string StripUnscalable(string line)
	{
		string text = _lex.Text("UNSCALABLE_VALUE");
		if (text.Length <= 0 || !line.EndsWith(text, StringComparison.Ordinal))
		{
			return line;
		}
		int length = text.Length;
		return line.Substring(0, line.Length - length);
	}

	internal static (string Line, ModKind? Kind) StripMarker(string line)
	{
		(string, ModKind)[] markers = Markers;
		for (int i = 0; i < markers.Length; i++)
		{
			var (text, value) = markers[i];
			if (line.EndsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				int length = text.Length;
				return (Line: line.Substring(0, line.Length - length), Kind: value);
			}
		}
		return (Line: line, Kind: null);
	}

	internal static IEnumerable<string> WithoutReminders(IEnumerable<string> lines)
	{
		int depth = 0;
		foreach (string line in lines)
		{
			string text = line.Trim();
			if (text.Length == 0)
			{
				continue;
			}
			if (depth > 0 || text.StartsWith('('))
			{
				depth += text.Count((char c) => c == '(') - text.Count((char c) => c == ')');
				if (depth < 0)
				{
					depth = 0;
				}
			}
			else
			{
				yield return text;
			}
		}
	}
}
