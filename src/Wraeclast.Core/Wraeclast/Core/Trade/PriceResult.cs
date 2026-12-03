using System.Collections.Generic;

namespace Wraeclast.Core.Trade;

public sealed record PriceResult(int Total, string SearchId, string BrowserUrl, IReadOnlyList<Listing> Listings);
