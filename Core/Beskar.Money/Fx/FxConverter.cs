using System.Globalization;
using System.Numerics;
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

      if (options.Rounding is < MoneyRoundingMode.ToEven or > MoneyRoundingMode.ToNegativeInfinity)
      {
         throw new ArgumentOutOfRangeException(nameof(options), "Unsupported rounding mode.");
      }

      if (!amount.IsValid)
      {
         return new Result<FxConversionResult, MoneyError>(MoneyError.InvalidCurrency(amount.Currency));
      }

      if (!CurrencyRegistry.TryGetMetadata(targetCurrency, out var targetMeta))
      {
         return new Result<FxConversionResult, MoneyError>(MoneyError.InvalidCurrency(targetCurrency));
      }

      if (snapshot is not FxRateSnapshot)
      {
         if (string.IsNullOrWhiteSpace(snapshot.SnapshotId)
             || snapshot.Version <= 0
             || snapshot.ExpiresAtUtc.UtcTicks <= snapshot.AsOfUtc.UtcTicks
             || snapshot.Count <= 0
             || (snapshot.PivotCurrency != CurrencyCode.None && !CurrencyRegistry.IsDefined(snapshot.PivotCurrency)))
         {
            return new Result<FxConversionResult, MoneyError>(MoneyError.Create(
               MoneyErrorCode.FxSnapshotInvalid,
               "FX snapshot metadata is invalid.",
               amount.Currency,
               targetCurrency));
         }
      }

      if (!options.AllowExpiredSnapshot && (snapshot.IsExpiredAt(utcNow) || utcNow.UtcTicks >= snapshot.ExpiresAtUtc.UtcTicks))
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
      var rounded = ConvertExactRationalToInt64(
         amount.MinorUnits,
         sourceMeta.MinorUnitDigits,
         targetMeta.MinorUnitDigits,
         rateNumerator,
         rateDenominator,
         options.Rounding,
         targetCurrency);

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

   private static Result<long, MoneyError> ConvertExactRationalToInt64(
      long sourceMinorUnits,
      byte sourceDigits,
      byte targetDigits,
      decimal rateNumerator,
      decimal rateDenominator,
      MoneyRoundingMode rounding,
      CurrencyCode targetCurrency)
   {
      if (sourceMinorUnits == 0L)
      {
         return new Result<long, MoneyError>(0L);
      }

      if (rateNumerator == rateDenominator)
      {
         if (sourceDigits == targetDigits)
         {
            return new Result<long, MoneyError>(sourceMinorUnits);
         }

         if (targetDigits > sourceDigits)
         {
            var scaled = (Int128)sourceMinorUnits * PowerOf10Int128(targetDigits - sourceDigits);

            if (scaled < long.MinValue || scaled > long.MaxValue)
            {
               return new Result<long, MoneyError>(MoneyError.Overflow("FX conversion exceeded Int64 minor-unit bounds.", targetCurrency));
            }

            return new Result<long, MoneyError>((long)scaled);
         }

         var reduced = MoneyRounding.RoundRational(sourceMinorUnits, PowerOf10Int128(sourceDigits - targetDigits), rounding);
         return new Result<long, MoneyError>((long)reduced);
      }

      var numMantissa = ExtractPositiveMantissa(rateNumerator, out var numScale);
      var denMantissa = ExtractPositiveMantissa(rateDenominator, out var denScale);
      var netExp = denScale - numScale + (targetDigits - sourceDigits);

      try
      {
         Int128 numerator;
         Int128 denominator;

         if (netExp >= 0)
         {
            numerator = checked((Int128)sourceMinorUnits * numMantissa * PowerOf10Int128(netExp));
            denominator = denMantissa;
         }
         else
         {
            numerator = checked((Int128)sourceMinorUnits * numMantissa);
            denominator = checked(denMantissa * PowerOf10Int128(-netExp));
         }

         var rounded = MoneyRounding.RoundRational(numerator, denominator, rounding);

         if (rounded < long.MinValue || rounded > long.MaxValue)
         {
            return new Result<long, MoneyError>(MoneyError.Overflow("Rounded FX conversion exceeded Int64 minor-unit bounds.", targetCurrency));
         }

         return new Result<long, MoneyError>((long)rounded);
      }
      catch (OverflowException)
      {
         BigInteger bigNum;
         BigInteger bigDen;

         if (netExp >= 0)
         {
            bigNum = (BigInteger)sourceMinorUnits * (BigInteger)numMantissa * BigInteger.Pow(10, netExp);
            bigDen = (BigInteger)denMantissa;
         }
         else
         {
            bigNum = (BigInteger)sourceMinorUnits * (BigInteger)numMantissa;
            bigDen = (BigInteger)denMantissa * BigInteger.Pow(10, -netExp);
         }

         return RoundBigRationalToInt64(bigNum, bigDen, rounding, targetCurrency);
      }
   }

   private static Result<long, MoneyError> RoundBigRationalToInt64(
      BigInteger numerator,
      BigInteger denominator,
      MoneyRoundingMode rounding,
      CurrencyCode currency)
   {
      var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
      BigInteger rounded;

      if (remainder.IsZero)
      {
         rounded = quotient;
      }
      else
      {
         var isNegative = numerator.Sign < 0;
         var absRem = BigInteger.Abs(remainder);
         var complement = denominator - absRem;

         rounded = rounding switch
         {
            MoneyRoundingMode.TowardZero => quotient,
            MoneyRoundingMode.ToPositiveInfinity => isNegative ? quotient : quotient + BigInteger.One,
            MoneyRoundingMode.ToNegativeInfinity => isNegative ? quotient - BigInteger.One : quotient,
            MoneyRoundingMode.AwayFromZero => absRem >= complement
               ? (isNegative ? quotient - BigInteger.One : quotient + BigInteger.One)
               : quotient,
            MoneyRoundingMode.ToEven => absRem > complement || (absRem == complement && !quotient.IsEven)
               ? (isNegative ? quotient - BigInteger.One : quotient + BigInteger.One)
               : quotient,
            _ => throw new ArgumentOutOfRangeException(nameof(rounding), "Unsupported rounding mode.")
         };
      }

      if (rounded < long.MinValue || rounded > long.MaxValue)
      {
         return new Result<long, MoneyError>(MoneyError.Overflow("Rounded FX conversion exceeded Int64 minor-unit bounds.", currency));
      }

      return new Result<long, MoneyError>((long)rounded);
   }

   private static Int128 ExtractPositiveMantissa(decimal value, out int scale)
   {
      Span<int> bits = stackalloc int[4];
      decimal.GetBits(value, bits);

      var lo = (uint)bits[0];
      var mid = (uint)bits[1];
      var hi = (uint)bits[2];
      scale = (bits[3] >> 16) & 0x7F;

      var magnitude = ((UInt128)hi << 64) | ((UInt128)mid << 32) | lo;
      return (Int128)magnitude;
   }

   private static Int128 PowerOf10Int128(int exponent)
   {
      Int128 value = 1;

      for (var i = 0; i < exponent; i++)
      {
         value *= 10;
      }

      return value;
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
         if (!IsMatchingValidRate(direct, source, target))
         {
            return FailInvalidSnapshotRate(source, target, out rateNumerator, out rateDenominator, out effectiveRate, out wasInverted, out wasTriangulated, out pivotUsed, out error);
         }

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
         if (!IsMatchingValidRate(reverse, target, source))
         {
            return FailInvalidSnapshotRate(source, target, out rateNumerator, out rateDenominator, out effectiveRate, out wasInverted, out wasTriangulated, out pivotUsed, out error);
         }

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

         var leg1 = TryGetLegFraction(snapshot, source, pivot, allowInverse, out var num1, out var den1, out var leg1Invalid);

         if (leg1Invalid)
         {
            return FailInvalidSnapshotRate(source, target, out rateNumerator, out rateDenominator, out effectiveRate, out wasInverted, out wasTriangulated, out pivotUsed, out error);
         }

         if (leg1)
         {
            var leg2 = TryGetLegFraction(snapshot, pivot, target, allowInverse, out var num2, out var den2, out var leg2Invalid);

            if (leg2Invalid)
            {
               return FailInvalidSnapshotRate(source, target, out rateNumerator, out rateDenominator, out effectiveRate, out wasInverted, out wasTriangulated, out pivotUsed, out error);
            }

            if (leg2)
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

   private static bool IsMatchingValidRate(FxRate rate, CurrencyCode expectedBase, CurrencyCode expectedQuote)
      => rate.IsValid && rate.BaseCurrency == expectedBase && rate.QuoteCurrency == expectedQuote;

   private static bool FailInvalidSnapshotRate(
      CurrencyCode source,
      CurrencyCode target,
      out decimal rateNumerator,
      out decimal rateDenominator,
      out decimal effectiveRate,
      out bool wasInverted,
      out bool wasTriangulated,
      out CurrencyCode pivotUsed,
      out MoneyError error)
   {
      rateNumerator = 0m;
      rateDenominator = 1m;
      effectiveRate = 0m;
      wasInverted = false;
      wasTriangulated = false;
      pivotUsed = CurrencyCode.None;
      error = MoneyError.Create(
         MoneyErrorCode.FxSnapshotInvalid,
         $"FX snapshot returned an invalid or mismatched rate entry for '{source.ToFastString()}/{target.ToFastString()}'.",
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
      out decimal denominator,
      out bool invalidRate)
   {
      invalidRate = false;

      if (snapshot.TryGetDirectRate(from, to, out var direct))
      {
         if (!IsMatchingValidRate(direct, from, to))
         {
            numerator = 0m;
            denominator = 1m;
            invalidRate = true;
            return false;
         }

         numerator = direct.Rate;
         denominator = 1m;
         return true;
      }

      if (allowInverse && snapshot.TryGetDirectRate(to, from, out var reverse))
      {
         if (!IsMatchingValidRate(reverse, to, from))
         {
            numerator = 0m;
            denominator = 1m;
            invalidRate = true;
            return false;
         }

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
