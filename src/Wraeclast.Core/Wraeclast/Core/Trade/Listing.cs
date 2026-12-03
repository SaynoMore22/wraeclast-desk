using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Wraeclast.Core.Trade;

public sealed record Listing(string Id, decimal? Amount, string? Currency, string Seller, bool Online, DateTimeOffset? Indexed, int? ItemLevel, bool Corrupted)
{
	internal static IReadOnlyList<Listing> ReadAll(JsonElement root)
	{
		if (!root.TryGetProperty("result", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<Listing>();
		}
		List<Listing> list = new List<Listing>();
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("listing", out var value2))
			{
				continue;
			}
			JsonElement value3;
			JsonElement jsonElement = ((item.TryGetProperty("item", out value3) && value3.ValueKind == JsonValueKind.Object) ? value3 : default(JsonElement));
			decimal? amount = null;
			string currency = null;
			if (value2.TryGetProperty("price", out var value4) && value4.ValueKind == JsonValueKind.Object)
			{
				if (value4.TryGetProperty("amount", out var value5) && value5.ValueKind == JsonValueKind.Number)
				{
					amount = value5.GetDecimal();
				}
				if (value4.TryGetProperty("currency", out var value6) && value6.ValueKind == JsonValueKind.String)
				{
					currency = value6.GetString();
				}
			}
			JsonElement value7;
			JsonElement element = ((value2.TryGetProperty("account", out value7) && value7.ValueKind == JsonValueKind.Object) ? value7 : default(JsonElement));
			list.Add(new Listing(Text(item, "id") ?? "", amount, currency, Text(element, "name") ?? "", element.ValueKind == JsonValueKind.Object && element.TryGetProperty("online", out var value8) && value8.ValueKind != JsonValueKind.Null, (value2.TryGetProperty("indexed", out var value9) && value9.ValueKind == JsonValueKind.String && value9.TryGetDateTimeOffset(out var value10)) ? new DateTimeOffset?(value10) : ((DateTimeOffset?)null), (jsonElement.ValueKind == JsonValueKind.Object && jsonElement.TryGetProperty("ilvl", out var value11) && value11.ValueKind == JsonValueKind.Number && value11.TryGetInt32(out var value12)) ? new int?(value12) : ((int?)null), jsonElement.ValueKind == JsonValueKind.Object && jsonElement.TryGetProperty("corrupted", out var value13) && value13.ValueKind == JsonValueKind.True));
		}
		return list;
	}

	private static string? Text(JsonElement element, string name)
	{
		if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}
}
