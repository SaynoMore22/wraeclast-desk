using System.Collections.Generic;

namespace Wraeclast.Core.Market;

public sealed record MarketLine(string Id, string Name, string? Icon, string? Category, decimal Value, decimal Volume, decimal? Change, IReadOnlyList<decimal?> Trend);
