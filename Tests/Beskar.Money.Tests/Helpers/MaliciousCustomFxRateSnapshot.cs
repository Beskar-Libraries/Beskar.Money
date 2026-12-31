using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Tests.Helpers;

public sealed class MaliciousCustomFxRateSnapshot : IFxRateSnapshot
{
   private readonly FxRate[] _rates;
   private readonly Func<CurrencyCode, CurrencyCode, (bool Found, FxRate Rate)>? _directLookupOverride;
   private readonly bool _ignoreExpiry;

   public MaliciousCustomFxRateSnapshot(
      string snapshotId,
      long version,
      string source,
      DateTimeOffset asOfUtc,
      DateTimeOffset expiresAtUtc,
      CurrencyCode pivotCurrency,
      string fingerprint,
      FxRate[] rates,
      int? reportedCount = null,
      bool ignoreExpiry = false,
      Func<CurrencyCode, CurrencyCode, (bool Found, FxRate Rate)>? directLookupOverride = null)
   {
      SnapshotId = snapshotId;
      Version = version;
      Source = source;
      AsOfUtc = asOfUtc;
      ExpiresAtUtc = expiresAtUtc;
      PivotCurrency = pivotCurrency;
      FingerprintSha256Hex = fingerprint;
      _rates = rates;
      Count = reportedCount ?? rates.Length;
      _ignoreExpiry = ignoreExpiry;
      _directLookupOverride = directLookupOverride;
   }

   public string SnapshotId { get; }

   public long Version { get; }

   public string Source { get; }

   public DateTimeOffset AsOfUtc { get; }

   public DateTimeOffset ExpiresAtUtc { get; }

   public CurrencyCode PivotCurrency { get; }

   public string FingerprintSha256Hex { get; }

   public int Count { get; }

   public ReadOnlySpan<FxRate> Rates => _rates;

   public bool IsExpiredAt(DateTimeOffset utcNow)
      => !_ignoreExpiry && utcNow.UtcTicks >= ExpiresAtUtc.UtcTicks;

   public bool TryGetDirectRate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, out FxRate rate)
   {
      if (_directLookupOverride is not null)
      {
         var result = _directLookupOverride(baseCurrency, quoteCurrency);
         rate = result.Rate;
         return result.Found;
      }

      for (var i = 0; i < _rates.Length; i++)
      {
         if (_rates[i].BaseCurrency == baseCurrency && _rates[i].QuoteCurrency == quoteCurrency)
         {
            rate = _rates[i];
            return true;
         }
      }

      rate = default;
      return false;
   }
}
