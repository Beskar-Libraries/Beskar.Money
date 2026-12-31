using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Contracts.Interfaces;

/// <summary>
/// Immutable, lock-free snapshot of foreign-exchange quotes effective for a bounded validity window.
/// </summary>
public interface IFxRateSnapshot
{
   /// <summary>Gets the unique identifier of this snapshot.</summary>
   public string SnapshotId { get; }

   /// <summary>Gets the monotonic version number of this snapshot.</summary>
   public long Version { get; }

   /// <summary>Gets the upstream source identifier (for example <c>ECB</c> or <c>Manual</c>).</summary>
   public string Source { get; }

   /// <summary>Gets the UTC timestamp at which these rates became effective.</summary>
   public DateTimeOffset AsOfUtc { get; }

   /// <summary>Gets the UTC timestamp after which these rates are considered expired.</summary>
   public DateTimeOffset ExpiresAtUtc { get; }

   /// <summary>Gets the optional pivot currency used for single-hop triangulation.</summary>
   public CurrencyCode PivotCurrency { get; }

   /// <summary>Gets the deterministic lowercase SHA-256 hex digest over the snapshot metadata and sorted rates.</summary>
   public string FingerprintSha256Hex { get; }

   /// <summary>Gets the number of directional rate entries in this snapshot.</summary>
   public int Count { get; }

   /// <summary>Gets all directional FX rate entries sorted canonically.</summary>
   public ReadOnlySpan<FxRate> Rates { get; }

   /// <summary>Returns <see langword="true"/> when the snapshot has expired at <paramref name="utcNow"/>.</summary>
   public bool IsExpiredAt(DateTimeOffset utcNow);

   /// <summary>Attempts to find a direct quote for <paramref name="baseCurrency"/> to <paramref name="quoteCurrency"/>.</summary>
   public bool TryGetDirectRate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, out FxRate rate);
}
