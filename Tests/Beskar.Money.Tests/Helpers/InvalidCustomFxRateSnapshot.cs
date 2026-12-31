using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Tests.Helpers;

public sealed class InvalidCustomFxRateSnapshot : IFxRateSnapshot
{
   private readonly FxRate[] _rates;

   public InvalidCustomFxRateSnapshot(
      string snapshotId,
      long version,
      DateTimeOffset asOfUtc,
      DateTimeOffset expiresAtUtc,
      FxRate[] rates)
   {
      SnapshotId = snapshotId;
      Version = version;
      AsOfUtc = asOfUtc;
      ExpiresAtUtc = expiresAtUtc;
      _rates = rates;
   }

   public string SnapshotId { get; }

   public long Version { get; }

   public string Source => "Custom";

   public DateTimeOffset AsOfUtc { get; }

   public DateTimeOffset ExpiresAtUtc { get; }

   public CurrencyCode PivotCurrency => CurrencyCode.None;

   public string FingerprintSha256Hex => "0000";

   public int Count => _rates.Length;

   public ReadOnlySpan<FxRate> Rates => _rates;

   public bool IsExpiredAt(DateTimeOffset utcNow) => utcNow.UtcTicks >= ExpiresAtUtc.UtcTicks;

   public bool TryGetDirectRate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, out FxRate rate)
   {
      rate = default;
      return false;
   }
}
