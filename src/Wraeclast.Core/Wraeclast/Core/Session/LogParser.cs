using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Wraeclast.Core.Session;

public static partial class LogParser
{
	[GeneratedRegex("^(?<at>\\d{4}/\\d\\d/\\d\\d \\d\\d:\\d\\d:\\d\\d) \\d+ \\S+ \\[\\w+ Client \\d+\\] (?<body>.*)$")]
	private static partial Regex Line();

	[GeneratedRegex("^Generating level (?<level>\\d+) area \"(?<id>[^\"]+)\"(?: with seed (?<seed>\\d+))?")]
	private static partial Regex Generating();

	[GeneratedRegex("^: (?:You have entered|Вы вошли в область|Вы вошли в локацию) (?<name>.+?)\\.?$")]
	private static partial Regex Entered();

	[GeneratedRegex("^: (?<char>.+) \\((?<class>.+)\\) (?:is now level|теперь на уровне|достигает уровня) (?<level>\\d+)$")]
	private static partial Regex Level();

	[GeneratedRegex("^: (?<char>\\S+) (?:has been slain|был убит|была убита)\\.?$")]
	private static partial Regex Slain();

	// PoE 2 writes zone changes as "[SCENE] Set Source [Hunting Grounds]" instead of "You have entered".
	[GeneratedRegex("^\\[SCENE\\] Set Source \\[(?<name>[^\\]]+)\\]$")]
	private static partial Regex Scene();

	[GeneratedRegex("^(?:\\(.*\\)|Act \\d+|Акт \\d+|Interlude.*|Интерлюдия.*)$")]
	private static partial Regex SceneNoise();

	public static LogEvent? Parse(string line)
	{
		Match match = Line().Match(line);
		if (!match.Success)
		{
			return null;
		}
		DateTime at = DateTime.ParseExact(match.Groups["at"].Value, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
		string value = match.Groups["body"].Value;
		Match match2 = Generating().Match(value);
		if (match2 != null && match2.Success)
		{
			return new AreaGenerated(at, int.Parse(match2.Groups["level"].Value, CultureInfo.InvariantCulture), match2.Groups["id"].Value, match2.Groups["seed"].Success ? long.Parse(match2.Groups["seed"].Value, CultureInfo.InvariantCulture) : 0);
		}
		Match match3 = Entered().Match(value);
		if (match3 != null && match3.Success)
		{
			return new AreaEntered(at, match3.Groups["name"].Value.Trim().Trim('"', '«', '»'));
		}
		Match scene = Scene().Match(value);
		if (scene.Success)
		{
			string name = scene.Groups["name"].Value.Trim();
			if (name.Length > 0 && !SceneNoise().IsMatch(name))
			{
				return new AreaEntered(at, name);
			}
			return null;
		}
		Match match4 = Level().Match(value);
		if (match4 != null && match4.Success)
		{
			return new LevelUp(at, match4.Groups["char"].Value, match4.Groups["class"].Value, int.Parse(match4.Groups["level"].Value, CultureInfo.InvariantCulture));
		}
		Match match5 = Slain().Match(value);
		if (match5 != null && match5.Success)
		{
			return new Died(at, match5.Groups["char"].Value);
		}
		return null;
	}

	public static AreaKind Classify(string areaId)
	{
		bool flag = areaId.Contains("Hideout", StringComparison.OrdinalIgnoreCase) || areaId.Contains("town", StringComparison.OrdinalIgnoreCase);
		if (!flag)
		{
			bool flag2;
			switch (areaId)
			{
			case "HeistHub":
			case "Delve_Main":
			case "KalguuranSettlement":
			case "Sanctum_Foyer":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (flag)
		{
			return AreaKind.Safe;
		}
		if (areaId.StartsWith("Map", StringComparison.Ordinal) && !areaId.Contains("Hub", StringComparison.Ordinal))
		{
			return AreaKind.Map;
		}
		return AreaKind.Other;
	}
}
