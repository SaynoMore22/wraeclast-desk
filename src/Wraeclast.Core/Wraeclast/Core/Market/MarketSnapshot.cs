using System;
using System.Collections.Generic;

namespace Wraeclast.Core.Market;

public sealed record MarketSnapshot(string Primary, IReadOnlyList<MarketUnit> Units, DateTimeOffset At, IReadOnlyList<MarketLine> Lines);
