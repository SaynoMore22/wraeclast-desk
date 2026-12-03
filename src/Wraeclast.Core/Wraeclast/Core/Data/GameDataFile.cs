using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

internal sealed record GameDataFile([property: JsonPropertyName("game")] string Game, [property: JsonPropertyName("items")] ItemRecord[] Items, [property: JsonPropertyName("stats")] StatRecord[] Stats, [property: JsonPropertyName("groups")] StatGroup[] Groups, [property: JsonPropertyName("matchers")] StatMatcherRecord[] Matchers, [property: JsonPropertyName("fallbackStats")] FallbackStatRecord[] FallbackStats, [property: JsonPropertyName("localStats")] LocalStatRecord[] LocalStats, [property: JsonPropertyName("currencies")] CurrencyRecord[] Currencies, [property: JsonPropertyName("areas")] AreaRecord[] Areas, [property: JsonPropertyName("lexicon")] Dictionary<string, Dictionary<string, JsonElement>> Lexicon);
