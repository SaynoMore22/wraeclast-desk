namespace Wraeclast.Core.Trade;

public sealed class NumberFilter
{
	public string Key { get; set; } = "";

	public string Group { get; set; } = "";

	public string Label { get; set; } = "";

	public decimal Value { get; set; }

	public bool Enabled { get; set; }

	public decimal? Threshold { get; set; }
}
