using System;
using System.Net.Http;
using System.Text.Json;
using Wraeclast.App.Platform;
using Wraeclast.Core.Net;

namespace Wraeclast.App.Web;

internal sealed record RpcError(string Code, string Message, double? RetryAfter = null)
{
	public static RpcError From(Exception ex)
	{
		if (!(ex is RpcException ex2))
		{
			if (!(ex is RateLimitedException ex3))
			{
				if (!(ex is TradeException ex4))
				{
					if (!(ex is HttpRequestException))
					{
						if (!(ex is OperationCanceledException))
						{
							if (ex is JsonException)
							{
								return new RpcError("bad", "Invalid request data");
							}
							return Internal(ex);
						}
						return new RpcError("cancelled", "Cancelled");
					}
					return new RpcError("network", "Could not reach the trade site");
				}
				return new RpcError("trade", ex4.Message);
			}
			Log.Info($"rate limit: {ex3.Message}");
			return new RpcError("rate", "Trade site rate limit", Math.Ceiling(ex3.RetryAfter.TotalSeconds));
		}
		return new RpcError(ex2.Code, ex2.Message);
	}

	private static RpcError Internal(Exception ex)
	{
		Log.Error("rpc", ex);
		return new RpcError("internal", "Internal error — see log.txt for details");
	}
}
