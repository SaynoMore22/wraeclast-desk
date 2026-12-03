namespace Wraeclast.Core.Items;

public readonly record struct DamageRange(decimal Min, decimal Max)
{
	public decimal Average => (Min + Max) / 2m;
}
