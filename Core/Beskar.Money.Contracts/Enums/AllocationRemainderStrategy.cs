using Beskar.Memory.Code.EnumGenerator.Attributes;

namespace Beskar.Money.Contracts.Enums;

/// <summary>
/// Deterministic remainder distribution strategy guaranteeing penny-exact conservation during monetary allocation.
/// </summary>
[FastEnum]
public enum AllocationRemainderStrategy : byte
{
   /// <summary>Hamilton / largest fractional remainder method with deterministic tie-breaking by index.</summary>
   LargestRemainder = 0,

   /// <summary>Assign leftover minor units sequentially starting from the first recipient.</summary>
   First = 1,

   /// <summary>Assign leftover minor units sequentially starting from the last recipient.</summary>
   Last = 2,

   /// <summary>Rotate the starting recipient using a deterministic caller-provided seed.</summary>
   DeterministicRoundRobin = 3
}
