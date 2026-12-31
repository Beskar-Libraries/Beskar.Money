using System.Globalization;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;
using Beskar.Validation.Contracts.Models;

namespace Beskar.Money.Validation;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Allocation-free <see cref="ValidationContext"/> extensions validating ISO 4217 currencies, <see cref="Money"/>, <see cref="BigMoney"/>, FX rates, allocation weights, and basis points.
/// </summary>
public static class MoneyValidationContextExtensions
{
   private const int FullBasisPoints = 10_000;

   extension(ref ValidationContext context)
   {
      /// <summary>Validates that <paramref name="currency"/> is a defined ISO 4217 currency.</summary>
      public bool ValidateCurrency(string propertyName, CurrencyCode currency)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (CurrencyRegistry.IsDefined(currency))
         {
            return true;
         }

         context.AddError(
            propertyName,
            MoneyValidationErrorCodes.InvalidCurrency,
            $"'{propertyName}' must be a valid ISO 4217 currency code.",
            attemptedValue: currency.ToFastString());

         return false;
      }

      /// <summary>Validates a <see cref="Money"/> value for currency validity, optional expected currency, and sign constraints.</summary>
      public bool ValidateMoney(
         string propertyName,
         Money value,
         CurrencyCode expectedCurrency = CurrencyCode.None,
         bool requirePositive = false,
         bool requireNonNegative = false,
         bool disallowZero = false)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (expectedCurrency != CurrencyCode.None && !CurrencyRegistry.IsDefined(expectedCurrency))
         {
            throw new InvalidCurrencyException(expectedCurrency, nameof(expectedCurrency));
         }

