using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Wraeclast.Core.Data;

namespace Wraeclast.Core.Items;

internal sealed class PropertyReader
{
	private readonly Lexicon _lex;

	private DamageRange? _physical;

	private readonly List<DamageRange> _elemental = new List<DamageRange>();

	private decimal _aps;

	private decimal _crit;

	private int _armour;

	private int _evasion;

	private int _energyShield;

	private int _ward;

	private int _block;

	public int? ItemLevel { get; private set; }

	public int? Quality { get; private set; }

	public int? GemLevel { get; private set; }

	public int? StackSize { get; private set; }

	public string? Sockets { get; private set; }

	public bool Corrupted { get; private set; }

	public bool Mirrored { get; private set; }

	public bool Unidentified { get; private set; }

	public WeaponStats? Weapon
	{
		get
		{
			if (!(_aps > 0m))
			{
				return null;
			}
			return new WeaponStats(_physical, _elemental, null, _aps, _crit);
		}
	}

	public ArmourStats? Armour
	{
		get
		{
			if (_armour + _evasion + _energyShield + _ward + _block <= 0)
			{
				return null;
			}
			return new ArmourStats(_armour, _evasion, _energyShield, _ward, _block);
		}
	}

	public int Links
	{
		get
		{
			if (Sockets != null)
			{
				return (from g in Sockets.Split(' ', StringSplitOptions.RemoveEmptyEntries)
					select g.Split('-').Length).DefaultIfEmpty(0).Max();
			}
			return 0;
		}
	}

	public PropertyReader(Lexicon lexicon)
	{
		_lex = lexicon;
	}

	public bool Read(string line, bool firstSection, bool isGem)
	{
		string text;
		if ((text = _lex.After(line, "ITEM_LEVEL")) != null)
		{
			ItemLevel = Int(text);
			return true;
		}
		if ((text = _lex.After(line, "QUALITY")) != null)
		{
			Quality = Int(text);
			return true;
		}
		if ((text = _lex.After(line, "STACK_SIZE")) != null)
		{
			StackSize = Int(text.Split('/')[0]);
			return true;
		}
		if ((text = _lex.After(line, "SOCKETS")) != null)
		{
			Sockets = text.Trim();
			return true;
		}
		if (isGem && firstSection && (text = _lex.After(line, "GEM_LEVEL")) != null)
		{
			GemLevel = Int(text);
			return true;
		}
		if ((text = _lex.After(line, "PHYSICAL_DAMAGE")) != null)
		{
			_physical = Ranges(text).FirstOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "ELEMENTAL_DAMAGE")) != null)
		{
			_elemental.AddRange(Ranges(text));
			return true;
		}
		string[] array = new string[3] { "FIRE_DAMAGE", "COLD_DAMAGE", "LIGHTNING_DAMAGE" };
		foreach (string key in array)
		{
			if ((text = _lex.After(line, key)) != null)
			{
				_elemental.AddRange(Ranges(text));
				return true;
			}
		}
		if ((text = _lex.After(line, "ATTACK_SPEED")) != null)
		{
			_aps = RollText.FirstNumber(text).GetValueOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "CRIT_CHANCE")) != null)
		{
			_crit = RollText.FirstNumber(text).GetValueOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "ARMOUR")) != null)
		{
			_armour = Int(text).GetValueOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "EVASION")) != null)
		{
			_evasion = Int(text).GetValueOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "ENERGY_SHIELD")) != null)
		{
			_energyShield = Int(text).GetValueOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "TAG_WARD")) != null)
		{
			_ward = Int(text).GetValueOrDefault();
			return true;
		}
		if ((text = _lex.After(line, "BLOCK_CHANCE")) != null)
		{
			_block = Int(text).GetValueOrDefault();
			return true;
		}
		return ReadFlag(line);
	}

	private bool ReadFlag(string line)
	{
		if (Is(line, "CORRUPTED") || Is(line, "TWICE_CORRUPTED") || Is(line, "DOUBLE_CORRUPTED"))
		{
			Corrupted = true;
			return true;
		}
		if (Is(line, "MIRRORED"))
		{
			Mirrored = true;
			return true;
		}
		if (!Is(line, "UNIDENTIFIED"))
		{
			Regex? regex = _lex.Pattern("UNIDENTIFIED");
			if (regex == null || !regex.IsMatch(line))
			{
				if (!Is(line, "SPLIT") && !Is(line, "UNMODIFIABLE"))
				{
					return Is(line, "SANCTIFIED");
				}
				return true;
			}
		}
		Unidentified = true;
		return true;
	}

	private bool Is(string line, string key)
	{
		string text = _lex.Text(key);
		if (text.Length > 0)
		{
			return line == text;
		}
		return false;
	}

	private static int? Int(string text)
	{
		decimal? num = RollText.FirstNumber(new string((from c in text.TakeWhile((char c) => c != '(')
			where char.IsDigit(c) || c == '.' || c == ','
			select c).ToArray()));
		if (num.HasValue)
		{
			return (int)Math.Floor(num.Value);
		}
		return null;
	}

	private static IEnumerable<DamageRange> Ranges(string text)
	{
		string[] array = text.Split(',');
		for (int i = 0; i < array.Length; i++)
		{
			IReadOnlyList<decimal> readOnlyList = RollText.Numbers(array[i].Replace('-', ' '));
			if (readOnlyList.Count >= 2)
			{
				yield return new DamageRange(readOnlyList[0], readOnlyList[1]);
			}
		}
	}
}
