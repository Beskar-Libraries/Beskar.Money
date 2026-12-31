using System.Globalization;
using System.Text.Json;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Fx;
using Beskar.Money.Serialization;
using Beskar.Money.Tests.Helpers;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class AdversarialAuditRegressionTests
{
   [Test]
   public async Task MoneyExactDecimalMultiplyDivideAndNegativeZeroPreventDoubleRoundingAndUnderflow()
   {
      var oneUsd = Money.FromMinor(1, CurrencyCode.USD);
      var negOneUsd = Money.FromMinor(-1, CurrencyCode.USD);

      var divTinyCeil = oneUsd.TryDivide(decimal.MaxValue, MoneyRoundingMode.ToPositiveInfinity);
      await Assert.That(divTinyCeil.HasValue).IsTrue();
      await Assert.That(divTinyCeil.Success.MinorUnits).IsEqualTo(1L);

      var divNegTinyFloor = negOneUsd.TryDivide(decimal.MaxValue, MoneyRoundingMode.ToNegativeInfinity);
      await Assert.That(divNegTinyFloor.HasValue).IsTrue();
      await Assert.That(divNegTinyFloor.Success.MinorUnits).IsEqualTo(-1L);

      var divPosByNegTinyFloor = oneUsd.TryDivide(-decimal.MaxValue, MoneyRoundingMode.ToNegativeInfinity);
      await Assert.That(divPosByNegTinyFloor.HasValue).IsTrue();
      await Assert.That(divPosByNegTinyFloor.Success.MinorUnits).IsEqualTo(-1L);

      var divNegZero = oneUsd.TryDivide(-0.0m);
      await Assert.That(divNegZero.Failed).IsTrue();
      await Assert.That(divNegZero.Error.Code).IsEqualTo(MoneyErrorCode.DivisionByZero);

      var mulNegZero = oneUsd.TryMultiply(-0.0m);
      await Assert.That(mulNegZero.HasValue).IsTrue();
      await Assert.That(mulNegZero.Success.MinorUnits).IsEqualTo(0L);

      var bigOdd = Money.FromMinor(1_000_000_000_000_000_001L, CurrencyCode.USD);
      var noDoubleRound = bigOdd.TryMultiply(0.5000000000000000000000000001m, MoneyRoundingMode.ToEven);
      await Assert.That(noDoubleRound.HasValue).IsTrue();
      await Assert.That(noDoubleRound.Success.MinorUnits).IsEqualTo(500_000_000_000_000_001L);

      var hugeBase = Money.FromMinor(2_000_000_000_000_000_000L, CurrencyCode.USD);
      var ceilTail = hugeBase.TryMultiply(4.0000000000000000000000000001m, MoneyRoundingMode.ToPositiveInfinity);
      await Assert.That(ceilTail.HasValue).IsTrue();
      await Assert.That(ceilTail.Success.MinorUnits).IsEqualTo(8_000_000_000_000_000_001L);

      var minMoney = Money.FromMinor(long.MinValue, CurrencyCode.USD);
      await Assert.That(minMoney.TryMultiply(-1m).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(minMoney.TryDivide(-1m).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(minMoney.TryDivide(1m).Success.MinorUnits).IsEqualTo(long.MinValue);

      var negZeroFromMajor = Money.TryFromMajor(-0.0m, CurrencyCode.EUR);
      await Assert.That(negZeroFromMajor.HasValue).IsTrue();
      await Assert.That(negZeroFromMajor.Success.MinorUnits).IsEqualTo(0L);

      var parsedNegZero = Money.Parse("-0.00 EUR", CultureInfo.InvariantCulture);
      await Assert.That(parsedNegZero.MinorUnits).IsEqualTo(0L);

      var badMode = (MoneyRoundingMode)99;
      await Assert.That(() => MoneyRounding.RoundRational(10, 5, badMode)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => Money.TryFromMajor(10m, CurrencyCode.EUR, badMode)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => BigMoney.TryFromMajor(10m, CurrencyCode.EUR, badMode)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => oneUsd.TryMultiply(2m, badMode)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => oneUsd.TryDivide(2m, badMode)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => oneUsd.TryMultiplyBasisPoints(10_000, badMode)).Throws<ArgumentOutOfRangeException>();
   }

   [Test]
   public async Task BigMoneyToMajorDecimalBasisPointsAndTrySumExactFailClosedCorrectly()
   {
      var overflowPlusFrac = BigMoney.FromMinor(((Int128)decimal.MaxValue * 100) + 49, CurrencyCode.USD);
      var overflowRes = overflowPlusFrac.TryToMajorDecimal();
      await Assert.That(overflowRes.Failed).IsTrue();
      await Assert.That(overflowRes.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var precisionLossVal = BigMoney.FromMinor(Int128.Parse("792281625142643375935439503355", CultureInfo.InvariantCulture), CurrencyCode.USD);
      var precisionRes = precisionLossVal.TryToMajorDecimal();
      await Assert.That(precisionRes.Failed).IsTrue();
      await Assert.That(precisionRes.Error.Code).IsEqualTo(MoneyErrorCode.PrecisionLoss);

      var exactTrailingZeroVal = BigMoney.FromMinor(Int128.Parse("792281625142643375935439503350", CultureInfo.InvariantCulture), CurrencyCode.USD);
      var exactRes = exactTrailingZeroVal.TryToMajorDecimal();
      await Assert.That(exactRes.HasValue).IsTrue();
      await Assert.That(exactRes.Success).IsEqualTo(7922816251426433759354395033.5m);

      var maxBig = BigMoney.FromMinor(Int128.MaxValue, CurrencyCode.USD);
      var fullBpsMax = maxBig.TryMultiplyBasisPoints(10_000);
      await Assert.That(fullBpsMax.HasValue).IsTrue();
      await Assert.That(fullBpsMax.Success.MinorUnits).IsEqualTo(Int128.MaxValue);

      var halfBpsMax = maxBig.TryMultiplyBasisPoints(5_000, MoneyRoundingMode.TowardZero);
      await Assert.That(halfBpsMax.HasValue).IsTrue();
      await Assert.That(halfBpsMax.Success.MinorUnits).IsEqualTo(Int128.MaxValue / 2);

      var overBpsMax = maxBig.TryMultiplyBasisPoints(10_001);
      await Assert.That(overBpsMax.Failed).IsTrue();
      await Assert.That(overBpsMax.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var minBig = BigMoney.FromMinor(Int128.MinValue, CurrencyCode.USD);
      var fullBpsMin = minBig.TryMultiplyBasisPoints(10_000);
      await Assert.That(fullBpsMin.HasValue).IsTrue();
      await Assert.That(fullBpsMin.Success.MinorUnits).IsEqualTo(Int128.MinValue);

      var negateBpsMin = minBig.TryMultiplyBasisPoints(-10_000);
      await Assert.That(negateBpsMin.Failed).IsTrue();
      await Assert.That(negateBpsMin.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var badDefaultMoney = Money.TrySumExact([Money.FromMinor(100, CurrencyCode.EUR)], (CurrencyCode)9999);
      await Assert.That(badDefaultMoney.Failed).IsTrue();
      await Assert.That(badDefaultMoney.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var badDefaultBig = BigMoney.TrySumExact([BigMoney.FromMinor(100, CurrencyCode.EUR)], (CurrencyCode)9999);
      await Assert.That(badDefaultBig.Failed).IsTrue();
      await Assert.That(badDefaultBig.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
   }

   [Test]
   public async Task JsonConvertersRejectCaseVariantSmugglingTruncatedJsonAndSupportCurrencyDictionaryKeys()
   {
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"MINORUNITS":999,"currency":"EUR"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"currency":"EUR","CURRENCY":"USD"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"currency":"EUR","\u0043URRENCY":"USD"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"currency":"EUR" """, MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();

      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100","MINORUNITS":"999","currency":"EUR"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100","currency":"EUR","CURRENCY":"USD"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100","currency":"EUR" """, MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();

      var map = new Dictionary<CurrencyCode, Money>
      {
         [CurrencyCode.EUR] = Money.FromMinor(1234, CurrencyCode.EUR),
         [CurrencyCode.JPY] = Money.FromMinor(500, CurrencyCode.JPY)
      };

      var mapJson = JsonSerializer.Serialize(map);
      var mapRoundtrip = JsonSerializer.Deserialize<Dictionary<CurrencyCode, Money>>(mapJson);
      await Assert.That(mapRoundtrip).IsNotNull();

      if (mapRoundtrip is not null)
      {
         await Assert.That(mapRoundtrip[CurrencyCode.EUR]).IsEqualTo(Money.FromMinor(1234, CurrencyCode.EUR));
         await Assert.That(mapRoundtrip[CurrencyCode.JPY]).IsEqualTo(Money.FromMinor(500, CurrencyCode.JPY));
      }

      var escapedKeyMap = JsonSerializer.Deserialize<Dictionary<CurrencyCode, Money>>("""{"\u0045UR":{"minorUnits":100,"currency":"EUR"}}""");
      await Assert.That(escapedKeyMap).IsNotNull();

      if (escapedKeyMap is not null)
      {
         await Assert.That(escapedKeyMap[CurrencyCode.EUR]).IsEqualTo(Money.FromMinor(100, CurrencyCode.EUR));
      }

      await Assert.That(() => JsonSerializer.Deserialize<Dictionary<CurrencyCode, Money>>("""{"ZZZ":{"minorUnits":100,"currency":"EUR"}}""")).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Serialize(new Dictionary<CurrencyCode, Money> { [CurrencyCode.None] = Money.FromMinor(100, CurrencyCode.EUR) })).Throws<JsonException>();
   }

   [Test]
   public async Task FxConverterExactRationalMathAndMalformedCustomSnapshotsFailClosed()
   {
      var asOf = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
      var expires = asOf.AddHours(1);

      var hugeTriSnap = FxRateSnapshot.CreateBuilder("huge-tri", 1, "Test", asOf, expires, CurrencyCode.EUR)
         .AddRate(CurrencyCode.USD, CurrencyCode.EUR, 100_000_000_000_000_000_000m)
         .AddRate(CurrencyCode.GBP, CurrencyCode.EUR, 300_000_000_000_000_000_000m)
         .Build();

      var exactThird = FxConverter.ConvertCore(
         Money.FromMinor(3_000_000_000L, CurrencyCode.USD),
         CurrencyCode.GBP,
         hugeTriSnap,
         new FxConversionOptions(Rounding: MoneyRoundingMode.TowardZero),
         asOf);
      await Assert.That(exactThird.HasValue).IsTrue();
      await Assert.That(exactThird.Success.Converted.MinorUnits).IsEqualTo(1_000_000_000L);

      var tinySnap = FxRateSnapshot.CreateBuilder("tiny-rate", 2, "Test", asOf, expires, CurrencyCode.EUR)
         .AddRate(CurrencyCode.CLF, CurrencyCode.JPY, 0.0000000000000000000000001m)
         .Build();

      var tinyCeil = FxConverter.ConvertCore(
         Money.FromMinor(1, CurrencyCode.CLF),
         CurrencyCode.JPY,
         tinySnap,
         new FxConversionOptions(Rounding: MoneyRoundingMode.ToPositiveInfinity),
         asOf);
      await Assert.That(tinyCeil.HasValue).IsTrue();
      await Assert.That(tinyCeil.Success.Converted.MinorUnits).IsEqualTo(1L);

      await Assert.That(() => FxConverter.ConvertCore(
         Money.FromMinor(100, CurrencyCode.EUR),
         CurrencyCode.EUR,
         tinySnap,
         new FxConversionOptions(Rounding: (MoneyRoundingMode)99),
         asOf)).Throws<ArgumentOutOfRangeException>();

      var brokenExpirySnap = new MaliciousCustomFxRateSnapshot(
         "broken-exp",
         1,
         "Custom",
         asOf,
         expires,
         CurrencyCode.EUR,
         "abcd",
         [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)],
         ignoreExpiry: true);

      var expiredRes = FxConverter.ConvertCore(Money.FromMinor(100, CurrencyCode.EUR), CurrencyCode.USD, brokenExpirySnap, FxConversionOptions.Default, expires);
      await Assert.That(expiredRes.Failed).IsTrue();
      await Assert.That(expiredRes.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotExpired);

      var defaultRateSnap = new MaliciousCustomFxRateSnapshot(
         "zero-rate",
         1,
         "Custom",
         asOf,
         expires,
         CurrencyCode.EUR,
         "abcd",
         [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)],
         directLookupOverride: (_, _) => (true, default));

      var directBadRes = FxConverter.ConvertCore(Money.FromMinor(100, CurrencyCode.EUR), CurrencyCode.USD, defaultRateSnap, FxConversionOptions.Default, asOf);
      await Assert.That(directBadRes.Failed).IsTrue();
      await Assert.That(directBadRes.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var triDivZeroSnap = new MaliciousCustomFxRateSnapshot(
         "tri-bad",
         1,
         "Custom",
         asOf,
         expires,
         CurrencyCode.EUR,
         "abcd",
         [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)],
         directLookupOverride: (from, to) => from == CurrencyCode.EUR && to == CurrencyCode.USD
            ? (true, default)
            : (false, default));

      var triBadRes = FxConverter.ConvertCore(Money.FromMinor(100, CurrencyCode.USD), CurrencyCode.GBP, triDivZeroSnap, FxConversionOptions.Default, asOf);
      await Assert.That(triBadRes.Failed).IsTrue();
      await Assert.That(triBadRes.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var mismatchedPairSnap = new MaliciousCustomFxRateSnapshot(
         "wrong-pair",
         1,
         "Custom",
         asOf,
         expires,
         CurrencyCode.EUR,
         "abcd",
         [new FxRate(CurrencyCode.EUR, CurrencyCode.GBP, 0.85m)],
         directLookupOverride: (_, _) => (true, new FxRate(CurrencyCode.EUR, CurrencyCode.GBP, 0.85m)));

      var mismatchPairRes = FxConverter.ConvertCore(Money.FromMinor(100, CurrencyCode.EUR), CurrencyCode.USD, mismatchedPairSnap, FxConversionOptions.Default, asOf);
      await Assert.That(mismatchPairRes.Failed).IsTrue();
      await Assert.That(mismatchPairRes.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);
   }

   [Test]
   public async Task InMemoryFxRateStoreRejectsMalformedCustomSnapshotsAndBoundsRepeatedIdEviction()
   {
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var store = new InMemoryFxRateStore(maxRetainedSnapshots: 2, timeProvider: clock);
      var asOf = clock.GetUtcNow();
      var expires = asOf.AddHours(1);

      var blankSource = new MaliciousCustomFxRateSnapshot("s1", 1, " ", asOf, expires, CurrencyCode.EUR, "abcd", [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)]);
      await Assert.That((await store.PublishAsync(blankSource)).Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var blankFp = new MaliciousCustomFxRateSnapshot("s2", 1, "Custom", asOf, expires, CurrencyCode.EUR, "", [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)]);
      await Assert.That((await store.PublishAsync(blankFp)).Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var badCount = new MaliciousCustomFxRateSnapshot("s3", 1, "Custom", asOf, expires, CurrencyCode.EUR, "abcd", [], reportedCount: 1);
      await Assert.That((await store.PublishAsync(badCount)).Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var defaultRate = new MaliciousCustomFxRateSnapshot("s4", 1, "Custom", asOf, expires, CurrencyCode.EUR, "abcd", [default]);
      await Assert.That((await store.PublishAsync(defaultRate)).Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var dupRates = new MaliciousCustomFxRateSnapshot(
         "s5",
         1,
         "Custom",
         asOf,
         expires,
         CurrencyCode.EUR,
         "abcd",
         [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m), new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.2m)]);
      await Assert.That((await store.PublishAsync(dupRates)).Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var badPivot = new MaliciousCustomFxRateSnapshot("s6", 1, "Custom", asOf, expires, (CurrencyCode)9999, "abcd", [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)]);
      await Assert.That((await store.PublishAsync(badPivot)).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var snapA = FxRateSnapshot.CreateBuilder("snap-a", 1, "ECB", asOf, expires).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m).Build();
      await Assert.That((await store.PublishAsync(snapA)).HasValue).IsTrue();

      for (var v = 2; v <= 500; v++)
      {
         var snapB = FxRateSnapshot.CreateBuilder("snap-b", v, "ECB", asOf, expires).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m).Build();
         var published = await store.PublishAsync(snapB);
         await Assert.That(published.HasValue).IsTrue();
      }

      await Assert.That(store.TryGetSnapshot("snap-a", out var keptA)).IsTrue();
      await Assert.That(keptA?.Version).IsEqualTo(1L);
      await Assert.That(store.TryGetSnapshot("snap-b", out var keptB)).IsTrue();
      await Assert.That(keptB?.Version).IsEqualTo(500L);

      var snapC = FxRateSnapshot.CreateBuilder("snap-c", 501, "ECB", asOf, expires).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.2m).Build();
      await Assert.That((await store.PublishAsync(snapC)).HasValue).IsTrue();
      await Assert.That(store.TryGetSnapshot("snap-a", out _)).IsFalse();
      await Assert.That(store.TryGetSnapshot("snap-b", out _)).IsTrue();
      await Assert.That(store.TryGetSnapshot("snap-c", out _)).IsTrue();
   }
}
