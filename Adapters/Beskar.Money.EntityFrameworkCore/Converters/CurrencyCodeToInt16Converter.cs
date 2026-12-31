using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Registry;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Beskar.Money.EntityFrameworkCore.Converters;

/// <summary>
/// EF Core value converter mapping <see cref="CurrencyCode"/> to its compact ISO 4217 numeric <see cref="short"/> identifier.
/// </summary>
public sealed class CurrencyCodeToInt16Converter : ValueConverter<CurrencyCode, short>
{
   /// <summary>Initializes a new <see cref="CurrencyCodeToInt16Converter"/>.</summary>
   public CurrencyCodeToInt16Converter()
      : base(
         v => ToNumeric(v),
         n => FromNumeric(n))
   {
   }

   private static short ToNumeric(CurrencyCode code)
   {
      if (!CurrencyRegistry.IsDefined(code))
      {
         throw new InvalidCurrencyException(code, nameof(code));
      }

      return (short)(ushort)code;
   }

   private static CurrencyCode FromNumeric(short numeric)
   {
      if (numeric > 0 && CurrencyRegistry.TryFromNumericCode((ushort)numeric, out var code))
      {
         return code;
      }

      throw new InvalidCurrencyException((CurrencyCode)(ushort)Math.Max((int)numeric, 0), nameof(numeric));
   }
}
