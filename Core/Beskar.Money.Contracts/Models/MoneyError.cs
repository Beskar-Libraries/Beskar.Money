using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Structured error value returned by non-throwing <c>Beskar.Money</c> operations.
/// </summary>
public readonly record struct MoneyError(
   MoneyErrorCode Code,
   string Message,
   CurrencyCode LeftCurrency = CurrencyCode.None,
   CurrencyCode RightCurrency = CurrencyCode.None)
{
   /// <summary>Creates a currency mismatch error.</summary>
   public static MoneyError CurrencyMismatch(CurrencyCode left, CurrencyCode right)
      => new(
         MoneyErrorCode.CurrencyMismatch,
         $"Currency mismatch: '{left.ToFastString()}' and '{right.ToFastString()}' cannot be combined directly.",
         left,
         right);

   /// <summary>Creates an invalid currency error.</summary>
   public static MoneyError InvalidCurrency(CurrencyCode currency)
      => new(
         MoneyErrorCode.InvalidCurrency,
         $"Currency '{currency.ToFastString()}' is not a defined ISO 4217 currency.",
         currency);

   /// <summary>Creates an arithmetic overflow error.</summary>
   public static MoneyError Overflow(string message, CurrencyCode currency = CurrencyCode.None)
      => new(MoneyErrorCode.Overflow, message, currency);

   /// <summary>Creates a division-by-zero error.</summary>
   public static MoneyError DivisionByZero(string message, CurrencyCode currency = CurrencyCode.None)
      => new(MoneyErrorCode.DivisionByZero, message, currency);

   /// <summary>Creates a precision-loss error.</summary>
   public static MoneyError PrecisionLoss(string message, CurrencyCode currency = CurrencyCode.None)
      => new(MoneyErrorCode.PrecisionLoss, message, currency);

   /// <summary>Creates an invalid-format error.</summary>
   public static MoneyError InvalidFormat(string message, CurrencyCode currency = CurrencyCode.None)
      => new(MoneyErrorCode.InvalidFormat, message, currency);

   /// <summary>Creates a general error for the specified code and message.</summary>
   public static MoneyError Create(
      MoneyErrorCode code,
      string message,
      CurrencyCode left = CurrencyCode.None,
      CurrencyCode right = CurrencyCode.None)
      => new(code, message, left, right);
}
