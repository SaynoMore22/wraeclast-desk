using System.Collections.Generic;

namespace Wraeclast.Core.Trade;

public sealed class StatFilter
{
	public string Key { get; set; } = "";

	public string Text { get; set; } = "";

	public string Kind { get; set; } = "explicit";

	public string Affix { get; set; } = "";

	public int? Tier { get; set; }

	public string TradeId { get; set; } = "";

	public int? Option { get; set; }

	public List<string> AltIds { get; set; } = new List<string>();

	public decimal? Value { get; set; }

	public decimal? RollMin { get; set; }

	public decimal? RollMax { get; set; }

	public int Better { get; set; }

	public bool Inverted { get; set; }

	public bool Approximate { get; set; }

	public bool Enabled { get; set; }

	public decimal? Threshold { get; set; }
}
