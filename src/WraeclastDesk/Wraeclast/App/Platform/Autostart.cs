using System;
using Microsoft.Win32;

namespace Wraeclast.App.Platform;

internal static class Autostart
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string Name = "WraeclastDesk";

	private static string Command => "\"" + Environment.ProcessPath + "\" --tray";

	public static bool Enabled
	{
		get
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			return registryKey?.GetValue("WraeclastDesk") is string text && text.Equals(Command, StringComparison.OrdinalIgnoreCase);
		}
		set
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			if (value)
			{
				registryKey.SetValue("WraeclastDesk", Command);
			}
			else
			{
				registryKey.DeleteValue("WraeclastDesk", throwOnMissingValue: false);
			}
		}
	}
}
