using System;

namespace Wraeclast.App.Services;

internal sealed record ListingView(decimal? Amount, string? Currency, string? CurrencyName, string? CurrencyIcon, string Seller, bool Online, DateTimeOffset? Indexed, int? ItemLevel, bool Corrupted);
