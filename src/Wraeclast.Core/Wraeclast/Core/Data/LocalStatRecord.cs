using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record LocalStatRecord([property: JsonPropertyName("lang")] string Lang, [property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("s")] string Text);
