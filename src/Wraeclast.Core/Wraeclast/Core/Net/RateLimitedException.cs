using System;

namespace Wraeclast.Core.Net;

public sealed class RateLimitedException : Exception
{
	public TimeSpan RetryAfter { get; }

	public RateLimitedException(TimeSpan retryAfter)
		: base($"Rate limited, retry in {Math.Ceiling(retryAfter.TotalSeconds)} s")
	{
		RetryAfter = retryAfter;
	}
}
