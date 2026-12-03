using System;

namespace Wraeclast.Core.Session;

public sealed record Died(DateTime At, string Character) : LogEvent(At);
