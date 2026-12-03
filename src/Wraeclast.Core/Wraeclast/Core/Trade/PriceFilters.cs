using System.Collections.Generic;

namespace Wraeclast.Core.Trade;

public sealed class PriceFilters
{
	public Game Game { get; set; }

	public string League { get; set; } = "Standard";

	public string Status { get; set; } = "securable";

	public string? Name { get; set; }

	public string? Type { get; set; }

	public string? Category { get; set; }

	public bool UseCategory { get; set; }

	public string? Rarity { get; set; }

	public List<StatFilter> Stats { get; set; } = new List<StatFilter>();

	public List<NumberFilter> Properties { get; set; } = new List<NumberFilter>();

	public NumberFilter? ItemLevel { get; set; }

	public NumberFilter? Links { get; set; }

	public NumberFilter? GemLevel { get; set; }

	public NumberFilter? Quality { get; set; }

	public FlagFilter? Corrupted { get; set; }

	public string Language { get; set; } = "en";
}
