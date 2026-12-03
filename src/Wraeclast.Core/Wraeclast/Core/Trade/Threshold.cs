using System;
using System.Globalization;

namespace Wraeclast.Core.Trade;

internal static class Threshold
{
	public static decimal Loosen(decimal value, int better, int percent)
	{
		decimal num = Math.Abs(value) * (decimal)(100 - Math.Clamp(percent, 0, 100)) / 100m;
		decimal num2 = ((better < 0) ? (value + num) : (value - num));
		decimal num3 = (decimal)Math.Pow(10.0, Math.Min(2, Decimals(value)));
		if (better >= 0)
		{
			return Math.Floor(num2 * num3) / num3;
		}
		return Math.Ceiling(num2 * num3) / num3;
	}

	private static int Decimals(decimal value)
	{
		string text = value.ToString(CultureInfo.InvariantCulture);
		int num = text.IndexOf('.');
		if (num >= 0)
		{
			string text2 = text;
			int num2 = num + 1;
			return text2.Substring(num2, text2.Length - num2).TrimEnd('0').Length;
		}
		return 0;
	}
}