         if (!value.IsValid)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidCurrency,
               $"'{propertyName}' must specify a valid ISO 4217 currency.",
               attemptedValue: value.Currency.ToFastString());

            return false;
         }

         var valid = true;

         if (expectedCurrency != CurrencyCode.None && value.Currency != expectedCurrency)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.CurrencyMismatch,
               $"'{propertyName}' must be denominated in '{expectedCurrency.ToFastString()}'.",
               attemptedValue: value.Currency.ToFastString(),
               target: expectedCurrency.ToFastString());

            valid = false;
         }

         if (requirePositive && value.MinorUnits <= 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.MustBePositive,
               $"'{propertyName}' must be greater than zero.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture));

            valid = false;
         }
         else if (requireNonNegative && value.MinorUnits < 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.MustBeNonNegative,
               $"'{propertyName}' must not be negative.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture));

            valid = false;
         }

         if (!requirePositive && disallowZero && value.MinorUnits == 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.MustNotBeZero,
               $"'{propertyName}' must not be zero.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture));

            valid = false;
         }

         return valid;
      }

      /// <summary>Validates that <paramref name="value"/> falls within <paramref name="minInclusive"/> and <paramref name="maxInclusive"/> in the same currency.</summary>
      public bool ValidateMoneyRange(
         string propertyName,
         Money value,
         Money minInclusive,
         Money maxInclusive)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (!minInclusive.IsValid)
         {
            throw new InvalidCurrencyException(minInclusive.Currency, nameof(minInclusive));
         }

         if (!maxInclusive.IsValid)
         {
            throw new InvalidCurrencyException(maxInclusive.Currency, nameof(maxInclusive));
         }

         if (minInclusive.Currency != maxInclusive.Currency)
         {
            throw new CurrencyMismatchException(minInclusive.Currency, maxInclusive.Currency);
         }

         if (minInclusive.MinorUnits > maxInclusive.MinorUnits)
         {
            throw new ArgumentException("minInclusive must be less than or equal to maxInclusive.", nameof(minInclusive));
         }

         if (!value.IsValid)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidCurrency,
               $"'{propertyName}' must specify a valid ISO 4217 currency.",
               attemptedValue: value.Currency.ToFastString());

            return false;
         }

         if (value.Currency != minInclusive.Currency)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.CurrencyMismatch,
               $"'{propertyName}' currency '{value.Currency.ToFastString()}' does not match allowed range currency '{minInclusive.Currency.ToFastString()}'.",
               attemptedValue: value.Currency.ToFastString(),
               target: minInclusive.Currency.ToFastString());

            return false;
         }

         if (value.MinorUnits < minInclusive.MinorUnits || value.MinorUnits > maxInclusive.MinorUnits)
         {
            var minText = minInclusive.ToString("G", CultureInfo.InvariantCulture);
            var maxText = maxInclusive.ToString("G", CultureInfo.InvariantCulture);

            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.OutOfRange,
               $"'{propertyName}' must be between {minText} and {maxText}.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture),
               min: minText,
               max: maxText);

            return false;
         }

         return true;
      }

      /// <summary>Validates that <paramref name="value"/> uses one of the specified allowed ISO 4217 currencies.</summary>
      public bool ValidateMoneyAllowedCurrencies(
         string propertyName,
         Money value,
         ReadOnlySpan<CurrencyCode> allowedCurrencies)
      {
         ArgumentNullException.ThrowIfNull(propertyName);
         ValidateAllowedCurrencyConfiguration(allowedCurrencies, nameof(allowedCurrencies));

         if (!value.IsValid)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidCurrency,
               $"'{propertyName}' must specify a valid ISO 4217 currency.",
               attemptedValue: value.Currency.ToFastString());

            return false;
         }

         for (var i = 0; i < allowedCurrencies.Length; i++)
         {
            if (allowedCurrencies[i] == value.Currency)
            {
               return true;
            }
         }

         context.AddError(
            propertyName,
            MoneyValidationErrorCodes.CurrencyNotAllowed,
            $"'{propertyName}' currency '{value.Currency.ToFastString()}' is not permitted.",
            attemptedValue: value.Currency.ToFastString());

         return false;
      }

      /// <summary>Validates a 128-bit <see cref="BigMoney"/> value for currency validity, expected currency, and sign constraints.</summary>
      public bool ValidateBigMoney(
         string propertyName,
         BigMoney value,
         CurrencyCode expectedCurrency = CurrencyCode.None,
         bool requirePositive = false,
         bool requireNonNegative = false,
         bool disallowZero = false)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (expectedCurrency != CurrencyCode.None && !CurrencyRegistry.IsDefined(expectedCurrency))
         {
            throw new InvalidCurrencyException(expectedCurrency, nameof(expectedCurrency));
         }

         if (!value.IsValid)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidCurrency,
               $"'{propertyName}' must specify a valid ISO 4217 currency.",
               attemptedValue: value.Currency.ToFastString());

            return false;
         }

         var valid = true;

         if (expectedCurrency != CurrencyCode.None && value.Currency != expectedCurrency)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.CurrencyMismatch,
               $"'{propertyName}' must be denominated in '{expectedCurrency.ToFastString()}'.",
               attemptedValue: value.Currency.ToFastString(),
               target: expectedCurrency.ToFastString());

            valid = false;
         }

         if (requirePositive && value.MinorUnits <= 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.MustBePositive,
               $"'{propertyName}' must be greater than zero.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture));

            valid = false;
         }
         else if (requireNonNegative && value.MinorUnits < 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.MustBeNonNegative,
               $"'{propertyName}' must not be negative.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture));

            valid = false;
         }

         if (!requirePositive && disallowZero && value.MinorUnits == 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.MustNotBeZero,
               $"'{propertyName}' must not be zero.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture));

            valid = false;
         }

         return valid;
      }

      /// <summary>Validates that a 128-bit <see cref="BigMoney"/> value falls within <paramref name="minInclusive"/> and <paramref name="maxInclusive"/> in the same currency.</summary>
      public bool ValidateBigMoneyRange(
         string propertyName,
         BigMoney value,
         BigMoney minInclusive,
         BigMoney maxInclusive)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (!minInclusive.IsValid)
         {
            throw new InvalidCurrencyException(minInclusive.Currency, nameof(minInclusive));
         }

         if (!maxInclusive.IsValid)
         {
            throw new InvalidCurrencyException(maxInclusive.Currency, nameof(maxInclusive));
         }

         if (minInclusive.Currency != maxInclusive.Currency)
         {
            throw new CurrencyMismatchException(minInclusive.Currency, maxInclusive.Currency);
         }

         if (minInclusive.MinorUnits > maxInclusive.MinorUnits)
         {
            throw new ArgumentException("minInclusive must be less than or equal to maxInclusive.", nameof(minInclusive));
         }

         if (!value.IsValid)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidCurrency,
               $"'{propertyName}' must specify a valid ISO 4217 currency.",
               attemptedValue: value.Currency.ToFastString());

            return false;
         }

         if (value.Currency != minInclusive.Currency)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.CurrencyMismatch,
               $"'{propertyName}' currency '{value.Currency.ToFastString()}' does not match allowed range currency '{minInclusive.Currency.ToFastString()}'.",
               attemptedValue: value.Currency.ToFastString(),
               target: minInclusive.Currency.ToFastString());

            return false;
         }

         if (value.MinorUnits < minInclusive.MinorUnits || value.MinorUnits > maxInclusive.MinorUnits)
         {
            var minText = minInclusive.ToString("G", CultureInfo.InvariantCulture);
            var maxText = maxInclusive.ToString("G", CultureInfo.InvariantCulture);

            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.OutOfRange,
               $"'{propertyName}' must be between {minText} and {maxText}.",
               attemptedValue: value.ToString("G", CultureInfo.InvariantCulture),
               min: minText,
               max: maxText);

            return false;
         }

         return true;
      }

      /// <summary>Validates that a 128-bit <see cref="BigMoney"/> value uses one of the specified allowed ISO 4217 currencies.</summary>
      public bool ValidateBigMoneyAllowedCurrencies(
         string propertyName,
         BigMoney value,
         ReadOnlySpan<CurrencyCode> allowedCurrencies)
      {
         ArgumentNullException.ThrowIfNull(propertyName);
         ValidateAllowedCurrencyConfiguration(allowedCurrencies, nameof(allowedCurrencies));

         if (!value.IsValid)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidCurrency,
               $"'{propertyName}' must specify a valid ISO 4217 currency.",
               attemptedValue: value.Currency.ToFastString());

            return false;
         }

         for (var i = 0; i < allowedCurrencies.Length; i++)
         {
            if (allowedCurrencies[i] == value.Currency)
            {
               return true;
            }
         }

         context.AddError(
            propertyName,
            MoneyValidationErrorCodes.CurrencyNotAllowed,
            $"'{propertyName}' currency '{value.Currency.ToFastString()}' is not permitted.",
            attemptedValue: value.Currency.ToFastString());

         return false;
      }

      /// <summary>Validates that <paramref name="rate"/> is an initialized, strictly positive FX quote.</summary>
      public bool ValidateFxRate(string propertyName, FxRate rate)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (rate.IsValid)
         {
            return true;
         }

         context.AddError(
            propertyName,
            MoneyValidationErrorCodes.InvalidFxRate,
            $"'{propertyName}' must specify valid ISO 4217 currencies and a strictly positive exchange rate.",
            attemptedValue: rate.ToString());

         return false;
      }

      /// <summary>Validates that <paramref name="weights"/> is non-empty, contains no negative weights, and has a strictly positive sum.</summary>
      public bool ValidateAllocationWeights(string propertyName, ReadOnlySpan<long> weights)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (weights.IsEmpty)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidAllocationWeights,
               $"'{propertyName}' allocation weights cannot be empty.");

            return false;
         }

         Int128 sum = 0;

         for (var i = 0; i < weights.Length; i++)
         {
            if (weights[i] < 0)
            {
               context.AddError(
                  propertyName,
                  MoneyValidationErrorCodes.InvalidAllocationWeights,
                  $"'{propertyName}' allocation weights cannot contain negative values.");

               return false;
            }

            sum += weights[i];
         }

         if (sum <= 0)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidAllocationWeights,
               $"'{propertyName}' allocation weights must sum to a strictly positive total.");

            return false;
         }

         return true;
      }

      /// <summary>Validates that <paramref name="basisPoints"/> is non-empty, non-negative, and sums to exactly <c>10_000</c> (100.00%).</summary>
      public bool ValidateBasisPoints(string propertyName, ReadOnlySpan<int> basisPoints)
      {
         ArgumentNullException.ThrowIfNull(propertyName);

         if (basisPoints.IsEmpty)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidBasisPoints,
               $"'{propertyName}' basis-point shares cannot be empty.");

            return false;
         }

         long sum = 0;

         for (var i = 0; i < basisPoints.Length; i++)
         {
            if (basisPoints[i] < 0)
            {
               context.AddError(
                  propertyName,
                  MoneyValidationErrorCodes.InvalidBasisPoints,
                  $"'{propertyName}' basis-point shares cannot contain negative values.");

               return false;
            }

            sum += basisPoints[i];
         }

         if (sum != FullBasisPoints)
         {
            context.AddError(
               propertyName,
               MoneyValidationErrorCodes.InvalidBasisPoints,
               $"'{propertyName}' basis-point shares must sum to exactly 10000 (100.00%), got {sum.ToString(CultureInfo.InvariantCulture)}.",
               attemptedValue: sum.ToString(CultureInfo.InvariantCulture),
               target: FullBasisPoints.ToString(CultureInfo.InvariantCulture));

            return false;
         }

         return true;
      }
   }

   private static void ValidateAllowedCurrencyConfiguration(ReadOnlySpan<CurrencyCode> allowedCurrencies, string paramName)
   {
      if (allowedCurrencies.IsEmpty)
      {
         throw new ArgumentException("Allowed currencies cannot be empty.", paramName);
      }

      for (var i = 0; i < allowedCurrencies.Length; i++)
      {
         if (!CurrencyRegistry.IsDefined(allowedCurrencies[i]))
         {
            throw new InvalidCurrencyException(allowedCurrencies[i], paramName);
         }
      }
   }
}
