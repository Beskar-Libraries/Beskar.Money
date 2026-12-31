using Beskar.Memory.Results;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Contracts.Interfaces;

/// <summary>
/// Mutable FX rate snapshot store enforcing monotonic version progression and observer notification.
/// </summary>
public interface IMutableFxRateStore : IFxRateStore
{
   /// <summary>Publishes a strictly newer immutable FX rate snapshot.</summary>
   public ValueTask<Result<IFxRateSnapshot, MoneyError>> PublishAsync(
      IFxRateSnapshot snapshot,
      string? actorId = null,
      CancellationToken ct = default);
}
