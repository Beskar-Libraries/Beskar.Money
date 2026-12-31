using System.Globalization;
using System.Runtime.InteropServices;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Registry;

namespace Beskar.Money.Contracts.Models;

/// <summary>
/// Blittable directional foreign-exchange quote representing one major unit of <see cref="BaseCurrency"/> in major units of <see cref="QuoteCurrency"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct FxRate
{
   /// <summary>Gets the base (source) currency.</summary>
   public CurrencyCode BaseCurrency { get; }

   /// <summary>Gets the quote (target) currency.</summary>
   public CurrencyCode QuoteCurrency { get; }

   /// <summary>Gets the positive exchange rate (1 major unit of base equals <see cref="Rate"/> major units of quote).</summary>
   public decimal Rate { get; }

   /// <summary>Initializes a validated <see cref="FxRate"/>.</summary>
   public FxRate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, decimal rate)
   {
      if (!CurrencyRegistry.IsDefined(baseCurrency))
      {
         throw new ArgumentOutOfRangeException(nameof(baseCurrency), "Base currency must be a defined ISO 4217 currency.");
      }

      if (!CurrencyRegistry.IsDefined(quoteCurrency))
      {
         throw new ArgumentOutOfRangeException(nameof(quoteCurrency), "Quote currency must be a defined ISO 4217 currency.");
      }

      if (baseCurrency == quoteCurrency && rate != 1m)
      {
         throw new ArgumentOutOfRangeException(nameof(rate), "Identity FX pair rate must equal 1.");
      }

      if (rate <= 0m)
      {
         throw new ArgumentOutOfRangeException(nameof(rate), "FX rate must be strictly greater than zero.");
      }

      BaseCurrency = baseCurrency;
      QuoteCurrency = quoteCurrency;
      Rate = rate;
   }

   /// <summary>Gets whether this rate is initialized with valid currencies and a positive quote.</summary>
   public bool IsValid =>
      Rate > 0m &&
      CurrencyRegistry.IsDefined(BaseCurrency) &&
      CurrencyRegistry.IsDefined(QuoteCurrency) &&
      (BaseCurrency != QuoteCurrency || Rate == 1m);

   /// <summary>Attempts to construct a validated <see cref="FxRate"/> without throwing.</summary>
   public static Result<FxRate, MoneyError> TryCreate(CurrencyCode baseCurrency, CurrencyCode quoteCurrency, decimal rate)
   {
      if (!CurrencyRegistry.IsDefined(baseCurrency))
      {
         return new Result<FxRate, MoneyError>(MoneyError.InvalidCurrency(baseCurrency));
      }

      if (!CurrencyRegistry.IsDefined(quoteCurrency))
      {
         return new Result<FxRate, MoneyError>(MoneyError.InvalidCurrency(quoteCurrency));
      }

      if (rate <= 0m)
      {
         return new Result<FxRate, MoneyError>(MoneyError.Create(
            MoneyErrorCode.InvalidArgument,
            "FX rate must be strictly positive.",
            baseCurrency,
            quoteCurrency));
      }

      if (baseCurrency == quoteCurrency && rate != 1m)
      {
         return new Result<FxRate, MoneyError>(MoneyError.Create(
            MoneyErrorCode.InvalidArgument,
            "Identity FX pair rate must equal 1.",
            baseCurrency,
            quoteCurrency));
      }

      return new Result<FxRate, MoneyError>(new FxRate(baseCurrency, quoteCurrency, rate));
   }

   /// <summary>Returns the inverse currency pair (<see cref="QuoteCurrency"/> to <see cref="BaseCurrency"/>).</summary>
   public Result<FxRate, MoneyError> TryInvert()
   {
      if (!IsValid)
      {
         return new Result<FxRate, MoneyError>(MoneyError.Create(MoneyErrorCode.InvalidArgument, "Cannot invert an uninitialized FX rate."));
      }

      try
      {
         var inverted = 1m / Rate;

         if (inverted <= 0m)
         {
            return new Result<FxRate, MoneyError>(MoneyError.Overflow("Inverted FX rate underflowed to zero.", QuoteCurrency));
         }

         return new Result<FxRate, MoneyError>(new FxRate(QuoteCurrency, BaseCurrency, inverted));
      }
      catch (OverflowException)
      {
         return new Result<FxRate, MoneyError>(MoneyError.Overflow("Inverted FX rate overflowed decimal range.", QuoteCurrency));
      }
   }

   /// <summary>Returns a canonical invariant string representation (for example <c>EUR/USD=1.0850</c>).</summary>
   public override string ToString()
      => $"{BaseCurrency.ToFastString()}/{QuoteCurrency.ToFastString()}={Rate.ToString(CultureInfo.InvariantCulture)}";
}
