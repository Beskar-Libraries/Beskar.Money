using System.Buffers;
using System.Globalization;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;
using Beskar.Money.Serialization;

namespace Beskar.Money.Benchmarks;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Hot-path micro-benchmarks for <see cref="Money"/>, <see cref="BigMoney"/>, <see cref="CurrencyRegistry"/>, and NativeAOT JSON serialization.
/// </summary>
[MemoryDiagnoser]
public class MoneyHotPathBenchmarks
{
   private readonly Money _left = Money.FromMinor(14_997, CurrencyCode.EUR);
   private readonly Money _right = Money.FromMinor(375, CurrencyCode.EUR);
   private readonly Money[] _batch16;
   private readonly byte[] _utf8MoneyText = "149.97 EUR"u8.ToArray();
   private readonly byte[] _utf8JsonPayload;
   private readonly ArrayBufferWriter<byte> _jsonBuffer = new(128);

   /// <summary>Initializes benchmark inputs.</summary>
   public MoneyHotPathBenchmarks()
   {
      _batch16 = new Money[16];

      for (var i = 0; i < _batch16.Length; i++)
      {
         _batch16[i] = Money.FromMinor(1_000 + (i * 137L), CurrencyCode.EUR);
      }

      _utf8JsonPayload = JsonSerializer.SerializeToUtf8Bytes(_left, MoneyJsonSerializerContext.Default.Money);
   }

   /// <summary>Benchmarks O(1) ISO 4217 currency metadata lookup.</summary>
   [Benchmark]
   public byte CurrencyRegistryLookup()
      => CurrencyRegistry.TryGetMetadata(CurrencyCode.EUR, out var meta) ? meta.MinorUnitDigits : (byte)0;

   /// <summary>Benchmarks zero-allocation 3-letter ISO 4217 code parsing.</summary>
   [Benchmark]
   public CurrencyCode CurrencyCodeParseSpan()
      => CurrencyRegistry.TryParseCode("EUR".AsSpan(), out var code) ? code : CurrencyCode.None;

   /// <summary>Benchmarks checked 64-bit fixed-point addition.</summary>
   [Benchmark]
   public Money MoneyAddChecked() => _left + _right;

   /// <summary>Benchmarks 128-bit exact basis-point fee calculation.</summary>
   [Benchmark]
   public Result<Money, MoneyError> MoneyMultiplyBasisPoints()
      => _left.TryMultiplyBasisPoints(250, MoneyRoundingMode.ToEven);

   /// <summary>Benchmarks zero-allocation UTF-16 span formatting.</summary>
   [Benchmark]
   public int MoneyTryFormatChars()
   {
      Span<char> dest = stackalloc char[32];
      return _left.TryFormat(dest, out var written, "G".AsSpan(), CultureInfo.InvariantCulture) ? written : 0;
   }

   /// <summary>Benchmarks zero-allocation UTF-8 span formatting.</summary>
   [Benchmark]
   public int MoneyTryFormatUtf8()
   {
      Span<byte> dest = stackalloc byte[32];
      return _left.TryFormat(dest, out var written, "G".AsSpan(), CultureInfo.InvariantCulture) ? written : 0;
   }

   /// <summary>Benchmarks zero-allocation UTF-8 monetary parsing.</summary>
   [Benchmark]
   public Money MoneyTryParseUtf8()
      => Money.TryParse(_utf8MoneyText, CultureInfo.InvariantCulture, out var parsed) ? parsed : default;

   /// <summary>Benchmarks overflow-free 128-bit sum over 16 same-currency values.</summary>
   [Benchmark]
   public Result<BigMoney, MoneyError> MoneyTrySumExact16()
      => Money.TrySumExact(_batch16);

   /// <summary>Benchmarks NativeAOT JSON serialization into a reusable buffer.</summary>
   [Benchmark]
   public int MoneyJsonSerializeAot()
   {
      _jsonBuffer.ResetWrittenCount();
      using var writer = new Utf8JsonWriter(_jsonBuffer);
      JsonSerializer.Serialize(writer, _left, MoneyJsonSerializerContext.Default.Money);
      writer.Flush();
      return _jsonBuffer.WrittenCount;
   }

   /// <summary>Benchmarks NativeAOT JSON deserialization from UTF-8 bytes.</summary>
   [Benchmark]
   public Money MoneyJsonDeserializeAot()
      => JsonSerializer.Deserialize(_utf8JsonPayload, MoneyJsonSerializerContext.Default.Money);
}
