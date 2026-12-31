using System.Globalization;
using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Exceptions;

/// <summary>
/// Exception thrown when a monetary operation receives an unspecified or unrecognized ISO 4217 currency code.
/// </summary>
public sealed class InvalidCurrencyException : ArgumentException
{
   /// <summary>Gets the invalid currency code value.</summary>
   public CurrencyCode Currency { get; }

   /// <summary>Initializes a new <see cref="InvalidCurrencyException"/>.</summary>
   public InvalidCurrencyException(CurrencyCode currency, string? paramName = null)
      : base($"Currency code '{currency.ToFastString()}' ({((ushort)currency).ToString(CultureInfo.InvariantCulture)}) is not a defined ISO 4217 currency.", paramName)
   {
      Currency = currency;
   }
}
