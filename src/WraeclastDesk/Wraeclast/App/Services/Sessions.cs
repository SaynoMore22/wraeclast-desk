using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Wraeclast.App.Platform;
using Wraeclast.App.Web;
using Wraeclast.Core;
using Wraeclast.Core.Session;

namespace Wraeclast.App.Services;

internal sealed class Sessions : IDisposable
{
	private sealed class State
	{
		public volatile bool Dirty;

		public RunHistory History { get; }

		public MapTracker Tracker { get; set; }

		public LogTail? Tail { get; set; }

		public string? LogPath { get; set; }

		public string? LastEmittedArea { get; set; }

		public State(RunHistory history)
		{
			History = history;
			Tracker = NewTracker(this);
		}
	}

	private readonly Dictionary<Game, State> _games = new Dictionary<Game, State>();

	private readonly Events _events;

	private readonly System.Windows.Forms.Timer _flush = new System.Windows.Forms.Timer
	{
		Interval = 1000
	};

	public event Action<Game, string?>? AreaChanged;

	/// <summary>Raised on the log tail thread for every raw Client.txt line.</summary>
	public event Action<Game, string>? LineReceived;

	public string? LogPathFor(Game game)
	{
		State state = _games[game];
		lock (state)
		{
			return state.LogPath;
		}
	}

	public string? CurrentArea(Game game)
	{
		State state = _games[game];
		lock (state)
		{
			return state.Tracker.Area;
		}
	}

	public Sessions(string folder, Events events, Rpc rpc)
	{
		_events = events;
		Game[] array = new Game[2]
		{
			Game.Poe1,
			Game.Poe2
		};
		foreach (Game game in array)
		{
			_games[game] = new State(new RunHistory(Path.Combine(folder, "runs-" + game.Key() + ".json")));
		}
		_flush.Tick += delegate
		{
			Flush();
		};
		_flush.Start();
		rpc.On("maps.state", (Game g) => Task.FromResult((object)View(g)));
	}

	public void Watch(GameWindow? game)
	{
		foreach (KeyValuePair<Game, State> game3 in _games)
		{
			game3.Deconstruct(out var key, out var value);
			Game game2 = key;
			State state = value;
			string text = (((object)game != null && game.Game == game2) ? game.LogPath : null);
			value = state;
			bool lockTaken = false;
			try
			{
				Monitor.Enter(value, ref lockTaken);
				if (text == state.LogPath)
				{
					continue;
				}
				state.Tail?.Dispose();
				state.Tail = null;
				state.LogPath = text;
				state.Tracker = NewTracker(state);
				goto IL_00cc;
			}
			finally
			{
				if (lockTaken)
				{
					Monitor.Exit(value);
				}
			}
			IL_00cc:
			if (text != null && File.Exists(text))
			{
				state.Tail = new LogTail(text, delegate(string line)
				{
					OnLine(state, line);
					try
					{
						LineReceived?.Invoke(game2, line);
					}
					catch (Exception ex)
					{
						Log.Error("log line handler", ex);
					}
				}, 4194304L);
			}
			state.Dirty = true;
		}
	}

	private static MapTracker NewTracker(State state)
	{
		MapTracker mapTracker = new MapTracker();
		mapTracker.RunFinished += delegate(MapRun run)
		{
			state.History.Add(run);
		};
		return mapTracker;
	}

	private static void OnLine(State state, string line)
	{
		LogEvent logEvent = LogParser.Parse(line);
		if ((object)logEvent == null)
		{
			return;
		}
		lock (state)
		{
			state.Tracker.Apply(logEvent);
			state.Dirty = true;
		}
	}

	private void Flush()
	{
		foreach (var (game2, state2) in _games)
		{
			if (state2.Dirty)
			{
				state2.Dirty = false;
				string? area;
				bool areaChanged;
				lock (state2)
				{
					area = state2.Tracker.Area;
					areaChanged = !string.Equals(area, state2.LastEmittedArea, StringComparison.Ordinal);
					if (areaChanged)
					{
						state2.LastEmittedArea = area;
					}
				}
				_events.Emit("maps.changed", game2);
				if (areaChanged)
				{
					AreaChanged?.Invoke(game2, area);
				}
			}
		}
	}

	private MapsView View(Game game)
	{
		State state = _games[game];
		lock (state)
		{
			MapTracker tracker = state.Tracker;
			RunView current = ((tracker.Current == null) ? null : RunView.From(tracker.Current, tracker.CurrentSeconds(DateTime.Now)));
			return new MapsView(state.Tail != null, current, tracker.InMap, tracker.Character, tracker.Area, (from r in state.History.Runs.Take(200)
				select RunView.From(r, r.Seconds)).ToArray());
		}
	}

	public void Dispose()
	{
		_flush.Dispose();
		foreach (State value in _games.Values)
		{
			value.Tail?.Dispose();
		}
	}
}
