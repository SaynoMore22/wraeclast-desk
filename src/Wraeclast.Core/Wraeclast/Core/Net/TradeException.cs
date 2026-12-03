using System;
using System.Net;

namespace Wraeclast.Core.Net;

public sealed class TradeException : Exception
{
	public HttpStatusCode? Status { get; }

	public TradeException(string message, HttpStatusCode? status = null)
		: base(message)
	{
		Status = status;
	}
}
