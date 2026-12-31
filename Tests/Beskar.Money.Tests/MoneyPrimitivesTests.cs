using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class MoneyPrimitivesTests
{
   [Test]
   public async Task MoneyAndBigMoneyAreBlittableWithExpectedSizes()
   {
      await Assert.That(RuntimeHelpers.IsReferenceOrContainsReferences<Money>()).IsFalse();
      await Assert.That(RuntimeHelpers.IsReferenceOrContainsReferences<BigMoney>()).IsFalse();
      await Assert.That(RuntimeHelpers.IsReferenceOrContainsReferences<FxRate>()).IsFalse();
      await Assert.That(Unsafe.SizeOf<Money>()).IsEqualTo(16);
      await Assert.That(Unsafe.SizeOf<BigMoney>()).IsEqualTo(32);
   }

   [Test]
   public async Task CurrencyRegistryMatchesEveryDefinedIso4217EnumMember()
   {
      var values = Enum.GetValues<CurrencyCode>();
      var definedCount = 0;

      for (var i = 0; i < values.Length; i++)
      {
         var code = values[i];

         if (code == CurrencyCode.None)
         {
            await Assert.That(CurrencyRegistry.IsDefined(code)).IsFalse();
            continue;
         }

         definedCount++;
         await Assert.That(CurrencyRegistry.IsDefined(code)).IsTrue();
         var meta = CurrencyRegistry.GetMetadata(code);
         await Assert.That(meta.Code).IsEqualTo(code);
         await Assert.That(meta.NumericCode).IsEqualTo((ushort)code);
         await Assert.That(CurrencyRegistry.TryFromNumericCode(meta.NumericCode, out var fromNumeric)).IsTrue();
         await Assert.That(fromNumeric).IsEqualTo(code);

         var alpha = code.ToFastString();
         await Assert.That(CurrencyRegistry.TryParseCode(alpha.AsSpan(), out var fromAlpha)).IsTrue();
         await Assert.That(fromAlpha).IsEqualTo(code);
         await Assert.That(CurrencyRegistry.TryParseCode(alpha.ToLowerInvariant().AsSpan(), out var fromLower)).IsTrue();
         await Assert.That(fromLower).IsEqualTo(code);
         await Assert.That(CurrencyRegistry.TryParseCode(Encoding.ASCII.GetBytes(alpha), out var fromUtf8)).IsTrue();
         await Assert.That(fromUtf8).IsEqualTo(code);
      }

      await Assert.That(CurrencyRegistry.All.Length).IsEqualTo(definedCount);
      await Assert.That(CurrencyRegistry.GetMinorUnitDigits(CurrencyCode.JPY)).IsEqualTo((byte)0);
      await Assert.That(CurrencyRegistry.GetMinorUnitDigits(CurrencyCode.EUR)).IsEqualTo((byte)2);
      await Assert.That(CurrencyRegistry.GetMinorUnitDigits(CurrencyCode.KWD)).IsEqualTo((byte)3);
      await Assert.That(CurrencyRegistry.GetMinorUnitDigits(CurrencyCode.CLF)).IsEqualTo((byte)4);
      await Assert.That(CurrencyRegistry.GetMinorUnitFactor(CurrencyCode.CLF)).IsEqualTo(10_000L);
      await Assert.That(CurrencyRegistry.TryFromNumericCode(0, out _)).IsFalse();
      await Assert.That(CurrencyRegistry.TryFromNumericCode(9999, out _)).IsFalse();
      await Assert.That(CurrencyRegistry.TryParseCode("ZZZ".AsSpan(), out _)).IsFalse();
      await Assert.That(CurrencyRegistry.TryParseCode("EU".AsSpan(), out _)).IsFalse();
      await Assert.That(CurrencyRegistry.TryParseCode("E1R".AsSpan(), out _)).IsFalse();
      await Assert.That(CurrencyRegistry.TryParseCode("e1r"u8, out _)).IsFalse();
      await Assert.That(CurrencyRegistry.TryParseCode("EU"u8, out _)).IsFalse();
      await Assert.That(() => CurrencyRegistry.GetMetadata(CurrencyCode.None)).Throws<InvalidCurrencyException>();
   }

   [Test]
   public async Task MoneyConstructionRoundingAndExactScalingBehaveDeterministically()
   {
      var zero = Money.Zero(CurrencyCode.EUR);
      await Assert.That(zero.IsValid).IsTrue();
      await Assert.That(zero.IsZero).IsTrue();
      await Assert.That(zero.IsPositive).IsFalse();
      await Assert.That(zero.IsNegative).IsFalse();
      await Assert.That(zero.Metadata.Code).IsEqualTo(CurrencyCode.EUR);

      await Assert.That(Money.FromMajor(10.005m, CurrencyCode.EUR, MoneyRoundingMode.ToEven).MinorUnits).IsEqualTo(1000L);
      await Assert.That(Money.FromMajor(10.015m, CurrencyCode.EUR, MoneyRoundingMode.ToEven).MinorUnits).IsEqualTo(1002L);
      await Assert.That(Money.FromMajor(10.005m, CurrencyCode.EUR, MoneyRoundingMode.AwayFromZero).MinorUnits).IsEqualTo(1001L);
      await Assert.That(Money.FromMajor(10.009m, CurrencyCode.EUR, MoneyRoundingMode.TowardZero).MinorUnits).IsEqualTo(1000L);
      await Assert.That(Money.FromMajor(10.001m, CurrencyCode.EUR, MoneyRoundingMode.ToPositiveInfinity).MinorUnits).IsEqualTo(1001L);
      await Assert.That(Money.FromMajor(-10.001m, CurrencyCode.EUR, MoneyRoundingMode.ToNegativeInfinity).MinorUnits).IsEqualTo(-1001L);

      var eurExactFail = Money.TryFromMajorExact(10.005m, CurrencyCode.EUR);
      await Assert.That(eurExactFail.Failed).IsTrue();
      await Assert.That(eurExactFail.Error.Code).IsEqualTo(MoneyErrorCode.PrecisionLoss);

      var kwdExact = Money.TryFromMajorExact(10.005m, CurrencyCode.KWD);
      await Assert.That(kwdExact.HasValue).IsTrue();
      await Assert.That(kwdExact.Success.MinorUnits).IsEqualTo(10_005L);
      await Assert.That(kwdExact.Success.ToMajorDecimal()).IsEqualTo(10.005m);

      var jpy = Money.FromMinor(1500, CurrencyCode.JPY);
      await Assert.That(jpy.ToMajorDecimal()).IsEqualTo(1500m);

      var majorOverflow = Money.TryFromMajor(decimal.MaxValue, CurrencyCode.EUR);
      await Assert.That(majorOverflow.Failed).IsTrue();
      await Assert.That(majorOverflow.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var exactOverflow = Money.TryFromMajorExact(100_000_000_000_000_000_000m, CurrencyCode.EUR);
      await Assert.That(exactOverflow.Failed).IsTrue();
      await Assert.That(exactOverflow.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      await Assert.That(() => Money.FromMinor(1, CurrencyCode.None)).Throws<InvalidCurrencyException>();
      await Assert.That(() => Money.FromMajor(1m, CurrencyCode.None)).Throws<InvalidCurrencyException>();
      await Assert.That(() => Money.FromMajor(decimal.MaxValue, CurrencyCode.EUR)).Throws<OverflowException>();
      await Assert.That(Money.TryFromMinor(1, CurrencyCode.None).Failed).IsTrue();
      await Assert.That(Money.TryFromMajor(1m, CurrencyCode.None).Failed).IsTrue();
      await Assert.That(Money.TryFromMajorExact(1m, CurrencyCode.None).Failed).IsTrue();
   }

   [Test]
   public async Task MoneyCheckedArithmeticOperatorsComparisonsAndInvalidOrderWorkCorrectly()
   {
      var a = Money.FromMinor(1500, CurrencyCode.EUR);
      var b = Money.FromMinor(500, CurrencyCode.EUR);
      var usd = Money.FromMinor(500, CurrencyCode.USD);
      Money uninit = default;

      await Assert.That((a + b).MinorUnits).IsEqualTo(2000L);
      await Assert.That((a - b).MinorUnits).IsEqualTo(1000L);
      await Assert.That((-a).MinorUnits).IsEqualTo(-1500L);
      await Assert.That((+a).MinorUnits).IsEqualTo(1500L);
      await Assert.That((a * 3L).MinorUnits).IsEqualTo(4500L);
      await Assert.That((3L * a).MinorUnits).IsEqualTo(4500L);
      await Assert.That((-a).Abs()).IsEqualTo(a);
      await Assert.That(a > b).IsTrue();
      await Assert.That(a >= b).IsTrue();
      await Assert.That(b < a).IsTrue();
      await Assert.That(b <= a).IsTrue();
      await Assert.That(a.CompareTo(b) > 0).IsTrue();

      var invalidOtherAdd = a.TryAdd(uninit);
      await Assert.That(invalidOtherAdd.Failed).IsTrue();
      await Assert.That(invalidOtherAdd.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var invalidOtherSub = a.TrySubtract(uninit);
      await Assert.That(invalidOtherSub.Failed).IsTrue();
      await Assert.That(invalidOtherSub.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var mismatchAdd = a.TryAdd(usd);
      await Assert.That(mismatchAdd.Failed).IsTrue();
      await Assert.That(mismatchAdd.Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);

      var maxEur = Money.FromMinor(long.MaxValue, CurrencyCode.EUR);
      var minEur = Money.FromMinor(long.MinValue, CurrencyCode.EUR);

      await Assert.That(maxEur.TryAdd(Money.FromMinor(1, CurrencyCode.EUR)).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(minEur.TrySubtract(Money.FromMinor(1, CurrencyCode.EUR)).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(minEur.TryNegate().Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(minEur.TryAbs().Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(() => minEur.Abs()).Throws<OverflowException>();
      await Assert.That(() => uninit.Abs()).Throws<InvalidCurrencyException>();
      await Assert.That(() => a + usd).Throws<CurrencyMismatchException>();
      await Assert.That(() => a - usd).Throws<CurrencyMismatchException>();
      await Assert.That(() => a < usd).Throws<CurrencyMismatchException>();
      await Assert.That(() => a + uninit).Throws<InvalidCurrencyException>();
      await Assert.That(() => uninit + a).Throws<InvalidCurrencyException>();

      await Assert.That(maxEur.TryMultiply(2L).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(a.TryMultiply(1.5m).Success.MinorUnits).IsEqualTo(2250L);
      await Assert.That(maxEur.TryMultiply(decimal.MaxValue).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(a.TryDivide(0m).Error.Code).IsEqualTo(MoneyErrorCode.DivisionByZero);
      await Assert.That(a.TryDivide(3m).Success.MinorUnits).IsEqualTo(500L);
      await Assert.That(maxEur.TryDivide(0.000000000000000001m).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var bps = Money.FromMinor(14_997, CurrencyCode.EUR).TryMultiplyBasisPoints(250, MoneyRoundingMode.ToEven);
      await Assert.That(bps.HasValue).IsTrue();
      await Assert.That(bps.Success.MinorUnits).IsEqualTo(375L);

      var bpsOverflow = maxEur.TryMultiplyBasisPoints(20_000);
      await Assert.That(bpsOverflow.Failed).IsTrue();
      await Assert.That(bpsOverflow.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
   }

   [Test]
   public async Task MoneyTrySumExactHandlesLargeSumsEmptyDefaultAndInvalidItems()
   {
      var bigPair = new[]
      {
         Money.FromMinor(long.MaxValue, CurrencyCode.USD),
         Money.FromMinor(long.MaxValue, CurrencyCode.USD)
      };

      var sumResult = Money.TrySumExact(bigPair);
      await Assert.That(sumResult.HasValue).IsTrue();
      await Assert.That(sumResult.Success.MinorUnits).IsEqualTo((Int128)long.MaxValue * 2);
      await Assert.That(sumResult.Success.FitsInMoney).IsFalse();

      var emptyValid = Money.TrySumExact([], CurrencyCode.EUR);
      await Assert.That(emptyValid.HasValue).IsTrue();
      await Assert.That(emptyValid.Success).IsEqualTo(BigMoney.Zero(CurrencyCode.EUR));

      var emptyInvalid = Money.TrySumExact([]);
      await Assert.That(emptyInvalid.Failed).IsTrue();
      await Assert.That(emptyInvalid.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var invalidSecond = Money.TrySumExact([Money.FromMinor(10, CurrencyCode.EUR), default]);
      await Assert.That(invalidSecond.Failed).IsTrue();
      await Assert.That(invalidSecond.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var mismatchedDefault = Money.TrySumExact([Money.FromMinor(10, CurrencyCode.EUR)], CurrencyCode.USD);
      await Assert.That(mismatchedDefault.Failed).IsTrue();
      await Assert.That(mismatchedDefault.Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);

      var mixed = Money.TrySumExact([Money.FromMinor(10, CurrencyCode.EUR), Money.FromMinor(10, CurrencyCode.USD)]);
      await Assert.That(mixed.Failed).IsTrue();
      await Assert.That(mixed.Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);
   }

   [Test]
   public async Task MoneyFormattingParsingUtf8AndUninitializedFailClosedWorkCorrectly()
   {
      var negEur = Money.FromMinor(-1234, CurrencyCode.EUR);
      var minJpy = Money.FromMinor(long.MinValue, CurrencyCode.JPY);

      await Assert.That(negEur.ToString()).IsEqualTo("-12.34 EUR");
      await Assert.That(negEur.ToString("I", CultureInfo.InvariantCulture)).IsEqualTo("EUR -12.34");
      await Assert.That(negEur.ToString("C", CultureInfo.InvariantCulture)).IsEqualTo("-€12.34");
      await Assert.That(negEur.ToString("N", CultureInfo.InvariantCulture)).IsEqualTo("-12.34");
      await Assert.That(negEur.ToString("M", CultureInfo.InvariantCulture)).IsEqualTo("-1234 EUR");
      await Assert.That(minJpy.ToString("G", CultureInfo.InvariantCulture)).IsEqualTo("-9223372036854775808 JPY");

      var utf8G = FormatUtf8(negEur, "G");
      var utf8I = FormatUtf8(negEur, "I");
      var utf8C = FormatUtf8(negEur, "C");
      var utf8N = FormatUtf8(negEur, "N");
      var utf8M = FormatUtf8(negEur, "M");
      await Assert.That(utf8G).IsEqualTo("-12.34 EUR");
      await Assert.That(utf8I).IsEqualTo("EUR -12.34");
      await Assert.That(utf8C).IsEqualTo("-€12.34");
      await Assert.That(utf8N).IsEqualTo("-12.34");
      await Assert.That(utf8M).IsEqualTo("-1234 EUR");

      await Assert.That(Money.Parse("-12.34 EUR", CultureInfo.InvariantCulture)).IsEqualTo(negEur);
      await Assert.That(Money.Parse("EUR\t-12.34", CultureInfo.InvariantCulture)).IsEqualTo(negEur);
      await Assert.That(Money.Parse("+12.3 EUR", CultureInfo.InvariantCulture).MinorUnits).IsEqualTo(1230L);
      await Assert.That(Money.Parse("-9223372036854775808 JPY", CultureInfo.InvariantCulture)).IsEqualTo(minJpy);
      await Assert.That(Money.Parse("  12.34 EUR  "u8, CultureInfo.InvariantCulture).MinorUnits).IsEqualTo(1234L);

      await Assert.That(Money.TryParse("   "u8, CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(Money.TryParse(""u8, CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(Money.TryParse("€12.34 EUR"u8, CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(Money.TryParse((string?)null, CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(Money.TryParseResult("10.005 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.PrecisionLoss);
      await Assert.That(Money.TryParseResult("10..5 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("10. EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("99999999999999999999 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      Money uninit = default;
      await Assert.That(() => uninit.ToString()).Throws<InvalidCurrencyException>();
      await Assert.That(() => $"Total: {uninit}").Throws<InvalidCurrencyException>();
      await Assert.That(() => FormatUtf8(uninit, "G")).Throws<InvalidCurrencyException>();
      await Assert.That(() => negEur.ToString("Z", CultureInfo.InvariantCulture)).Throws<FormatException>();
      await Assert.That(TryFormatSmallCharBuffer(negEur)).IsFalse();
      await Assert.That(TryFormatSmallUtf8Buffer(negEur)).IsFalse();
   }

   [Test]
   public async Task MoneyRoundingRationalHandlesExtremeValuesWithoutOverflow()
   {
      var maxDiv = Int128.MaxValue;
      var bigNum = Int128.MaxValue - 1;

      await Assert.That(MoneyRounding.RoundRational(bigNum, maxDiv, MoneyRoundingMode.AwayFromZero)).IsEqualTo((Int128)1);
      await Assert.That(MoneyRounding.RoundRational(bigNum, maxDiv, MoneyRoundingMode.ToEven)).IsEqualTo((Int128)1);
      await Assert.That(MoneyRounding.RoundRational(bigNum, maxDiv, MoneyRoundingMode.TowardZero)).IsEqualTo((Int128)0);
      await Assert.That(MoneyRounding.RoundRational(5, 2, MoneyRoundingMode.ToEven)).IsEqualTo((Int128)2);
      await Assert.That(MoneyRounding.RoundRational(7, 2, MoneyRoundingMode.ToEven)).IsEqualTo((Int128)4);
      await Assert.That(MoneyRounding.RoundRational(-5, 2, MoneyRoundingMode.AwayFromZero)).IsEqualTo((Int128)(-3));
      await Assert.That(MoneyRounding.RoundRational(-1, 2, MoneyRoundingMode.ToPositiveInfinity)).IsEqualTo((Int128)0);
      await Assert.That(MoneyRounding.RoundRational(-1, 2, MoneyRoundingMode.ToNegativeInfinity)).IsEqualTo((Int128)(-1));
      await Assert.That(() => MoneyRounding.RoundRational(1, 0, MoneyRoundingMode.ToEven)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => MoneyRounding.RoundRational(1, 2, (MoneyRoundingMode)99)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => MoneyRounding.RoundDecimal(1.5m, (MoneyRoundingMode)99)).Throws<ArgumentOutOfRangeException>();
   }

   private static string FormatUtf8(Money value, string format)
   {
      Span<byte> buf = stackalloc byte[64];
      var ok = value.TryFormat(buf, out var written, format.AsSpan(), CultureInfo.InvariantCulture);
      return ok ? Encoding.UTF8.GetString(buf[..written]) : string.Empty;
   }

   private static bool TryFormatSmallCharBuffer(Money value)
   {
      Span<char> tiny = stackalloc char[2];
      return value.TryFormat(tiny, out _, "G".AsSpan(), CultureInfo.InvariantCulture);
   }

   private static bool TryFormatSmallUtf8Buffer(Money value)
   {
      Span<byte> tiny = stackalloc byte[2];
      return value.TryFormat(tiny, out _, "G".AsSpan(), CultureInfo.InvariantCulture);
   }
}
