using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading.Tasks;

namespace Wraeclast.Core.Data;

public static class GameDataStore
{
	private static readonly ConcurrentDictionary<Game, Lazy<Task<GameData>>> Cache = new ConcurrentDictionary<Game, Lazy<Task<GameData>>>();

	public static Task<GameData> GetAsync(Game game)
	{
		return Cache.GetOrAdd(game, (Game g) => new Lazy<Task<GameData>>(() => Task.Run(() => Load(g)))).Value;
	}

	public static GameData Load(Game game)
	{
		string text = "data." + game.Key() + ".json.gz";
		using Stream stream = typeof(GameDataStore).Assembly.GetManifestResourceStream(text) ?? throw new InvalidOperationException("Embedded data " + text + " is missing.");
		using GZipStream utf8Json = new GZipStream(stream, CompressionMode.Decompress);
		GameDataFile file = JsonSerializer.Deserialize<GameDataFile>(utf8Json) ?? throw new InvalidOperationException("Embedded data " + text + " is empty.");
		return new GameData(game, file);
	}
}
