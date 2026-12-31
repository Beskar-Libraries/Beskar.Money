using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Tests.Helpers;

public sealed class ThrowingMoneyObserver : IMoneyObserver
{
   public ValueTask OnEventAsync(MoneyEvent moneyEvent, CancellationToken ct = default)
      => throw new InvalidOperationException("Simulated telemetry failure.");
}
