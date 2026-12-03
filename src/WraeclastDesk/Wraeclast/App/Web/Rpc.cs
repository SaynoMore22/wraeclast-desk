using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Threading.Tasks;

namespace Wraeclast.App.Web;

internal sealed class Rpc
{
	private readonly Dictionary<string, RpcHandler> _handlers = new Dictionary<string, RpcHandler>(StringComparer.Ordinal);

	public void On(string method, RpcHandler handler)
	{
		_handlers[method] = handler;
	}

	public void On<T>(string method, Func<T, Task<object?>> handler)
	{
		_handlers[method] = (JsonElement args, Bridge _) => handler(Json.Read<T>(args));
	}

	public void On(string method, Func<object?> handler)
	{
		_handlers[method] = (JsonElement _, Bridge _) => Task.FromResult(handler());
	}

	public bool TryGet(string method, [NotNullWhen(true)] out RpcHandler? handler)
	{
		return _handlers.TryGetValue(method, out handler);
	}
}
