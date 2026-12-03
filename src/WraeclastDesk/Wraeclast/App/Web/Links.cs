using System;
using System.Diagnostics;
using System.Linq;

namespace Wraeclast.App.Web;

internal static class Links
{
	private static readonly string[] Hosts = new string[4] { "pathofexile.com", "poe.ninja", "poe2db.tw", "poedb.tw" };

	public static bool Open(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps)
		{
			return false;
		}
		if (!Hosts.Any((string h) => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		using (Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
		{
			UseShellExecute = true
		}))
		{
			return true;
		}
	}
}
