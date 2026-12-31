using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Deterministic integer-boundary rounding helpers for fixed-point monetary conversions and basis-point ratios.
/// </summary>
public static class MoneyRounding
{
   /// <summary>Rounds a <see cref="decimal"/> value to a 64-bit signed integer minor-unit count using <paramref name="mode"/>.</summary>
   public static Result<long, MoneyError> TryRoundToInt64(
      decimal value,
      MoneyRoundingMode mode,
      CurrencyCode currency = CurrencyCode.None)
   {
      try
      {
         var rounded = RoundDecimal(value, mode);

         if (rounded < long.MinValue || rounded > long.MaxValue)
         {
            return new Result<long, MoneyError>(MoneyError.Overflow("Rounded monetary value exceeded Int64 minor-unit bounds.", currency));
         }

         return new Result<long, MoneyError>(decimal.ToInt64(rounded));
      }
      catch (OverflowException)
      {
         return new Result<long, MoneyError>(MoneyError.Overflow("Monetary rounding overflowed decimal range.", currency));
      }
   }

   /// <summary>Rounds a <see cref="decimal"/> value to a 128-bit signed integer minor-unit count using <paramref name="mode"/>.</summary>
   public static Result<Int128, MoneyError> TryRoundToInt128(
      decimal value,
      MoneyRoundingMode mode,
      CurrencyCode currency = CurrencyCode.None)
   {
      try
      {
         var rounded = RoundDecimal(value, mode);
         var result = (Int128)rounded;
         return new Result<Int128, MoneyError>(result);
      }
      catch (OverflowException)
      {
         return new Result<Int128, MoneyError>(MoneyError.Overflow("Monetary rounding overflowed Int128 minor-unit range.", currency));
      }
   }

   /// <summary>Rounds an exact rational ratio <paramref name="numerator"/> / <paramref name="denominator"/> to a 128-bit integer without floating-point drift or overflow.</summary>
   public static Int128 RoundRational(Int128 numerator, Int128 denominator, MoneyRoundingMode mode)
   {
      if (denominator <= 0)
      {
         throw new ArgumentOutOfRangeException(nameof(denominator), "Denominator must be strictly positive.");
      }

      var quotient = numerator / denominator;
      var remainder = numerator % denominator;

      if (remainder == 0)
      {
         return quotient;
      }

      var isNegative = numerator < 0;
      var absRem = remainder < 0 ? -remainder : remainder;
      var complement = denominator - absRem;

      return mode switch
      {
         MoneyRoundingMode.TowardZero => quotient,
         MoneyRoundingMode.ToPositiveInfinity => isNegative ? quotient : checked(quotient + 1),
         MoneyRoundingMode.ToNegativeInfinity => isNegative ? checked(quotient - 1) : quotient,
         MoneyRoundingMode.AwayFromZero => absRem >= complement
            ? (isNegative ? checked(quotient - 1) : checked(quotient + 1))
            : quotient,
         MoneyRoundingMode.ToEven => absRem > complement || (absRem == complement && (quotient & 1) != 0)
            ? (isNegative ? checked(quotient - 1) : checked(quotient + 1))
            : quotient,
         _ => throw new ArgumentOutOfRangeException(nameof(mode), "Unsupported rounding mode.")
      };
   }

   /// <summary>Rounds a <see cref="decimal"/> to an integral decimal using <paramref name="mode"/>.</summary>
   public static decimal RoundDecimal(decimal value, MoneyRoundingMode mode)
      => mode switch
      {
         MoneyRoundingMode.ToEven => decimal.Round(value, 0, MidpointRounding.ToEven),
         MoneyRoundingMode.AwayFromZero => decimal.Round(value, 0, MidpointRounding.AwayFromZero),
         MoneyRoundingMode.TowardZero => decimal.Truncate(value),
         MoneyRoundingMode.ToPositiveInfinity => decimal.Ceiling(value),
         MoneyRoundingMode.ToNegativeInfinity => decimal.Floor(value),
         _ => throw new ArgumentOutOfRangeException(nameof(mode), "Unsupported rounding mode.")
      };
}
