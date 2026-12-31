using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Beskar.Money.EntityFrameworkCore.Converters;

/// <summary>
/// EF Core value converter persisting 128-bit integer minor units losslessly as invariant decimal strings across SQL providers.
/// </summary>
public sealed class Int128ToStringConverter : ValueConverter<Int128, string>
{
   /// <summary>Initializes a new <see cref="Int128ToStringConverter"/>.</summary>
   public Int128ToStringConverter()
      : base(
         v => v.ToString(CultureInfo.InvariantCulture),
         s => Int128.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture))
   {
   }
}
