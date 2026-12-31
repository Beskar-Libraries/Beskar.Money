using System.Globalization;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;
using Beskar.Money.Observers;

namespace Beskar.Money.Fx;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Deterministic fixed-point currency converter executing against immutable <see cref="IFxRateSnapshot"/> instances with direct, inverse, and pivot-triangulated lookup.
/// </summary>
public sealed class FxConverter : IFxConverter
{
   private readonly IFxRateStore _store;
   private readonly TimeProvider _timeProvider;
   private readonly MoneyObserverDispatcher _dispatcher;

   /// <summary>Initializes a new <see cref="FxConverter"/>.</summary>
   public FxConverter(
      IFxRateStore store,
      TimeProvider? timeProvider = null,
      MoneyObserverDispatcher? dispatcher = null)
   {
      ArgumentNullException.ThrowIfNull(store);
      _store = store;
      _timeProvider = timeProvider ?? TimeProvider.System;
      _dispatcher = dispatcher ?? new MoneyObserverDispatcher();
   }

   /// <inheritdoc />
   public ValueTask<Result<FxConversionResult, MoneyError>> ConvertAsync(
      Money amount,
      CurrencyCode targetCurrency,
      FxConversionOptions? options = null,
      CancellationToken ct = default)
   {
      var snapshot = _store.GetCurrentSnapshot();

      if (snapshot is null)
      {
         var error = MoneyError.Create(
            MoneyErrorCode.FxRateNotFound,
            "No active FX rate snapshot is published in the store.",
            amount.Currency,
            targetCurrency);

         if (!_dispatcher.HasObservers)
         {
            return ValueTask.FromResult(new Result<FxConversionResult, MoneyError>(error));
         }

         return EmitAndFailAsync(amount, targetCurrency, null, options, error, ct);
      }

      return ConvertAsync(amount, targetCurrency, snapshot, options, ct);
   }

   /// <inheritdoc />
   public async ValueTask<Result<FxConversionResult, MoneyError>> ConvertAsync(
      Money amount,
      CurrencyCode targetCurrency,
      IFxRateSnapshot snapshot,
      FxConversionOptions? options = null,
      CancellationToken ct = default)
   {
      ArgumentNullException.ThrowIfNull(snapshot);

      var effectiveOptions = options ?? FxConversionOptions.Default;
      var utcNow = _timeProvider.GetUtcNow();
      var result = ConvertCore(amount, targetCurrency, snapshot, effectiveOptions, utcNow);

      if (!_dispatcher.HasObservers)
      {
         return result;
      }

      if (result.HasValue)
      {
         var converted = result.Success;

         await _dispatcher.DispatchAsync(
            new MoneyEvent(
               TimestampUtc: utcNow,
               Operation: MoneyOperationKind.FxConversion,
               Succeeded: true,
               SourceCurrency: amount.Currency,
               TargetCurrency: targetCurrency,
               SourceMinorUnits: amount.MinorUnits,
               TargetMinorUnits: converted.Converted.MinorUnits,
               SnapshotId: snapshot.SnapshotId,
               SnapshotVersion: snapshot.Version,
               SnapshotFingerprint: snapshot.FingerprintSha256Hex,
               ActorId: effectiveOptions.ActorId),
            ct).ConfigureAwait(false);

         return result;
      }

      await _dispatcher.DispatchAsync(
         new MoneyEvent(
            TimestampUtc: utcNow,
            Operation: MoneyOperationKind.FxConversion,
            Succeeded: false,
            ErrorCode: result.Error.Code,
            ErrorMessage: result.Error.Message,
            SourceCurrency: amount.Currency,
            TargetCurrency: targetCurrency,
            SourceMinorUnits: amount.MinorUnits,
            SnapshotId: snapshot.SnapshotId,
            SnapshotVersion: snapshot.Version,
            SnapshotFingerprint: snapshot.FingerprintSha256Hex,
            ActorId: effectiveOptions.ActorId),
         ct).ConfigureAwait(false);

      return result;
   }

