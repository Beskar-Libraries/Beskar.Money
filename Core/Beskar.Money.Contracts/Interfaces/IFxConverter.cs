using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Contracts.Interfaces;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Exact fixed-point currency converter executing against immutable FX rate snapshots.
/// </summary>
public interface IFxConverter
{
   /// <summary>Converts <paramref name="amount"/> into <paramref name="targetCurrency"/> using the store's active snapshot.</summary>
   public ValueTask<Result<FxConversionResult, MoneyError>> ConvertAsync(
      Money amount,
      CurrencyCode targetCurrency,
      FxConversionOptions? options = null,
      CancellationToken ct = default);

   /// <summary>Converts <paramref name="amount"/> into <paramref name="targetCurrency"/> using an explicit immutable <paramref name="snapshot"/>.</summary>
   public ValueTask<Result<FxConversionResult, MoneyError>> ConvertAsync(
      Money amount,
      CurrencyCode targetCurrency,
      IFxRateSnapshot snapshot,
      FxConversionOptions? options = null,
      CancellationToken ct = default);
}
