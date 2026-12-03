using System;
using System.Collections.Generic;
using System.Linq;
using Wraeclast.Core.Data;
using Wraeclast.Core.Items;
using Wraeclast.Core.Stats;

namespace Wraeclast.Core.Trade;

public sealed class FilterFactory
{
	private readonly GameData _data;

	public FilterFactory(GameData data)
	{
		_data = data;
	}

	public PriceFilters Create(ParsedItem item, IReadOnlyList<MatchedStat> stats, string league, string status, int percent = 100)
	{
		PriceFilters priceFilters = new PriceFilters
		{
			Game = item.Game,
			League = league,
			Status = status,
			Language = item.Lexicon.Language
		};
		SetType(priceFilters, item);
		HashSet<string> totalsOn = AddProperties(priceFilters, item, percent);
		int num = 0;
		foreach (MatchedStat item2 in stats.Where((MatchedStat s) => s.Searchable))
		{
			bool enabled = DefaultOn(item, item2, totalsOn);
			List<StatFilter> stats2 = priceFilters.Stats;
			StatFilter obj = new StatFilter
			{
				Key = $"s{num++}",
				Text = item2.Text,
				Kind = TradeTypes.Of(item2.Modifier.Kind),
				Affix = ((item2.Modifier.Affix == ModAffix.None) ? "" : item2.Modifier.Affix.ToString().ToLowerInvariant()),
				Tier = item2.Modifier.Tier,
				TradeId = item2.TradeId,
				Option = item2.Option,
				AltIds = (item2.AltIds?.ToList() ?? new List<string>()),
				Value = item2.Value,
				RollMin = item2.RollMin,
				RollMax = item2.RollMax,
				Better = item2.Better,
				Inverted = item2.Inverted,
				Approximate = item2.Approximate,
				Enabled = enabled
			};
			decimal? value = item2.Value;
			decimal? threshold;
			if (value.HasValue)
			{
				decimal valueOrDefault = value.GetValueOrDefault();
				threshold = Threshold.Loosen(valueOrDefault, item2.Better, percent);
			}
			else
			{
				threshold = null;
			}
			obj.Threshold = threshold;
			stats2.Add(obj);
		}
		if (item.Links >= 5)
		{
			priceFilters.Links = new NumberFilter
			{
				Key = "links",
				Label = "links",
				Value = item.Links,
				Enabled = true,
				Threshold = item.Links
			};
		}
		int? itemLevel = item.ItemLevel;
		Rarity rarity;
		bool enabled2;
		if (itemLevel.HasValue)
		{
			int valueOrDefault2 = itemLevel.GetValueOrDefault();
			PriceFilters priceFilters2 = priceFilters;
			NumberFilter numberFilter = new NumberFilter();
			numberFilter.Key = "ilvl";
			numberFilter.Label = "ilvl";
			numberFilter.Value = valueOrDefault2;
			numberFilter.Threshold = valueOrDefault2;
			NumberFilter numberFilter2 = numberFilter;
			rarity = item.Rarity;
			enabled2 = (uint)(rarity - 1) <= 1u;
			numberFilter2.Enabled = enabled2;
			priceFilters2.ItemLevel = numberFilter;
		}
		if (item.Rarity == Rarity.Gem)
		{
			itemLevel = item.GemLevel;
			if (itemLevel.HasValue)
			{
				int valueOrDefault3 = itemLevel.GetValueOrDefault();
				priceFilters.GemLevel = new NumberFilter
				{
					Key = "gem_level",
					Label = "gem_level",
					Value = valueOrDefault3,
					Threshold = valueOrDefault3,
					Enabled = true
				};
			}
			itemLevel = item.Quality;
			if (itemLevel.HasValue)
			{
				int valueOrDefault4 = itemLevel.GetValueOrDefault();
				priceFilters.Quality = new NumberFilter
				{
					Key = "quality",
					Label = "quality",
					Value = valueOrDefault4,
					Threshold = valueOrDefault4,
					Enabled = (valueOrDefault4 > 0)
				};
			}
		}
		rarity = item.Rarity;
		enabled2 = (uint)(rarity - 4) <= 1u;
		if (enabled2 || item.Corrupted)
		{
			PriceFilters priceFilters2 = priceFilters;
			FlagFilter flagFilter = new FlagFilter();
			flagFilter.Value = item.Corrupted;
			FlagFilter flagFilter2 = flagFilter;
			rarity = item.Rarity;
			enabled2 = (uint)(rarity - 4) <= 1u;
			flagFilter2.Enabled = enabled2;
			priceFilters2.Corrupted = flagFilter;
		}
		return priceFilters;
	}

