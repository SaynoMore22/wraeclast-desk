using System;

namespace Wraeclast.Core.Session;

public sealed record AreaGenerated(DateTime At, int Level, string AreaId, long Seed) : LogEvent(At);
