using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Options controlling FX conversion rounding, inverse lookup, pivot triangulation, and expiry enforcement.
/// </summary>
public readonly record struct FxConversionOptions(
   MoneyRoundingMode Rounding = MoneyRoundingMode.ToEven,
   bool AllowInverse = true,
   bool AllowTriangulation = true,
   bool AllowExpiredSnapshot = false,
   string? ActorId = null)
{
   /// <summary>Gets the strict default conversion options (banker's rounding, inverse and triangulation enabled, fail-closed on expired snapshots).</summary>
   public static FxConversionOptions Default => new(
      MoneyRoundingMode.ToEven,
      AllowInverse: true,
      AllowTriangulation: true,
      AllowExpiredSnapshot: false,
      ActorId: null);
}
