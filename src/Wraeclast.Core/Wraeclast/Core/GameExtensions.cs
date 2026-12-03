namespace Wraeclast.Core;

public static class GameExtensions
{
	public static string Key(this Game game)
	{
		if (game != Game.Poe2)
		{
			return "poe1";
		}
		return "poe2";
	}

	public static Game? FromKey(string? key)
	{
		if (!(key == "poe1"))
		{
			if (key == "poe2")
			{
				return Game.Poe2;
			}
			return null;
		}
		return Game.Poe1;
	}
}
