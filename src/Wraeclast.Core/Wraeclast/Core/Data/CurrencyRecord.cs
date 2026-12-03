using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record CurrencyRecord([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("names")] string[] Names, [property: JsonPropertyName("icon")] string Icon);
