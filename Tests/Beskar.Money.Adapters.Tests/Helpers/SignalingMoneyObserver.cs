using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class SignalingMoneyObserver : IMoneyObserver
{
   private readonly Lock _lock = new();
   private readonly List<MoneyEvent> _events = [];
   private readonly List<(MoneyOperationKind Operation, int TargetCount, TaskCompletionSource<MoneyEvent> Tcs)> _waiters = [];

   public MoneyEvent[] Snapshot
   {
      get
      {
         lock (_lock)
         {
            return [.. _events];
         }
      }
   }

   public ValueTask OnEventAsync(MoneyEvent moneyEvent, CancellationToken ct = default)
   {
      lock (_lock)
      {
         _events.Add(moneyEvent);

         var matchingCount = 0;

         for (var i = 0; i < _events.Count; i++)
         {
            if (_events[i].Operation == moneyEvent.Operation)
            {
               matchingCount++;
            }
         }

         for (var i = _waiters.Count - 1; i >= 0; i--)
         {
            var waiter = _waiters[i];

            if (waiter.Operation == moneyEvent.Operation && matchingCount >= waiter.TargetCount)
            {
               waiter.Tcs.TrySetResult(moneyEvent);
               _waiters.RemoveAt(i);
            }
         }
      }

      return ValueTask.CompletedTask;
   }

   public Task<MoneyEvent> WaitForCountAsync(MoneyOperationKind operation, int targetCount, TimeSpan timeout)
   {
      lock (_lock)
      {
         var count = 0;
         MoneyEvent? last = null;

         for (var i = 0; i < _events.Count; i++)
         {
            if (_events[i].Operation == operation)
            {
               count++;
               last = _events[i];
            }
         }

         if (count >= targetCount && last is not null)
         {
            return Task.FromResult(last);
         }

         var tcs = new TaskCompletionSource<MoneyEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
         _waiters.Add((operation, targetCount, tcs));
         return tcs.Task.WaitAsync(timeout);
      }
   }
}
