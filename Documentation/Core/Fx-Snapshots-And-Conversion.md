# FX Rate Snapshots & Conversion

`Beskar.Money` treats foreign-exchange rates as **immutable, time-bounded, cryptographically fingerprinted snapshots** rather than mutable global state or ambient live HTTP calls.

## `FxRate` & `FxRateSnapshot`

- **`FxRate`**: Blittable `(BaseCurrency, QuoteCurrency, Rate)` struct representing `1 major unit of BaseCurrency = Rate major units of QuoteCurrency`. Rejects undefined currencies, non-positive rates, and identity pairs (`EUR/EUR`) whose rate is not `1m`.
- **`FxRateSnapshotBuilder`**: Validates metadata (`SnapshotId`, `Source`, `Version > 0`, `ExpiresAtUtc > AsOfUtc`, optional valid `PivotCurrency`, at least one rate, no duplicate directional pairs), canonically sorts rates by packed `((uint)Base << 16) | Quote` keys, and seals an immutable `FxRateSnapshot`.
- **Canonical SHA-256 Fingerprint**: Computed deterministically over length-prefixed UTF-8 metadata and normalized sorted rates using `Beskar.Memory.Writers.ByteWriter` and `stackalloc` UTF-8 rate formatting, enabling end-to-end integrity verification across clusters and audit trails.
- **Lock-Free O(log N) Lookup**: `TryGetDirectRate` executes binary search over the immutable key array (`6.37 ns`, `0 B`).
- **Half-Open Expiry `[AsOfUtc, ExpiresAtUtc)`**: `IsExpiredAt(utcNow)` returns `true` when `utcNow.UtcTicks >= ExpiresAtUtc.UtcTicks`, failing closed at the exact expiration instant.

## `InMemoryFxRateStore`

- Lock-free reads via `Volatile.Read(ref _current)` (`GetCurrentSnapshot`) and `ConcurrentDictionary` history lookup (`TryGetSnapshot`).
- Serialized publishing under `Lock` enforcing strictly monotonic version progression (`snapshot.Version > current.Version`; regressions fail with `MoneyErrorCode.FxVersionRegression`).
- Validates custom `IFxRateSnapshot` implementations before accepting them.
- Bounded historical retention (`MaxRetainedFxSnapshots`, default `128`) with version-verified eviction so republished identifiers never evict newer versions.

## `FxConverter`

`FxConverter` resolves conversion paths in deterministic order:

1. **Same-currency identity**: Returns `EffectiveRate = 1m` after verifying snapshot expiry.
2. **Direct rate** (`Source -> Target`): Exact `(sourceMinor * rate * scaleAdjustment)`.
3. **Inverse rate** (`Target -> Source`, when `AllowInverse = true`): Preserves exact rational `(1 / reverse.Rate)` instead of pre-truncating repeating decimals (`1m / 3m * 3m` stays exact!).
4. **Single-hop pivot triangulation** (`Source -> Pivot -> Target`, when `AllowTriangulation = true` and `PivotCurrency != None`): Combines both legs as an exact rational fraction `(num1 * num2) / (den1 * den2)`, guarding against decimal overflow and underflow-to-zero.

Minor-unit scale factors (`1`, `100`, `1_000`, `10_000`) are reduced by their exact power-of-10 ratio before multiplication, maximizing headroom before decimal overflow, then rounded deterministically with `MoneyRoundingMode`.

## Shielded Observers (`IMoneyObserver`)

`InMemoryFxRateStore` and `FxConverter` notify registered `IMoneyObserver` instances via `MoneyObserverDispatcher`. Observer faults are isolated so telemetry or logging errors never disrupt financial calculations, and zero-observer configurations bypass event/async state-machine allocations.

```csharp
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Fx;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddBeskarMoney(o => o.MaxRetainedFxSnapshots = 256);

await using var provider = services.BuildServiceProvider();
var store = provider.GetRequiredService<IMutableFxRateStore>();
var converter = provider.GetRequiredService<IFxConverter>();

var now = DateTimeOffset.UtcNow;
var snapshot = FxRateSnapshot.CreateBuilder("ecb-2026-12-31", 1, "ECB", now, now.AddHours(24), CurrencyCode.EUR)
   .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.45m)
   .Build();

await store.PublishAsync(snapshot, actorId: "treasury-feed");

var result = await converter.ConvertAsync(Money.FromMajor(250.00m, CurrencyCode.USD), CurrencyCode.JPY);

if (result.HasValue)
{
   Console.WriteLine($"{result.Success.Source} -> {result.Success.Converted} (Pivot={result.Success.PivotUsed})");
}
```