   /// <summary>Synchronous, allocation-free conversion core against an explicit immutable <paramref name="snapshot"/>.</summary>
   public static Result<FxConversionResult, MoneyError> ConvertCore(
      Money amount,
      CurrencyCode targetCurrency,
      IFxRateSnapshot snapshot,
      FxConversionOptions options,
      DateTimeOffset utcNow)
   {
      ArgumentNullException.ThrowIfNull(snapshot);

      if (!amount.IsValid)
      {
         return new Result<FxConversionResult, MoneyError>(MoneyError.InvalidCurrency(amount.Currency));
      }

      if (!CurrencyRegistry.TryGetMetadata(targetCurrency, out var targetMeta))
      {
         return new Result<FxConversionResult, MoneyError>(MoneyError.InvalidCurrency(targetCurrency));
      }

      if (!options.AllowExpiredSnapshot && snapshot.IsExpiredAt(utcNow))
      {
         return new Result<FxConversionResult, MoneyError>(MoneyError.Create(
            MoneyErrorCode.FxSnapshotExpired,
            $"FX snapshot '{snapshot.SnapshotId}' (v{snapshot.Version.ToString(CultureInfo.InvariantCulture)}) expired at {snapshot.ExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture)}.",
            amount.Currency,
            targetCurrency));
      }

      if (amount.Currency == targetCurrency)
      {
         return new Result<FxConversionResult, MoneyError>(new FxConversionResult(
            Source: amount,
            Converted: amount,
            EffectiveRate: 1m,
            WasInverted: false,
            WasTriangulated: false,
            PivotUsed: CurrencyCode.None,
            SnapshotId: snapshot.SnapshotId,
            SnapshotVersion: snapshot.Version,
            SnapshotAsOfUtc: snapshot.AsOfUtc));
      }

      if (!TryResolveRatePath(
             snapshot,
             amount.Currency,
             targetCurrency,
             options.AllowInverse,
             options.AllowTriangulation,
             out var rateNumerator,
             out var rateDenominator,
             out var effectiveRate,
             out var wasInverted,
             out var wasTriangulated,
             out var pivotUsed,
             out var resolveError))
      {
         return new Result<FxConversionResult, MoneyError>(resolveError);
      }

      var sourceMeta = CurrencyRegistry.GetMetadata(amount.Currency);
      decimal targetMinorDecimal;

      try
      {
         targetMinorDecimal = ComputeExactTargetMinorDecimal(
            amount.MinorUnits,
            sourceMeta.MinorUnitFactor,
            targetMeta.MinorUnitFactor,
            rateNumerator,
            rateDenominator,
            effectiveRate);
      }
      catch (OverflowException)
      {
         return new Result<FxConversionResult, MoneyError>(MoneyError.Overflow(
            "FX conversion overflowed decimal calculation range.",
            targetCurrency));
      }

      var rounded = MoneyRounding.TryRoundToInt64(targetMinorDecimal, options.Rounding, targetCurrency);

      if (rounded.Failed)
      {
         return new Result<FxConversionResult, MoneyError>(rounded.Error);
      }

      return new Result<FxConversionResult, MoneyError>(new FxConversionResult(
         Source: amount,
         Converted: new Money(rounded.Success, targetCurrency),
         EffectiveRate: effectiveRate,
         WasInverted: wasInverted,
         WasTriangulated: wasTriangulated,
         PivotUsed: pivotUsed,
         SnapshotId: snapshot.SnapshotId,
         SnapshotVersion: snapshot.Version,
         SnapshotAsOfUtc: snapshot.AsOfUtc));
   }

   private static decimal ComputeExactTargetMinorDecimal(
      long sourceMinorUnits,
      long sourceFactor,
      long targetFactor,
      decimal rateNumerator,
      decimal rateDenominator,
      decimal effectiveRate)
   {
      if (rateNumerator == rateDenominator)
      {
         if (sourceFactor == targetFactor)
         {
            return sourceMinorUnits;
         }

         return targetFactor > sourceFactor
            ? (decimal)sourceMinorUnits * (targetFactor / sourceFactor)
            : (decimal)sourceMinorUnits / (sourceFactor / targetFactor);
      }

      try
      {
         if (sourceFactor == targetFactor)
         {
            return (decimal)sourceMinorUnits * rateNumerator / rateDenominator;
         }

         if (targetFactor > sourceFactor)
         {
            var scaleUp = targetFactor / sourceFactor;
            return (decimal)sourceMinorUnits * rateNumerator * scaleUp / rateDenominator;
         }

         var scaleDown = sourceFactor / targetFactor;
         return (decimal)sourceMinorUnits * rateNumerator / (rateDenominator * scaleDown);
      }
      catch (OverflowException)
      {
         var sourceMajor = sourceFactor == 1L
            ? (decimal)sourceMinorUnits
            : (decimal)sourceMinorUnits / sourceFactor;

         return sourceMajor * effectiveRate * targetFactor;
      }
   }

