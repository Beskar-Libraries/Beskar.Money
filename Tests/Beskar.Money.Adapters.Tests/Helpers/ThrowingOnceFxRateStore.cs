using System.Diagnostics.CodeAnalysis;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class ThrowingOnceFxRateStore : IMutableFxRateStore
{
   private readonly IMutableFxRateStore _inner;
   private int _attempts;

   public ThrowingOnceFxRateStore(IMutableFxRateStore inner)
   {
      _inner = inner;
   }

   public int Attempts => Volatile.Read(ref _attempts);

   public IFxRateSnapshot? GetCurrentSnapshot() => _inner.GetCurrentSnapshot();

   public bool TryGetSnapshot(string snapshotId, [NotNullWhen(true)] out IFxRateSnapshot? snapshot)
      => _inner.TryGetSnapshot(snapshotId, out snapshot);

   public ValueTask<Result<IFxRateSnapshot, MoneyError>> PublishAsync(
      IFxRateSnapshot snapshot,
      string? actorId = null,
      CancellationToken ct = default)
   {
      if (Interlocked.Increment(ref _attempts) == 1)
      {
         throw new IOException("Simulated transient store outage.");
      }

      return _inner.PublishAsync(snapshot, actorId, ct);
   }
}
