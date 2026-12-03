using System.Collections.Generic;
using Wraeclast.Core;
using Wraeclast.Core.Config;

namespace Wraeclast.App.Services;

internal sealed record CampaignGoals(Game Game, List<Goal> Goals);
