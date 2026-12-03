using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wraeclast.Core.Data;

public sealed class Lexicon
{
	private readonly Dictionary<string, JsonElement> _values;

	private readonly ConcurrentDictionary<string, Regex?> _regexes = new ConcurrentDictionary<string, Regex>();

	public string Language { get; }

	internal Lexicon(string language, Dictionary<string, JsonElement> values)
	{
		Language = language;
		_values = values;
	}

	public string Text(string key)
	{
		if (!_values.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return string.Empty;
		}
		return value.GetString();
	}

	public Regex? Pattern(string key)
	{
		return _regexes.GetOrAdd(key, Build);
	}

	private Regex? Build(string key)
	{
		if (!_values.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string? pattern = value.GetProperty("re").GetString();
		JsonElement value2;
		string text = (value.TryGetProperty("flags", out value2) ? (value2.GetString() ?? "") : "");
		RegexOptions options = (RegexOptions)(0x200 | (text.Contains('i') ? 1 : 0));
		return new Regex(pattern, options);
	}

	public IReadOnlyList<string> List(string key)
	{
		if (!_values.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<string>();
		}
		return (from x in value.EnumerateArray()
			select x.GetString() ?? "").ToArray();
	}

	public string? After(string line, string key)
	{
		string text = Text(key);
		if (text.Length <= 0 || !line.StartsWith(text, StringComparison.Ordinal))
		{
			return null;
		}
		int length = text.Length;
		return line.Substring(length, line.Length - length);
	}
}
