using System.Collections.Generic;

namespace Wraeclast.Core.Trade;

public sealed record SearchResult(string Id, int Total, IReadOnlyList<string> Hashes);
