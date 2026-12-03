using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;

namespace Wraeclast.App.Platform;

internal readonly record struct HotkeyChord(uint Modifiers, Keys Key)
{
	public static bool TryParse(string? text, out HotkeyChord chord)
	{
		chord = default(HotkeyChord);
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		uint num = 0u;
		Keys? keys = null;
		string[] array = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string text2 in array)
		{
			switch (text2.ToUpperInvariant())
			{
			case "ALT":
				num |= 1;
				continue;
			case "CTRL":
			case "CONTROL":
				num |= 2;
				continue;
			case "SHIFT":
				num |= 4;
				continue;
			case "WIN":
				num |= 8;
				continue;
			}
			if (keys.HasValue)
			{
				return false;
			}
			keys = ParseKey(text2);
			if (!keys.HasValue)
			{
				return false;
			}
		}
		if (!keys.HasValue)
		{
			return false;
		}
		chord = new HotkeyChord(num, keys.Value);
		return true;
	}

	private static Keys? ParseKey(string raw)
	{
		if (raw.Length == 1 && char.IsAsciiDigit(raw[0]))
		{
			return (Keys)(48 + (raw[0] - 48));
		}
		if (raw.Length == 1 && char.IsAsciiLetter(raw[0]))
		{
			return (Keys)(65 + (char.ToUpperInvariant(raw[0]) - 65));
		}
		int length = raw.Length;
		bool flag = (uint)(length - 2) <= 1u;
		bool flag2 = flag;
		if (flag2)
		{
			char c = raw[0];
			bool flag3 = ((c == 'F' || c == 'f') ? true : false);
			flag2 = flag3;
		}
		if (flag2)
		{
			if (int.TryParse(raw.Substring(1, raw.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var result) && result >= 1 && result <= 24)
			{
				return (Keys)(112 + (result - 1));
			}
		}
		flag2 = Enum.TryParse<Keys>(raw, ignoreCase: true, out var result2);
		if (flag2)
		{
			flag = ((result2 == Keys.Shift || result2 == Keys.Control || result2 == Keys.Alt) ? true : false);
			flag2 = !flag;
		}
		if (!flag2)
		{
			return null;
		}
		return result2;
	}

	public override string ToString()
	{
		List<string> list = new List<string>();
		if ((Modifiers & 2) != 0)
		{
			list.Add("Ctrl");
		}
		if ((Modifiers & 1) != 0)
		{
			list.Add("Alt");
		}
		if ((Modifiers & 4) != 0)
		{
			list.Add("Shift");
		}
		if ((Modifiers & 8) != 0)
		{
			list.Add("Win");
		}
		Keys key = Key;
		list.Add((key >= Keys.D0 && key <= Keys.D9) ? ((int)(Key - 48)).ToString(CultureInfo.InvariantCulture) : Key.ToString());
		return string.Join('+', list);
	}
}
