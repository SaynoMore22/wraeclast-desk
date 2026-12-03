namespace Wraeclast.Core.Market;

public sealed record UniquePrice(string Name, string BaseType, string? Variant, int Links, decimal Chaos, decimal Divine, int Listings);
