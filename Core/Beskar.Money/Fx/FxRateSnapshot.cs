using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Beskar.Memory.Writers;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Fx;

/// <summary>
/// Immutable, lock-free snapshot of canonically sorted foreign-exchange quotes with O(log N) binary search and SHA-256 fingerprinting.
/// </summary>
public sealed class FxRateSnapshot : IFxRateSnapshot
{
   private readonly uint[] _sortedKeys;
   private readonly FxRate[] _sortedRates;

   internal FxRateSnapshot(
      string snapshotId,
      long version,
      string source,
      DateTimeOffset asOfUtc,
      DateTimeOffset expiresAtUtc,
      CurrencyCode pivotCurrency,
      uint[] sortedKeys,
      FxRate[] sortedRates)
   {
      SnapshotId = snapshotId;
      Version = version;
      Source = source;
      AsOfUtc = asOfUtc.ToUniversalTime();
      ExpiresAtUtc = expiresAtUtc.ToUniversalTime();
      PivotCurrency = pivotCurrency;
      _sortedKeys = sortedKeys;
      _sortedRates = sortedRates;
      FingerprintSha256Hex = ComputeCanonicalFingerprint(
         SnapshotId,
         Version,
         Source,
         AsOfUtc,
         ExpiresAtUtc,
         PivotCurrency,
         _sortedRates);
   }

   /// <inheritdoc />
   public string SnapshotId { get; }

   /// <inheritdoc />
   public long Version { get; }

   /// <inheritdoc />
   public string Source { get; }

   /// <inheritdoc />
   public DateTimeOffset AsOfUtc { get; }

   /// <inheritdoc />
   public DateTimeOffset ExpiresAtUtc { get; }

   /// <inheritdoc />
   public CurrencyCode PivotCurrency { get; }

   /// <inheritdoc />
   public string FingerprintSha256Hex { get; }

   /// <inheritdoc />
   public int Count => _sortedRates.Length;

   /// <inheritdoc />
   public ReadOnlySpan<FxRate> Rates => _sortedRates;

   /// <summary>Creates a fluent builder for constructing a validated immutable <see cref="FxRateSnapshot"/>.</summary>
   public static FxRateSnapshotBuilder CreateBuilder(
      string snapshotId,
      long version,
      string source,
      DateTimeOffset asOfUtc,
      DateTimeOffset expiresAtUtc,
      CurrencyCode pivotCurrency = CurrencyCode.EUR)
      => new(snapshotId, version, source, asOfUtc, expiresAtUtc, pivotCurrency);

   /// <inheritdoc />
   public bool IsExpiredAt(DateTimeOffset utcNow) => utcNow.UtcTicks >= ExpiresAtUtc.UtcTicks;

   /// <inheritdoc />
   public bool TryGetDirectRate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, out FxRate rate)
   {
      var key = PackPairKey(baseCurrency, quoteCurrency);
      var idx = Array.BinarySearch(_sortedKeys, key);

      if (idx >= 0)
      {
         rate = _sortedRates[idx];
         return true;
      }

      rate = default;
      return false;
   }

   internal static uint PackPairKey(CurrencyCode baseCurrency, CurrencyCode quoteCurrency)
      => ((uint)(ushort)baseCurrency << 16) | (ushort)quoteCurrency;

   private static string ComputeCanonicalFingerprint(
      string snapshotId,
      long version,
      string source,
      DateTimeOffset asOfUtc,
      DateTimeOffset expiresAtUtc,
      CurrencyCode pivotCurrency,
      ReadOnlySpan<FxRate> sortedRates)
   {
      var writer = new ByteWriter(stackalloc byte[512]);
      Span<byte> rateUtf8 = stackalloc byte[48];

      try
      {
         WriteLengthPrefixedUtf8(ref writer, snapshotId);
         writer.WriteLittleEndian(version);
         WriteLengthPrefixedUtf8(ref writer, source);
         writer.WriteLittleEndian(asOfUtc.UtcTicks);
         writer.WriteLittleEndian(expiresAtUtc.UtcTicks);
         writer.WriteLittleEndian((ushort)pivotCurrency);
         writer.WriteLittleEndian(sortedRates.Length);

         for (var i = 0; i < sortedRates.Length; i++)
         {
            var r = sortedRates[i];
            writer.WriteLittleEndian((ushort)r.BaseCurrency);
            writer.WriteLittleEndian((ushort)r.QuoteCurrency);

            var normalizedRate = NormalizeDecimal(r.Rate);
            normalizedRate.TryFormat(rateUtf8, out var rateLen, provider: CultureInfo.InvariantCulture);
            writer.WriteLittleEndian(rateLen);
            writer.WriteBytes(rateUtf8[..rateLen]);
         }

         Span<byte> hash = stackalloc byte[32];
         SHA256.HashData(writer.WrittenSpan, hash);
         return Convert.ToHexStringLower(hash);
      }
      finally
      {
         writer.Dispose();
      }
   }

   private static decimal NormalizeDecimal(decimal value)
      => value / 1.0000000000000000000000000000m;

   private static void WriteLengthPrefixedUtf8(ref ByteWriter writer, string value)
   {
      writer.WriteLittleEndian(Encoding.UTF8.GetByteCount(value));
      writer.WriteString(value.AsSpan());
   }
}
