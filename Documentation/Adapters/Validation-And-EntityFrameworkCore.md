# Validation & Entity Framework Core Adapters

Both adapters depend solely on `Beskar.Money.Contracts` (no runtime FX engine or DI coupling).

## `Beskar.Money.Validation`

Provides C# 14 `extension(ref ValidationContext context)` helpers integrating directly with `Beskar.Validation.Contracts`:

| Helper | Checks | Error Codes |
| :--- | :--- | :--- |
| `ValidateCurrency` | Defined ISO 4217 currency | `money.invalid_currency` |
| `ValidateMoney` | Valid currency, optional expected currency, `requirePositive`, `requireNonNegative`, `disallowZero` | `money.invalid_currency`, `money.currency_mismatch`, `money.must_be_positive`, `money.must_be_non_negative`, `money.must_not_be_zero` |
| `ValidateMoneyRange` | Valid currency, matching range currency, inclusive `[min, max]` bounds | `money.invalid_currency`, `money.currency_mismatch`, `money.out_of_range` |
| `ValidateMoneyAllowedCurrencies` | Currency membership in `ReadOnlySpan<CurrencyCode>` allowlist | `money.invalid_currency`, `money.currency_not_allowed` |
| `ValidateBigMoney` | Same currency and sign guarantees for 128-bit `BigMoney` | `money.invalid_currency`, `money.currency_mismatch`, `money.must_be_positive`, `money.must_be_non_negative`, `money.must_not_be_zero` |
| `ValidateBigMoneyRange` | Valid currency, matching range currency, inclusive `[min, max]` bounds for `BigMoney` | `money.invalid_currency`, `money.currency_mismatch`, `money.out_of_range` |
| `ValidateBigMoneyAllowedCurrencies` | Currency membership in `ReadOnlySpan<CurrencyCode>` allowlist for `BigMoney` | `money.invalid_currency`, `money.currency_not_allowed` |
| `ValidateFxRate` | Valid currencies and strictly positive rate (`1m` for identity) | `money.invalid_fx_rate` |
| `ValidateAllocationWeights` | Non-empty, non-negative, strictly positive `Int128` sum | `money.invalid_allocation_weights` |
| `ValidateBasisPoints` | Non-empty, non-negative, exact sum of `10_000` (100.00%) | `money.invalid_basis_points` |

```csharp
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Validation;
using Beskar.Validation.Contracts.Models;

var ctx = new ValidationContext(options: ValidationOptions.Default);
ctx.ValidateMoney("Total", Money.FromMajor(49.99m, CurrencyCode.EUR), expectedCurrency: CurrencyCode.EUR, requirePositive: true);
ctx.ValidateBasisPoints("Split", [8450, 1250, 300]);

using var result = ctx.Complete();
```

## `Beskar.Money.EntityFrameworkCore`

Provides NativeAOT-friendly `ValueConverter` types and fluent `ComplexPropertyBuilder` / `PropertyBuilder` extensions for SQLite, PostgreSQL, SQL Server, and any EF Core relational provider.

### Value Converters (Fail-Closed)

- **`CurrencyCodeToStringConverter`**: Persists canonical 3-character ASCII ISO 4217 codes (`CHAR(3)`). Throws `InvalidCurrencyException` if writing `CurrencyCode.None` / undefined values and throws `FormatException` if reading corrupted database text (trimming fixed-length padding cleanly).
- **`CurrencyCodeToInt16Converter`**: Persists compact 2-byte ISO 4217 numeric codes (`SMALLINT`, e.g., `978` for `EUR`). Fails closed on invalid values in both directions.
- **`Int128ToStringConverter`**: Persists 128-bit `BigMoney.MinorUnits` losslessly as invariant ASCII decimal strings (`VARCHAR(44)`, `IsUnicode(false)`).

### Fluent Column Mapping

Supports both required (`Money`, `BigMoney`, `FxRate`, `CurrencyCode`) and nullable (`Money?`, `BigMoney?`, `FxRate?`, `CurrencyCode?`) properties seamlessly:

```csharp
using Beskar.Money.EntityFrameworkCore.Extensions;
using Microsoft.EntityFrameworkCore;

protected override void OnModelCreating(ModelBuilder modelBuilder)
{
   var invoice = modelBuilder.Entity<InvoiceEntity>();

   invoice.ComplexProperty(x => x.Subtotal)
      .HasMoneyColumns("SubtotalMinor", "SubtotalCurrency");

   invoice.ComplexProperty(x => x.Discount) // Money? (nullable columns handled automatically)
      .HasMoneyColumns("DiscountMinor", "DiscountCurrency");

   invoice.ComplexProperty(x => x.LedgerRunningTotal)
      .HasBigMoneyColumns("LedgerTotalMinor", "LedgerTotalCurrency");

   invoice.ComplexProperty(x => x.AppliedFxRate)
      .HasFxRateColumns("FxBaseCurrency", "FxQuoteCurrency", "FxRate", ratePrecision: 28, rateScale: 12);

   invoice.Property(x => x.ReportingCurrency)
      .HasIso4217StringConversion();

   invoice.Property(x => x.SettlementCurrency) // CurrencyCode?
      .HasIso4217NumericConversion();
}
```
