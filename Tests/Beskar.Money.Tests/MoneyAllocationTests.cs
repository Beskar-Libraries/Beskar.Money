using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class MoneyAllocationTests
{
   [Test]
   public async Task AllocateEvenlyConservesEveryPennyAcrossAllStrategiesAndSigns()
   {
      var total = Money.FromMinor(10_000, CurrencyCode.EUR);
      var first = new Money[3];
      var last = new Money[3];
      var rr0 = new Money[3];
      var rr1 = new Money[3];
      var rrNeg = new Money[3];

      await Assert.That(MoneyAllocator.AllocateEvenly(total, first, AllocationRemainderStrategy.First).HasValue).IsTrue();
      await Assert.That(first[0].MinorUnits).IsEqualTo(3334L);
      await Assert.That(first[1].MinorUnits).IsEqualTo(3333L);
      await Assert.That(first[2].MinorUnits).IsEqualTo(3333L);

      await Assert.That(MoneyAllocator.AllocateEvenly(total, last, AllocationRemainderStrategy.Last).HasValue).IsTrue();
      await Assert.That(last[0].MinorUnits).IsEqualTo(3333L);
      await Assert.That(last[1].MinorUnits).IsEqualTo(3333L);
      await Assert.That(last[2].MinorUnits).IsEqualTo(3334L);

      await Assert.That(MoneyAllocator.AllocateEvenly(total, rr0, AllocationRemainderStrategy.DeterministicRoundRobin, 0).HasValue).IsTrue();
      await Assert.That(MoneyAllocator.AllocateEvenly(total, rr1, AllocationRemainderStrategy.DeterministicRoundRobin, 1).HasValue).IsTrue();
      await Assert.That(MoneyAllocator.AllocateEvenly(total, rrNeg, AllocationRemainderStrategy.DeterministicRoundRobin, -1).HasValue).IsTrue();
      await Assert.That(rr0[0].MinorUnits).IsEqualTo(3334L);
      await Assert.That(rr1[1].MinorUnits).IsEqualTo(3334L);
      await Assert.That(rrNeg[2].MinorUnits).IsEqualTo(3334L);

      var negTotal = Money.FromMinor(-10_000, CurrencyCode.EUR);
      var negArray = MoneyAllocator.AllocateEvenly(negTotal, 3, AllocationRemainderStrategy.First);
      await Assert.That(negArray.HasValue).IsTrue();

      if (negArray.HasValue)
      {
         await Assert.That(negArray.Success[0].MinorUnits).IsEqualTo(-3334L);
         await Assert.That(Money.TrySumExact(negArray.Success).Success.MinorUnits).IsEqualTo((Int128)(-10_000));
      }

      var minTotal = Money.FromMinor(long.MinValue, CurrencyCode.EUR);
      var minDest = new Money[3];
      await Assert.That(MoneyAllocator.AllocateEvenly(minTotal, minDest).HasValue).IsTrue();
      await Assert.That(Money.TrySumExact(minDest).Success.MinorUnits).IsEqualTo((Int128)long.MinValue);
   }

   [Test]
   public async Task AllocateByWeightsHandlesHamiltonLargeBatchesZeroWeightsAndDecimalBigIntFallback()
   {
      var weights = new long[100];
      var dest = new Money[100];

      for (var i = 0; i < weights.Length; i++)
      {
         weights[i] = i % 7 == 0 ? 0 : (i * 13) + 1;
      }

      var total = Money.FromMinor(123_456_789L, CurrencyCode.USD);
      var largeResult = MoneyAllocator.AllocateByWeights(total, weights, dest, AllocationRemainderStrategy.LargestRemainder);
      await Assert.That(largeResult.HasValue).IsTrue();
      await Assert.That(largeResult.Success).IsEqualTo(100);
      await Assert.That(Money.TrySumExact(dest).Success.MinorUnits).IsEqualTo((Int128)total.MinorUnits);

      for (var i = 0; i < weights.Length; i++)
      {
         if (weights[i] == 0)
         {
            await Assert.That(dest[i].MinorUnits).IsEqualTo(0L);
         }
      }

      var intWeights = new int[80];
      var intDest = new Money[80];

      for (var i = 0; i < intWeights.Length; i++)
      {
         intWeights[i] = i + 1;
      }

      var intRes = MoneyAllocator.AllocateByWeights(total, intWeights, intDest, AllocationRemainderStrategy.Last);
      await Assert.That(intRes.HasValue).IsTrue();
      await Assert.That(Money.TrySumExact(intDest).Success.MinorUnits).IsEqualTo((Int128)total.MinorUnits);

      var extremeDecimals = new[] { 1_000_000_000_000_000_000m, 0.000000000000000000000001m, 1_000_000_000_000_000_000m };
      var decDest = new Money[3];
      var decRes = MoneyAllocator.AllocateByWeights(Money.FromMinor(101, CurrencyCode.EUR), extremeDecimals, decDest, AllocationRemainderStrategy.LargestRemainder);
      await Assert.That(decRes.HasValue).IsTrue();
      await Assert.That(Money.TrySumExact(decDest).Success.MinorUnits).IsEqualTo((Int128)101);

      var normalDecimals = new[] { 1.25m, 2.50m, 6.25m };
      var normalDecDest = new Money[3];
      var normalDecRes = MoneyAllocator.AllocateByWeights(Money.FromMinor(1000, CurrencyCode.EUR), normalDecimals, normalDecDest, AllocationRemainderStrategy.First);
      await Assert.That(normalDecRes.HasValue).IsTrue();
      await Assert.That(Money.TrySumExact(normalDecDest).Success.MinorUnits).IsEqualTo((Int128)1000);

      var allocatedArray = MoneyAllocator.AllocateByWeights(Money.FromMinor(100, CurrencyCode.EUR), new long[] { 1, 2, 3 });
      await Assert.That(allocatedArray.HasValue).IsTrue();

      if (allocatedArray.HasValue)
      {
         await Assert.That(Money.TrySumExact(allocatedArray.Success).Success.MinorUnits).IsEqualTo((Int128)100);
      }
   }

   [Test]
   public async Task AllocateByBasisPointsAndProportionallyEnforceAllInvariants()
   {
      var splits = new Money[3];
      var bpsRes = MoneyAllocator.AllocateByBasisPoints(Money.FromMinor(4999, CurrencyCode.EUR), [8450, 1250, 300], splits);
      await Assert.That(bpsRes.HasValue).IsTrue();
      await Assert.That(splits[0].MinorUnits).IsEqualTo(4224L);
      await Assert.That(splits[1].MinorUnits).IsEqualTo(625L);
      await Assert.That(splits[2].MinorUnits).IsEqualTo(150L);
      await Assert.That(Money.TrySumExact(splits).Success.MinorUnits).IsEqualTo((Int128)4999);

      var wrongSum = MoneyAllocator.AllocateByBasisPoints(Money.FromMinor(4999, CurrencyCode.EUR), [5000, 4000], new Money[2]);
      await Assert.That(wrongSum.Failed).IsTrue();
      await Assert.That(wrongSum.Error.Code).IsEqualTo(MoneyErrorCode.InvalidWeights);

      var lines = new[]
      {
         Money.FromMajor(120m, CurrencyCode.USD),
         Money.FromMajor(80m, CurrencyCode.USD),
         Money.FromMajor(50m, CurrencyCode.USD)
      };
      var discounts = new Money[3];
      var propRes = MoneyAllocator.AllocateProportionally(Money.FromMajor(-25m, CurrencyCode.USD), lines, discounts);
      await Assert.That(propRes.HasValue).IsTrue();
      await Assert.That(discounts[0].MinorUnits).IsEqualTo(-1200L);
      await Assert.That(discounts[1].MinorUnits).IsEqualTo(-800L);
      await Assert.That(discounts[2].MinorUnits).IsEqualTo(-500L);

      var invalidLine = MoneyAllocator.AllocateProportionally(
         Money.FromMinor(100, CurrencyCode.USD),
         [Money.FromMinor(50, CurrencyCode.USD), default],
         new Money[2]);
      await Assert.That(invalidLine.Failed).IsTrue();
      await Assert.That(invalidLine.Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      var mismatchLine = MoneyAllocator.AllocateProportionally(
         Money.FromMinor(100, CurrencyCode.USD),
         [Money.FromMinor(50, CurrencyCode.EUR)],
         new Money[1]);
      await Assert.That(mismatchLine.Failed).IsTrue();
      await Assert.That(mismatchLine.Error.Code).IsEqualTo(MoneyErrorCode.CurrencyMismatch);

      var negativeLine = MoneyAllocator.AllocateProportionally(
         Money.FromMinor(100, CurrencyCode.USD),
         [Money.FromMinor(-10, CurrencyCode.USD)],
         new Money[1]);
      await Assert.That(negativeLine.Failed).IsTrue();
      await Assert.That(negativeLine.Error.Code).IsEqualTo(MoneyErrorCode.InvalidWeights);
   }

   [Test]
   public async Task AllocatorFailsClosedOnInvalidCurrencyStrategyWeightsAndDestinationSize()
   {
      Money uninit = default;
      var eur = Money.FromMinor(100, CurrencyCode.EUR);
      var badStrategy = (AllocationRemainderStrategy)99;

      await Assert.That(MoneyAllocator.AllocateEvenly(uninit, new Money[2]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(MoneyAllocator.AllocateEvenly(uninit, 2).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(MoneyAllocator.AllocateByBasisPoints(uninit, [10_000], new Money[1]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(MoneyAllocator.AllocateByWeights(uninit, [1], new Money[1]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(MoneyAllocator.AllocateByWeights(uninit, [1L], new Money[1]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(MoneyAllocator.AllocateByWeights(uninit, [1m], new Money[1]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);
      await Assert.That(MoneyAllocator.AllocateProportionally(uninit, [eur], new Money[1]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidCurrency);

      await Assert.That(MoneyAllocator.AllocateEvenly(eur, new Money[2], badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateEvenly(eur, 2, badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [1, 2], new Money[2], badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [1L, 2L], new Money[2], badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [1m, 2m], new Money[2], badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateByBasisPoints(eur, [5000, 5000], new Money[2], badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateProportionally(eur, [eur], new Money[1], badStrategy).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);

      await Assert.That(MoneyAllocator.AllocateEvenly(eur, Span<Money>.Empty).Error.Code).IsEqualTo(MoneyErrorCode.DestinationTooSmall);
      await Assert.That(MoneyAllocator.AllocateEvenly(eur, 0).Error.Code).IsEqualTo(MoneyErrorCode.InvalidArgument);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [1L, 2L], new Money[1]).Error.Code).IsEqualTo(MoneyErrorCode.DestinationTooSmall);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [-1L, 2L], new Money[2]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidWeights);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [0L, 0L], new Money[2]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidWeights);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [-1m, 2m], new Money[2]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidWeights);
      await Assert.That(MoneyAllocator.AllocateByWeights(eur, [0m, 0m], new Money[2]).Error.Code).IsEqualTo(MoneyErrorCode.InvalidWeights);
   }
}
