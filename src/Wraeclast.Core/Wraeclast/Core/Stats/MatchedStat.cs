using System.Collections.Generic;
using Wraeclast.Core.Data;
using Wraeclast.Core.Items;

namespace Wraeclast.Core.Stats;

public sealed record MatchedStat(ItemModifier Modifier, string Text, StatRecord? Stat, string? TradeId, int? Option, decimal? Value, decimal? RollMin, decimal? RollMax, int Better, bool Inverted, bool Approximate, IReadOnlyList<string>? AltIds = null)
{
	public bool Searchable => TradeId != null;
}
