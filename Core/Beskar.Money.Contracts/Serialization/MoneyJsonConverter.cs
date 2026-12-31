using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Registry;

namespace Beskar.Money.Contracts.Serialization;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Reflection-free, NativeAOT JSON converter for <see cref="Money"/> serializing exact minor units and ISO 4217 code.
/// </summary>
public sealed class MoneyJsonConverter : JsonConverter<Money>
{
   /// <inheritdoc />
   public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
   {
      if (reader.TokenType == JsonTokenType.String)
      {
         if (!reader.HasValueSequence && !reader.ValueIsEscaped)
         {
            if (Money.TryParse(reader.ValueSpan, CultureInfo.InvariantCulture, out var parsed))
            {
               return parsed;
            }
         }
         else
         {
            var text = reader.GetString();

            if (text is not null && Money.TryParse(text, CultureInfo.InvariantCulture, out var parsed))
            {
               return parsed;
            }
         }

         throw new JsonException("Invalid string representation for Money.");
      }

      if (reader.TokenType != JsonTokenType.StartObject)
      {
         throw new JsonException("Expected JSON object or string for Money.");
      }

      long minorUnits = 0;
      var hasMinorUnits = false;
      var currency = CurrencyCode.None;
      var hasCurrency = false;

      while (reader.Read())
      {
         if (reader.TokenType == JsonTokenType.EndObject)
         {
            if (!hasMinorUnits || !hasCurrency || !CurrencyRegistry.IsDefined(currency))
            {
               throw new JsonException("Money JSON object must specify valid 'minorUnits' and 'currency'.");
            }

            return new Money(minorUnits, currency);
         }

         if (reader.TokenType != JsonTokenType.PropertyName)
         {
            throw new JsonException("Expected property name in Money JSON object.");
         }

         if (reader.ValueTextEquals("minorUnits"u8) || reader.ValueTextEquals("MinorUnits"u8))
         {
            if (hasMinorUnits)
            {
               throw new JsonException("Duplicate 'minorUnits' property in Money JSON object.");
            }

            if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out minorUnits))
            {
               throw new JsonException("Money 'minorUnits' must be an Int64 JSON number.");
            }

            hasMinorUnits = true;
         }
         else if (reader.ValueTextEquals("currency"u8) || reader.ValueTextEquals("Currency"u8))
         {
            if (hasCurrency)
            {
               throw new JsonException("Duplicate 'currency' property in Money JSON object.");
            }

            if (!reader.Read())
            {
               throw new JsonException("Unexpected end of JSON while reading Money 'currency'.");
            }

            if (reader.TokenType == JsonTokenType.String)
            {
               var parsedCurrency = !reader.HasValueSequence && !reader.ValueIsEscaped
                  ? CurrencyRegistry.TryParseCode(reader.ValueSpan, out currency)
                  : reader.GetString() is { } text && CurrencyRegistry.TryParseCode(text.AsSpan(), out currency);

               if (!parsedCurrency)
               {
                  throw new JsonException("Money 'currency' is not a valid ISO 4217 code.");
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
               throw new JsonException("Money 'currency' must be an ISO 4217 3-letter string or numeric code.");
            }
         }
         else
         {
            var propName = reader.GetString();

            if (string.Equals(propName, "minorUnits", StringComparison.OrdinalIgnoreCase))
            {
               throw new JsonException("Ambiguous or duplicate case-variant 'minorUnits' property in Money JSON object.");
            }

            if (string.Equals(propName, "currency", StringComparison.OrdinalIgnoreCase))
            {
               throw new JsonException("Ambiguous or duplicate case-variant 'currency' property in Money JSON object.");
            }

            if (!reader.Read())
            {
               throw new JsonException("Unexpected end of JSON while skipping unknown Money property.");
            }

            reader.Skip();
         }
      }

      throw new JsonException("Unexpected end of JSON while reading Money.");
   }

   /// <inheritdoc />
   public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options)
   {
      if (!value.IsValid)
      {
         throw new JsonException("Cannot serialize an uninitialized Money value with CurrencyCode.None.");
      }

      writer.WriteStartObject();
      writer.WriteNumber("minorUnits"u8, value.MinorUnits);
      writer.WriteString("currency"u8, value.Currency.ToFastString());
      writer.WriteEndObject();
   }
}
