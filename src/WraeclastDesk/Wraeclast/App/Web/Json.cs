using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wraeclast.App.Web;

internal static class Json
{
	public static readonly JsonSerializerOptions Options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
	{
		Converters = { (JsonConverter)new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public static T Read<T>(JsonElement element)
	{
		JsonValueKind valueKind = element.ValueKind;
		if ((valueKind != JsonValueKind.Undefined && valueKind != JsonValueKind.Null) || 1 == 0)
		{
			T val = element.Deserialize<T>(Options);
			if (val == null)
			{
				throw new RpcException("bad", "Missing argument");
			}
			return val;
		}
		throw new RpcException("bad", "Missing argument");
	}

	public static string Write(object? value)
	{
		return JsonSerializer.Serialize(value, Options);
	}
}
