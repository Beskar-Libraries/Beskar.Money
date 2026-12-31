namespace Beskar.Money.Validation;

/// <summary>
/// Canonical machine-readable validation error codes emitted by <c>Beskar.Money.Validation</c>.
/// </summary>
public static class MoneyValidationErrorCodes
{
   /// <summary>Currency code is unspecified or not a defined ISO 4217 currency.</summary>
   public const string InvalidCurrency = "money.invalid_currency";

   /// <summary>Monetary value currency did not match the required currency.</summary>
   public const string CurrencyMismatch = "money.currency_mismatch";

   /// <summary>Monetary value currency was not in the permitted allowlist.</summary>
   public const string CurrencyNotAllowed = "money.currency_not_allowed";

   /// <summary>Monetary value was required to be strictly positive (&gt; 0).</summary>
   public const string MustBePositive = "money.must_be_positive";

   /// <summary>Monetary value was required to be non-negative (&gt;= 0).</summary>
   public const string MustBeNonNegative = "money.must_be_non_negative";

   /// <summary>Monetary value was required to be non-zero.</summary>
   public const string MustNotBeZero = "money.must_not_be_zero";

   /// <summary>Monetary value fell outside the allowed inclusive range.</summary>
   public const string OutOfRange = "money.out_of_range";

   /// <summary>Foreign-exchange rate was uninitialized, non-positive, or used undefined currencies.</summary>
   public const string InvalidFxRate = "money.invalid_fx_rate";

   /// <summary>Allocation weight array was empty, contained negative values, or summed to zero.</summary>
   public const string InvalidAllocationWeights = "money.invalid_allocation_weights";

   /// <summary>Basis-point split array was empty, contained negative values, or did not sum to 10000.</summary>
   public const string InvalidBasisPoints = "money.invalid_basis_points";
}
