using System.Globalization;
using System.Numerics;
using Beskar.Memory.Owners;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Allocation;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Penny-safe, allocation-conscious splitter guaranteeing exact minor-unit conservation across equal, weighted, basis-point, and line-item allocations.
/// </summary>
public static class MoneyAllocator
{
   private const int StackAllocThreshold = 64;
   private const int InsertionSortThreshold = 32;
   private const int FullBasisPoints = 10_000;

   /// <summary>Splits <paramref name="total"/> evenly into <paramref name="destination"/> without losing or creating a single minor unit.</summary>
   public static Result<int, MoneyError> AllocateEvenly(
      Money total,
      Span<Money> destination,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.First,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<int, MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (destination.IsEmpty)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.DestinationTooSmall, "Allocation destination must have at least one slot.", total.Currency));
      }

      var count = destination.Length;
      var baseShare = total.MinorUnits / count;
      var remainder = total.MinorUnits % count;
      var absRemainder = (int)Math.Abs(remainder);
      var step = remainder < 0 ? -1L : 1L;

      for (var i = 0; i < count; i++)
      {
         destination[i] = new Money(baseShare, total.Currency);
      }

      if (absRemainder > 0)
      {
         DistributeEvenRemainder(destination, absRemainder, step, strategy, roundRobinSeed);
      }

      return new Result<int, MoneyError>(count);
   }

   /// <summary>Allocates <paramref name="total"/> evenly into a newly created array of length <paramref name="parts"/>.</summary>
   public static Result<Money[], MoneyError> AllocateEvenly(
      Money total,
      int parts,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.First,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<Money[], MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<Money[], MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (parts <= 0)
      {
         return new Result<Money[], MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Allocation part count must be strictly positive.", total.Currency));
      }

      var result = new Money[parts];
      var status = AllocateEvenly(total, result.AsSpan(), strategy, roundRobinSeed);

      return status.HasValue
         ? new Result<Money[], MoneyError>(result)
         : new Result<Money[], MoneyError>(status.Error);
   }

   /// <summary>Splits <paramref name="total"/> proportionally according to non-negative integer <paramref name="weights"/>.</summary>
   public static Result<int, MoneyError> AllocateByWeights(
      Money total,
      ReadOnlySpan<int> weights,
      Span<Money> destination,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.LargestRemainder,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<int, MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (weights.IsEmpty)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be empty.", total.Currency));
      }

      if (destination.Length < weights.Length)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.DestinationTooSmall, "Allocation destination span is smaller than weight count.", total.Currency));
      }

      if (weights.Length <= StackAllocThreshold)
      {
         Span<long> widened = stackalloc long[weights.Length];

         for (var i = 0; i < weights.Length; i++)
         {
            widened[i] = weights[i];
         }

         return AllocateByWeights(total, widened, destination, strategy, roundRobinSeed);
      }

      using var rented = new SpanOwner<long>(weights.Length, clearArray: false);
      var span = rented.Span;

      for (var i = 0; i < weights.Length; i++)
      {
         span[i] = weights[i];
      }

      return AllocateByWeights(total, span, destination, strategy, roundRobinSeed);
   }

   /// <summary>Splits <paramref name="total"/> proportionally according to non-negative 64-bit integer <paramref name="weights"/> using exact 128-bit arithmetic.</summary>
   public static Result<int, MoneyError> AllocateByWeights(
      Money total,
      ReadOnlySpan<long> weights,
      Span<Money> destination,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.LargestRemainder,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<int, MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (weights.IsEmpty)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be empty.", total.Currency));
      }

      if (destination.Length < weights.Length)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.DestinationTooSmall, "Allocation destination span is smaller than weight count.", total.Currency));
      }

      Int128 totalWeight = 0;

      for (var i = 0; i < weights.Length; i++)
      {
         if (weights[i] < 0)
         {
            return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be negative.", total.Currency));
         }

         totalWeight += weights[i];
      }

      if (totalWeight <= 0)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Sum of allocation weights must be strictly positive.", total.Currency));
      }

      var count = weights.Length;

      if (count <= StackAllocThreshold)
      {
         Span<UInt128> remainders = stackalloc UInt128[count];
         Span<int> indices = stackalloc int[count];
         AllocateWeightedCore(total, weights, totalWeight, destination[..count], remainders, indices, strategy, roundRobinSeed);
         return new Result<int, MoneyError>(count);
      }

      using var rentedRemainders = new SpanOwner<UInt128>(count, clearArray: false);
      using var rentedIndices = new SpanOwner<int>(count, clearArray: false);
      AllocateWeightedCore(total, weights, totalWeight, destination[..count], rentedRemainders.Span, rentedIndices.Span, strategy, roundRobinSeed);
      return new Result<int, MoneyError>(count);
   }

   /// <summary>Splits <paramref name="total"/> proportionally according to non-negative <see cref="decimal"/> weights without floating-point drift.</summary>
   public static Result<int, MoneyError> AllocateByWeights(
      Money total,
      ReadOnlySpan<decimal> weights,
      Span<Money> destination,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.LargestRemainder,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<int, MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (weights.IsEmpty)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be empty.", total.Currency));
      }

      if (destination.Length < weights.Length)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.DestinationTooSmall, "Allocation destination span is smaller than weight count.", total.Currency));
      }

      var maxScale = 0;

      for (var i = 0; i < weights.Length; i++)
      {
         if (weights[i] < 0m)
         {
            return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be negative.", total.Currency));
         }

         var normalized = NormalizeDecimal(weights[i]);
         var scale = normalized.Scale;

         if (scale > maxScale)
         {
            maxScale = scale;
         }
      }

      var count = weights.Length;

      if (count <= StackAllocThreshold)
      {
         Span<Int128> scaled = stackalloc Int128[count];
         Span<UInt128> remainders = stackalloc UInt128[count];
         Span<int> indices = stackalloc int[count];
         return AllocateDecimalWeightsCore(total, weights, maxScale, destination[..count], scaled, remainders, indices, strategy, roundRobinSeed);
      }

      using var rentedScaled = new SpanOwner<Int128>(count, clearArray: false);
      using var rentedRemainders = new SpanOwner<UInt128>(count, clearArray: false);
      using var rentedIndices = new SpanOwner<int>(count, clearArray: false);
      return AllocateDecimalWeightsCore(total, weights, maxScale, destination[..count], rentedScaled.Span, rentedRemainders.Span, rentedIndices.Span, strategy, roundRobinSeed);
   }

   /// <summary>Splits <paramref name="total"/> proportionally according to basis-point shares that must sum to exactly <c>10_000</c> (100.00%).</summary>
   public static Result<int, MoneyError> AllocateByBasisPoints(
      Money total,
      ReadOnlySpan<int> basisPoints,
      Span<Money> destination,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.LargestRemainder,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<int, MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (basisPoints.IsEmpty)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Basis-point shares cannot be empty.", total.Currency));
      }

      long sum = 0;

      for (var i = 0; i < basisPoints.Length; i++)
      {
         if (basisPoints[i] < 0)
         {
            return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Basis-point shares cannot be negative.", total.Currency));
         }

         sum += basisPoints[i];
      }

      if (sum != FullBasisPoints)
      {
         return new Result<int, MoneyError>(MoneyError.Create(
            MoneyErrorCode.InvalidWeights,
            $"Basis-point shares must sum to exactly 10000 (100.00%), got {sum.ToString(CultureInfo.InvariantCulture)}.",
            total.Currency));
      }

      return AllocateByWeights(total, basisPoints, destination, strategy, roundRobinSeed);
   }

   /// <summary>Distributes an invoice-level <paramref name="totalToDistribute"/> (such as a discount or surcharge) proportionally across same-currency line amounts.</summary>
   public static Result<int, MoneyError> AllocateProportionally(
      Money totalToDistribute,
      ReadOnlySpan<Money> lineBases,
      Span<Money> destination,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.LargestRemainder,
      long roundRobinSeed = 0)
   {
      if (!totalToDistribute.IsValid)
      {
         return new Result<int, MoneyError>(MoneyError.InvalidCurrency(totalToDistribute.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", totalToDistribute.Currency));
      }

      if (lineBases.IsEmpty)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Line base amounts cannot be empty.", totalToDistribute.Currency));
      }

      var count = lineBases.Length;

      if (count <= StackAllocThreshold)
      {
         Span<long> weights = stackalloc long[count];
         var check = ExtractLineWeights(totalToDistribute.Currency, lineBases, weights);

         if (check.Failed)
         {
            return new Result<int, MoneyError>(check.Error);
         }

         return AllocateByWeights(totalToDistribute, weights, destination, strategy, roundRobinSeed);
      }

      using var rented = new SpanOwner<long>(count, clearArray: false);
      var status = ExtractLineWeights(totalToDistribute.Currency, lineBases, rented.Span);

      if (status.Failed)
      {
         return new Result<int, MoneyError>(status.Error);
      }

      return AllocateByWeights(totalToDistribute, rented.Span, destination, strategy, roundRobinSeed);
   }

   /// <summary>Allocates <paramref name="total"/> proportionally by integer weights into a newly allocated array.</summary>
   public static Result<Money[], MoneyError> AllocateByWeights(
      Money total,
      ReadOnlySpan<long> weights,
      AllocationRemainderStrategy strategy = AllocationRemainderStrategy.LargestRemainder,
      long roundRobinSeed = 0)
   {
      if (!total.IsValid)
      {
         return new Result<Money[], MoneyError>(MoneyError.InvalidCurrency(total.Currency));
      }

      if (!IsValidStrategy(strategy))
      {
         return new Result<Money[], MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Unsupported allocation remainder strategy.", total.Currency));
      }

      if (weights.IsEmpty)
      {
         return new Result<Money[], MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be empty.", total.Currency));
      }

      Int128 totalWeight = 0;

      for (var i = 0; i < weights.Length; i++)
      {
         if (weights[i] < 0)
         {
            return new Result<Money[], MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Allocation weights cannot be negative.", total.Currency));
         }

         totalWeight += weights[i];
      }

      if (totalWeight <= 0)
      {
         return new Result<Money[], MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Sum of allocation weights must be strictly positive.", total.Currency));
      }

      var result = new Money[weights.Length];
      var status = AllocateByWeights(total, weights, result.AsSpan(), strategy, roundRobinSeed);

      return status.HasValue
         ? new Result<Money[], MoneyError>(result)
         : new Result<Money[], MoneyError>(status.Error);
   }

   private static bool IsValidStrategy(AllocationRemainderStrategy strategy)
      => strategy is >= AllocationRemainderStrategy.LargestRemainder and <= AllocationRemainderStrategy.DeterministicRoundRobin;

   private static VoidResult<MoneyError> ExtractLineWeights(CurrencyCode expectedCurrency, ReadOnlySpan<Money> lineBases, Span<long> weights)
   {
      for (var i = 0; i < lineBases.Length; i++)
      {
         var line = lineBases[i];

         if (!line.IsValid)
         {
            return new VoidResult<MoneyError>(MoneyError.InvalidCurrency(line.Currency));
         }

         if (line.Currency != expectedCurrency)
         {
            return new VoidResult<MoneyError>(MoneyError.CurrencyMismatch(expectedCurrency, line.Currency));
         }

         if (line.MinorUnits < 0)
         {
            return new VoidResult<MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Proportional line bases cannot be negative.", expectedCurrency));
         }

         weights[i] = line.MinorUnits;
      }

      return new VoidResult<MoneyError>();
   }

   private static Result<int, MoneyError> AllocateDecimalWeightsCore(
      Money total,
      ReadOnlySpan<decimal> weights,
      int maxScale,
      Span<Money> destination,
      Span<Int128> scaledWeights,
      Span<UInt128> remainders,
      Span<int> indices,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed)
   {
      Int128 totalWeight = 0;
      var needsBigInt = false;
      Span<int> bits = stackalloc int[4];

      for (var i = 0; i < weights.Length; i++)
      {
         var normalized = NormalizeDecimal(weights[i]);
         decimal.GetBits(normalized, bits);
         var mantissa = (UInt128)(uint)bits[0]
            | ((UInt128)(uint)bits[1] << 32)
            | ((UInt128)(uint)bits[2] << 64);

         var shift = maxScale - normalized.Scale;

         try
         {
            var scaled = checked((Int128)(mantissa * PowerOf10UInt128(shift)));
            scaledWeights[i] = scaled;
            totalWeight = checked(totalWeight + scaled);
         }
         catch (OverflowException)
         {
            needsBigInt = true;
            break;
         }
      }

      if (needsBigInt)
      {
         return AllocateDecimalWeightsBigIntFallback(total, weights, maxScale, destination, strategy, roundRobinSeed);
      }

      if (totalWeight <= 0)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Sum of allocation weights must be strictly positive.", total.Currency));
      }

      if (!TryAllocateInt128WeightedCore(total, scaledWeights, totalWeight, destination, remainders, indices, strategy, roundRobinSeed))
      {
         return AllocateDecimalWeightsBigIntFallback(total, weights, maxScale, destination, strategy, roundRobinSeed);
      }

      return new Result<int, MoneyError>(weights.Length);
   }

   private static bool TryAllocateInt128WeightedCore(
      Money total,
      ReadOnlySpan<Int128> weights,
      Int128 totalWeight,
      Span<Money> destination,
      Span<UInt128> remainders,
      Span<int> indices,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed)
   {
      var count = weights.Length;
      Int128 distributed = 0;

      for (var i = 0; i < count; i++)
      {
         Int128 numerator;

         try
         {
            numerator = checked((Int128)total.MinorUnits * weights[i]);
         }
         catch (OverflowException)
         {
            return false;
         }

         var quotient = numerator / totalWeight;
         var rem = numerator % totalWeight;

         destination[i] = new Money((long)quotient, total.Currency);
         remainders[i] = rem < 0 ? (UInt128)(-rem) : (UInt128)rem;
         indices[i] = i;
         distributed += quotient;
      }

      var leftover = (long)((Int128)total.MinorUnits - distributed);

      if (leftover == 0)
      {
         return true;
      }

      var step = leftover < 0 ? -1L : 1L;
      var absLeftover = (int)Math.Abs(leftover);

      if (strategy == AllocationRemainderStrategy.LargestRemainder)
      {
         SortIndicesByRemainderDesc(indices, remainders);

         for (var k = 0; k < absLeftover; k++)
         {
            var idx = indices[k];
            destination[idx] = new Money(destination[idx].MinorUnits + step, total.Currency);
         }

         return true;
      }

      DistributeSequentialWeightedInt128(destination, weights, absLeftover, step, strategy, roundRobinSeed);
      return true;
   }

   private static Result<int, MoneyError> AllocateDecimalWeightsBigIntFallback(
      Money total,
      ReadOnlySpan<decimal> weights,
      int maxScale,
      Span<Money> destination,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed)
   {
      var count = weights.Length;
      var bigWeights = new BigInteger[count];
      var totalWeight = BigInteger.Zero;
      Span<int> bits = stackalloc int[4];

      for (var i = 0; i < count; i++)
      {
         var normalized = NormalizeDecimal(weights[i]);
         decimal.GetBits(normalized, bits);
         var mantissa = new BigInteger((uint)bits[0])
            | (new BigInteger((uint)bits[1]) << 32)
            | (new BigInteger((uint)bits[2]) << 64);

         var shift = maxScale - normalized.Scale;
         var scaled = shift > 0 ? mantissa * BigInteger.Pow(10, shift) : mantissa;
         bigWeights[i] = scaled;
         totalWeight += scaled;
      }

      if (totalWeight <= BigInteger.Zero)
      {
         return new Result<int, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidWeights, "Sum of allocation weights must be strictly positive.", total.Currency));
      }

      var totalBig = new BigInteger(total.MinorUnits);
      var remainders = new BigInteger[count];
      var indices = new int[count];
      var distributed = BigInteger.Zero;

      for (var i = 0; i < count; i++)
      {
         var numerator = totalBig * bigWeights[i];
         var quotient = BigInteger.DivRem(numerator, totalWeight, out var rem);
         destination[i] = new Money((long)quotient, total.Currency);
         remainders[i] = BigInteger.Abs(rem);
         indices[i] = i;
         distributed += quotient;
      }

      var leftover = (long)(totalBig - distributed);

      if (leftover == 0)
      {
         return new Result<int, MoneyError>(count);
      }

      var step = leftover < 0 ? -1L : 1L;
      var absLeftover = (int)Math.Abs(leftover);

      if (strategy == AllocationRemainderStrategy.LargestRemainder)
      {
         Array.Sort(indices, (a, b) =>
         {
            var cmp = remainders[b].CompareTo(remainders[a]);
            return cmp != 0 ? cmp : a.CompareTo(b);
         });

         for (var k = 0; k < absLeftover; k++)
         {
            var idx = indices[k];
            destination[idx] = new Money(destination[idx].MinorUnits + step, total.Currency);
         }

         return new Result<int, MoneyError>(count);
      }

      var start = ComputeStartOffset(count, strategy, roundRobinSeed);
      var assigned = 0;

      for (var offset = 0; offset < count && assigned < absLeftover; offset++)
      {
         var idx = strategy == AllocationRemainderStrategy.Last
            ? (count - 1 - offset)
            : (start + offset) % count;

         if (bigWeights[idx].IsZero)
         {
            continue;
         }

         destination[idx] = new Money(destination[idx].MinorUnits + step, total.Currency);
         assigned++;
      }

      return new Result<int, MoneyError>(count);
   }

   private static void AllocateWeightedCore(
      Money total,
      ReadOnlySpan<long> weights,
      Int128 totalWeight,
      Span<Money> destination,
      Span<UInt128> remainders,
      Span<int> indices,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed)
   {
      var count = weights.Length;
      Int128 distributed = 0;

      for (var i = 0; i < count; i++)
      {
         var numerator = (Int128)total.MinorUnits * weights[i];
         var quotient = numerator / totalWeight;
         var rem = numerator % totalWeight;

         destination[i] = new Money((long)quotient, total.Currency);
         remainders[i] = rem < 0 ? (UInt128)(-rem) : (UInt128)rem;
         indices[i] = i;
         distributed += quotient;
      }

      DistributeWeightedLeftover(total, distributed, destination, remainders, indices, strategy, roundRobinSeed, weights);
   }

   private static void DistributeWeightedLeftover(
      Money total,
      Int128 distributed,
      Span<Money> destination,
      Span<UInt128> remainders,
      Span<int> indices,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed,
      ReadOnlySpan<long> weights)
   {
      var leftover = (long)((Int128)total.MinorUnits - distributed);

      if (leftover == 0)
      {
         return;
      }

      var step = leftover < 0 ? -1L : 1L;
      var absLeftover = (int)Math.Abs(leftover);

      if (strategy == AllocationRemainderStrategy.LargestRemainder)
      {
         SortIndicesByRemainderDesc(indices, remainders);

         for (var k = 0; k < absLeftover; k++)
         {
            var idx = indices[k];
            destination[idx] = new Money(destination[idx].MinorUnits + step, total.Currency);
         }

         return;
      }

      var count = destination.Length;
      var start = ComputeStartOffset(count, strategy, roundRobinSeed);
      var assigned = 0;

      for (var offset = 0; offset < count && assigned < absLeftover; offset++)
      {
         var idx = strategy == AllocationRemainderStrategy.Last
            ? (count - 1 - offset)
            : (start + offset) % count;

         if (weights[idx] == 0)
         {
            continue;
         }

         destination[idx] = new Money(destination[idx].MinorUnits + step, total.Currency);
         assigned++;
      }
   }

   private static void DistributeSequentialWeightedInt128(
      Span<Money> destination,
      ReadOnlySpan<Int128> weights,
      int absLeftover,
      long step,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed)
   {
      var count = destination.Length;
      var start = ComputeStartOffset(count, strategy, roundRobinSeed);
      var assigned = 0;

      for (var offset = 0; offset < count && assigned < absLeftover; offset++)
      {
         var idx = strategy == AllocationRemainderStrategy.Last
            ? (count - 1 - offset)
            : (start + offset) % count;

         if (weights[idx] == 0)
         {
            continue;
         }

         destination[idx] = new Money(destination[idx].MinorUnits + step, destination[idx].Currency);
         assigned++;
      }
   }

   private static void DistributeEvenRemainder(
      Span<Money> destination,
      int absRemainder,
      long step,
      AllocationRemainderStrategy strategy,
      long roundRobinSeed)
   {
      var count = destination.Length;
      var start = ComputeStartOffset(count, strategy, roundRobinSeed);

      for (var i = 0; i < absRemainder; i++)
      {
         var idx = strategy == AllocationRemainderStrategy.Last
            ? (count - 1 - i)
            : (start + i) % count;

         destination[idx] = new Money(destination[idx].MinorUnits + step, destination[idx].Currency);
      }
   }

   private static int ComputeStartOffset(int count, AllocationRemainderStrategy strategy, long roundRobinSeed)
   {
      if (strategy != AllocationRemainderStrategy.DeterministicRoundRobin)
      {
         return 0;
      }

      var mod = (int)(roundRobinSeed % count);
      return mod < 0 ? mod + count : mod;
   }

   private static void SortIndicesByRemainderDesc(Span<int> indices, ReadOnlySpan<UInt128> remainders)
   {
      if (indices.Length <= InsertionSortThreshold)
      {
         for (var i = 1; i < indices.Length; i++)
         {
            var keyIdx = indices[i];
            var j = i - 1;

            while (j >= 0 && ComesAfter(indices[j], keyIdx, remainders))
            {
               indices[j + 1] = indices[j];
               j--;
            }

            indices[j + 1] = keyIdx;
         }

         return;
      }

      var n = indices.Length;

      for (var i = (n / 2) - 1; i >= 0; i--)
      {
         SiftDownMaxForDescSort(indices, i, n, remainders);
      }

      for (var end = n - 1; end > 0; end--)
      {
         (indices[0], indices[end]) = (indices[end], indices[0]);
         SiftDownMaxForDescSort(indices, 0, end, remainders);
      }
   }

   private static void SiftDownMaxForDescSort(Span<int> indices, int root, int count, ReadOnlySpan<UInt128> remainders)
   {
      while (true)
      {
         var left = (2 * root) + 1;

         if (left >= count)
         {
            break;
         }

         var largest = root;

         if (ComesAfter(indices[left], indices[largest], remainders))
         {
            largest = left;
         }

         var right = left + 1;

         if (right < count && ComesAfter(indices[right], indices[largest], remainders))
         {
            largest = right;
         }

         if (largest == root)
         {
            break;
         }

         (indices[root], indices[largest]) = (indices[largest], indices[root]);
         root = largest;
      }
   }

   private static bool ComesAfter(int candidate, int other, ReadOnlySpan<UInt128> remainders)
   {
      var candRem = remainders[candidate];
      var otherRem = remainders[other];
      return candRem < otherRem || (candRem == otherRem && candidate > other);
   }

   private static decimal NormalizeDecimal(decimal value)
      => value / 1.0000000000000000000000000000m;

   private static UInt128 PowerOf10UInt128(int scale)
   {
      UInt128 result = 1;

      for (var i = 0; i < scale; i++)
      {
         result = checked(result * 10);
      }

      return result;
   }
}
