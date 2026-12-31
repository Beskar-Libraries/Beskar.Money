# Beskar.Money Documentation

Comprehensive reference documentation for `Beskar.Money` core engines and optional Beskar ecosystem adapters.

## Core Guides

- [Money, BigMoney & ISO 4217 Registry](Core/Money-And-Registry.md) - Blittable fixed-point value types (`Money` 16B / `BigMoney` 24B), O(1) `CurrencyRegistry`, checked arithmetic, rounding modes, UTF-8 span formatting/parsing, and NativeAOT JSON serialization.
- [Penny-Safe Allocation](Core/Allocation.md) - Exact minor-unit conservation across equal, integer/decimal weighted, basis-point (`10_000` bps), and line-item splits (`LargestRemainder` Hamilton, `First`, `Last`, `DeterministicRoundRobin`).
- [FX Rate Snapshots & Conversion](Core/Fx-Snapshots-And-Conversion.md) - Immutable SHA-256-fingerprinted `FxRateSnapshot`, lock-free `InMemoryFxRateStore`, exact rational direct/inverse/pivot-triangulated `FxConverter`, and shielded `IMoneyObserver` telemetry.

## Adapter Guides

- [Validation & Entity Framework Core](Adapters/Validation-And-EntityFrameworkCore.md) - Zero-allocation `Beskar.Validation` helpers (`Beskar.Money.Validation`) and NativeAOT-friendly EF Core `ComplexProperty` column mappings & fail-closed ISO 4217 converters (`Beskar.Money.EntityFrameworkCore`).
- [Audit & MQTT Cluster Sync](Adapters/Audit-And-Mqtt.md) - Tamper-evident `Beskar.Audit` SHA-256 hash-chained logging (`Beskar.Money.Audit`) and retained MQTT v5.0 cluster FX snapshot replication with canonical HMAC-SHA256 signing & fail-closed replay protection (`Beskar.Money.Mqtt`).
