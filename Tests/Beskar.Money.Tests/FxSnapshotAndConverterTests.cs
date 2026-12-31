using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Fx;
using Beskar.Money.Observers;
using Beskar.Money.Tests.Helpers;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class FxSnapshotAndConverterTests
{
   [Test]
   public async Task FxRateValidationAndInversionEnforceInvariants()
   {
      var valid = FxRate.TryCreate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m);
      await Assert.That(valid.HasValue).IsTrue();
      await Assert.That(valid.Success.IsValid).IsTrue();
      await Assert.That(valid.Success.ToString()).IsEqualTo("EUR/USD=1.0850");

      var inverted = valid.Success.TryInvert();
      await Assert.That(inverted.HasValue).IsTrue();
      await Assert.That(inverted.Success.BaseCurrency).IsEqualTo(CurrencyCode.USD);
      await Assert.That(inverted.Success.QuoteCurrency).IsEqualTo(CurrencyCode.EUR);

      await Assert.That(FxRate.TryCreate(CurrencyCode.EUR, CurrencyCode.EUR, 1m).HasValue).IsTrue();
      await Assert.That(FxRate.TryCreate(CurrencyCode.EUR, CurrencyCode.EUR, 1.1m).Failed).IsTrue();
      await Assert.That(FxRate.TryCreate(CurrencyCode.EUR, CurrencyCode.USD, 0m).Failed).IsTrue();
      await Assert.That(FxRate.TryCreate(CurrencyCode.None, CurrencyCode.USD, 1m).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(FxRate.TryCreate(CurrencyCode.EUR, CurrencyCode.None, 1m).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(default(FxRate).IsValid).IsFalse();
      await Assert.That(default(FxRate).TryInvert().Failed).IsTrue();
      await Assert.That(() => new FxRate(CurrencyCode.None, CurrencyCode.USD, 1m)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => new FxRate(CurrencyCode.EUR, CurrencyCode.EUR, 2m)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => new FxRate(CurrencyCode.EUR, CurrencyCode.USD, -1m)).Throws<ArgumentOutOfRangeException>();
   }

   [Test]
   public async Task FxRateSnapshotFingerprintIsOrderAndTrailingZeroInvariantAndHalfOpenExpiryEnforced()
   {
      var asOf = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
      var expires = asOf.AddHours(1);

      var snapA = FxRateSnapshot.CreateBuilder("ecb-1", 1, "ECB", asOf, expires, CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.4500m)
         .Build();

      var snapB = FxRateSnapshot.CreateBuilder("ecb-1", 1, "ECB", asOf, expires, CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.45m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.085m)
         .Build();

      await Assert.That(snapA.FingerprintSha256Hex).IsEqualTo(snapB.FingerprintSha256Hex);
      await Assert.That(snapA.FingerprintSha256Hex.Length).IsEqualTo(64);
      await Assert.That(snapA.IsExpiredAt(asOf)).IsFalse();
      await Assert.That(snapA.IsExpiredAt(expires.AddTicks(-1))).IsFalse();
      await Assert.That(snapA.IsExpiredAt(expires)).IsTrue();
      await Assert.That(snapA.IsExpiredAt(expires.AddTicks(1))).IsTrue();

      var dup = FxRateSnapshot.CreateBuilder("dup", 1, "ECB", asOf, expires)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.2m)
         .TryBuild();
      await Assert.That(dup.Failed).IsTrue();
      await Assert.That(dup.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      await Assert.That(FxRateSnapshot.CreateBuilder("", 1, "ECB", asOf, expires).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m).TryBuild().Failed).IsTrue();
      await Assert.That(FxRateSnapshot.CreateBuilder("s", 0, "ECB", asOf, expires).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m).TryBuild().Failed).IsTrue();
      await Assert.That(FxRateSnapshot.CreateBuilder("s", 1, "", asOf, expires).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m).TryBuild().Failed).IsTrue();
      await Assert.That(FxRateSnapshot.CreateBuilder("s", 1, "ECB", asOf, asOf).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m).TryBuild().Failed).IsTrue();
      await Assert.That(FxRateSnapshot.CreateBuilder("s", 1, "ECB", asOf, expires).TryBuild().Failed).IsTrue();
      await Assert.That(FxRateSnapshot.CreateBuilder("s", 1, "ECB", asOf, expires).AddRate(default).TryBuild().Failed).IsTrue();
      await Assert.That(() => FxRateSnapshot.CreateBuilder("s", 1, "ECB", asOf, expires).Build()).Throws<InvalidOperationException>();
   }

   [Test]
   public async Task FxConverterHandlesDirectInverseExactRationalTriangulationScaleFactorsAndExpiry()
   {
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var store = new InMemoryFxRateStore(timeProvider: clock);
      var converter = new FxConverter(store, clock);

      var noSnapshot = await converter.ConvertAsync(Money.FromMajor(10m, CurrencyCode.EUR), CurrencyCode.USD);
      await Assert.That(noSnapshot.Failed).IsTrue();
      await Assert.That(noSnapshot.Error.Code).IsEqualTo(MoneyErrorCode.FxRateNotFound);

      var asOf = clock.GetUtcNow();
      var snap = FxRateSnapshot.CreateBuilder("fx-v1", 1, "ECB", asOf, asOf.AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 3m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.GBP, 3m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 160m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.KWD, 0.335m)
         .Build();

      await store.PublishAsync(snap);

      var same = await converter.ConvertAsync(Money.FromMajor(42.50m, CurrencyCode.EUR), CurrencyCode.EUR);
      await Assert.That(same.HasValue).IsTrue();
      await Assert.That(same.Success.Converted).IsEqualTo(Money.FromMajor(42.50m, CurrencyCode.EUR));
      await Assert.That(same.Success.EffectiveRate).IsEqualTo(1m);

      var repeatingInverse = await converter.ConvertAsync(Money.FromMajor(30.00m, CurrencyCode.USD), CurrencyCode.EUR);
      await Assert.That(repeatingInverse.HasValue).IsTrue();
      await Assert.That(repeatingInverse.Success.WasInverted).IsTrue();
      await Assert.That(repeatingInverse.Success.Converted).IsEqualTo(Money.FromMajor(10.00m, CurrencyCode.EUR));

      var repeatingTriangulated = await converter.ConvertAsync(Money.FromMajor(100.00m, CurrencyCode.USD), CurrencyCode.GBP);
      await Assert.That(repeatingTriangulated.HasValue).IsTrue();
      await Assert.That(repeatingTriangulated.Success.WasTriangulated).IsTrue();
      await Assert.That(repeatingTriangulated.Success.PivotUsed).IsEqualTo(CurrencyCode.EUR);
      await Assert.That(repeatingTriangulated.Success.Converted).IsEqualTo(Money.FromMajor(100.00m, CurrencyCode.GBP));
      await Assert.That(repeatingTriangulated.Success.EffectiveRate).IsEqualTo(1m);

      var eurToJpy = await converter.ConvertAsync(Money.FromMajor(10.00m, CurrencyCode.EUR), CurrencyCode.JPY);
      await Assert.That(eurToJpy.HasValue).IsTrue();
      await Assert.That(eurToJpy.Success.Converted).IsEqualTo(Money.FromMinor(1600, CurrencyCode.JPY));

      var eurToKwd = await converter.ConvertAsync(Money.FromMajor(10.00m, CurrencyCode.EUR), CurrencyCode.KWD);
      await Assert.That(eurToKwd.HasValue).IsTrue();
      await Assert.That(eurToKwd.Success.Converted).IsEqualTo(Money.FromMinor(3350, CurrencyCode.KWD));

      var inverseBlocked = await converter.ConvertAsync(
         Money.FromMajor(10m, CurrencyCode.USD),
         CurrencyCode.EUR,
         new FxConversionOptions(AllowInverse: false, AllowTriangulation: false));
      await Assert.That(inverseBlocked.Failed).IsTrue();
      await Assert.That(inverseBlocked.Error.Code).IsEqualTo(MoneyErrorCode.FxRateNotFound);

      clock.Advance(TimeSpan.FromHours(1));
      var expiredFail = await converter.ConvertAsync(Money.FromMajor(10m, CurrencyCode.EUR), CurrencyCode.USD);
      await Assert.That(expiredFail.Failed).IsTrue();
      await Assert.That(expiredFail.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotExpired);

      var expiredAllowed = await converter.ConvertAsync(
         Money.FromMajor(10m, CurrencyCode.EUR),
         CurrencyCode.USD,
         new FxConversionOptions(AllowExpiredSnapshot: true));
      await Assert.That(expiredAllowed.HasValue).IsTrue();
      await Assert.That(expiredAllowed.Success.Converted).IsEqualTo(Money.FromMajor(30m, CurrencyCode.USD));

      var underflowSnap = FxRateSnapshot.CreateBuilder("underflow", 2, "Test", asOf, asOf.AddHours(2), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 100_000_000_000_000_000m)
         .AddRate(CurrencyCode.EUR, CurrencyCode.GBP, 0.00000000000000000001m)
         .Build();
      var underflowResult = FxConverter.ConvertCore(
         Money.FromMajor(1m, CurrencyCode.USD),
         CurrencyCode.GBP,
         underflowSnap,
         FxConversionOptions.Default,
         asOf);
      await Assert.That(underflowResult.Failed).IsTrue();
      await Assert.That(underflowResult.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
   }

   [Test]
   public async Task InMemoryFxRateStoreEnforcesMonotonicityValidationAndDuplicateIdEvictionSafety()
   {
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var observer = new SignalingMoneyObserver();
      var store = new InMemoryFxRateStore(maxRetainedSnapshots: 2, timeProvider: clock, dispatcher: new MoneyObserverDispatcher([observer]));
      var asOf = clock.GetUtcNow();

      var invalidCustom = new InvalidCustomFxRateSnapshot("", 1, asOf, asOf.AddHours(1), [new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.1m)]);
      var invalidRes = await store.PublishAsync(invalidCustom);
      await Assert.That(invalidRes.Failed).IsTrue();
      await Assert.That(invalidRes.Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var emptyCustom = new InvalidCustomFxRateSnapshot("empty", 1, asOf, asOf.AddHours(1), []);
      await Assert.That((await store.PublishAsync(emptyCustom)).Error.Code).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var a1 = FxRateSnapshot.CreateBuilder("snap-a", 1, "ECB", asOf, asOf.AddHours(1)).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.10m).Build();
      var a2 = FxRateSnapshot.CreateBuilder("snap-a", 2, "ECB", asOf, asOf.AddHours(1)).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.11m).Build();
      var b3 = FxRateSnapshot.CreateBuilder("snap-b", 3, "ECB", asOf, asOf.AddHours(1)).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.12m).Build();
      var c4 = FxRateSnapshot.CreateBuilder("snap-c", 4, "ECB", asOf, asOf.AddHours(1)).AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.13m).Build();

      await Assert.That((await store.PublishAsync(a1)).HasValue).IsTrue();
      await Assert.That((await store.PublishAsync(a1)).Error.Code).IsEqualTo(MoneyErrorCode.FxVersionRegression);
      await Assert.That((await store.PublishAsync(a2)).HasValue).IsTrue();
      await Assert.That((await store.PublishAsync(b3)).HasValue).IsTrue();
      await Assert.That(store.TryGetSnapshot("snap-a", out var stillA2)).IsTrue();
      await Assert.That(stillA2?.Version).IsEqualTo(2L);

      await Assert.That((await store.PublishAsync(c4)).HasValue).IsTrue();
      await Assert.That(store.TryGetSnapshot("snap-a", out _)).IsFalse();
      await Assert.That(store.TryGetSnapshot("snap-b", out _)).IsTrue();
      await Assert.That(store.TryGetSnapshot("snap-c", out _)).IsTrue();
      await Assert.That(store.TryGetSnapshot("", out _)).IsFalse();
      await Assert.That(store.GetCurrentSnapshot()?.Version).IsEqualTo(4L);
   }
}
