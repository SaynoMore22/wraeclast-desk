using Wraeclast.Core;

namespace Wraeclast.App.Services;

internal sealed record PricePrefs(Game Game, string? League, string? Status);
