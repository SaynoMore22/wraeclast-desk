using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Wraeclast.Core.Session;

public sealed class RunHistory
{
	private const int Keep = 500;

	private readonly string _path;

	private readonly List<MapRun> _runs;

	private readonly object _gate = new object();

	public IReadOnlyList<MapRun> Runs
	{
		get
		{
			lock (_gate)
			{
				return _runs.ToArray();
			}
		}
	}

	public RunHistory(string path)
	{
		_path = path;
		_runs = Load(path);
	}

	public bool Add(MapRun run)
	{
		lock (_gate)
		{
			if (run.Seconds < 5.0 || _runs.Any((MapRun r) => r.Seed == run.Seed && r.AreaId == run.AreaId && r.Started == run.Started))
			{
				return false;
			}
			_runs.Insert(0, run);
			if (_runs.Count > 500)
			{
				_runs.RemoveRange(500, _runs.Count - 500);
			}
			Save();
			return true;
		}
	}

	private void Save()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(_path));
		string text = _path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(_runs));
		File.Move(text, _path, overwrite: true);
	}

	private static List<MapRun> Load(string path)
	{
		try
		{
			return File.Exists(path) ? (JsonSerializer.Deserialize<List<MapRun>>(File.ReadAllText(path)) ?? new List<MapRun>()) : new List<MapRun>();
		}
		catch (JsonException)
		{
			return new List<MapRun>();
		}
	}
}
