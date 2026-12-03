using System.IO;
using Wraeclast.Core;

namespace Wraeclast.App.Platform;

internal sealed record GameWindow(nint Handle, Game Game, string? ExePath)
{
	public string? LogPath
	{
		get
		{
			if (ExePath != null)
			{
				return Path.Combine(Path.GetDirectoryName(ExePath), "logs", "Client.txt");
			}
			return null;
		}
	}
}
