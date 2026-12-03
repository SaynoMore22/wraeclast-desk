using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Headers;

namespace Wraeclast.Core.Net;

public sealed class RateLimiter
{
	private static readonly TimeSpan MaxExternalWait = TimeSpan.FromSeconds(15.0);

	private sealed class Bucket
	{
		public int Max { get; set; }

		public int PeriodSeconds { get; set; }

		public int ServerHits { get; set; }

		public DateTimeOffset ServerUpdatedAt { get; set; }
	}

	private sealed class Policy
	{
		public Dictionary<(string Group, int PeriodSeconds), Bucket> Buckets { get; } = new Dictionary<(string, int), Bucket>();

		public List<DateTimeOffset> LocalSent { get; } = new List<DateTimeOffset>();

		public DateTimeOffset BlockedUntil { get; set; }
	}

	private readonly object _gate = new object();

	private readonly Dictionary<string, Policy> _policies = new Dictionary<string, Policy>();

	private readonly TimeProvider _time;

	public RateLimiter(TimeProvider? time = null)
	{
		_time = time ?? TimeProvider.System;
	}

	public TimeSpan WaitTime(string key)
	{
		lock (_gate)
		{
			Policy policy = Get(key);
			DateTimeOffset now = _time.GetUtcNow();
			TimeSpan wait = ((policy.BlockedUntil > now) ? (policy.BlockedUntil - now) : TimeSpan.Zero);
			foreach (Bucket bucket in policy.Buckets.Values)
			{
				TimeSpan window = TimeSpan.FromSeconds(bucket.PeriodSeconds);
				List<DateTimeOffset> localInWindow = (from t in policy.LocalSent
					where now - t < window
					orderby t
					select t).ToList();
				int safeMax = Math.Max(1, bucket.Max - 1);
				if (localInWindow.Count >= safeMax)
				{
					DateTimeOffset readyAt = localInWindow[localInWindow.Count - safeMax] + window;
					if (readyAt - now > wait)
					{
						wait = readyAt - now;
					}
					continue;
				}
				if (bucket.ServerUpdatedAt == default(DateTimeOffset) || now - bucket.ServerUpdatedAt >= window)
				{
					continue;
				}
				int localAfterReport = localInWindow.Count((DateTimeOffset t) => t > bucket.ServerUpdatedAt);
				int effectiveHits = Math.Max(localInWindow.Count, bucket.ServerHits + localAfterReport);
				if (effectiveHits >= bucket.Max)
				{
					TimeSpan backoff = ((window < MaxExternalWait) ? window : MaxExternalWait);
					DateTimeOffset readyAt = bucket.ServerUpdatedAt + backoff;
					if (readyAt - now > wait)
					{
						wait = readyAt - now;
					}
				}
			}
			return wait;
		}
	}

	public void Record(string key)
	{
		lock (_gate)
		{
			Policy policy = Get(key);
			DateTimeOffset now = _time.GetUtcNow();
			policy.LocalSent.Add(now);
			int longest = ((policy.Buckets.Count == 0) ? 600 : policy.Buckets.Values.Max((Bucket b) => b.PeriodSeconds));
			policy.LocalSent.RemoveAll((DateTimeOffset t) => now - t > TimeSpan.FromSeconds(longest));
		}
	}

	public void Update(string key, HttpResponseHeaders headers, int status)
	{
		lock (_gate)
		{
			Policy policy = Get(key);
			DateTimeOffset utcNow = _time.GetUtcNow();
			string? text = Header(headers, "X-Rate-Limit-Rules");
			if (text != null)
			{
				HashSet<(string, int)> seen = new HashSet<(string, int)>();
				string[] groups = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				foreach (string group in groups)
				{
					ReadRule(policy, group, utcNow, Header(headers, "X-Rate-Limit-" + group), Header(headers, "X-Rate-Limit-" + group + "-State"), seen);
				}
				foreach ((string, int) stale in policy.Buckets.Keys.Where(((string Group, int PeriodSeconds) k) => !seen.Contains(k)).ToArray())
				{
					policy.Buckets.Remove(stale);
				}
			}
			if (status == 429)
			{
				TimeSpan retryAfter = headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60.0);
				if (utcNow + retryAfter > policy.BlockedUntil)
				{
					policy.BlockedUntil = utcNow + retryAfter;
				}
			}
		}
	}

	private static void ReadRule(Policy policy, string group, DateTimeOffset now, string? rules, string? states, HashSet<(string, int)> seen)
	{
		if (rules == null)
		{
			return;
		}
		string[] ruleParts = rules.Split(',');
		string[] stateParts = states?.Split(',') ?? Array.Empty<string>();
		for (int i = 0; i < ruleParts.Length; i++)
		{
			string[] r = ruleParts[i].Split(':');
			if (r.Length < 2 || !int.TryParse(r[0], out var max) || !int.TryParse(r[1], out var period) || max <= 0 || period <= 0)
			{
				continue;
			}
			(string, int) bucketKey = (group, period);
			seen.Add(bucketKey);
			if (!policy.Buckets.TryGetValue(bucketKey, out Bucket? bucket))
			{
				bucket = (policy.Buckets[bucketKey] = new Bucket());
			}
			bucket.Max = max;
			bucket.PeriodSeconds = period;
			if (i >= stateParts.Length)
			{
				continue;
			}
			string[] s = stateParts[i].Split(':');
			if (s.Length >= 3 && int.TryParse(s[0], out var currentHits) && int.TryParse(s[2], out var blockedSeconds))
			{
				bucket.ServerHits = currentHits;
				bucket.ServerUpdatedAt = now;
				if (blockedSeconds > 0 && now.AddSeconds(blockedSeconds) > policy.BlockedUntil)
				{
					policy.BlockedUntil = now.AddSeconds(blockedSeconds);
				}
			}
		}
	}

	private Policy Get(string key)
	{
		if (!_policies.TryGetValue(key, out Policy? value))
		{
			return _policies[key] = new Policy();
		}
		return value;
	}

	private static string? Header(HttpResponseHeaders headers, string name)
	{
		if (!headers.TryGetValues(name, out IEnumerable<string>? values))
		{
			return null;
		}
		return values.FirstOrDefault();
	}
}
