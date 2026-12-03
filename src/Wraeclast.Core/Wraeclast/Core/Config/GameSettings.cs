using System.Collections.Generic;

namespace Wraeclast.Core.Config;

public sealed class GameSettings
{
	public string Hotkey { get; set; } = "Alt+D";

	public string? League { get; set; }

	public HashSet<string> CampaignDone { get; set; } = new HashSet<string>();

	public HashSet<string> CampaignSkipped { get; set; } = new HashSet<string>();

	public List<Goal> Goals { get; set; } = new List<Goal>();
}
