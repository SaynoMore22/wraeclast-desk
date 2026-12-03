using System.Collections.Generic;
using Wraeclast.Core;
using Wraeclast.Core.Trade;

namespace Wraeclast.App.Services;

internal sealed record PriceView(Game Game, string? Error, ItemCard? Item, PriceFilters? Filters, IReadOnlyList<string> Leagues, bool LeagueAuto, IReadOnlyList<string> Unmatched);
