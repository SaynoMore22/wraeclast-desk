using Wraeclast.Core.Items;

namespace Wraeclast.App.Services;

internal sealed record ItemCard(string Name, string BaseType, Rarity Rarity, string ItemClass, int? ItemLevel, int? Quality, int? GemLevel, int? StackSize, string? Sockets, int Links, bool Identified, bool Corrupted, bool Mirrored, string? Icon)
{
	public static ItemCard From(ParsedItem i)
	{
		return new ItemCard(i.Name, i.BaseType, i.Rarity, i.ItemClass, i.ItemLevel, i.Quality, i.GemLevel, i.StackSize, i.Sockets, i.Links, i.Identified, i.Corrupted, i.Mirrored, i.Icon);
	}
}
