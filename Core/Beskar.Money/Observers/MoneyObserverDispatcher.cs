using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Observers;

/// <summary>
/// Shielded dispatcher notifying registered <see cref="IMoneyObserver"/> instances without allowing telemetry failures to disrupt financial logic.
/// </summary>
public sealed class MoneyObserverDispatcher
{
   private readonly IMoneyObserver[] _observers;

   /// <summary>Initializes a new <see cref="MoneyObserverDispatcher"/>.</summary>
   public MoneyObserverDispatcher(IEnumerable<IMoneyObserver>? observers = null)
   {
      if (observers is null)
      {
         _observers = [];
         return;
      }

      var list = new List<IMoneyObserver>();

      foreach (var observer in observers)
      {
         if (observer is not null)
         {
            list.Add(observer);
         }
      }

      _observers = [.. list];
   }

   /// <summary>Gets whether at least one observer is registered.</summary>
   public bool HasObservers => _observers.Length > 0;

   /// <summary>Dispatches <paramref name="moneyEvent"/> to every registered observer, isolating observer faults.</summary>
   public ValueTask DispatchAsync(MoneyEvent moneyEvent, CancellationToken ct = default)
   {
      if (_observers.Length == 0)
      {
         return ValueTask.CompletedTask;
      }

      return DispatchCoreAsync(moneyEvent, ct);
   }

   private async ValueTask DispatchCoreAsync(MoneyEvent moneyEvent, CancellationToken ct)
   {
      for (var i = 0; i < _observers.Length; i++)
      {
         try
         {
            await _observers[i].OnEventAsync(moneyEvent, ct).ConfigureAwait(false);
         }
         catch
         {
            // ignored
         }
      }
   }
}
