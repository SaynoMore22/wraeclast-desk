using System.Text.RegularExpressions;

namespace Wraeclast.Core.Stats;

internal static partial class LocalRule
{
	[GeneratedRegex("Armour|Evasion|Energy Shield|Ward|Block|брон|уклонени|энергетическ|оберег|блок", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex Defence();

	public static bool Fits(string? categoryClass, string localText)
	{
		if (!(categoryClass == "ARMOUR"))
		{
			if (categoryClass == "WEAPON")
			{
				return !Defence().IsMatch(localText);
			}
			return false;
		}
		return Defence().IsMatch(localText);
	}
}
