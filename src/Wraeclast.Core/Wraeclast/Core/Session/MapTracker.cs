using System;

namespace Wraeclast.Core.Session;

public sealed class MapTracker
{
	private MapRun? _current;

	private bool _inRun;

	private DateTime _since;

	private bool _awaitingName;

	public MapRun? Current => _current;

	public bool InMap
	{
		get
		{
			if (_inRun)
			{
				return _current != null;
			}
			return false;
		}
	}

	public CharacterState? Character { get; private set; }

	public string? Area { get; private set; }

	public event Action<MapRun>? RunFinished;

	public event Action? Changed;

	public void Apply(LogEvent e)
	{
		if (!(e is AreaGenerated g))
		{
			if (!(e is AreaEntered areaEntered))
			{
				if (!(e is LevelUp levelUp))
				{
					if (e is Died died && _inRun && _current != null && ((object)Character == null || Character.Name == died.Character))
					{
						_current.Deaths++;
					}
				}
				else
				{
					Character = new CharacterState(levelUp.Character, levelUp.Class, levelUp.Level);
					if (_inRun && _current != null)
					{
						_current.LevelUps++;
					}
				}
			}
			else
			{
				Area = areaEntered.Name;
				if (_awaitingName && _current != null)
				{
					_current.Name = areaEntered.Name;
				}
				_awaitingName = false;
			}
		}
		else
		{
			OnArea(g);
		}
		this.Changed?.Invoke();
	}

	public double CurrentSeconds(DateTime now)
	{
		if (_current != null)
		{
			return _current.Seconds + (_inRun ? (now - _since).TotalSeconds : 0.0);
		}
		return 0.0;
	}

	public void Finish(DateTime at)
	{
		Pause(at);
		if (_current != null)
		{
			this.RunFinished?.Invoke(_current);
		}
		_current = null;
	}

	private void OnArea(AreaGenerated g)
	{
		switch (LogParser.Classify(g.AreaId))
		{
		case AreaKind.Map:
			if (_current == null || _current.Seed != g.Seed || _current.AreaId != g.AreaId)
			{
				Finish(g.At);
				_current = new MapRun
				{
					Seed = g.Seed,
					AreaId = g.AreaId,
					Level = g.Level,
					Started = g.At
				};
				_awaitingName = true;
			}
			Resume(g.At);
			return;
		case AreaKind.Other:
			if (_inRun)
			{
				Resume(g.At);
				return;
			}
			break;
		}
		Pause(g.At);
	}

	private void Resume(DateTime at)
	{
		if (_inRun)
		{
			Pause(at);
		}
		_inRun = true;
		_since = at;
	}

	private void Pause(DateTime at)
	{
		if (!_inRun || _current == null)
		{
			_inRun = false;
			return;
		}
		_current.Seconds += Math.Max(0.0, (at - _since).TotalSeconds);
		_inRun = false;
	}
}
