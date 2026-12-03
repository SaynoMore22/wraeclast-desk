using System.Collections.Generic;
using System.Linq;

namespace Wraeclast.Core.Items;

public sealed record WeaponStats(DamageRange? Physical, IReadOnlyList<DamageRange> Elemental, DamageRange? Chaos, decimal AttacksPerSecond, decimal CriticalChance)
{
	public decimal PhysicalDps => (Physical?.Average ?? 0m) * AttacksPerSecond;

	public decimal ElementalDps => Elemental.Sum((DamageRange e) => e.Average) * AttacksPerSecond;

	public decimal TotalDps => PhysicalDps + ElementalDps + (Chaos?.Average ?? 0m) * AttacksPerSecond;
}
