using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record StatGroup([property: JsonPropertyName("strat")] string Strategy, [property: JsonPropertyName("test")] string?[]? Test, [property: JsonPropertyName("members")] int[] Members);
