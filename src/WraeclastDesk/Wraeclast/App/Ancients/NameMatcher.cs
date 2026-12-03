using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wraeclast.App.Ancients;

internal static class NameMatcher
{
	private static readonly Regex NonWordSpace = new Regex("[^\\w\\s]", RegexOptions.Compiled);
	private static readonly Regex MultiSpace = new Regex("\\s+", RegexOptions.Compiled);
	private static readonly Regex EnGemType = new Regex("\\b(skill|spirit|support)\\b", RegexOptions.Compiled);
	private static readonly Regex RuGemType = new Regex("(умения|умени|духа|дух|поддержк)", RegexOptions.Compiled);
	private static readonly Regex GemLevel = new Regex("(?:level|уровень|ур\\.?)\\s*(\\d{1,2})\\b", RegexOptions.Compiled);

	private static readonly Lazy<Dictionary<string, string>> RuToEn = new Lazy<Dictionary<string, string>>(LoadRuTable);

	public static string Normalize(string? text)
	{
		if (string.IsNullOrWhiteSpace(text)) return "";
		string s = text.ToLowerInvariant().Replace('ё', 'е');
		s = NonWordSpace.Replace(s, " ");
		s = MultiSpace.Replace(s, " ");
		return s.Trim();
	}

	public static string DigitFold(string normalized)
	{
		StringBuilder sb = new StringBuilder(normalized.Length);
		foreach (char c in normalized)
		{
			sb.Append(c switch
			{
				'0' => 'o',
				'1' => 'l',
				'5' => 's',
				'8' => 'b',
				_ => c
			});
		}
		return sb.ToString();
	}

	public static string Skeleton(string normalized)
	{
		StringBuilder sb = new StringBuilder(normalized.Length);
		foreach (char c in normalized)
		{
			sb.Append(c switch
			{
				'm' or 'n' or 'u' or 'w' => 'n',
				'r' or 'v' => 'r',
				'i' or 'j' or 'l' or 't' => 'i',
				'0' or 'c' or 'e' or 'o' => 'o',
				'4' or 'a' => 'a',
				_ => c
			});
		}
		return sb.ToString();
	}

	public static string TranslateToEnglish(string normalized)
	{
		if (string.IsNullOrEmpty(normalized)) return normalized;
		Dictionary<string, string> map = RuToEn.Value;
		if (map.TryGetValue(normalized, out string? en)) return en;
		return normalized;
	}

	public static bool TryResolveUncutGemKey(string normalized, out string? key)
	{
		key = null;
		bool isGem = normalized.Contains("gem") || normalized.Contains("камен") || normalized.Contains("камн");
		if (!isGem) return false;

		string? gemKind = null;
		Match enMatch = EnGemType.Match(normalized);
		if (enMatch.Success)
		{
			gemKind = enMatch.Groups[1].Value;
		}
		else
		{
			Match ruMatch = RuGemType.Match(normalized);
			if (ruMatch.Success)
			{
				string v = ruMatch.Groups[1].Value;
				gemKind = v.StartsWith("умен") ? "skill" : v.StartsWith("дух") ? "spirit" : "support";
			}
		}
		if (gemKind == null) return false;

		Match lvl = GemLevel.Match(normalized);
		if (lvl.Success)
		{
			key = $"uncut {gemKind} gem level {lvl.Groups[1].Value}";
		}
		return true;
	}

	public static int Levenshtein(string a, string b)
	{
		if (a.Length == 0) return b.Length;
		if (b.Length == 0) return a.Length;
		int[] prev = new int[b.Length + 1];
		int[] curr = new int[b.Length + 1];
		for (int i = 0; i <= b.Length; i++) prev[i] = i;
		for (int j = 1; j <= a.Length; j++)
		{
			curr[0] = j;
			for (int k = 1; k <= b.Length; k++)
			{
				int cost = (a[j - 1] == b[k - 1]) ? 0 : 1;
				curr[k] = Math.Min(Math.Min(curr[k - 1] + 1, prev[k] + 1), prev[k - 1] + cost);
			}
			(prev, curr) = (curr, prev);
		}
		return prev[b.Length];
	}

	public static double Similarity(string a, string b)
	{
		int max = Math.Max(a.Length, b.Length);
		if (max == 0) return 1.0;
		return 1.0 - (double)Levenshtein(a, b) / max;
	}

	private static Dictionary<string, string> LoadRuTable()
	{
		Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
		try
		{
			using Stream? stream = typeof(NameMatcher).Assembly.GetManifestResourceStream("ancients/ru.json");
			if (stream == null) return map;
			using JsonDocument doc = JsonDocument.Parse(stream);
			if (doc.RootElement.TryGetProperty("entries", out JsonElement entries) && entries.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty prop in entries.EnumerateObject())
				{
					string en = Normalize(prop.Name);
					string ru = Normalize(prop.Value.GetString());
					if (en.Length > 0 && ru.Length > 0)
					{
						map[ru] = en;
					}
				}
			}
		}
		catch
		{
		}
		return map;
	}
}
