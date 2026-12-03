using System;

namespace Wraeclast.Core.Session;

public sealed class MapRun
{
	public long Seed { get; init; }

	public string AreaId { get; init; } = "";

	public string Name { get; set; } = "";

	public int Level { get; init; }

	public DateTime Started { get; init; }

	public double Seconds { get; set; }

	public int Deaths { get; set; }

	public int LevelUps { get; set; }
}
