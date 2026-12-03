using System.Collections.Generic;

namespace Wraeclast.Core.Items;

public sealed record ItemModifier(ModKind Kind, ModAffix Affix, int? Tier, string? Name, bool Unique, bool Advanced, IReadOnlyList<ModLine> Lines);
