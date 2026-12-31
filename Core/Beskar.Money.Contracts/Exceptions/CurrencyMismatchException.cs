using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Exceptions;

/// <summary>
/// Exception thrown when an operation attempts to combine or compare monetary values of different currencies.
/// </summary>
public sealed class CurrencyMismatchException : InvalidOperationException
{
   /// <summary>Gets the left-hand currency.</summary>
   public CurrencyCode LeftCurrency { get; }

   /// <summary>Gets the right-hand currency.</summary>
   public CurrencyCode RightCurrency { get; }

   /// <summary>Initializes a new <see cref="CurrencyMismatchException"/>.</summary>
   public CurrencyMismatchException(CurrencyCode leftCurrency, CurrencyCode rightCurrency)
      : base($"Cannot perform monetary operation across different currencies '{leftCurrency.ToFastString()}' and '{rightCurrency.ToFastString()}'.")
   {
      LeftCurrency = leftCurrency;
      RightCurrency = rightCurrency;
   }
}
