using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;

namespace Beskar.Money.Contracts.Serialization;

/// <summary>
/// Reflection-free, NativeAOT JSON converter for <see cref="BigMoney"/> preserving exact 128-bit minor units as strings.
/// </summary>
public sealed class BigMoneyJsonConverter : JsonConverter<BigMoney>
{
   /// <inheritdoc />
   public override BigMoney Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
   {
      if (reader.TokenType == JsonTokenType.String)
      {
         if (!reader.HasValueSequence && !reader.ValueIsEscaped)
         {
            if (BigMoney.TryParse(reader.ValueSpan, CultureInfo.InvariantCulture, out var parsed))
            {
               return parsed;
            }
         }
         else
         {
            var text = reader.GetString();

            if (text is not null && BigMoney.TryParse(text, CultureInfo.InvariantCulture, out var parsed))
            {
               return parsed;
            }
         }

         throw new JsonException("Invalid string representation for BigMoney.");
      }

      if (reader.TokenType != JsonTokenType.StartObject)
      {
         throw new JsonException("Expected JSON object or string for BigMoney.");
      }

      Int128 minorUnits = 0;
      var hasMinorUnits = false;
      var currency = CurrencyCode.None;
      var hasCurrency = false;

      while (reader.Read())
      {
         if (reader.TokenType == JsonTokenType.EndObject)
         {
            if (!hasMinorUnits || !hasCurrency || !CurrencyRegistry.IsDefined(currency))
            {
               throw new JsonException("BigMoney JSON object must specify valid 'minorUnits' and 'currency'.");
            }

            return new BigMoney(minorUnits, currency);
         }

         if (reader.TokenType != JsonTokenType.PropertyName)
         {
            throw new JsonException("Expected property name in BigMoney JSON object.");
         }

         if (reader.ValueTextEquals("minorUnits"u8) || reader.ValueTextEquals("MinorUnits"u8))
         {
            if (hasMinorUnits)
            {
               throw new JsonException("Duplicate 'minorUnits' property in BigMoney JSON object.");
            }

            if (!reader.Read())
            {
               throw new JsonException("Unexpected end of JSON while reading BigMoney 'minorUnits'.");
            }

            if (reader.TokenType == JsonTokenType.String)
            {
               var parsedMinor = !reader.HasValueSequence && !reader.ValueIsEscaped
                  ? Int128.TryParse(reader.ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out minorUnits)
                  : reader.GetString() is { } raw && Int128.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out minorUnits);

               if (!parsedMinor)
               {
                  throw new JsonException("BigMoney 'minorUnits' string is not a valid Int128.");
               }

               hasMinorUnits = true;
            }
            else if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var small))
            {
               minorUnits = small;
               hasMinorUnits = true;
            }
            else
            {
               throw new JsonException("BigMoney 'minorUnits' must be an Int128 string or Int64 number.");
            }
         }
         else if (reader.ValueTextEquals("currency"u8) || reader.ValueTextEquals("Currency"u8))
         {
            if (hasCurrency)
            {
               throw new JsonException("Duplicate 'currency' property in BigMoney JSON object.");
            }

            if (!reader.Read())
            {
               throw new JsonException("Unexpected end of JSON while reading BigMoney 'currency'.");
            }

            if (reader.TokenType == JsonTokenType.String)
            {
               var parsedCurrency = !reader.HasValueSequence && !reader.ValueIsEscaped
                  ? CurrencyRegistry.TryParseCode(reader.ValueSpan, out currency)
                  : reader.GetString() is { } text && CurrencyRegistry.TryParseCode(text.AsSpan(), out currency);

               if (!parsedCurrency)
               {
                  throw new JsonException("BigMoney 'currency' must be a valid 3-letter ISO 4217 code.");
               }

               hasCurrency = true;
            }
            else if (reader.TokenType == JsonTokenType.Number &&
                     reader.TryGetUInt16(out var numeric) &&
                     CurrencyRegistry.TryFromNumericCode(numeric, out currency))
            {
               hasCurrency = true;
            }
            else
            {
               throw new JsonException("BigMoney 'currency' must be an ISO 4217 3-letter string or numeric code.");
            }
         }
         else
         {
            var propName = reader.GetString();

            if (string.Equals(propName, "minorUnits", StringComparison.OrdinalIgnoreCase))
            {
               throw new JsonException("Ambiguous or duplicate case-variant 'minorUnits' property in BigMoney JSON object.");
            }

            if (string.Equals(propName, "currency", StringComparison.OrdinalIgnoreCase))
            {
               throw new JsonException("Ambiguous or duplicate case-variant 'currency' property in BigMoney JSON object.");
            }

            if (!reader.Read())
            {
               throw new JsonException("Unexpected end of JSON while skipping unknown BigMoney property.");
            }

            reader.Skip();
         }
      }

      throw new JsonException("Unexpected end of JSON while reading BigMoney.");
   }

   /// <inheritdoc />
   public override void Write(Utf8JsonWriter writer, BigMoney value, JsonSerializerOptions options)
   {
      if (!value.IsValid)
      {
         throw new JsonException("Cannot serialize an uninitialized BigMoney value.");
      }

      Span<byte> utf8Minor = stackalloc byte[48];
      value.MinorUnits.TryFormat(utf8Minor, out var written, provider: CultureInfo.InvariantCulture);

      writer.WriteStartObject();
      writer.WriteString("minorUnits"u8, utf8Minor[..written]);
      writer.WriteString("currency"u8, value.Currency.ToFastString());
      writer.WriteEndObject();
   }
}
