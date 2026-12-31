using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Beskar.Memory.Owners;
using Beskar.Memory.Writers;
using Beskar.Mqtt.Protocol.Collections;
using Beskar.Mqtt.Protocol.Enums;

namespace Beskar.Money.Mqtt.Security;

/// <summary>
/// Canonical HMAC-SHA256 signer and constant-time verifier binding MQTT topic, retain flag, TTL, timestamp, nonce, origin node, actor, and payload.
/// </summary>
internal static class MqttFxCanonicalSignature
{
   public const int SignatureUtf8Length = 7 + 64;

   public static void WriteSignatureUtf8(
      ReadOnlySpan<byte> topicUtf8,
      bool retain,
      uint ttlSeconds,
      long timestampUnixMs,
      ReadOnlySpan<byte> nonceUtf8,
      ReadOnlySpan<byte> originNodeUtf8,
      ReadOnlySpan<byte> actorUtf8,
      ReadOnlySpan<byte> payloadUtf8,
      ReadOnlySpan<byte> hmacKey,
      Span<byte> destination)
   {
      Span<byte> hash = stackalloc byte[32];

      try
      {
         ComputeCanonicalHmac(
            topicUtf8,
            retain,
            ttlSeconds,
            timestampUnixMs,
            nonceUtf8,
            originNodeUtf8,
            actorUtf8,
            payloadUtf8,
            hmacKey,
            hash);

         "sha256="u8.CopyTo(destination);
         Convert.TryToHexStringLower(hash, destination[7..], out _);
      }
      finally
      {
         CryptographicOperations.ZeroMemory(hash);
      }
   }

   public static bool VerifySignature(
      ReadOnlySpan<char> topic,
      bool retain,
      uint ttlSeconds,
      long timestampUnixMs,
      ReadOnlySpan<byte> nonceUtf8,
      ReadOnlySpan<byte> originNodeUtf8,
      ReadOnlySpan<byte> actorUtf8,
      ReadOnlySpan<byte> payloadUtf8,
      ReadOnlySpan<byte> candidateUtf8,
      ReadOnlySpan<byte> hmacKey)
   {
      if (candidateUtf8.Length != SignatureUtf8Length)
      {
         return false;
      }

      Span<byte> expected = stackalloc byte[SignatureUtf8Length];

      try
      {
         var maxTopicBytes = Encoding.UTF8.GetMaxByteCount(topic.Length);

         if (maxTopicBytes <= 256)
         {
            Span<byte> topicBuf = stackalloc byte[maxTopicBytes];
            var written = Encoding.UTF8.GetBytes(topic, topicBuf);
            WriteSignatureUtf8(
               topicBuf[..written],
               retain,
               ttlSeconds,
               timestampUnixMs,
               nonceUtf8,
               originNodeUtf8,
               actorUtf8,
               payloadUtf8,
               hmacKey,
               expected);
         }
         else
         {
            using var rented = new SpanOwner<byte>(maxTopicBytes, clearArray: false);
            var written = Encoding.UTF8.GetBytes(topic, rented.Span);
            WriteSignatureUtf8(
               rented.Span[..written],
               retain,
               ttlSeconds,
               timestampUnixMs,
               nonceUtf8,
               originNodeUtf8,
               actorUtf8,
               payloadUtf8,
               hmacKey,
               expected);
         }

         return CryptographicOperations.FixedTimeEquals(expected, candidateUtf8);
      }
      finally
      {
         CryptographicOperations.ZeroMemory(expected);
      }
   }

   public static bool FixedTimeEqualsAscii(string? left, string? right)
   {
      if (left is null || right is null || left.Length != right.Length)
      {
         return false;
      }

      var maxBytes = Encoding.UTF8.GetMaxByteCount(left.Length);

      if (maxBytes <= 128)
      {
         Span<byte> leftBuf = stackalloc byte[maxBytes];
         Span<byte> rightBuf = stackalloc byte[maxBytes];
         var leftLen = Encoding.UTF8.GetBytes(left, leftBuf);
         var rightLen = Encoding.UTF8.GetBytes(right, rightBuf);
         return leftLen == rightLen && CryptographicOperations.FixedTimeEquals(leftBuf[..leftLen], rightBuf[..rightLen]);
      }

      using var leftRented = new SpanOwner<byte>(maxBytes, clearArray: false);
      using var rightRented = new SpanOwner<byte>(maxBytes, clearArray: false);
      var l = Encoding.UTF8.GetBytes(left, leftRented.Span);
      var r = Encoding.UTF8.GetBytes(right, rightRented.Span);
      return l == r && CryptographicOperations.FixedTimeEquals(leftRented.Span[..l], rightRented.Span[..r]);
   }

