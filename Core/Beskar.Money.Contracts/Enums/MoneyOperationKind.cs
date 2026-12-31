using Beskar.Memory.Code.EnumGenerator.Attributes;

namespace Beskar.Money.Contracts.Enums;

/// <summary>
/// Lifecycle and telemetry event kinds emitted by <c>Beskar.Money</c> components.
/// </summary>
[FastEnum]
public enum MoneyOperationKind : byte
{
   /// <summary>A new immutable FX rate snapshot was published into the store.</summary>
   FxSnapshotPublished = 0,

   /// <summary>A currency conversion was executed against an FX rate snapshot.</summary>
   FxConversion = 1,

   /// <summary>A penny-safe allocation split was performed.</summary>
   Allocation = 2,

   /// <summary>A cluster FX update was rejected by signature, replay, or version checks.</summary>
   FxClusterSyncRejected = 3
}
