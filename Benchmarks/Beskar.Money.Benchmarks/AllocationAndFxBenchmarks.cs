using BenchmarkDotNet.Attributes;
using Beskar.Memory.Results;
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Fx;

namespace Beskar.Money.Benchmarks;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Benchmarks for penny-safe <see cref="MoneyAllocator"/> splits and immutable <see cref="FxConverter"/> operations.
/// </summary>
[MemoryDiagnoser]
public class AllocationAndFxBenchmarks
{
   private readonly Money _splitTotal = Money.FromMinor(4_999, CurrencyCode.EUR);
   private readonly Money _annualTotal = Money.FromMinor(10_000, CurrencyCode.EUR);
   private readonly Money _largeTotal = Money.FromMinor(10_000_000, CurrencyCode.EUR);
   private readonly Money _eur100 = Money.FromMinor(10_000, CurrencyCode.EUR);
   private readonly Money _usd10850 = Money.FromMinor(10_850, CurrencyCode.USD);
   private readonly Money _gbp250 = Money.FromMinor(25_000, CurrencyCode.GBP);
   private readonly int[] _marketplaceBps = [8450, 1250, 300];
   private readonly long[] _weights64;
   private readonly Money[] _dest64;
   private readonly FxRate[] _rates16;
   private readonly FxRateSnapshot _snapshot;
   private readonly DateTimeOffset _asOfUtc = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
   private readonly DateTimeOffset _evalUtc = new(2026, 12, 31, 12, 30, 0, TimeSpan.Zero);

   /// <summary>Initializes allocation and FX benchmark fixtures.</summary>
   public AllocationAndFxBenchmarks()
   {
      _weights64 = new long[64];
      _dest64 = new Money[64];

      for (var i = 0; i < _weights64.Length; i++)
      {
         _weights64[i] = ((i * 37) % 100) + 1;
      }

      _rates16 =
      [
         new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.GBP, 0.8420m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.45m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.CHF, 0.9410m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.CAD, 1.4920m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.AUD, 1.6530m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.SEK, 11.4250m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.NOK, 11.7800m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.DKK, 7.4580m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.PLN, 4.2850m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.CZK, 25.180m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.HUF, 408.50m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.SGD, 1.4510m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.HKD, 8.4420m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.NZD, 1.8120m),
         new FxRate(CurrencyCode.EUR, CurrencyCode.KWD, 0.3340m)
      ];

      _snapshot = FxRateSnapshot.CreateBuilder("ecb-bench", 1, "ECB", _asOfUtc, _asOfUtc.AddHours(24), CurrencyCode.EUR)
         .AddRates(_rates16)
         .Build();
   }

   /// <summary>Benchmarks 12-way equal allocation onto a stack buffer.</summary>
   [Benchmark]
   public int AllocateEvenly12Stack()
   {
      Span<Money> dest = stackalloc Money[12];
      var result = MoneyAllocator.AllocateEvenly(_annualTotal, dest, AllocationRemainderStrategy.DeterministicRoundRobin, 42);
      return result.HasValue ? result.Success : 0;
   }

   /// <summary>Benchmarks 3-way marketplace basis-point split onto a stack buffer.</summary>
   [Benchmark]
   public int AllocateBasisPoints3Stack()
   {
      Span<Money> dest = stackalloc Money[3];
      var result = MoneyAllocator.AllocateByBasisPoints(_splitTotal, _marketplaceBps, dest, AllocationRemainderStrategy.LargestRemainder);
      return result.HasValue ? result.Success : 0;
   }

   /// <summary>Benchmarks 64-way Hamilton largest-remainder weighted allocation (heapsort path).</summary>
   [Benchmark]
   public int AllocateWeights64Hamilton()
   {
      var result = MoneyAllocator.AllocateByWeights(_largeTotal, _weights64, _dest64, AllocationRemainderStrategy.LargestRemainder);
      return result.HasValue ? result.Success : 0;
   }

   /// <summary>Benchmarks lock-free O(log N) binary-search direct FX rate lookup.</summary>
   [Benchmark]
   public decimal FxSnapshotDirectLookup()
      => _snapshot.TryGetDirectRate(CurrencyCode.EUR, CurrencyCode.USD, out var rate) ? rate.Rate : 0m;

   /// <summary>Benchmarks direct EUR to USD conversion via <see cref="FxConverter.ConvertCore"/>.</summary>
   [Benchmark]
   public Result<FxConversionResult, MoneyError> FxConvertDirectCore()
      => FxConverter.ConvertCore(_eur100, CurrencyCode.USD, _snapshot, FxConversionOptions.Default, _evalUtc);

   /// <summary>Benchmarks inverse USD to EUR conversion via <see cref="FxConverter.ConvertCore"/>.</summary>
   [Benchmark]
   public Result<FxConversionResult, MoneyError> FxConvertInverseCore()
      => FxConverter.ConvertCore(_usd10850, CurrencyCode.EUR, _snapshot, FxConversionOptions.Default, _evalUtc);

   /// <summary>Benchmarks EUR-pivot triangulated GBP to JPY conversion via <see cref="FxConverter.ConvertCore"/>.</summary>
   [Benchmark]
   public Result<FxConversionResult, MoneyError> FxConvertTriangulatedCore()
      => FxConverter.ConvertCore(_gbp250, CurrencyCode.JPY, _snapshot, FxConversionOptions.Default, _evalUtc);

   /// <summary>Benchmarks sealing and SHA-256 fingerprinting a 16-rate immutable FX snapshot.</summary>
   [Benchmark]
   public string FxSnapshotBuild16Rates()
      => FxRateSnapshot.CreateBuilder("ecb-bench", 1, "ECB", _asOfUtc, _asOfUtc.AddHours(24), CurrencyCode.EUR)
         .AddRates(_rates16)
         .Build()
         .FingerprintSha256Hex;
}