   public static bool TryGetSingleUserPropertyValue(
      UserPropertyCollection properties,
      ReadOnlySpan<byte> keyUtf8,
      out ReadOnlyMemory<byte> value,
      out bool isDuplicate)
   {
      value = ReadOnlyMemory<byte>.Empty;
      isDuplicate = false;

      if (keyUtf8.IsEmpty)
      {
         return false;
      }

      var found = false;
      var enumerator = properties.GetDirectEnumerator();

      while (enumerator.MoveNext())
      {
         var current = enumerator.Current;

         if (current.Identifier != PropertyIdentifier.UserProperty)
         {
            continue;
         }

         var userProp = current.AsUserProperty();

         if (!SequenceEqualsAsciiIgnoreCase(userProp.KeyBytes, keyUtf8))
         {
            continue;
         }

         if (found)
         {
            value = ReadOnlyMemory<byte>.Empty;
            isDuplicate = true;
            return false;
         }

         value = userProp.ValueBytes.IsSingleSegment
            ? userProp.ValueBytes.First
            : userProp.ValueBytes.ToArray();

         found = true;
      }

      return found;
   }

   public static bool TryGetSingleUserPropertyString(
      UserPropertyCollection properties,
      ReadOnlySpan<byte> keyUtf8,
      out string? value,
      out bool isDuplicate)
   {
      if (TryGetSingleUserPropertyValue(properties, keyUtf8, out var raw, out isDuplicate))
      {
         value = Encoding.UTF8.GetString(raw.Span);
         return true;
      }

      value = null;
      return false;
   }

   private static void ComputeCanonicalHmac(
      ReadOnlySpan<byte> topicUtf8,
      bool retain,
      uint ttlSeconds,
      long timestampUnixMs,
      ReadOnlySpan<byte> nonceUtf8,
      ReadOnlySpan<byte> originNodeUtf8,
      ReadOnlySpan<byte> actorUtf8,
      ReadOnlySpan<byte> payloadUtf8,
      ReadOnlySpan<byte> hmacKey,
      Span<byte> destination)
   {
      var writer = new ByteWriter(stackalloc byte[512]);

      try
      {
         writer.WriteLittleEndian(topicUtf8.Length);
         writer.WriteBytes(topicUtf8);
         writer.WriteLittleEndian(retain ? (byte)1 : (byte)0);
         writer.WriteLittleEndian(ttlSeconds);
         writer.WriteLittleEndian(timestampUnixMs);
         writer.WriteLittleEndian(nonceUtf8.Length);
         writer.WriteBytes(nonceUtf8);
         writer.WriteLittleEndian(originNodeUtf8.Length);
         writer.WriteBytes(originNodeUtf8);
         writer.WriteLittleEndian(actorUtf8.Length);
         writer.WriteBytes(actorUtf8);
         writer.WriteLittleEndian(payloadUtf8.Length);
         writer.WriteBytes(payloadUtf8);

         HMACSHA256.HashData(hmacKey, writer.WrittenSpan, destination);
      }
      finally
      {
         writer.Dispose();
      }
   }

   private static bool SequenceEqualsAsciiIgnoreCase(
      ReadOnlySequence<byte> sequence,
      ReadOnlySpan<byte> target)
   {
      if (sequence.Length != target.Length)
      {
         return false;
      }

      if (sequence.IsSingleSegment)
      {
         return SpanEqualsAsciiIgnoreCase(sequence.FirstSpan, target);
      }

      var offset = 0;

      foreach (var segment in sequence)
      {
         var span = segment.Span;

         if (!SpanEqualsAsciiIgnoreCase(span, target.Slice(offset, span.Length)))
         {
            return false;
         }

         offset += span.Length;
      }

      return true;
   }

   private static bool SpanEqualsAsciiIgnoreCase(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
   {
      for (var i = 0; i < left.Length; i++)
      {
         var a = left[i];
         var b = right[i];

         if (a == b)
         {
            continue;
         }

         if (a is >= (byte)'A' and <= (byte)'Z')
         {
            a = (byte)(a + 32);
         }

         if (b is >= (byte)'A' and <= (byte)'Z')
         {
            b = (byte)(b + 32);
         }

         if (a != b)
         {
            return false;
         }
      }

      return true;
   }
}
