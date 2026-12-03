using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record StatMatcherRecord([property: JsonPropertyName("s")] string Text, [property: JsonPropertyName("lang")] string Lang, [property: JsonPropertyName("stat")] int Stat, [property: JsonPropertyName("neg")] bool Negate, [property: JsonPropertyName("val")] decimal? Value);
