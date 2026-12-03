using System.Collections.Generic;

namespace Wraeclast.Core.Items;

public sealed record ModLine(string Text, string Template, IReadOnlyList<Roll> Rolls);
