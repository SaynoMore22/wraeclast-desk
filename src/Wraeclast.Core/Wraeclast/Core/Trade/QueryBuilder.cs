using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Wraeclast.Core.Trade;

public static class QueryBuilder
{
	public static JsonObject Build(PriceFilters f)
	{
		bool flag = f.Game == Game.Poe2;
		JsonObject jsonObject = new JsonObject { ["status"] = new JsonObject { ["option"] = f.Status } };
		if (!string.IsNullOrEmpty(f.Name))
		{
			jsonObject["name"] = f.Name;
		}
		if (!string.IsNullOrEmpty(f.Type) && !f.UseCategory)
		{
			jsonObject["type"] = f.Type;
		}
		Dictionary<string, JsonObject> groups = new Dictionary<string, JsonObject>();
		if (f.UseCategory && f.Category != null)
		{
			Group("type_filters")["category"] = Option(f.Category);
		}
		if (f.Rarity != null)
		{
			Group("type_filters")["rarity"] = Option(f.Rarity);
		}
		foreach (NumberFilter item in f.Properties.Where((NumberFilter p) => p.Enabled))
		{
			Group(item.Group)[item.Key] = Min(item.Threshold ?? item.Value);
		}
		NumberFilter links = f.Links;
		if (links != null && links.Enabled && !flag)
		{
			Group("socket_filters")["links"] = Min(links.Threshold ?? links.Value);
		}
		NumberFilter itemLevel = f.ItemLevel;
		if (itemLevel != null && itemLevel.Enabled)
		{
			Group(flag ? "type_filters" : "misc_filters")["ilvl"] = Min(itemLevel.Threshold ?? itemLevel.Value);
		}
		NumberFilter quality = f.Quality;
		if (quality != null && quality.Enabled)
		{
			Group(flag ? "type_filters" : "misc_filters")["quality"] = Min(quality.Threshold ?? quality.Value);
		}
		NumberFilter gemLevel = f.GemLevel;
		if (gemLevel != null && gemLevel.Enabled)
		{
			Group("misc_filters")["gem_level"] = Min(gemLevel.Threshold ?? gemLevel.Value);
		}
		FlagFilter corrupted = f.Corrupted;
		if (corrupted != null && corrupted.Enabled)
		{
			Group("misc_filters")["corrupted"] = Option(corrupted.Value ? "true" : "false");
		}
		JsonArray jsonArray = new JsonArray();
		List<JsonObject> list = new List<JsonObject>();
		foreach (StatFilter item2 in f.Stats.Where((StatFilter s) => s.Enabled && s.TradeId.Length > 0))
		{
			if (item2.AltIds.Count == 0)
			{
				jsonArray.Add(StatFilter(item2, item2.TradeId));
			}
			else
			{
				list.Add(AnyOf(item2));
			}
		}
		JsonArray jsonArray2 = new JsonArray(new JsonObject
		{
			["type"] = "and",
			["filters"] = jsonArray
		});
		foreach (JsonObject item3 in list)
		{
			jsonArray2.Add(item3);
		}
		jsonObject["stats"] = jsonArray2;
		if (groups.Count > 0)
		{
			JsonObject jsonObject2 = new JsonObject();
			foreach (KeyValuePair<string, JsonObject> item4 in groups)
			{
				item4.Deconstruct(out var key, out var value);
				string propertyName = key;
				JsonObject value2 = value;
				jsonObject2[propertyName] = new JsonObject { ["filters"] = value2 };
			}
			jsonObject["filters"] = jsonObject2;
		}
		return new JsonObject
		{
			["query"] = jsonObject,
			["sort"] = new JsonObject { ["price"] = "asc" }
		};
		JsonObject Group(string name)
		{
			if (!groups.TryGetValue(name, out JsonObject value3))
			{
				return groups[name] = new JsonObject();
			}
			return value3;
		}
	}

	private static JsonObject AnyOf(StatFilter s)
	{
		JsonArray jsonArray = new JsonArray();
		foreach (string item in s.AltIds.Prepend(s.TradeId))
		{
			jsonArray.Add(StatFilter(s, item));
		}
		return new JsonObject
		{
			["type"] = "count",
			["value"] = new JsonObject { ["min"] = 1 },
			["filters"] = jsonArray
		};
	}

	private static JsonObject StatFilter(StatFilter s, string id)
	{
		JsonObject jsonObject = new JsonObject { ["id"] = id };
		JsonObject jsonObject2 = StatValue(s);
		if (jsonObject2 != null)
		{
			jsonObject["value"] = jsonObject2;
		}
		return jsonObject;
	}

	internal static JsonObject? StatValue(StatFilter s)
	{
		int? option = s.Option;
		if (option.HasValue)
		{
			int valueOrDefault = option.GetValueOrDefault();
			return new JsonObject { ["option"] = valueOrDefault };
		}
		decimal? num = s.Threshold ?? s.Value;
		if (num.HasValue)
		{
			decimal valueOrDefault2 = num.GetValueOrDefault();
			decimal? num2 = ((s.Better < 0) ? ((decimal?)null) : new decimal?(valueOrDefault2));
			decimal? num3 = ((s.Better < 0) ? new decimal?(valueOrDefault2) : ((decimal?)null));
			if (s.Inverted)
			{
				decimal? num4 = -num3;
				num3 = -num2;
				num2 = num4;
			}
			JsonObject jsonObject = new JsonObject();
			if (num2.HasValue)
			{
				decimal valueOrDefault3 = num2.GetValueOrDefault();
				jsonObject["min"] = valueOrDefault3;
			}
			if (num3.HasValue)
			{
				decimal valueOrDefault4 = num3.GetValueOrDefault();
				jsonObject["max"] = valueOrDefault4;
			}
			return jsonObject;
		}
		return null;
	}

	private static JsonObject Option(string option)
	{
		return new JsonObject { ["option"] = option };
	}

	private static JsonObject Min(decimal min)
	{
		return new JsonObject { ["min"] = min };
	}
}
