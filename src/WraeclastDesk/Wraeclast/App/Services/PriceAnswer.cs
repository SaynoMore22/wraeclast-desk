using System.Collections.Generic;

namespace Wraeclast.App.Services;

internal sealed record PriceAnswer(int Total, string BrowserUrl, IReadOnlyList<ListingView> Listings);
