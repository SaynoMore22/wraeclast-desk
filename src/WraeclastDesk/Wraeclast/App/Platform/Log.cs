using System;
using System.IO;

namespace Wraeclast.App.Platform;

internal static class Log
{
	private static readonly object Gate = new object();

	private static string? _path;

	public static void Init(string folder)
	{
		_path = Path.Combine(folder, "log.txt");
	}

	public static void Error(string what, Exception ex)
	{
		Write($"ERROR {what}: {ex}");
	}

	public static void Info(string text)
	{
		Write(text);
	}

	private static void Write(string line)
	{
		lock (Gate)
		{
			if (_path == null)
			{
				return;
			}
			try
			{
				FileInfo fileInfo = new FileInfo(_path);
				if (fileInfo.Exists && fileInfo.Length > 1000000)
				{
					File.Move(_path, _path + ".old", overwrite: true);
				}
				File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
			}
			catch (IOException)
			{
			}
		}
	}
}
