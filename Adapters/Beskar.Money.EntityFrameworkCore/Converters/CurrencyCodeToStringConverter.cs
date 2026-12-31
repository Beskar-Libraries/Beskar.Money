using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Registry;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Beskar.Money.EntityFrameworkCore.Converters;

/// <summary>
/// EF Core value converter mapping <see cref="CurrencyCode"/> to its canonical 3-character ISO 4217 alphabetic string.
/// </summary>
public sealed class CurrencyCodeToStringConverter : ValueConverter<CurrencyCode, string>
{
   /// <summary>Initializes a new <see cref="CurrencyCodeToStringConverter"/>.</summary>
   public CurrencyCodeToStringConverter()
      : base(
         v => ToIsoString(v),
         s => FromIsoString(s))
   {
   }

   private static string ToIsoString(CurrencyCode code)
   {
      if (!CurrencyRegistry.IsDefined(code))
      {
         throw new InvalidCurrencyException(code, nameof(code));
      }

      return code.ToFastString();
   }

   private static CurrencyCode FromIsoString(string value)
   {
      if (value is not null && CurrencyRegistry.TryParseCode(value.AsSpan().Trim(), out var code))
      {
         return code;
      }

      throw new FormatException($"Database currency value '{value}' is not a valid ISO 4217 currency code.");
   }
}
