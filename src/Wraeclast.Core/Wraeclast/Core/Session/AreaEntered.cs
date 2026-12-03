using System;

namespace Wraeclast.Core.Session;

public sealed record AreaEntered(DateTime At, string Name) : LogEvent(At);
