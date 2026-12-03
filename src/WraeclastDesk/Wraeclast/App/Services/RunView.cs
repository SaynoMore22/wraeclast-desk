using System;
using Wraeclast.Core.Session;

namespace Wraeclast.App.Services;

internal sealed record RunView(string Name, string AreaId, int Level, DateTime Started, double Seconds, int Deaths, int LevelUps)
{
	public static RunView From(MapRun r, double seconds)
	{
		return new RunView(r.Name, r.AreaId, r.Level, r.Started, seconds, r.Deaths, r.LevelUps);
	}
}