   private static bool TryResolveRatePath(
      IFxRateSnapshot snapshot,
      CurrencyCode source,
      CurrencyCode target,
      bool allowInverse,
      bool allowTriangulation,
      out decimal rateNumerator,
      out decimal rateDenominator,
      out decimal effectiveRate,
      out bool wasInverted,
      out bool wasTriangulated,
      out CurrencyCode pivotUsed,
      out MoneyError error)
   {
      if (snapshot.TryGetDirectRate(source, target, out var direct))
      {
         rateNumerator = direct.Rate;
         rateDenominator = 1m;
         effectiveRate = direct.Rate;
         wasInverted = false;
         wasTriangulated = false;
         pivotUsed = CurrencyCode.None;
         error = default;
         return true;
      }

      if (allowInverse && snapshot.TryGetDirectRate(target, source, out var reverse))
      {
         var inverted = reverse.TryInvert();

         if (inverted.HasValue)
         {
            rateNumerator = 1m;
            rateDenominator = reverse.Rate;
            effectiveRate = inverted.Success.Rate;
            wasInverted = true;
            wasTriangulated = false;
            pivotUsed = CurrencyCode.None;
            error = default;
            return true;
         }

         rateNumerator = 0m;
         rateDenominator = 1m;
         effectiveRate = 0m;
         wasInverted = false;
         wasTriangulated = false;
         pivotUsed = CurrencyCode.None;
         error = inverted.Error;
         return false;
      }

      if (allowTriangulation
          && snapshot.PivotCurrency != CurrencyCode.None
          && snapshot.PivotCurrency != source
          && snapshot.PivotCurrency != target)
      {
         var pivot = snapshot.PivotCurrency;

         if (TryGetLegFraction(snapshot, source, pivot, allowInverse, out var num1, out var den1)
             && TryGetLegFraction(snapshot, pivot, target, allowInverse, out var num2, out var den2))
         {
            try
            {
               rateNumerator = num1 * num2;
               rateDenominator = den1 * den2;
               effectiveRate = rateNumerator == rateDenominator ? 1m : rateNumerator / rateDenominator;

               if (effectiveRate <= 0m)
               {
                  rateNumerator = 0m;
                  rateDenominator = 1m;
                  effectiveRate = 0m;
                  wasInverted = false;
                  wasTriangulated = false;
                  pivotUsed = CurrencyCode.None;
                  error = MoneyError.Overflow("Triangulated FX rate underflowed decimal range.", target);
                  return false;
               }

               wasInverted = false;
               wasTriangulated = true;
               pivotUsed = pivot;
               error = default;
               return true;
            }
            catch (OverflowException)
            {
               rateNumerator = 0m;
               rateDenominator = 1m;
               effectiveRate = 0m;
               wasInverted = false;
               wasTriangulated = false;
               pivotUsed = CurrencyCode.None;
               error = MoneyError.Overflow("Triangulated FX rate overflowed decimal range.", target);
               return false;
            }
         }
      }

      rateNumerator = 0m;
      rateDenominator = 1m;
      effectiveRate = 0m;
      wasInverted = false;
      wasTriangulated = false;
      pivotUsed = CurrencyCode.None;
      error = MoneyError.Create(
         MoneyErrorCode.FxRateNotFound,
         $"No FX rate available for '{source.ToFastString()}/{target.ToFastString()}' in snapshot '{snapshot.SnapshotId}'.",
         source,
         target);

      return false;
   }

   private static bool TryGetLegFraction(
      IFxRateSnapshot snapshot,
      CurrencyCode from,
      CurrencyCode to,
      bool allowInverse,
      out decimal numerator,
      out decimal denominator)
   {
      if (snapshot.TryGetDirectRate(from, to, out var direct))
      {
         numerator = direct.Rate;
         denominator = 1m;
         return true;
      }

      if (allowInverse && snapshot.TryGetDirectRate(to, from, out var reverse))
      {
         numerator = 1m;
         denominator = reverse.Rate;
         return true;
      }

      numerator = 0m;
      denominator = 1m;
      return false;
   }

   private async ValueTask<Result<FxConversionResult, MoneyError>> EmitAndFailAsync(
      Money amount,
      CurrencyCode targetCurrency,
      IFxRateSnapshot? snapshot,
      FxConversionOptions? options,
      MoneyError error,
      CancellationToken ct)
   {
      await _dispatcher.DispatchAsync(
         new MoneyEvent(
            TimestampUtc: _timeProvider.GetUtcNow(),
            Operation: MoneyOperationKind.FxConversion,
            Succeeded: false,
            ErrorCode: error.Code,
            ErrorMessage: error.Message,
            SourceCurrency: amount.Currency,
            TargetCurrency: targetCurrency,
            SourceMinorUnits: amount.MinorUnits,
            SnapshotId: snapshot?.SnapshotId,
            SnapshotVersion: snapshot?.Version ?? 0,
            SnapshotFingerprint: snapshot?.FingerprintSha256Hex,
            ActorId: options?.ActorId),
         ct).ConfigureAwait(false);

      return new Result<FxConversionResult, MoneyError>(error);
   }
}
