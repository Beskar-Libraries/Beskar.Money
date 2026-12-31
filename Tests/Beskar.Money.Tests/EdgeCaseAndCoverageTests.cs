using System.Globalization;
using System.Text;
using System.Text.Json;
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Fx;
using Beskar.Money.Serialization;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class EdgeCaseAndCoverageTests
{
   [Test]
   public async Task BigMoneyOperatorsComparisonsAndErrorPathsBehaveDeterministically()
   {
      var a = BigMoney.FromMinor(2000, CurrencyCode.EUR);
      var b = BigMoney.FromMinor(500, CurrencyCode.EUR);
      var usd = BigMoney.FromMinor(500, CurrencyCode.USD);
      BigMoney uninit = default;

      await Assert.That((a + b).MinorUnits).IsEqualTo((Int128)2500);
      await Assert.That((a - b).MinorUnits).IsEqualTo((Int128)1500);
      await Assert.That((-a).MinorUnits).IsEqualTo((Int128)(-2000));
      await Assert.That((+a).MinorUnits).IsEqualTo((Int128)2000);
      await Assert.That((a * 3).MinorUnits).IsEqualTo((Int128)6000);
      await Assert.That((3 * a).MinorUnits).IsEqualTo((Int128)6000);
      await Assert.That((-a).Abs()).IsEqualTo(a);
      await Assert.That(a > b).IsTrue();
      await Assert.That(a >= b).IsTrue();
      await Assert.That(b < a).IsTrue();
      await Assert.That(b <= a).IsTrue();
      await Assert.That(a.IsPositive).IsTrue();
      await Assert.That((-a).IsNegative).IsTrue();
      await Assert.That(BigMoney.Zero(CurrencyCode.EUR).IsZero).IsTrue();

      await Assert.That(uninit.TryAdd(a).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(a.TryAdd(uninit).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(a.TryAdd(usd).Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);
      await Assert.That(BigMoney.FromMinor(Int128.MaxValue, CurrencyCode.EUR).TryAdd(a).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      await Assert.That(uninit.TrySubtract(a).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(a.TrySubtract(uninit).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(a.TrySubtract(usd).Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);
      await Assert.That(BigMoney.FromMinor(Int128.MinValue, CurrencyCode.EUR).TrySubtract(a).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      await Assert.That(uninit.TryNegate().Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(uninit.TryAbs().Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(() => uninit.Abs()).Throws<InvalidCurrencyException>();
      await Assert.That(() => BigMoney.FromMinor(Int128.MinValue, CurrencyCode.EUR).Abs()).Throws<OverflowException>();
      await Assert.That(uninit.TryToMoney().Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(() => uninit.ToMoney()).Throws<InvalidCurrencyException>();
      await Assert.That(uninit.TryToMajorDecimal().Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(uninit.TryMultiply(2).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(BigMoney.FromMinor(Int128.MaxValue, CurrencyCode.EUR).TryMultiply(2).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(uninit.TryMultiplyBasisPoints(100).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      await Assert.That(() => new BigMoney(1, CurrencyCode.None)).Throws<InvalidCurrencyException>();
      await Assert.That(() => BigMoney.FromMajor(1m, CurrencyCode.None)).Throws<InvalidCurrencyException>();
      await Assert.That(BigMoney.TryFromMinor(1, CurrencyCode.None).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(BigMoney.TryFromMajor(1m, CurrencyCode.None).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(BigMoney.TryFromMajorExact(1m, CurrencyCode.None).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(BigMoney.TrySumExact([], CurrencyCode.EUR).Success).IsEqualTo(BigMoney.Zero(CurrencyCode.EUR));
      await Assert.That(BigMoney.TrySumExact([]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(BigMoney.TrySumExact([a], CurrencyCode.USD).Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);
      await Assert.That(BigMoney.TrySumExact([a, default]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(BigMoney.TrySumExact([a, usd]).Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);

      await Assert.That(() => a + usd).Throws<CurrencyMismatchException>();
      await Assert.That(() => a - uninit).Throws<InvalidCurrencyException>();
      await Assert.That(() => uninit + a).Throws<InvalidCurrencyException>();
   }

   [Test]
   public async Task MoneyAndBigMoneyParsingAndFormattingRejectEveryMalformedInput()
   {
      var eur = Money.FromMinor(-1234, CurrencyCode.EUR);
      var big = BigMoney.FromMinor(-1234, CurrencyCode.EUR);

      await Assert.That(TryFormatAllSpecsOnTinyBuffer(eur)).IsTrue();
      await Assert.That(TryFormatAllSpecsOnTinyBigBuffer(big)).IsTrue();

      await Assert.That(Money.TryParseResult("1".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("12345".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("12 34 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("12.34 ZZZ".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("- EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("12a34 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(Money.TryParseResult("-99999999999999999999 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(() => Money.Parse("bad", CultureInfo.InvariantCulture)).Throws<FormatException>();
      await Assert.That(() => Money.Parse("bad"u8, CultureInfo.InvariantCulture)).Throws<FormatException>();
      await Assert.That(Money.TryParse(new string('1', 70) + " EUR", CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(Money.TryParse(Encoding.ASCII.GetBytes(new string('1', 70) + " EUR"), CultureInfo.InvariantCulture, out _)).IsFalse();

      await Assert.That(BigMoney.TryParseResult("1".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("12345".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("12 34 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("12.34 ZZZ".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("- EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("12..34 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("12a34 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("12. EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.InvalidFormat);
      await Assert.That(BigMoney.TryParseResult("10.005 EUR".AsSpan()).Error.Code).IsEqualTo(MoneyErrorCode.PrecisionLoss);
      await Assert.That(BigMoney.TryParseResult(new string('9', 40) + " EUR").Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(BigMoney.TryParseResult("-" + new string('9', 39) + " EUR").Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(() => BigMoney.Parse("bad", CultureInfo.InvariantCulture)).Throws<FormatException>();
      await Assert.That(() => BigMoney.Parse("bad"u8, CultureInfo.InvariantCulture)).Throws<FormatException>();
      await Assert.That(BigMoney.TryParse((string?)null, CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(BigMoney.TryParse("€12 EUR"u8, CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(BigMoney.TryParse(Encoding.ASCII.GetBytes(new string('1', 100) + " EUR"), CultureInfo.InvariantCulture, out _)).IsFalse();
      await Assert.That(() => big.ToString("Z", CultureInfo.InvariantCulture)).Throws<FormatException>();
   }

   [Test]
   public async Task AllocatorBigIntSequentialStrategiesJsonFailuresAndFxEdgePathsWork()
   {
      var extremeDecimals = new[] { 0m, 1_000_000_000_000_000_000m, 0.000000000000000000000001m, 1_000_000_000_000_000_000m };
      var destFirst = new Money[4];
      var destLast = new Money[4];
      var destRr = new Money[4];

      await Assert.That(MoneyAllocator.AllocateByWeights(Money.FromMinor(101, CurrencyCode.EUR), extremeDecimals, destFirst, AllocationRemainderStrategy.First).HasValue).IsTrue();
      await Assert.That(MoneyAllocator.AllocateByWeights(Money.FromMinor(101, CurrencyCode.EUR), extremeDecimals, destLast, AllocationRemainderStrategy.Last).HasValue).IsTrue();
      await Assert.That(MoneyAllocator.AllocateByWeights(Money.FromMinor(-101, CurrencyCode.EUR), extremeDecimals, destRr, AllocationRemainderStrategy.DeterministicRoundRobin, 5).HasValue).IsTrue();
      await Assert.That(destFirst[0].MinorUnits).IsEqualTo(0L);
      await Assert.That(destLast[0].MinorUnits).IsEqualTo(0L);
      await Assert.That(Money.TrySumExact(destFirst).Success.MinorUnits).IsEqualTo((Int128)101);
      await Assert.That(Money.TrySumExact(destLast).Success.MinorUnits).IsEqualTo((Int128)101);
      await Assert.That(Money.TrySumExact(destRr).Success.MinorUnits).IsEqualTo((Int128)(-101));

      var largeDecimals = new decimal[70];
      var largeDecDest = new Money[70];

      for (var i = 0; i < largeDecimals.Length; i++)
      {
         largeDecimals[i] = i == 0 ? 0m : 1.5m + (i * 0.25m);
      }

      await Assert.That(MoneyAllocator.AllocateByWeights(Money.FromMinor(99_999, CurrencyCode.EUR), largeDecimals, largeDecDest, AllocationRemainderStrategy.Last).HasValue).IsTrue();
      await Assert.That(Money.TrySumExact(largeDecDest).Success.MinorUnits).IsEqualTo((Int128)99_999);

      var largeLines = new Money[70];
      var largeLineDest = new Money[70];

      for (var i = 0; i < largeLines.Length; i++)
      {
         largeLines[i] = Money.FromMinor(100 + i, CurrencyCode.EUR);
      }

      await Assert.That(MoneyAllocator.AllocateProportionally(Money.FromMinor(500, CurrencyCode.EUR), largeLines, largeLineDest).HasValue).IsTrue();
      await Assert.That(Money.TrySumExact(largeLineDest).Success.MinorUnits).IsEqualTo((Int128)500);

      await Assert.That(() => JsonSerializer.Deserialize("123", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize(""" "not-money" """, MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"abc","currency":"EUR"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"currency":"ZZZ"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"currency":true}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();

      await Assert.That(() => JsonSerializer.Deserialize("123", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize(""" "not-big" """, MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"not-int","currency":"EUR"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":true,"currency":"EUR"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100","currency":"ZZZ"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize(""" "ZZZ" """, MoneyJsonSerializerContext.Default.CurrencyCode)).Throws<JsonException>();

      var asOf = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
      var hugeRateSnap = FxRateSnapshot.CreateBuilder("huge", 1, "Test", asOf, asOf.AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1_000_000_000_000m)
         .Build();
      var convOverflow = FxConverter.ConvertCore(Money.FromMinor(long.MaxValue, CurrencyCode.EUR), CurrencyCode.USD, hugeRateSnap, FxConversionOptions.Default, asOf);
      await Assert.That(convOverflow.Failed).IsTrue();
      await Assert.That(convOverflow.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var invalidSource = FxConverter.ConvertCore(default, CurrencyCode.USD, hugeRateSnap, FxConversionOptions.Default, asOf);
      await Assert.That(invalidSource.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var invalidTarget = FxConverter.ConvertCore(Money.FromMinor(100, CurrencyCode.EUR), CurrencyCode.None, hugeRateSnap, FxConversionOptions.Default, asOf);
      await Assert.That(invalidTarget.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var bigIntRounding = MoneyRounding.TryRoundToInt128(123.5m, MoneyRoundingMode.ToEven);
      await Assert.That(bigIntRounding.HasValue).IsTrue();
      await Assert.That(bigIntRounding.Success).IsEqualTo((Int128)124);
   }

   private static bool TryFormatAllSpecsOnTinyBuffer(Money value)
   {
      Span<char> c = stackalloc char[1];
      Span<byte> b = stackalloc byte[1];
      string[] specs = ["G", "I", "C", "N", "M"];

      for (var i = 0; i < specs.Length; i++)
      {
         if (value.TryFormat(c, out _, specs[i].AsSpan(), CultureInfo.InvariantCulture))
         {
            return false;
         }

         if (value.TryFormat(b, out _, specs[i].AsSpan(), CultureInfo.InvariantCulture))
         {
            return false;
         }
      }

      return true;
   }

   private static bool TryFormatAllSpecsOnTinyBigBuffer(BigMoney value)
   {
      Span<char> c = stackalloc char[1];
      Span<byte> b = stackalloc byte[1];
      string[] specs = ["G", "I", "C", "N", "M"];

      for (var i = 0; i < specs.Length; i++)
      {
         if (value.TryFormat(c, out _, specs[i].AsSpan(), CultureInfo.InvariantCulture))
         {
            return false;
         }

         if (value.TryFormat(b, out _, specs[i].AsSpan(), CultureInfo.InvariantCulture))
         {
            return false;
         }
      }

      Span<byte> bigUtf8 = stackalloc byte[96];

      for (var i = 0; i < specs.Length; i++)
      {
         if (!value.TryFormat(bigUtf8, out _, specs[i].AsSpan(), CultureInfo.InvariantCulture))
         {
            return false;
         }
      }

      return true;
   }
}
