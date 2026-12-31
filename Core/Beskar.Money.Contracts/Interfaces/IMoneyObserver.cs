using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Contracts.Interfaces;

/// <summary>
/// Observer receiving monetary lifecycle, FX snapshot, allocation, and cluster synchronization events.
/// </summary>
public interface IMoneyObserver
{
   /// <summary>Handles an emitted <see cref="MoneyEvent"/>.</summary>
   public ValueTask OnEventAsync(MoneyEvent moneyEvent, CancellationToken ct = default);
}
