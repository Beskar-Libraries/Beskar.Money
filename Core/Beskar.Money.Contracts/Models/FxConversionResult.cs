using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Audited result of converting a monetary amount against an immutable FX rate snapshot.
/// </summary>
public readonly record struct FxConversionResult(
   Money Source,
   Money Converted,
   decimal EffectiveRate,
   bool WasInverted,
   bool WasTriangulated,
   CurrencyCode PivotUsed,
   string SnapshotId,
   long SnapshotVersion,
   DateTimeOffset SnapshotAsOfUtc);
