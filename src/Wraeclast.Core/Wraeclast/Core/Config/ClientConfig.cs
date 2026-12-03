using System;
using System.IO;
using System.Linq;

namespace Wraeclast.Core.Config;

public static class ClientConfig
{
	private static readonly string[] AllLeagues = new string[5] { "all", "all leagues", "все", "все лиги", "none" };

	public static string ConfigPath(Game game)
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "My Games", (game == Game.Poe2) ? "Path of Exile 2" : "Path of Exile", (game == Game.Poe2) ? "poe2_production_Config.ini" : "production_Config.ini");
	}

	public static string? ReadLeague(Game game)
	{
		try
		{
			using FileStream stream = new FileStream(ConfigPath(game), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using StreamReader reader = new StreamReader(stream);
			return ReadLeague(reader);
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static string? ReadLeague(TextReader reader)
	{
		bool flag = false;
		string text;
		while ((text = reader.ReadLine()) != null)
		{
			text = text.Trim();
			if (text.StartsWith('['))
			{
				flag = text.Equals("[UI]", StringComparison.OrdinalIgnoreCase);
				continue;
			}
			int num = text.IndexOf('=');
			if (!flag || num < 0 || !text.Substring(0, num).Trim().Equals("league_selected", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text2 = text;
			int num2 = num + 1;
			string text3 = text2.Substring(num2, text2.Length - num2).Trim().Trim('"')
				.Trim();
			num2 = text3.Length;
			bool flag2 = ((num2 > 128 || num2 == 0) ? true : false);
			if (!flag2 && !text3.Any(char.IsControl) && !AllLeagues.Contains<string>(text3, StringComparer.OrdinalIgnoreCase))
			{
				return text3;
			}
			return null;
		}
		return null;
	}
}
