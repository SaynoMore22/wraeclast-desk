using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record StatRecord([property: JsonPropertyName("ref")] string Ref, [property: JsonPropertyName("better")] int Better, [property: JsonPropertyName("ids")] Dictionary<string, string[]> Ids, [property: JsonPropertyName("inverted")] bool Inverted, [property: JsonPropertyName("option")] bool Option, [property: JsonPropertyName("dp")] bool Fractional, [property: JsonPropertyName("group")] int? Group);
