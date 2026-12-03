using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Wraeclast.Core.Data;

namespace Wraeclast.Core.Items;

public sealed record ParsedItem
{
	public required Game Game { get; init; }

	public required Lexicon Lexicon { get; init; }

	public required string ItemClass { get; init; }

	public required Rarity Rarity { get; init; }

	public required string Name { get; init; }

	public required string BaseType { get; init; }

	public ItemRecord? Base { get; init; }

	public ItemRecord? UniqueRecord { get; init; }

	public bool Identified { get; init; } = true;

	public bool Corrupted { get; init; }

	public bool Mirrored { get; init; }

	public bool Foulborn { get; init; }

	public int? ItemLevel { get; init; }

	public int? Quality { get; init; }

	public int? GemLevel { get; init; }

	public int? StackSize { get; init; }

	public string? Sockets { get; init; }

	public int Links { get; init; }

	public WeaponStats? Weapon { get; init; }

	public ArmourStats? Armour { get; init; }

	public IReadOnlyList<ItemModifier> Modifiers { get; init; } = Array.Empty<ItemModifier>();

	public required string Raw { get; init; }

	public string? Category => Base?.Category;

	public string? CategoryClass => Base?.CategoryClass;

	public string? Icon => UniqueRecord?.Icon ?? Base?.Icon ?? null;

	[CompilerGenerated]
	[SetsRequiredMembers]
	private ParsedItem(ParsedItem original)
	{
		Game = original.Game;
		Lexicon = original.Lexicon;
		ItemClass = original.ItemClass;
		Rarity = original.Rarity;
		Name = original.Name;
		BaseType = original.BaseType;
		Base = original.Base;
		UniqueRecord = original.UniqueRecord;
		Identified = original.Identified;
		Corrupted = original.Corrupted;
		Mirrored = original.Mirrored;
		Foulborn = original.Foulborn;
		ItemLevel = original.ItemLevel;
		Quality = original.Quality;
		GemLevel = original.GemLevel;
		StackSize = original.StackSize;
		Sockets = original.Sockets;
		Links = original.Links;
		Weapon = original.Weapon;
		Armour = original.Armour;
		Modifiers = original.Modifiers;
		Raw = original.Raw;
	}

	public ParsedItem()
	{
	}
}