	private void SetType(PriceFilters filters, ParsedItem item)
	{
		switch (item.Rarity)
		{
		case Rarity.Unique:
			filters.Name = item.UniqueRecord?.Ref ?? item.Name;
			filters.Type = item.Base?.Ref ?? item.BaseType;
			filters.Rarity = "unique";
			break;
		case Rarity.Normal:
		case Rarity.Magic:
		case Rarity.Rare:
			filters.Type = item.Base?.Ref;
			filters.Category = item.Base?.TradeCategory;
			filters.Rarity = ((item.Rarity == Rarity.Normal) ? "normal" : "nonunique");
			if (filters.Type == null)
			{
				filters.UseCategory = filters.Category != null;
			}
			break;
		default:
			filters.Type = (_data.FindItem(item.Name) ?? item.Base)?.Ref ?? item.Name;
			break;
		}
	}

	private static HashSet<string> AddProperties(PriceFilters filters, ParsedItem item, int percent)
	{
		HashSet<string> on = new HashSet<string>();
		Rarity rarity = item.Rarity;
		bool defaultEnabled = (uint)(rarity - 2) <= 1u;
		bool poe2 = item.Game == Game.Poe2;
		WeaponStats? weapon = item.Weapon;
		if ((object?)weapon != null)
		{
			Add("pdps", "weapon_filters", Math.Round(weapon.PhysicalDps, 1), defaultEnabled, computed: true);
			Add("edps", "weapon_filters", Math.Round(weapon.ElementalDps, 1), defaultEnabled, computed: true);
			Add("dps", "weapon_filters", Math.Round(weapon.TotalDps, 1), enabled: false, computed: true);
			Add("aps", "weapon_filters", weapon.AttacksPerSecond, enabled: false);
			Add("crit", "weapon_filters", weapon.CriticalChance, enabled: false);
		}
		ArmourStats? armour = item.Armour;
		if ((object?)armour != null)
		{
			Add("ar", "armour_filters", armour.Armour, defaultEnabled);
			Add("ev", "armour_filters", armour.Evasion, defaultEnabled);
			Add("es", "armour_filters", armour.EnergyShield, defaultEnabled);
			Add("ward", "armour_filters", armour.Ward, defaultEnabled);
			Add("block", "armour_filters", armour.Block, enabled: false);
		}
		return on;
		void Add(string key, string group, decimal value, bool enabled, bool computed = false)
		{
			if (!(value <= 0m))
			{
				decimal value2 = (computed ? Math.Floor(Threshold.Loosen(value, 1, Math.Min(percent, 99))) : Threshold.Loosen(value, 1, percent));
				filters.Properties.Add(new NumberFilter
				{
					Key = key,
					Group = (poe2 ? "equipment_filters" : group),
					Label = key,
					Value = value,
					Enabled = enabled,
					Threshold = value2
				});
				if (enabled)
				{
					on.Add(key);
				}
			}
		}
	}

	private bool DefaultOn(ParsedItem item, MatchedStat stat, HashSet<string> totalsOn)
	{
		if (item.Rarity == Rarity.Unique)
		{
			return false;
		}
		Rarity rarity = item.Rarity;
		if ((uint)(rarity - 2) > 1u)
		{
			return true;
		}
		if (totalsOn.Count != 0)
		{
			return !FeedsTotal(item, stat);
		}
		return true;
	}

	private bool FeedsTotal(ParsedItem item, MatchedStat stat)
	{
		if (!_data.IsLocal(stat.TradeId))
		{
			if ((object)item.Weapon != null)
			{
				return stat.Stat?.Ref == "#% increased Physical Damage";
			}
			return false;
		}
		return true;
	}
}
