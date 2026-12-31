using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Registry;
using Beskar.Money.Contracts.Serialization;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Blittable 16-byte fixed-point monetary value storing exact 64-bit integer minor units paired with an ISO 4217 <see cref="CurrencyCode"/>.
/// </summary>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(MoneyJsonConverter))]
public readonly record struct Money :
   IComparable<Money>,
   ISpanFormattable,
   IUtf8SpanFormattable,
   ISpanParsable<Money>,
   IUtf8SpanParsable<Money>
{
   /// <summary>Gets the exact signed minor-unit count (for example, cents for EUR/USD or yen for JPY).</summary>
   public long MinorUnits { get; }

   /// <summary>Gets the ISO 4217 currency code.</summary>
   public CurrencyCode Currency { get; }

   /// <summary>Initializes a new <see cref="Money"/> value from exact minor units and a validated ISO 4217 currency.</summary>
   public Money(long minorUnits, CurrencyCode currency)
   {
      if (!CurrencyRegistry.IsDefined(currency))
      {
         throw new InvalidCurrencyException(currency, nameof(currency));
      }

      MinorUnits = minorUnits;
      Currency = currency;
   }

   /// <summary>Gets whether this value has a defined ISO 4217 currency.</summary>
   public bool IsValid => CurrencyRegistry.IsDefined(Currency);

   /// <summary>Gets whether the minor-unit amount is zero.</summary>
   public bool IsZero => MinorUnits == 0;

   /// <summary>Gets whether the minor-unit amount is strictly greater than zero.</summary>
   public bool IsPositive => MinorUnits > 0;

   /// <summary>Gets whether the minor-unit amount is strictly less than zero.</summary>
   public bool IsNegative => MinorUnits < 0;

   /// <summary>Gets the ISO 4217 metadata for this currency.</summary>
   public CurrencyMetadata Metadata => CurrencyRegistry.GetMetadata(Currency);

   private string DebuggerDisplay => IsValid
      ? ToString("G", CultureInfo.InvariantCulture)
      : $"Uninitialized ({MinorUnits.ToString(CultureInfo.InvariantCulture)}, {Currency.ToFastString()})";

   /// <summary>Creates a zero-valued <see cref="Money"/> in <paramref name="currency"/>.</summary>
   public static Money Zero(CurrencyCode currency) => new(0, currency);

   /// <summary>Creates a <see cref="Money"/> directly from exact minor units.</summary>
   public static Money FromMinor(long minorUnits, CurrencyCode currency) => new(minorUnits, currency);

   /// <summary>Attempts to create a <see cref="Money"/> directly from minor units without throwing.</summary>
   public static Result<Money, MoneyError> TryFromMinor(long minorUnits, CurrencyCode currency)
   {
      if (!CurrencyRegistry.IsDefined(currency))
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      return new Result<Money, MoneyError>(new Money(minorUnits, currency));
   }

   /// <summary>Creates a <see cref="Money"/> from a major-unit <see cref="decimal"/> using explicit rounding.</summary>
   public static Money FromMajor(
      decimal majorAmount,
      CurrencyCode currency,
      MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      var result = TryFromMajor(majorAmount, currency, rounding);

      if (result.HasValue)
      {
         return result.Success;
      }

      if (result.Error.Code == MoneyErrorCode.InvalidCurrency)
      {
         throw new InvalidCurrencyException(currency, nameof(currency));
      }

      throw new OverflowException(result.Error.Message);
   }

   /// <summary>Attempts to create a <see cref="Money"/> from a major-unit <see cref="decimal"/> using explicit rounding.</summary>
   public static Result<Money, MoneyError> TryFromMajor(
      decimal majorAmount,
      CurrencyCode currency,
      MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      if (!CurrencyRegistry.TryGetMetadata(currency, out var meta))
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      MoneyRounding.ValidateMode(rounding);

      var signedMantissa = MoneyRounding.ExtractSignedMantissa(majorAmount, out var scale);
      Int128 rounded;

      if (scale <= meta.MinorUnitDigits)
      {
         rounded = signedMantissa * MoneyRounding.PowerOf10Int128(meta.MinorUnitDigits - scale);
      }
      else
      {
         var denominator = MoneyRounding.PowerOf10Int128(scale - meta.MinorUnitDigits);
         rounded = MoneyRounding.RoundRational(signedMantissa, denominator, rounding);
      }

      if (rounded < long.MinValue || rounded > long.MaxValue)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Rounded monetary value exceeded Int64 minor-unit bounds.", currency));
      }

      return new Result<Money, MoneyError>(new Money((long)rounded, currency));
   }

   /// <summary>Attempts to create a <see cref="Money"/> from a major-unit <see cref="decimal"/>, failing if sub-minor precision would be lost.</summary>
   public static Result<Money, MoneyError> TryFromMajorExact(decimal majorAmount, CurrencyCode currency)
   {
      if (!CurrencyRegistry.TryGetMetadata(currency, out var meta))
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      var signedMantissa = MoneyRounding.ExtractSignedMantissa(majorAmount, out var scale);
      Int128 exact;

      if (scale <= meta.MinorUnitDigits)
      {
         exact = signedMantissa * MoneyRounding.PowerOf10Int128(meta.MinorUnitDigits - scale);
      }
      else
      {
         var denominator = MoneyRounding.PowerOf10Int128(scale - meta.MinorUnitDigits);

         if (signedMantissa % denominator != 0)
         {
            return new Result<Money, MoneyError>(MoneyError.PrecisionLoss(
               $"Amount '{majorAmount.ToString(CultureInfo.InvariantCulture)}' exceeds the {meta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)} minor-unit digits of '{currency.ToFastString()}'.",
               currency));
         }

         exact = signedMantissa / denominator;
      }

      if (exact < long.MinValue || exact > long.MaxValue)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Exact major amount exceeded Int64 minor-unit bounds.", currency));
      }

      return new Result<Money, MoneyError>(new Money((long)exact, currency));
   }

   /// <summary>Converts this monetary value to an exact major-unit <see cref="decimal"/>.</summary>
   public decimal ToMajorDecimal()
   {
      var meta = CurrencyRegistry.GetMetadata(Currency);
      return meta.MinorUnitFactor == 1L ? MinorUnits : (decimal)MinorUnits / meta.MinorUnitFactor;
   }

   /// <summary>Widens this 64-bit <see cref="Money"/> losslessly into a 128-bit <see cref="BigMoney"/>.</summary>
   public BigMoney ToBigMoney() => new(MinorUnits, Currency);

   /// <summary>Attempts to add <paramref name="other"/> in the same currency with checked overflow handling.</summary>
   public Result<Money, MoneyError> TryAdd(Money other)
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (!other.IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(other.Currency));
      }

      if (Currency != other.Currency)
      {
         return new Result<Money, MoneyError>(MoneyError.CurrencyMismatch(Currency, other.Currency));
      }

      try
      {
         return new Result<Money, MoneyError>(new Money(checked(MinorUnits + other.MinorUnits), Currency));
      }
      catch (OverflowException)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Monetary addition overflowed Int64 minor units.", Currency));
      }
   }

   /// <summary>Attempts to subtract <paramref name="other"/> in the same currency with checked overflow handling.</summary>
   public Result<Money, MoneyError> TrySubtract(Money other)
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (!other.IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(other.Currency));
      }

      if (Currency != other.Currency)
      {
         return new Result<Money, MoneyError>(MoneyError.CurrencyMismatch(Currency, other.Currency));
      }

      try
      {
         return new Result<Money, MoneyError>(new Money(checked(MinorUnits - other.MinorUnits), Currency));
      }
      catch (OverflowException)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Monetary subtraction overflowed Int64 minor units.", Currency));
      }
   }

   /// <summary>Attempts to negate this value with checked handling for <see cref="long.MinValue"/>.</summary>
   public Result<Money, MoneyError> TryNegate()
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (MinorUnits == long.MinValue)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Cannot negate long.MinValue minor units.", Currency));
      }

      return new Result<Money, MoneyError>(new Money(-MinorUnits, Currency));
   }

   /// <summary>Attempts to compute the absolute value with checked handling for <see cref="long.MinValue"/>.</summary>
   public Result<Money, MoneyError> TryAbs()
      => MinorUnits < 0
         ? TryNegate()
         : (IsValid ? new Result<Money, MoneyError>(this) : new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency)));

   /// <summary>Returns the absolute monetary value or throws on overflow.</summary>
   public Money Abs()
   {
      var result = TryAbs();

      if (result.HasValue)
      {
         return result.Success;
      }

      throw result.Error.Code == MoneyErrorCode.InvalidCurrency
         ? new InvalidCurrencyException(Currency)
         : new OverflowException(result.Error.Message);
   }

   /// <summary>Attempts to multiply by an exact 64-bit integer factor.</summary>
   public Result<Money, MoneyError> TryMultiply(long factor)
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      try
      {
         return new Result<Money, MoneyError>(new Money(checked(MinorUnits * factor), Currency));
      }
      catch (OverflowException)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Monetary integer multiplication overflowed Int64 minor units.", Currency));
      }
   }

   /// <summary>Attempts to multiply by a <see cref="decimal"/> factor using explicit rounding.</summary>
   public Result<Money, MoneyError> TryMultiply(decimal factor, MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      MoneyRounding.ValidateMode(rounding);

      var mantissa = MoneyRounding.ExtractSignedMantissa(factor, out var scale);

      if (MinorUnits == 0 || mantissa == 0)
      {
         return new Result<Money, MoneyError>(new Money(0L, Currency));
      }

      var denominator = MoneyRounding.PowerOf10Int128(scale);

      try
      {
         var numerator = checked((Int128)MinorUnits * mantissa);
         var rounded = MoneyRounding.RoundRational(numerator, denominator, rounding);

         if (rounded < long.MinValue || rounded > long.MaxValue)
         {
            return new Result<Money, MoneyError>(MoneyError.Overflow("Rounded monetary value exceeded Int64 minor-unit bounds.", Currency));
         }

         return new Result<Money, MoneyError>(new Money((long)rounded, Currency));
      }
      catch (OverflowException)
      {
         var bigNum = (BigInteger)MinorUnits * (BigInteger)mantissa;
         var bigDen = (BigInteger)denominator;
         var bigRounded = MoneyRounding.TryRoundBigRationalToInt64(bigNum, bigDen, rounding, Currency);

         return bigRounded.HasValue
            ? new Result<Money, MoneyError>(new Money(bigRounded.Success, Currency))
            : new Result<Money, MoneyError>(bigRounded.Error);
      }
   }

   /// <summary>Attempts to multiply by an exact integer basis-points ratio (<c>10_000</c> bps = 100%) using 128-bit integer math.</summary>
   public Result<Money, MoneyError> TryMultiplyBasisPoints(int basisPoints, MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      var numerator = (Int128)MinorUnits * basisPoints;
      var rounded = MoneyRounding.RoundRational(numerator, 10_000, rounding);

      if (rounded < long.MinValue || rounded > long.MaxValue)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Basis-point multiplication overflowed Int64 minor units.", Currency));
      }

      return new Result<Money, MoneyError>(new Money((long)rounded, Currency));
   }

   /// <summary>Attempts to divide by a non-zero <see cref="decimal"/> divisor using explicit rounding.</summary>
   public Result<Money, MoneyError> TryDivide(decimal divisor, MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      MoneyRounding.ValidateMode(rounding);

      var mantissa = MoneyRounding.ExtractSignedMantissa(divisor, out var scale);

      if (mantissa == 0)
      {
         return new Result<Money, MoneyError>(MoneyError.DivisionByZero("Cannot divide monetary value by zero.", Currency));
      }

      if (MinorUnits == 0)
      {
         return new Result<Money, MoneyError>(new Money(0L, Currency));
      }

      var scaleFactor = MoneyRounding.PowerOf10Int128(scale);
      var divisorNegative = mantissa < 0;
      var positiveDen = divisorNegative ? -mantissa : mantissa;

      try
      {
         var numerator = checked((Int128)MinorUnits * scaleFactor);

         if (divisorNegative)
         {
            numerator = checked(-numerator);
         }

         var rounded = MoneyRounding.RoundRational(numerator, positiveDen, rounding);

         if (rounded < long.MinValue || rounded > long.MaxValue)
         {
            return new Result<Money, MoneyError>(MoneyError.Overflow("Rounded monetary value exceeded Int64 minor-unit bounds.", Currency));
         }

         return new Result<Money, MoneyError>(new Money((long)rounded, Currency));
      }
      catch (OverflowException)
      {
         var bigNum = (BigInteger)MinorUnits * (BigInteger)scaleFactor;

         if (divisorNegative)
         {
            bigNum = -bigNum;
         }

         var bigDen = (BigInteger)positiveDen;
         var bigRounded = MoneyRounding.TryRoundBigRationalToInt64(bigNum, bigDen, rounding, Currency);

         return bigRounded.HasValue
            ? new Result<Money, MoneyError>(new Money(bigRounded.Success, Currency))
            : new Result<Money, MoneyError>(bigRounded.Error);
      }
   }

   /// <summary>Computes an overflow-free sum of a span of same-currency monetary amounts using 128-bit accumulation.</summary>
   public static Result<BigMoney, MoneyError> TrySumExact(ReadOnlySpan<Money> values, CurrencyCode defaultCurrency = CurrencyCode.None)
   {
      if (values.IsEmpty)
      {
         if (!CurrencyRegistry.IsDefined(defaultCurrency))
         {
            return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(defaultCurrency));
         }

         return new Result<BigMoney, MoneyError>(BigMoney.Zero(defaultCurrency));
      }

      var currency = values[0].Currency;

      if (!CurrencyRegistry.IsDefined(currency))
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      if (defaultCurrency != CurrencyCode.None)
      {
         if (!CurrencyRegistry.IsDefined(defaultCurrency))
         {
            return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(defaultCurrency));
         }

         if (defaultCurrency != currency)
         {
            return new Result<BigMoney, MoneyError>(MoneyError.CurrencyMismatch(defaultCurrency, currency));
         }
      }

      Int128 sum = 0;

      for (var i = 0; i < values.Length; i++)
      {
         var item = values[i];

         if (!item.IsValid)
         {
            return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(item.Currency));
         }

         if (item.Currency != currency)
         {
            return new Result<BigMoney, MoneyError>(MoneyError.CurrencyMismatch(currency, item.Currency));
         }

         sum = checked(sum + item.MinorUnits);
      }

      return new Result<BigMoney, MoneyError>(new BigMoney(sum, currency));
   }

   /// <inheritdoc />
   public int CompareTo(Money other)
   {
      EnsureSameCurrency(this, other);
      return MinorUnits.CompareTo(other.MinorUnits);
   }

   /// <summary>Adds two same-currency monetary values using checked arithmetic.</summary>
   public static Money operator +(Money left, Money right)
   {
      EnsureSameCurrency(left, right);
      return new Money(checked(left.MinorUnits + right.MinorUnits), left.Currency);
   }

   /// <summary>Subtracts two same-currency monetary values using checked arithmetic.</summary>
   public static Money operator -(Money left, Money right)
   {
      EnsureSameCurrency(left, right);
      return new Money(checked(left.MinorUnits - right.MinorUnits), left.Currency);
   }

   /// <summary>Negates a monetary value using checked arithmetic.</summary>
   public static Money operator -(Money value)
      => new(checked(-value.MinorUnits), value.Currency);

   /// <summary>Unary plus operator returning the validated value.</summary>
   public static Money operator +(Money value)
      => new(value.MinorUnits, value.Currency);

   /// <summary>Multiplies a monetary value by an exact 64-bit integer.</summary>
   public static Money operator *(Money value, long factor)
      => new(checked(value.MinorUnits * factor), value.Currency);

   /// <summary>Multiplies a monetary value by an exact 64-bit integer.</summary>
   public static Money operator *(long factor, Money value)
      => new(checked(value.MinorUnits * factor), value.Currency);

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is strictly less than <paramref name="right"/> in the same currency.</summary>
   public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is less than or equal to <paramref name="right"/> in the same currency.</summary>
   public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is strictly greater than <paramref name="right"/> in the same currency.</summary>
   public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is greater than or equal to <paramref name="right"/> in the same currency.</summary>
   public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

   /// <summary>Implicitly widens <see cref="Money"/> to <see cref="BigMoney"/>.</summary>
   public static implicit operator BigMoney(Money value) => new(value.MinorUnits, value.Currency);

   /// <inheritdoc />
   public override string ToString()
      => ToString("G", CultureInfo.InvariantCulture);

   /// <inheritdoc />
   public string ToString(string? format, IFormatProvider? formatProvider)
   {
      Span<char> buffer = stackalloc char[64];

      if (TryFormat(buffer, out var written, format.AsSpan(), formatProvider))
      {
         return new string(buffer[..written]);
      }

      throw new FormatException("Monetary formatting exceeded buffer capacity.");
   }

   /// <inheritdoc />
   public bool TryFormat(
      Span<char> destination,
      out int charsWritten,
      ReadOnlySpan<char> format = default,
      IFormatProvider? provider = null)
   {
      charsWritten = 0;

      if (!CurrencyRegistry.TryGetMetadata(Currency, out var meta))
      {
         throw new InvalidCurrencyException(Currency);
      }

      var fmt = format.IsEmpty ? 'G' : char.ToUpperInvariant(format[0]);

      if (format.Length > 1 || fmt is not ('G' or 'I' or 'C' or 'N' or 'M'))
      {
         throw new FormatException($"Unsupported Money format specifier '{new string(format)}'.");
      }

      var code = Currency.ToFastString();
      var pos = 0;

      if (fmt == 'I')
      {
         if (!TryWriteChars(destination, ref pos, code.AsSpan()) || !TryWriteChar(destination, ref pos, ' '))
         {
            return false;
         }
      }

      if (fmt == 'C')
      {
         if (MinorUnits < 0 && !TryWriteChar(destination, ref pos, '-'))
         {
            return false;
         }

         if (!TryWriteChars(destination, ref pos, meta.Symbol.AsSpan()))
         {
            return false;
         }

         if (!TryWriteUnsignedAmountChars(destination, ref pos, GetAbsMinorUnits(MinorUnits), meta))
         {
            return false;
         }

         charsWritten = pos;
         return true;
      }

      if (fmt == 'M')
      {
         if (!MinorUnits.TryFormat(destination[pos..], out var minorWritten, provider: CultureInfo.InvariantCulture))
         {
            return false;
         }

         pos += minorWritten;

         if (!TryWriteChar(destination, ref pos, ' ') || !TryWriteChars(destination, ref pos, code.AsSpan()))
         {
            return false;
         }

         charsWritten = pos;
         return true;
      }

      if (MinorUnits < 0 && !TryWriteChar(destination, ref pos, '-'))
      {
         return false;
      }

      if (!TryWriteUnsignedAmountChars(destination, ref pos, GetAbsMinorUnits(MinorUnits), meta))
      {
         return false;
      }

      if (fmt == 'G')
      {
         if (!TryWriteChar(destination, ref pos, ' ') || !TryWriteChars(destination, ref pos, code.AsSpan()))
         {
            return false;
         }
      }

      charsWritten = pos;
      return true;
   }

   /// <inheritdoc />
   public bool TryFormat(
      Span<byte> utf8Destination,
      out int bytesWritten,
      ReadOnlySpan<char> format = default,
      IFormatProvider? provider = null)
   {
      bytesWritten = 0;

      if (!CurrencyRegistry.TryGetMetadata(Currency, out var meta))
      {
         throw new InvalidCurrencyException(Currency);
      }

      var fmt = format.IsEmpty ? 'G' : char.ToUpperInvariant(format[0]);

      if (format.Length > 1 || fmt is not ('G' or 'I' or 'C' or 'N' or 'M'))
      {
         throw new FormatException($"Unsupported Money format specifier '{new string(format)}'.");
      }

      var code = Currency.ToFastString();
      var pos = 0;

      if (fmt == 'I')
      {
         if (!TryWriteAscii(utf8Destination, ref pos, code.AsSpan()) || !TryWriteByte(utf8Destination, ref pos, (byte)' '))
         {
            return false;
         }
      }

      if (fmt == 'C')
      {
         if (MinorUnits < 0 && !TryWriteByte(utf8Destination, ref pos, (byte)'-'))
         {
            return false;
         }

         if (!TryWriteUtf8(utf8Destination, ref pos, meta.Symbol.AsSpan()))
         {
            return false;
         }

         if (!TryWriteUnsignedAmountUtf8(utf8Destination, ref pos, GetAbsMinorUnits(MinorUnits), meta))
         {
            return false;
         }

         bytesWritten = pos;
         return true;
      }

      if (fmt == 'M')
      {
         if (!MinorUnits.TryFormat(utf8Destination[pos..], out var minorWritten, provider: CultureInfo.InvariantCulture))
         {
            return false;
         }

         pos += minorWritten;

         if (!TryWriteByte(utf8Destination, ref pos, (byte)' ') || !TryWriteAscii(utf8Destination, ref pos, code.AsSpan()))
         {
            return false;
         }

         bytesWritten = pos;
         return true;
      }

      if (MinorUnits < 0 && !TryWriteByte(utf8Destination, ref pos, (byte)'-'))
      {
         return false;
      }

      if (!TryWriteUnsignedAmountUtf8(utf8Destination, ref pos, GetAbsMinorUnits(MinorUnits), meta))
      {
         return false;
      }

      if (fmt == 'G')
      {
         if (!TryWriteByte(utf8Destination, ref pos, (byte)' ') || !TryWriteAscii(utf8Destination, ref pos, code.AsSpan()))
         {
            return false;
         }
      }

      bytesWritten = pos;
      return true;
   }

   /// <summary>Parses a monetary string such as <c>"123.45 EUR"</c> or <c>"USD -99.95"</c> with strict scale validation.</summary>
   public static Money Parse(string s, IFormatProvider? provider = null)
   {
      ArgumentNullException.ThrowIfNull(s);
      return Parse(s.AsSpan(), provider);
   }

   /// <inheritdoc />
   public static Money Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
   {
      var result = TryParseResult(s);

      if (result.HasValue)
      {
         return result.Success;
      }

      throw new FormatException(result.Error.Message);
   }

   /// <inheritdoc />
   public static bool TryParse(string? s, IFormatProvider? provider, out Money result)
   {
      if (s is null)
      {
         result = default;
         return false;
      }

      return TryParse(s.AsSpan(), provider, out result);
   }

   /// <inheritdoc />
   public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Money result)
   {
      var parsed = TryParseResult(s);

      if (parsed.HasValue)
      {
         result = parsed.Success;
         return true;
      }

      result = default;
      return false;
   }

   /// <summary>Parses a span into a <see cref="Result{TSuccess, TError}"/> returning detailed parse errors without throwing.</summary>
   public static Result<Money, MoneyError> TryParseResult(ReadOnlySpan<char> input)
   {
      var trimmed = input.Trim();

      if (trimmed.Length < 5)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary text is too short."));
      }

      var spaceIdx = trimmed.IndexOfAny(' ', '\t');

      if (spaceIdx <= 0 || spaceIdx >= trimmed.Length - 1)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary text must contain an amount and a 3-letter ISO 4217 currency separated by whitespace."));
      }

      var left = trimmed[..spaceIdx];
      var right = trimmed[(spaceIdx + 1)..].TrimStart();

      if (right.IndexOfAny(' ', '\t') >= 0)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary text contains unexpected whitespace segments."));
      }

      ReadOnlySpan<char> amountSpan;
      CurrencyCode currency;

      if (CurrencyRegistry.TryParseCode(right, out currency))
      {
         amountSpan = left;
      }
      else if (CurrencyRegistry.TryParseCode(left, out currency))
      {
         amountSpan = right;
      }
      else
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary text does not contain a valid 3-letter ISO 4217 currency code."));
      }

      return TryParseAmountSpan(amountSpan, currency);
   }

   /// <inheritdoc />
   public static Money Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider = null)
   {
      if (TryParse(utf8Text, provider, out var result))
      {
         return result;
      }

      throw new FormatException("Invalid UTF-8 monetary value.");
   }

   /// <inheritdoc />
   public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Money result)
   {
      result = default;

      var start = 0;
      var end = utf8Text.Length - 1;

      while (start <= end && IsAsciiWhitespace(utf8Text[start]))
      {
         start++;
      }

      while (end >= start && IsAsciiWhitespace(utf8Text[end]))
      {
         end--;
      }

      if (start > end)
      {
         return false;
      }

      var trimmed = utf8Text.Slice(start, end - start + 1);

      if (trimmed.Length > 64)
      {
         return false;
      }

      Span<char> chars = stackalloc char[trimmed.Length];

      for (var i = 0; i < trimmed.Length; i++)
      {
         var b = trimmed[i];

         if (b >= 0x80)
         {
            return false;
         }

         chars[i] = (char)b;
      }

      return TryParse(chars, provider, out result);
   }

   private static bool IsAsciiWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

   private static Result<Money, MoneyError> TryParseAmountSpan(ReadOnlySpan<char> span, CurrencyCode currency)
   {
      if (span.IsEmpty)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary amount is empty.", currency));
      }

      var meta = CurrencyRegistry.GetMetadata(currency);
      var negative = false;
      var index = 0;

      if (span[0] == '-')
      {
         negative = true;
         index = 1;
      }
      else if (span[0] == '+')
      {
         index = 1;
      }

      if (index >= span.Length)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary amount has no digits.", currency));
      }

      UInt128 integerPart = 0;
      UInt128 fractionalPart = 0;
      var hasIntegerDigits = false;
      var seenDot = false;
      var fractionalDigits = 0;

      for (; index < span.Length; index++)
      {
         var ch = span[index];

         if (ch == '.')
         {
            if (seenDot)
            {
               return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary amount contains multiple decimal points.", currency));
            }

            seenDot = true;
            continue;
         }

         if (ch is < '0' or > '9')
         {
            return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary amount contains an invalid character.", currency));
         }

         var digit = (uint)(ch - '0');

         if (!seenDot)
         {
            hasIntegerDigits = true;

            if (integerPart > (UInt128)long.MaxValue)
            {
               return new Result<Money, MoneyError>(MoneyError.Overflow("Monetary amount exceeded Int64 minor-unit bounds.", currency));
            }

            integerPart = (integerPart * 10) + digit;
         }
         else
         {
            fractionalDigits++;

            if (fractionalDigits > meta.MinorUnitDigits)
            {
               return new Result<Money, MoneyError>(MoneyError.PrecisionLoss(
                  $"Monetary amount exceeds the {meta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)} minor-unit digits of '{currency.ToFastString()}'.",
                  currency));
            }

            fractionalPart = (fractionalPart * 10) + digit;
         }
      }

      if (!hasIntegerDigits || (seenDot && fractionalDigits == 0))
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidFormat("Monetary amount is malformed.", currency));
      }

      for (var pad = fractionalDigits; pad < meta.MinorUnitDigits; pad++)
      {
         fractionalPart *= 10;
      }

      var totalMagnitude = (integerPart * (UInt128)meta.MinorUnitFactor) + fractionalPart;

      if (negative)
      {
         var minMagnitude = (UInt128)long.MaxValue + 1;

         if (totalMagnitude > minMagnitude)
         {
            return new Result<Money, MoneyError>(MoneyError.Overflow("Negative monetary amount exceeded Int64 minor-unit bounds.", currency));
         }

         var signed = totalMagnitude == minMagnitude ? long.MinValue : -(long)totalMagnitude;
         return new Result<Money, MoneyError>(new Money(signed, currency));
      }

      if (totalMagnitude > (UInt128)long.MaxValue)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("Positive monetary amount exceeded Int64 minor-unit bounds.", currency));
      }

      return new Result<Money, MoneyError>(new Money((long)totalMagnitude, currency));
   }

   private static void EnsureSameCurrency(Money left, Money right)
   {
      if (!left.IsValid)
      {
         throw new InvalidCurrencyException(left.Currency);
      }

      if (!right.IsValid)
      {
         throw new InvalidCurrencyException(right.Currency);
      }

      if (left.Currency != right.Currency)
      {
         throw new CurrencyMismatchException(left.Currency, right.Currency);
      }
   }

   private static ulong GetAbsMinorUnits(long minorUnits)
      => minorUnits < 0 ? (ulong)(-(minorUnits + 1)) + 1UL : (ulong)minorUnits;

   private static bool TryWriteUnsignedAmountChars(Span<char> destination, ref int pos, ulong absMinor, CurrencyMetadata meta)
   {
      var factor = (ulong)meta.MinorUnitFactor;
      var major = absMinor / factor;
      var minor = absMinor % factor;

      if (!major.TryFormat(destination[pos..], out var majorWritten, provider: CultureInfo.InvariantCulture))
      {
         return false;
      }

      pos += majorWritten;

      if (meta.MinorUnitDigits == 0)
      {
         return true;
      }

      if (!TryWriteChar(destination, ref pos, '.'))
      {
         return false;
      }

      if (destination.Length - pos < meta.MinorUnitDigits)
      {
         return false;
      }

      for (var i = meta.MinorUnitDigits - 1; i >= 0; i--)
      {
         destination[pos + i] = (char)('0' + (minor % 10));
         minor /= 10;
      }

      pos += meta.MinorUnitDigits;
      return true;
   }

   private static bool TryWriteUnsignedAmountUtf8(Span<byte> destination, ref int pos, ulong absMinor, CurrencyMetadata meta)
   {
      var factor = (ulong)meta.MinorUnitFactor;
      var major = absMinor / factor;
      var minor = absMinor % factor;

      if (!major.TryFormat(destination[pos..], out var majorWritten, provider: CultureInfo.InvariantCulture))
      {
         return false;
      }

      pos += majorWritten;

      if (meta.MinorUnitDigits == 0)
      {
         return true;
      }

      if (!TryWriteByte(destination, ref pos, (byte)'.'))
      {
         return false;
      }

      if (destination.Length - pos < meta.MinorUnitDigits)
      {
         return false;
      }

      for (var i = meta.MinorUnitDigits - 1; i >= 0; i--)
      {
         destination[pos + i] = (byte)('0' + (minor % 10));
         minor /= 10;
      }

      pos += meta.MinorUnitDigits;
      return true;
   }

   private static bool TryWriteChar(Span<char> destination, ref int pos, char ch)
   {
      if (pos >= destination.Length)
      {
         return false;
      }

      destination[pos++] = ch;
      return true;
   }

   private static bool TryWriteChars(Span<char> destination, ref int pos, ReadOnlySpan<char> text)
   {
      if (destination.Length - pos < text.Length)
      {
         return false;
      }

      text.CopyTo(destination[pos..]);
      pos += text.Length;
      return true;
   }

   private static bool TryWriteByte(Span<byte> destination, ref int pos, byte value)
   {
      if (pos >= destination.Length)
      {
         return false;
      }

      destination[pos++] = value;
      return true;
   }

   private static bool TryWriteAscii(Span<byte> destination, ref int pos, ReadOnlySpan<char> ascii)
   {
      if (destination.Length - pos < ascii.Length)
      {
         return false;
      }

      for (var i = 0; i < ascii.Length; i++)
      {
         destination[pos++] = (byte)ascii[i];
      }

      return true;
   }

   private static bool TryWriteUtf8(Span<byte> destination, ref int pos, ReadOnlySpan<char> text)
   {
      var byteCount = Encoding.UTF8.GetByteCount(text);

      if (destination.Length - pos < byteCount)
      {
         return false;
      }

      pos += Encoding.UTF8.GetBytes(text, destination[pos..]);
      return true;
   }
}
