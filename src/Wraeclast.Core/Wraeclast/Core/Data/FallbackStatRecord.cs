using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record FallbackStatRecord([property: JsonPropertyName("lang")] string Lang, [property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("s")] string Text, [property: JsonPropertyName("local")] bool Local);
