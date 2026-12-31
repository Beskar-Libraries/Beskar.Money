using System.Diagnostics.CodeAnalysis;

namespace Beskar.Money.Contracts.Interfaces;

/// <summary>
/// Read-only store providing lock-free access to the active and historical immutable FX rate snapshots.
/// </summary>
public interface IFxRateStore
{
   /// <summary>Gets the currently active FX rate snapshot, or <see langword="null"/> if none has been published.</summary>
   public IFxRateSnapshot? GetCurrentSnapshot();

   /// <summary>Attempts to retrieve a historical or active snapshot by its identifier.</summary>
   public bool TryGetSnapshot(string snapshotId, [NotNullWhen(true)] out IFxRateSnapshot? snapshot);
}
