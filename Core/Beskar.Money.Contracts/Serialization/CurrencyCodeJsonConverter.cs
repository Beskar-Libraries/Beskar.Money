using System.Text.Json;
using System.Text.Json.Serialization;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Registry;

namespace Beskar.Money.Contracts.Serialization;

/// <summary>
/// Reflection-free JSON converter serializing <see cref="CurrencyCode"/> as a 3-letter ISO 4217 code.
/// </summary>
public sealed class CurrencyCodeJsonConverter : JsonConverter<CurrencyCode>
{
   /// <inheritdoc />
   public override CurrencyCode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
   {
      if (reader.TokenType == JsonTokenType.String)
      {
         if (!reader.HasValueSequence && !reader.ValueIsEscaped)
         {
            if (CurrencyRegistry.TryParseCode(reader.ValueSpan, out var parsed))
            {
               return parsed;
            }
         }
         else
         {
            var text = reader.GetString();

            if (text is not null && CurrencyRegistry.TryParseCode(text.AsSpan(), out var parsed))
            {
               return parsed;
            }
         }
      }
      else if (reader.TokenType == JsonTokenType.Number &&
               reader.TryGetUInt16(out var numeric) &&
               CurrencyRegistry.TryFromNumericCode(numeric, out var fromNumeric))
      {
         return fromNumeric;
      }

      throw new JsonException("Invalid ISO 4217 currency code.");
   }

   /// <inheritdoc />
   public override void Write(Utf8JsonWriter writer, CurrencyCode value, JsonSerializerOptions options)
   {
      if (!CurrencyRegistry.IsDefined(value))
      {
         throw new JsonException("Cannot serialize undefined CurrencyCode.");
      }

      writer.WriteStringValue(value.ToFastString());
   }

   /// <inheritdoc />
   public override CurrencyCode ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
   {
      if (!reader.HasValueSequence && !reader.ValueIsEscaped)
      {
         if (CurrencyRegistry.TryParseCode(reader.ValueSpan, out var parsed))
         {
            return parsed;
         }
      }
      else
      {
         var text = reader.GetString();

         if (text is not null && CurrencyRegistry.TryParseCode(text.AsSpan(), out var parsed))
         {
            return parsed;
         }
      }

      throw new JsonException("Invalid ISO 4217 currency code property name.");
   }

   /// <inheritdoc />
   public override void WriteAsPropertyName(Utf8JsonWriter writer, CurrencyCode value, JsonSerializerOptions options)
   {
      if (!CurrencyRegistry.IsDefined(value))
      {
         throw new JsonException("Cannot serialize undefined CurrencyCode property name.");
      }

      writer.WritePropertyName(value.ToFastString());
   }
}
