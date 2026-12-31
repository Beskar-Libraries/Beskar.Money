using System.Diagnostics;
using System.Globalization;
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
/// Blittable 128-bit fixed-point monetary value for overflow-free ledger aggregation and treasury-scale arithmetic.
/// </summary>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(BigMoneyJsonConverter))]
public readonly record struct BigMoney :
   IComparable<BigMoney>,
   ISpanFormattable,
   IUtf8SpanFormattable,
   ISpanParsable<BigMoney>,
   IUtf8SpanParsable<BigMoney>
{
   /// <summary>Gets the exact signed 128-bit minor-unit count.</summary>
   public Int128 MinorUnits { get; }

   /// <summary>Gets the ISO 4217 currency code.</summary>
   public CurrencyCode Currency { get; }

   /// <summary>Initializes a new <see cref="BigMoney"/> value from 128-bit minor units and a validated ISO 4217 currency.</summary>
   public BigMoney(Int128 minorUnits, CurrencyCode currency)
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

   /// <summary>Gets whether the 128-bit minor-unit count fits losslessly into a 64-bit <see cref="Money"/>.</summary>
   public bool FitsInMoney => MinorUnits >= long.MinValue && MinorUnits <= long.MaxValue;

   /// <summary>Gets the ISO 4217 metadata for this currency.</summary>
   public CurrencyMetadata Metadata => CurrencyRegistry.GetMetadata(Currency);

   private string DebuggerDisplay => IsValid
      ? ToString("G", CultureInfo.InvariantCulture)
      : $"Uninitialized ({MinorUnits.ToString(CultureInfo.InvariantCulture)}, {Currency.ToFastString()})";

   /// <summary>Creates a zero-valued <see cref="BigMoney"/> in <paramref name="currency"/>.</summary>
   public static BigMoney Zero(CurrencyCode currency) => new(0, currency);

   /// <summary>Creates a <see cref="BigMoney"/> directly from 128-bit minor units.</summary>
   public static BigMoney FromMinor(Int128 minorUnits, CurrencyCode currency) => new(minorUnits, currency);

   /// <summary>Attempts to create a <see cref="BigMoney"/> directly from 128-bit minor units without throwing.</summary>
   public static Result<BigMoney, MoneyError> TryFromMinor(Int128 minorUnits, CurrencyCode currency)
   {
      if (!CurrencyRegistry.IsDefined(currency))
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      return new Result<BigMoney, MoneyError>(new BigMoney(minorUnits, currency));
   }

   /// <summary>Creates a <see cref="BigMoney"/> from a major-unit <see cref="decimal"/> using explicit rounding.</summary>
   public static BigMoney FromMajor(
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

   /// <summary>Attempts to create a <see cref="BigMoney"/> from a major-unit <see cref="decimal"/> using exact 128-bit scaling and explicit rounding.</summary>
   public static Result<BigMoney, MoneyError> TryFromMajor(
      decimal majorAmount,
      CurrencyCode currency,
      MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      if (!CurrencyRegistry.TryGetMetadata(currency, out var meta))
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      MoneyRounding.ValidateMode(rounding);

      var signedMantissa = MoneyRounding.ExtractSignedMantissa(majorAmount, out var scale);

      if (scale <= meta.MinorUnitDigits)
      {
         var minorUnits = signedMantissa * MoneyRounding.PowerOf10Int128(meta.MinorUnitDigits - scale);
         return new Result<BigMoney, MoneyError>(new BigMoney(minorUnits, currency));
      }

      var denominator = MoneyRounding.PowerOf10Int128(scale - meta.MinorUnitDigits);
      var rounded = MoneyRounding.RoundRational(signedMantissa, denominator, rounding);
      return new Result<BigMoney, MoneyError>(new BigMoney(rounded, currency));
   }

   /// <summary>Attempts to create a <see cref="BigMoney"/> from a major-unit <see cref="decimal"/>, failing if sub-minor precision would be lost.</summary>
   public static Result<BigMoney, MoneyError> TryFromMajorExact(decimal majorAmount, CurrencyCode currency)
   {
      if (!CurrencyRegistry.TryGetMetadata(currency, out var meta))
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(currency));
      }

      var signedMantissa = MoneyRounding.ExtractSignedMantissa(majorAmount, out var scale);

      if (scale <= meta.MinorUnitDigits)
      {
         var minorUnits = signedMantissa * MoneyRounding.PowerOf10Int128(meta.MinorUnitDigits - scale);
         return new Result<BigMoney, MoneyError>(new BigMoney(minorUnits, currency));
      }

      var denominator = MoneyRounding.PowerOf10Int128(scale - meta.MinorUnitDigits);

      if (signedMantissa % denominator != 0)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.PrecisionLoss(
            $"Amount '{majorAmount.ToString(CultureInfo.InvariantCulture)}' exceeds the {meta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)} minor-unit digits of '{currency.ToFastString()}'.",
            currency));
      }

      return new Result<BigMoney, MoneyError>(new BigMoney(signedMantissa / denominator, currency));
   }

   /// <summary>Attempts to convert this 128-bit monetary value to an exact major-unit <see cref="decimal"/>.</summary>
   public Result<decimal, MoneyError> TryToMajorDecimal()
   {
      if (!CurrencyRegistry.TryGetMetadata(Currency, out var meta))
      {
         return new Result<decimal, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      var isNegative = MinorUnits < 0;
      var absMinor = GetAbsMinorUnits(MinorUnits);
      var reduced = absMinor;
      var scale = meta.MinorUnitDigits;

      while (scale > 0 && reduced % 10 == 0)
      {
         reduced /= 10;
         scale--;
      }

      var maxDecimalMantissa = (UInt128)decimal.MaxValue;

      if (reduced <= maxDecimalMantissa)
      {
         var lo = (int)(uint)reduced;
         var mid = (int)(uint)(reduced >> 32);
         var hi = (int)(uint)(reduced >> 64);
         return new Result<decimal, MoneyError>(new decimal(lo, mid, hi, isNegative, scale));
      }

      var factor = (UInt128)meta.MinorUnitFactor;
      var absMajor = absMinor / factor;
      var hasRemainder = (absMinor % factor) != 0;

      if (absMajor > maxDecimalMantissa || (absMajor == maxDecimalMantissa && hasRemainder))
      {
         return new Result<decimal, MoneyError>(MoneyError.Overflow("BigMoney value exceeds decimal major-unit range.", Currency));
      }

      return new Result<decimal, MoneyError>(MoneyError.PrecisionLoss("BigMoney value exceeds exact 96-bit decimal precision.", Currency));
   }

   /// <summary>Attempts to narrow this <see cref="BigMoney"/> to a 64-bit <see cref="Money"/> without throwing.</summary>
   public Result<Money, MoneyError> TryToMoney()
   {
      if (!IsValid)
      {
         return new Result<Money, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (!FitsInMoney)
      {
         return new Result<Money, MoneyError>(MoneyError.Overflow("BigMoney minor units exceed Int64 Money range.", Currency));
      }

      return new Result<Money, MoneyError>(new Money((long)MinorUnits, Currency));
   }

   /// <summary>Narrows this <see cref="BigMoney"/> to a 64-bit <see cref="Money"/> or throws <see cref="OverflowException"/>.</summary>
   public Money ToMoney()
   {
      var result = TryToMoney();

      if (result.HasValue)
      {
         return result.Success;
      }

      throw result.Error.Code == MoneyErrorCode.InvalidCurrency
         ? new InvalidCurrencyException(Currency)
         : new OverflowException(result.Error.Message);
   }

   /// <summary>Attempts to add <paramref name="other"/> in the same currency.</summary>
   public Result<BigMoney, MoneyError> TryAdd(BigMoney other)
   {
      if (!IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (!other.IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(other.Currency));
      }

      if (Currency != other.Currency)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.CurrencyMismatch(Currency, other.Currency));
      }

      try
      {
         return new Result<BigMoney, MoneyError>(new BigMoney(checked(MinorUnits + other.MinorUnits), Currency));
      }
      catch (OverflowException)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney addition overflowed Int128 minor units.", Currency));
      }
   }

   /// <summary>Attempts to subtract <paramref name="other"/> in the same currency.</summary>
   public Result<BigMoney, MoneyError> TrySubtract(BigMoney other)
   {
      if (!IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (!other.IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(other.Currency));
      }

      if (Currency != other.Currency)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.CurrencyMismatch(Currency, other.Currency));
      }

      try
      {
         return new Result<BigMoney, MoneyError>(new BigMoney(checked(MinorUnits - other.MinorUnits), Currency));
      }
      catch (OverflowException)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney subtraction overflowed Int128 minor units.", Currency));
      }
   }

   /// <summary>Attempts to negate this 128-bit monetary value with checked handling for <see cref="Int128.MinValue"/>.</summary>
   public Result<BigMoney, MoneyError> TryNegate()
   {
      if (!IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      if (MinorUnits == Int128.MinValue)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("Cannot negate Int128.MinValue minor units.", Currency));
      }

      return new Result<BigMoney, MoneyError>(new BigMoney(-MinorUnits, Currency));
   }

   /// <summary>Attempts to compute the absolute value with checked handling for <see cref="Int128.MinValue"/>.</summary>
   public Result<BigMoney, MoneyError> TryAbs()
      => MinorUnits < 0
         ? TryNegate()
         : (IsValid ? new Result<BigMoney, MoneyError>(this) : new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(Currency)));

   /// <summary>Returns the absolute value or throws on overflow.</summary>
   public BigMoney Abs()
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

   /// <summary>Attempts to multiply by an exact 128-bit integer factor.</summary>
   public Result<BigMoney, MoneyError> TryMultiply(Int128 factor)
   {
      if (!IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      try
      {
         return new Result<BigMoney, MoneyError>(new BigMoney(checked(MinorUnits * factor), Currency));
      }
      catch (OverflowException)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney multiplication overflowed Int128 minor units.", Currency));
      }
   }

   /// <summary>Attempts to multiply by an exact integer basis-points ratio (<c>10_000</c> bps = 100%).</summary>
   public Result<BigMoney, MoneyError> TryMultiplyBasisPoints(int basisPoints, MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)
   {
      if (!IsValid)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(Currency));
      }

      MoneyRounding.ValidateMode(rounding);

      if (MinorUnits == 0 || basisPoints == 0)
      {
         return new Result<BigMoney, MoneyError>(new BigMoney(0, Currency));
      }

      try
      {
         var q = MinorUnits / 10_000;
         var r = MinorUnits % 10_000;

         var remProduct = r * basisPoints;
         var q2 = remProduct / 10_000;
         var r2 = remProduct % 10_000;

         var totalQuotient = checked((q * basisPoints) + q2);
         var isNegative = (MinorUnits < 0) ^ (basisPoints < 0);
         var rounded = MoneyRounding.RoundQuotientAndRemainder(totalQuotient, r2, 10_000, isNegative, rounding);

         return new Result<BigMoney, MoneyError>(new BigMoney(rounded, Currency));
      }
      catch (OverflowException)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney basis-point multiplication overflowed Int128.", Currency));
      }
   }

   /// <summary>Computes a checked 128-bit sum over a span of same-currency <see cref="BigMoney"/> values.</summary>
   public static Result<BigMoney, MoneyError> TrySumExact(ReadOnlySpan<BigMoney> values, CurrencyCode defaultCurrency = CurrencyCode.None)
   {
      if (values.IsEmpty)
      {
         if (!CurrencyRegistry.IsDefined(defaultCurrency))
         {
            return new Result<BigMoney, MoneyError>(MoneyError.InvalidCurrency(defaultCurrency));
         }

         return new Result<BigMoney, MoneyError>(Zero(defaultCurrency));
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

      try
      {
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
      }
      catch (OverflowException)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney sum overflowed Int128 minor units.", currency));
      }

      return new Result<BigMoney, MoneyError>(new BigMoney(sum, currency));
   }

   /// <inheritdoc />
   public int CompareTo(BigMoney other)
   {
      EnsureSameCurrency(this, other);
      return MinorUnits.CompareTo(other.MinorUnits);
   }

   /// <summary>Adds two same-currency 128-bit monetary values using checked arithmetic.</summary>
   public static BigMoney operator +(BigMoney left, BigMoney right)
   {
      EnsureSameCurrency(left, right);
      return new BigMoney(checked(left.MinorUnits + right.MinorUnits), left.Currency);
   }

   /// <summary>Subtracts two same-currency 128-bit monetary values using checked arithmetic.</summary>
   public static BigMoney operator -(BigMoney left, BigMoney right)
   {
      EnsureSameCurrency(left, right);
      return new BigMoney(checked(left.MinorUnits - right.MinorUnits), left.Currency);
   }

   /// <summary>Negates a 128-bit monetary value using checked arithmetic.</summary>
   public static BigMoney operator -(BigMoney value)
      => new(checked(-value.MinorUnits), value.Currency);

   /// <summary>Unary plus operator returning the validated value.</summary>
   public static BigMoney operator +(BigMoney value)
      => new(value.MinorUnits, value.Currency);

   /// <summary>Multiplies a 128-bit monetary value by a 128-bit integer.</summary>
   public static BigMoney operator *(BigMoney value, Int128 factor)
      => new(checked(value.MinorUnits * factor), value.Currency);

   /// <summary>Multiplies a 128-bit monetary value by a 128-bit integer.</summary>
   public static BigMoney operator *(Int128 factor, BigMoney value)
      => new(checked(value.MinorUnits * factor), value.Currency);

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is strictly less than <paramref name="right"/>.</summary>
   public static bool operator <(BigMoney left, BigMoney right) => left.CompareTo(right) < 0;

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is less than or equal to <paramref name="right"/>.</summary>
   public static bool operator <=(BigMoney left, BigMoney right) => left.CompareTo(right) <= 0;

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is strictly greater than <paramref name="right"/>.</summary>
   public static bool operator >(BigMoney left, BigMoney right) => left.CompareTo(right) > 0;

   /// <summary>Returns <see langword="true"/> when <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</summary>
   public static bool operator >=(BigMoney left, BigMoney right) => left.CompareTo(right) >= 0;

   /// <inheritdoc />
   public override string ToString() => ToString("G", CultureInfo.InvariantCulture);

   /// <inheritdoc />
   public string ToString(string? format, IFormatProvider? formatProvider)
   {
      Span<char> buffer = stackalloc char[96];

      if (TryFormat(buffer, out var written, format.AsSpan(), formatProvider))
      {
         return new string(buffer[..written]);
      }

      throw new FormatException("BigMoney formatting exceeded buffer capacity.");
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
         throw new FormatException($"Unsupported BigMoney format specifier '{new string(format)}'.");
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
         throw new FormatException($"Unsupported BigMoney format specifier '{new string(format)}'.");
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

   /// <summary>Parses a 128-bit monetary string such as <c>"98765432109876543210.99 USD"</c>.</summary>
   public static BigMoney Parse(string s, IFormatProvider? provider = null)
   {
      ArgumentNullException.ThrowIfNull(s);
      return Parse(s.AsSpan(), provider);
   }

   /// <inheritdoc />
   public static BigMoney Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
   {
      var result = TryParseResult(s);

      if (result.HasValue)
      {
         return result.Success;
      }

      throw new FormatException(result.Error.Message);
   }

   /// <inheritdoc />
   public static bool TryParse(string? s, IFormatProvider? provider, out BigMoney result)
   {
      if (s is null)
      {
         result = default;
         return false;
      }

      return TryParse(s.AsSpan(), provider, out result);
   }

   /// <inheritdoc />
   public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out BigMoney result)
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
   public static Result<BigMoney, MoneyError> TryParseResult(ReadOnlySpan<char> input)
   {
      var trimmed = input.Trim();

      if (trimmed.Length < 5)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary text is too short."));
      }

      var spaceIdx = trimmed.IndexOfAny(' ', '\t');

      if (spaceIdx <= 0 || spaceIdx >= trimmed.Length - 1)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary text must contain an amount and a 3-letter ISO 4217 currency separated by whitespace."));
      }

      var left = trimmed[..spaceIdx];
      var right = trimmed[(spaceIdx + 1)..].TrimStart();

      if (right.IndexOfAny(' ', '\t') >= 0)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary text contains unexpected whitespace segments."));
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
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary text does not contain a valid 3-letter ISO 4217 currency code."));
      }

      return TryParseAmountSpan(amountSpan, currency);
   }

   /// <inheritdoc />
   public static BigMoney Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider = null)
   {
      if (TryParse(utf8Text, provider, out var result))
      {
         return result;
      }

      throw new FormatException("Invalid UTF-8 BigMoney value.");
   }

   /// <inheritdoc />
   public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out BigMoney result)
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

      if (trimmed.Length > 96)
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

   private static Result<BigMoney, MoneyError> TryParseAmountSpan(ReadOnlySpan<char> span, CurrencyCode currency)
   {
      if (span.IsEmpty)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary amount is empty.", currency));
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
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary amount has no digits.", currency));
      }

      var maxIntBeforeMul = UInt128.MaxValue / 10;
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
               return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary amount contains multiple decimal points.", currency));
            }

            seenDot = true;
            continue;
         }

         if (ch is < '0' or > '9')
         {
            return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary amount contains an invalid character.", currency));
         }

         var digit = (uint)(ch - '0');

         if (!seenDot)
         {
            hasIntegerDigits = true;

            if (integerPart > maxIntBeforeMul || (integerPart == maxIntBeforeMul && digit > (uint)(UInt128.MaxValue % 10)))
            {
               return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney amount exceeded Int128 minor-unit bounds.", currency));
            }

            integerPart = (integerPart * 10) + digit;
         }
         else
         {
            fractionalDigits++;

            if (fractionalDigits > meta.MinorUnitDigits)
            {
               return new Result<BigMoney, MoneyError>(MoneyError.PrecisionLoss(
                  $"Monetary amount exceeds the {meta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)} minor-unit digits of '{currency.ToFastString()}'.",
                  currency));
            }

            fractionalPart = (fractionalPart * 10) + digit;
         }
      }

      if (!hasIntegerDigits || (seenDot && fractionalDigits == 0))
      {
         return new Result<BigMoney, MoneyError>(MoneyError.InvalidFormat("Monetary amount is malformed.", currency));
      }

      for (var pad = fractionalDigits; pad < meta.MinorUnitDigits; pad++)
      {
         fractionalPart *= 10;
      }

      var factor = (UInt128)meta.MinorUnitFactor;
      UInt128 totalMagnitude;

      try
      {
         totalMagnitude = checked((integerPart * factor) + fractionalPart);
      }
      catch (OverflowException)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("BigMoney amount exceeded Int128 minor-unit bounds.", currency));
      }

      if (negative)
      {
         var minMagnitude = (UInt128)Int128.MaxValue + 1;

         if (totalMagnitude > minMagnitude)
         {
            return new Result<BigMoney, MoneyError>(MoneyError.Overflow("Negative BigMoney amount exceeded Int128 minor-unit bounds.", currency));
         }

         var signed = totalMagnitude == minMagnitude ? Int128.MinValue : -(Int128)totalMagnitude;
         return new Result<BigMoney, MoneyError>(new BigMoney(signed, currency));
      }

      if (totalMagnitude > (UInt128)Int128.MaxValue)
      {
         return new Result<BigMoney, MoneyError>(MoneyError.Overflow("Positive BigMoney amount exceeded Int128 minor-unit bounds.", currency));
      }

      return new Result<BigMoney, MoneyError>(new BigMoney((Int128)totalMagnitude, currency));
   }

   private static bool TryWriteUnsignedAmountChars(Span<char> destination, ref int pos, UInt128 absMinor, CurrencyMetadata meta)
   {
      var factor = (UInt128)meta.MinorUnitFactor;
      var major = absMinor / factor;
      var minor = (ulong)(absMinor % factor);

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

   private static bool TryWriteUnsignedAmountUtf8(Span<byte> destination, ref int pos, UInt128 absMinor, CurrencyMetadata meta)
   {
      var factor = (UInt128)meta.MinorUnitFactor;
      var major = absMinor / factor;
      var minor = (ulong)(absMinor % factor);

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

   private static bool IsAsciiWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

   private static UInt128 GetAbsMinorUnits(Int128 minorUnits)
      => minorUnits < 0 ? (UInt128)(-(minorUnits + 1)) + 1 : (UInt128)minorUnits;

   private static void EnsureSameCurrency(BigMoney left, BigMoney right)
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
}
