using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Lifecycle telemetry and audit event emitted by <c>Beskar.Money</c> stores, converters, and cluster synchronizers.
/// </summary>
public sealed record MoneyEvent(
   DateTimeOffset TimestampUtc,
   MoneyOperationKind Operation,
   bool Succeeded,
   MoneyErrorCode ErrorCode = MoneyErrorCode.None,
   string? ErrorMessage = null,
   CurrencyCode SourceCurrency = CurrencyCode.None,
   CurrencyCode TargetCurrency = CurrencyCode.None,
   long SourceMinorUnits = 0,
   long TargetMinorUnits = 0,
   string? SnapshotId = null,
   long SnapshotVersion = 0,
   string? SnapshotFingerprint = null,
   string? ActorId = null,
   string? Detail = null);
