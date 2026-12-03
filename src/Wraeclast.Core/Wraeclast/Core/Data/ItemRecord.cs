using System.Text.Json.Serialization;

namespace Wraeclast.Core.Data;

public sealed record ItemRecord([property: JsonPropertyName("ref")] string Ref, [property: JsonPropertyName("kind")] string Kind, [property: JsonPropertyName("names")] string[] Names, [property: JsonPropertyName("cat")] string? Category, [property: JsonPropertyName("cls")] string? CategoryClass, [property: JsonPropertyName("tcat")] string? TradeCategory, [property: JsonPropertyName("base")] string? UniqueBase, [property: JsonPropertyName("tag")] string? TradeTag, [property: JsonPropertyName("icon")] string? Icon)
{
	public bool IsBase
	{
		get
		{
			if (Kind == "item")
			{
				return Category != null;
			}
			return false;
		}
	}
}
