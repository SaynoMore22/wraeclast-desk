using System;
using System.IO;
using System.Text.Json;

namespace Wraeclast.Core.Config;

public sealed class SettingsStore
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private readonly string _path;

	private readonly object _gate = new object();

	public string Folder { get; }

	public Settings Current { get; private set; }

	public SettingsStore(string folder)
	{
		Folder = folder;
		_path = Path.Combine(folder, "settings.json");
		Current = Load();
	}

	public T Read<T>(Func<Settings, T> reader)
	{
		lock (_gate)
		{
			return reader(Current);
		}
	}

	public void Update(Action<Settings> change)
	{
		lock (_gate)
		{
			change(Current);
			Directory.CreateDirectory(Folder);
			string text = _path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(Current, Options));
			File.Move(text, _path, overwrite: true);
		}
	}

	private Settings Load()
	{
		try
		{
			Settings s = File.Exists(_path)
				? (JsonSerializer.Deserialize<Settings>(File.ReadAllText(_path)) ?? new Settings())
				: new Settings();
			s.Poe1 ??= new GameSettings { Hotkey = "Alt+D" };
			s.Poe2 ??= new GameSettings { Hotkey = "Alt+E" };
			s.Poe1.CampaignDone ??= new System.Collections.Generic.HashSet<string>();
			s.Poe1.CampaignSkipped ??= new System.Collections.Generic.HashSet<string>();
			s.Poe1.Goals ??= new System.Collections.Generic.List<Goal>();
			s.Poe2.CampaignDone ??= new System.Collections.Generic.HashSet<string>();
			s.Poe2.CampaignSkipped ??= new System.Collections.Generic.HashSet<string>();
			s.Poe2.Goals ??= new System.Collections.Generic.List<Goal>();
			s.Ancients ??= new AncientsSettings();
			s.CampaignHud ??= new CampaignHudSettings();
			return s;
		}
		catch (Exception ex) when (ex is JsonException || ex is IOException)
		{
			return new Settings();
		}
	}
}
