using System;

namespace Wraeclast.App.Web;

internal sealed class RpcException : Exception
{
	public string Code { get; }

	public RpcException(string code, string message)
		: base(message)
	{
		Code = code;
	}
}
