using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Immutable ISO 4217 metadata describing minor-unit precision, display symbol, and status for a currency.
/// </summary>
public readonly record struct CurrencyMetadata(
   CurrencyCode Code,
   ushort NumericCode,
   byte MinorUnitDigits,
   long MinorUnitFactor,
   string Symbol,
   string EnglishName,
   bool IsActive,
   bool IsPseudoCurrency)
{
   /// <summary>Gets whether this metadata entry corresponds to a defined ISO 4217 currency.</summary>
   public bool IsValid => Code != CurrencyCode.None && MinorUnitFactor > 0;
}
