using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record AreaRecord([property: JsonPropertyName("ref")] string Ref, [property: JsonPropertyName("ru")] string Ru);
