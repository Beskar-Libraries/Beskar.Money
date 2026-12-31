using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;

namespace Beskar.Money.Fx;

/// <summary>
/// Validating builder producing an immutable, canonically sorted <see cref="FxRateSnapshot"/>.
/// </summary>
public sealed class FxRateSnapshotBuilder
{
   private readonly string _snapshotId;
   private readonly long _version;
   private readonly string _source;
   private readonly DateTimeOffset _asOfUtc;
   private readonly DateTimeOffset _expiresAtUtc;
   private readonly CurrencyCode _pivotCurrency;
   private readonly List<FxRate> _rates = [];
   private MoneyError? _firstError;

   /// <summary>Initializes a new <see cref="FxRateSnapshotBuilder"/>.</summary>
   public FxRateSnapshotBuilder(
      string snapshotId,
      long version,
      string source,
      DateTimeOffset asOfUtc,
      DateTimeOffset expiresAtUtc,
      CurrencyCode pivotCurrency = CurrencyCode.EUR)
   {
      _snapshotId = snapshotId;
      _version = version;
      _source = source;
      _asOfUtc = asOfUtc;
      _expiresAtUtc = expiresAtUtc;
      _pivotCurrency = pivotCurrency;
   }

   /// <summary>Adds a directional exchange rate to the snapshot.</summary>
   public FxRateSnapshotBuilder AddRate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, decimal rate)
   {
      var created = FxRate.TryCreate(baseCurrency, quoteCurrency, rate);

      if (created.HasValue)
      {
         _rates.Add(created.Success);
      }
      else
      {
         _firstError ??= created.Error;
      }

      return this;
   }

   /// <summary>Adds a pre-validated <see cref="FxRate"/> to the snapshot.</summary>
   public FxRateSnapshotBuilder AddRate(FxRate rate)
   {
      if (!rate.IsValid)
      {
         _firstError ??= MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "Cannot add an uninitialized FX rate to a snapshot.");
         return this;
      }

      _rates.Add(rate);
      return this;
   }

   /// <summary>Adds a batch of rates to the snapshot.</summary>
   public FxRateSnapshotBuilder AddRates(ReadOnlySpan<FxRate> rates)
   {
      for (var i = 0; i < rates.Length; i++)
      {
         AddRate(rates[i]);
      }

      return this;
   }

   /// <summary>Validates, sorts canonically, and seals an immutable <see cref="FxRateSnapshot"/>.</summary>
   public Result<FxRateSnapshot, MoneyError> TryBuild()
   {
      if (_firstError.HasValue)
      {
         return new Result<FxRateSnapshot, MoneyError>(_firstError.Value);
      }

      if (string.IsNullOrWhiteSpace(_snapshotId))
      {
         return new Result<FxRateSnapshot, MoneyError>(MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "SnapshotId cannot be empty."));
      }

      if (string.IsNullOrWhiteSpace(_source))
      {
         return new Result<FxRateSnapshot, MoneyError>(MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "Source cannot be empty."));
      }

      if (_version <= 0)
      {
         return new Result<FxRateSnapshot, MoneyError>(MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "Snapshot version must be strictly positive."));
      }

      if (_expiresAtUtc.UtcTicks <= _asOfUtc.UtcTicks)
      {
         return new Result<FxRateSnapshot, MoneyError>(MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "Snapshot ExpiresAtUtc must be strictly later than AsOfUtc."));
      }

      if (_pivotCurrency != CurrencyCode.None && !CurrencyRegistry.IsDefined(_pivotCurrency))
      {
         return new Result<FxRateSnapshot, MoneyError>(MoneyError.InvalidCurrency(_pivotCurrency));
      }

      if (_rates.Count == 0)
      {
         return new Result<FxRateSnapshot, MoneyError>(MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX rate snapshot must contain at least one rate."));
      }

      var count = _rates.Count;
      var keys = new uint[count];
      var sortedRates = new FxRate[count];

      for (var i = 0; i < count; i++)
      {
         var r = _rates[i];
         keys[i] = FxRateSnapshot.PackPairKey(r.BaseCurrency, r.QuoteCurrency);
         sortedRates[i] = r;
      }

      Array.Sort(keys, sortedRates);

      for (var i = 1; i < count; i++)
      {
         if (keys[i] == keys[i - 1])
         {
            var dup = sortedRates[i];
            return new Result<FxRateSnapshot, MoneyError>(MoneyError.Create(
               MoneyErrorCode.FxSnapshotInvalid,
               $"Duplicate FX pair '{dup.BaseCurrency.ToFastString()}/{dup.QuoteCurrency.ToFastString()}' in snapshot.",
               dup.BaseCurrency,
               dup.QuoteCurrency));
         }
      }

      return new Result<FxRateSnapshot, MoneyError>(new FxRateSnapshot(
         _snapshotId.Trim(),
         _version,
         _source.Trim(),
         _asOfUtc,
         _expiresAtUtc,
         _pivotCurrency,
         keys,
         sortedRates));
   }

   /// <summary>Builds the immutable snapshot or throws <see cref="InvalidOperationException"/> on validation failure.</summary>
   public FxRateSnapshot Build()
   {
      var result = TryBuild();

      if (result.HasValue)
      {
         return result.Success;
      }

      throw new InvalidOperationException(result.Error.Message);
   }
}
