using System;

namespace Wraeclast.Core.Session;

public sealed record LevelUp(DateTime At, string Character, string Class, int Level) : LogEvent(At);
