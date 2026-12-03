using System.Collections.Generic;
using Wraeclast.Core.Session;

namespace Wraeclast.App.Services;

internal sealed record MapsView(bool Watching, RunView? Current, bool Running, CharacterState? Character, string? Area, IReadOnlyList<RunView> History);
