# Penny-Safe Allocation

`MoneyAllocator` guarantees **exact minor-unit conservation**: for every successful split of `total` into `destination`, the exact sum of all shares equals `total.MinorUnits`, with zero pennies lost or created, for both positive charges and negative credits/refunds.

## Supported Split Modes

| Method | Description |
| :--- | :--- |
| `AllocateEvenly` | Splits `total` into `N` equal shares (`Span<Money>` or `Money[]`). |
| `AllocateByWeights` (`int`, `long`, `decimal`) | Splits `total` proportionally according to non-negative weights. |
| `AllocateByBasisPoints` | Splits `total` by integer basis-point shares that must sum to exactly `10_000` (100.00%). |
| `AllocateProportionally` | Distributes an invoice-level discount, surcharge, or refund proportionally across same-currency line amounts. |

## Remainder Distribution Strategies

When `total` cannot be divided cleanly without fractional minor units, the leftover minor units (`|leftover| < count`) are distributed deterministically according to `AllocationRemainderStrategy`:

1. **`LargestRemainder` (Hamilton method)**: Assigns leftover minor units to recipients with the largest exact fractional remainders, breaking ties deterministically by lowest recipient index.
2. **`First`**: Assigns leftover minor units sequentially from index `0` upward (skipping zero-weighted recipients).
3. **`Last`**: Assigns leftover minor units sequentially from the last recipient downward (skipping zero-weighted recipients).
4. **`DeterministicRoundRobin`**: Rotates the starting index using a caller-supplied `roundRobinSeed` (for example, an invoice number or `yyyyMM` billing period) so odd cents rotate fairly across recurring settlements.

## Exact Arithmetic & Algorithmic Complexity

- **Stack-first buffers**: Allocations up to 64 recipients use `stackalloc` scratch buffers (`0 B` heap allocation). Larger recipient counts rent deterministic pooled buffers via `Beskar.Memory.Owners.SpanOwner<T>`.
- **Overflow-free 128-bit core + `BigInteger` fallback**: Integer weights accumulate and multiply in exact `Int128` (`long.MinValue * long.MaxValue` never overflows `Int128`). Decimal weights normalize trailing zeros and scale into `Int128`, automatically falling back to arbitrary-precision `BigInteger` only when extreme dynamic range (for example, mixing `1e-24m` and `1e18m`) exceeds 128 bits.
- **Hybrid O(N log N) sorting**: `LargestRemainder` uses insertion sort up to 32 recipients and switches automatically to in-place Heapsort above 32 recipients, avoiding worst-case quadratic behavior on large payout batches.
- **Fail-closed validation**: Invalid `Money` currencies, unsupported `AllocationRemainderStrategy` enum values, negative weights, zero total weight, basis-point sums != `10_000`, mismatched line-item currencies, and undersized destination spans all return structured `MoneyError` results without mutating invalid outputs.

## Example

```csharp
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

Span<Money> shares = stackalloc Money[3];
ReadOnlySpan<int> bps = [8450, 1250, 300]; // 84.50% seller, 12.50% platform, 3.00% PSP

var allocated = MoneyAllocator.AllocateByBasisPoints(
   Money.FromMajor(49.99m, CurrencyCode.EUR),
   bps,
   shares,
   AllocationRemainderStrategy.LargestRemainder);

if (allocated.HasValue)
{
   // shares = [42.24 EUR, 6.25 EUR, 1.50 EUR]; sum == 49.99 EUR exactly
}
```
