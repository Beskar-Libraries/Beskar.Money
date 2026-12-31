<p align="center">
   <img src="https://raw.githubusercontent.com/Beskar-Libraries/Beskar.Money/main/Resources/banner.png" alt="Beskar.Money" width="100%" />
</p>
<p align="center">
   Exact fixed-point <code>Money</code> (16-byte <code>Int64</code>) and <code>BigMoney</code> (32-byte <code>Int128</code>) for <code>.NET 11</code>.<br/>
   Backed by an O(1) ISO 4217 <code>[FastEnum]</code> registry, penny-safe proportional allocation, immutable SHA-256-fingerprinted FX rate snapshots with pivot triangulation, and optional Beskar adapters for Validation, Audit, MQTT v5.0 cluster sync, and EF Core.<br/>
   Zero reflection and NativeAOT-ready from single-node billing engines to multi-region clusters.<br/><br/>
   <a href="#about">About</a>
   ·
   <a href="#nuget-packages-overview">NuGet Packages</a>
   ·
   <a href="#quick-start">Quick Start</a>
   ·
   <a href="#real-world-use-case-examples">Use Cases</a>
   ·
   <a href="#security--nativeaot">Security &amp; NativeAOT</a>
   ·
   <a href="#examples">Examples</a>
   ·
   <a href="#documentation">Documentation</a>
   ·
   <a href="#performance-benchmarks">Performance</a>
</p>
<br/>

---
<br/>

![.NET 11](https://img.shields.io/badge/.NET-11.0-blueviolet)
![Code Poetry](https://img.shields.io/badge/code-is_poetry-orange)
![Issues](https://img.shields.io/github/issues/Beskar-Libraries/Beskar.Money)
![Repo Size](https://img.shields.io/github/repo-size/Beskar-Libraries/Beskar.Money.svg)
[![License: MITNC-1.1](https://img.shields.io/badge/License-MITNC--1.1-red.svg)](https://github.com/Beskar-Libraries/Beskar.Money/blob/main/LICENSE.md)

## About

- Built for **.NET 11**, NativeAOT-ready, and reflection-free on currency lookup, arithmetic, formatting, parsing, allocation, FX conversion, and JSON serialization hot paths.
- **Exact fixed-point value types**: Blittable 16-byte `Money` (`long` minor units) and 32-byte `BigMoney` (`Int128` minor units) with checked arithmetic, explicit `MoneyRoundingMode`, and compile-time + runtime currency safety (mixed-currency operations always fail closed).
- **Span-first hot paths**: `1.01 ns` (`0 B`) ISO 4217 metadata lookup, `1.74 ns` (`0 B`) 3-letter currency parsing, `3.24 ns` (`0 B`) checked addition, `9.09 ns` (`0 B`) exact basis-point math, `11.56 ns` (`0 B`) UTF-8 formatting, `22.47 ns` (`0 B`) 12-way penny-safe allocation, `64.15 ns` (`0 B`) NativeAOT JSON deserialization, and `72.28 ns` (`0 B`) direct / `143.67 ns` (`0 B`) triangulated FX conversion.
- **Penny-safe allocation (`MoneyAllocator`)**: Equal, integer/decimal weighted, basis-point (`10_000` bps), and line-item proportional splits using Hamilton `LargestRemainder`, `First`, `Last`, or `DeterministicRoundRobin` - guaranteeing exact minor-unit conservation with zero lost cents.
- **Immutable FX rate snapshots (`FxRateSnapshot` + `FxConverter`)**: Lock-free O(log N) binary-search quotes, canonical SHA-256 fingerprints, half-open `[AsOfUtc, ExpiresAtUtc)` fail-closed expiry, exact rational direct/inverse/pivot-triangulated math, and monotonic version progression in `InMemoryFxRateStore`.
- **Native Beskar ecosystem adapters**: Optional packages for `Beskar.Validation` (zero-allocation edge validation), `Beskar.Audit` (SHA-256 hash-chained compliance logs), `Beskar.Mqtt` (HMAC-SHA256-signed retained MQTT v5.0 cluster replication), and Entity Framework Core (`ComplexProperty` mappings and fail-closed ISO 4217 converters).

---

## NuGet Packages Overview

| Package / Project | Description | NuGet Link |
| :--- | :--- | :--- |
| **Beskar.Money** | Core engine: `MoneyAllocator` (penny-safe equal, weighted, basis-point, and line splits), immutable `FxRateSnapshot` + `FxRateSnapshotBuilder`, lock-free `InMemoryFxRateStore`, exact rational `FxConverter`, `MoneyObserverDispatcher`, DI extensions, and NativeAOT `MoneyJsonSerializerContext`. | [![NuGet Version](https://img.shields.io/nuget/v/Beskar.Money.svg)](https://www.nuget.org/packages/Beskar.Money/) |
| **Beskar.Money.Contracts** | Lightweight zero-reflection contracts: ISO 4217 `CurrencyCode` `[FastEnum]` (165 currencies), O(1) `CurrencyRegistry`, blittable `Money` & `BigMoney`, `FxRate`, `MoneyRounding`, `MoneyError`, NativeAOT JSON converters, and interfaces. | [![NuGet Version](https://img.shields.io/nuget/v/Beskar.Money.Contracts.svg)](https://www.nuget.org/packages/Beskar.Money.Contracts/) |
| **Beskar.Money.Validation** | Contracts-only zero-allocation `Beskar.Validation` extensions for `CurrencyCode`, `Money`, `BigMoney`, ranges, allowlists, `FxRate`, allocation weights, and basis points. | [![NuGet Version](https://img.shields.io/nuget/v/Beskar.Money.Validation.svg)](https://www.nuget.org/packages/Beskar.Money.Validation/) |
| **Beskar.Money.Audit** | `BeskarAuditMoneyObserver` forwarding FX snapshot publications, conversions, allocations, and cluster security rejections into `Beskar.Audit` SHA-256 hash chains with control/bidi sanitization and a 5-second post-cancellation grace timeout. | [![NuGet Version](https://img.shields.io/nuget/v/Beskar.Money.Audit.svg)](https://www.nuget.org/packages/Beskar.Money.Audit/) |
| **Beskar.Money.Mqtt** | Retained MQTT v5.0 cluster FX snapshot replication (`MqttFxRateClusterSync`) with canonical HMAC-SHA256 signing, generation-stamped fail-closed replay protection, key zeroization, and monotonic version enforcement. | [![NuGet Version](https://img.shields.io/nuget/v/Beskar.Money.Mqtt.svg)](https://www.nuget.org/packages/Beskar.Money.Mqtt/) |
| **Beskar.Money.EntityFrameworkCore** | Contracts-only NativeAOT-friendly EF Core `ComplexProperty` column mappings (`Money`, `BigMoney`, `FxRate`, required and nullable) and fail-closed ISO 4217 string/Int16 and `Int128` converters. | [![NuGet Version](https://img.shields.io/nuget/v/Beskar.Money.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Beskar.Money.EntityFrameworkCore/) |

---

## Quick Start

```powershell
dotnet add package Beskar.Money
```

```csharp
using System.Globalization;
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

var unitPrice = Money.FromMajor(49.99m, CurrencyCode.EUR);
var subtotal = unitPrice * 3; // 149.97 EUR (14997 minor units)

Span<Money> installments = stackalloc Money[3];
var split = MoneyAllocator.AllocateEvenly(Money.FromMajor(100.00m, CurrencyCode.EUR), installments);

if (split.HasValue)
{
   // [33.34 EUR, 33.33 EUR, 33.33 EUR] - sum is guaranteed to equal 100.00 EUR
   Console.WriteLine(installments[0].ToString("G", CultureInfo.InvariantCulture));
}
```

---

## Real-World Use-Case Examples

### 1. SaaS Billing, Proration & API Edge Validation

Distribute an invoice-level coupon or proration adjustment across line items without losing a cent, and enforce currency/range rules at API boundaries with zero-allocation `Beskar.Money.Validation`.

```csharp
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Validation;
using Beskar.Validation.Contracts.Models;

ReadOnlySpan<Money> lines =
[
   Money.FromMajor(29.00m, CurrencyCode.EUR), // Base seat plan
   Money.FromMajor(19.00m, CurrencyCode.EUR), // Storage add-on
   Money.FromMajor(12.00m, CurrencyCode.EUR)  // Dedicated worker add-on
];

var coupon = Money.FromMajor(-10.00m, CurrencyCode.EUR);
Span<Money> lineDiscounts = stackalloc Money[3];
var allocated = MoneyAllocator.AllocateProportionally(coupon, lines, lineDiscounts);

if (allocated.HasValue)
{
   // Line discounts sum to exactly -10.00 EUR
   var netLine0 = lines[0] + lineDiscounts[0];
}

// Validate incoming checkout payload before hitting billing handlers
var ctx = new ValidationContext(options: ValidationOptions.Default);
ctx.ValidateMoney("Subtotal", lines[0], expectedCurrency: CurrencyCode.EUR, requirePositive: true);
ctx.ValidateMoneyRange("Subtotal", lines[0], Money.FromMajor(1.00m, CurrencyCode.EUR), Money.FromMajor(10_000.00m, CurrencyCode.EUR));
ctx.ValidateMoneyAllowedCurrencies("SettlementCurrency", lines[0], [CurrencyCode.EUR, CurrencyCode.USD, CurrencyCode.GBP]);

using var validation = ctx.Complete();
```

### 2. Multi-Party Marketplace Splits & Fair Recurring Payouts

Split customer payments across sellers, affiliates, and platform fees with strict `10_000` basis-point validation (100.00%), or rotate odd cents fairly across billing periods with `DeterministicRoundRobin`.

```csharp
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

var checkoutTotal = Money.FromMajor(99.95m, CurrencyCode.USD);
Span<Money> payouts = stackalloc Money[3];

// 80.00% seller, 7.50% affiliate, 12.50% platform fee (must sum to 10_000 bps)
ReadOnlySpan<int> basisPoints = [8000, 750, 1250];
var payoutResult = MoneyAllocator.AllocateByBasisPoints(
   checkoutTotal,
   basisPoints,
   payouts,
   AllocationRemainderStrategy.LargestRemainder);

// Rotate leftover minor units deterministically across monthly partner settlements
var billingPeriodSeed = 202612L;
Span<Money> partnerShares = stackalloc Money[3];
var partnerSplit = MoneyAllocator.AllocateEvenly(
   Money.FromMajor(100.00m, CurrencyCode.EUR),
   partnerShares,
   AllocationRemainderStrategy.DeterministicRoundRobin,
   roundRobinSeed: billingPeriodSeed);
```

### 3. Double-Entry Ledgers & Overflow-Free Treasury Aggregation

Keep individual journal entries as 16-byte blittable `Money`, fail closed on accidental mixed-currency math, and roll up high-volume ledgers into 128-bit `BigMoney` without `Int64` overflow.

```csharp
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

ReadOnlySpan<Money> postings =
[
   Money.FromMajor(500_000.00m, CurrencyCode.USD),
   Money.FromMajor(750_000.25m, CurrencyCode.USD),
   Money.FromMajor(-125_000.10m, CurrencyCode.USD)
];

// Accumulates in Int128; fails with MoneyErrorCode.CurrencyMismatch if any posting currency differs
var balanceResult = Money.TrySumExact(postings);

if (balanceResult.HasValue)
{
   BigMoney runningBalance = balanceResult.Success;

   // Safe checked narrowing back to 64-bit Money when within Int64 range
   var narrowed = runningBalance.TryToMoney();
}

// Mixed-currency arithmetic fails closed instead of silently adding raw decimals
var mixed = Money.FromMajor(10m, CurrencyCode.EUR).TryAdd(Money.FromMajor(10m, CurrencyCode.USD));
// mixed.Failed == true, mixed.Error.Code == MoneyErrorCode.CurrencyMismatch
```

### 4. Cluster-Consistent Multi-Currency FX, MQTT Sync & Audit Trails

Publish one immutable, SHA-256-fingerprinted `FxRateSnapshot` and replicate it across API/Worker nodes over canonically HMAC-SHA256-signed retained MQTT v5.0 topics while recording rate publications and conversions in `Beskar.Audit`.

```csharp
using Beskar.Audit.DependencyInjection;
using Beskar.Money.Audit;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Fx;
using Beskar.Money.Mqtt.DependencyInjection;
using Beskar.Money.Mqtt.Sync;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddBeskarAudit().AddSink(auditSink);
services.AddBeskarMoney()
   .UseBeskarAudit(recordConversions: true)
   .UseMqttFxSync(o =>
   {
      o.NodeId = "citadel-api-1";
      o.Namespace = "prod";
      o.HmacKey = sharedHmacKey; // 32-byte key cloned safely per ServiceProvider build
   });

// Build immutable snapshot with EUR as triangulation pivot and strict expiry window
var now = DateTimeOffset.UtcNow;
var snapshot = FxRateSnapshot.CreateBuilder("ecb-2026-12-31", version: 1, "ECB", now, now.AddHours(24), CurrencyCode.EUR)
   .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.45m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.KWD, 0.335m)
   .Build();

// Publish locally + broadcast retained signed update to cluster
await sync.PublishSnapshotAsync(snapshot, actorId: "treasury-bot");

// Convert across non-direct pairs (USD -> EUR -> JPY) with 0-decimal JPY scaling and snapshot provenance
var converted = await converter.ConvertAsync(Money.FromMajor(250.00m, CurrencyCode.USD), CurrencyCode.JPY);

if (converted.HasValue)
{
   // converted.Success.Converted == 37431 JPY
   // converted.Success.WasTriangulated == true, PivotUsed == CurrencyCode.EUR
   // converted.Success.SnapshotId == "ecb-2026-12-31", SnapshotVersion == 1
}
```

### 5. E-Commerce Refunds, Basis-Points Fees & Non-2-Decimal Currencies

Handle 0-decimal (`JPY`), 2-decimal (`EUR`), 3-decimal (`KWD`), and 4-decimal (`CLF`) currencies with exact minor-unit scaling, integer basis-points fees, and penny-safe partial refunds.

```csharp
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

// Reject silent precision loss when accepting major-unit decimals
var rejected = Money.TryFromMajorExact(10.005m, CurrencyCode.EUR); // PrecisionLoss
var accepted = Money.TryFromMajorExact(10.005m, CurrencyCode.KWD); // 10005 fils (3 digits)

// Exact 2.50% payment processing fee using 128-bit integer ratio math
var order = Money.FromMajor(149.97m, CurrencyCode.EUR);
var fee = order.TryMultiplyBasisPoints(250, MoneyRoundingMode.AwayFromZero);

// Allocate a partial refund proportionally across original order lines
var partialRefund = Money.FromMajor(-35.00m, CurrencyCode.EUR);
ReadOnlySpan<Money> itemTotals = [Money.FromMajor(89.97m, CurrencyCode.EUR), Money.FromMajor(60.00m, CurrencyCode.EUR)];
Span<Money> itemRefunds = stackalloc Money[2];
MoneyAllocator.AllocateProportionally(partialRefund, itemTotals, itemRefunds);
```

### 6. NativeAOT JSON, UTF-8 Wire Formatting & EF Core Persistence

Serialize exact `Int64` minor units over JSON (avoiding JavaScript float precision bugs), format directly to UTF-8 spans without intermediate string allocations, and persist `Money`/`BigMoney` cleanly with `Beskar.Money.EntityFrameworkCore`.

```csharp
using System.Globalization;
using System.Text.Json;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.EntityFrameworkCore.Extensions;
using Beskar.Money.Serialization;
using Microsoft.EntityFrameworkCore;

// NativeAOT JSON: {"minorUnits":14997,"currency":"EUR"}
var total = Money.FromMajor(149.97m, CurrencyCode.EUR);
var json = JsonSerializer.Serialize(total, MoneyJsonSerializerContext.Default.Money);
var parsed = JsonSerializer.Deserialize(json, MoneyJsonSerializerContext.Default.Money);

// Zero-allocation UTF-8 wire formatting ("149.97 EUR")
Span<byte> utf8 = stackalloc byte[32];
total.TryFormat(utf8, out var bytesWritten, "G", CultureInfo.InvariantCulture);

// EF Core IEntityTypeConfiguration mapping (required & nullable complex properties)
// entity.ComplexProperty(x => x.Subtotal).HasMoneyColumns("SubtotalMinor", "SubtotalCurrency");
// entity.ComplexProperty(x => x.Discount).HasMoneyColumns("DiscountMinor", "DiscountCurrency");
// entity.ComplexProperty(x => x.LedgerBalance).HasBigMoneyColumns("LedgerMinor", "LedgerCurrency");
// entity.ComplexProperty(x => x.AppliedFxRate).HasFxRateColumns("FxBase", "FxQuote", "FxRate");
// entity.Property(x => x.ReportingCurrency).HasIso4217StringConversion();
```

---

## Security & NativeAOT

- **Fail-closed financial invariants**: Mixed currencies, undefined ISO 4217 codes, uninitialized `default(Money)` values, expired FX snapshots, version regressions, duplicate JSON keys, and corrupted EF Core currency rows all fail closed instead of silently rounding, defaulting, or truncating.
- **Hardened cluster sync**: `Beskar.Money.Mqtt` requires `>= 16`-byte HMAC keys by default, binds topic, `Retain`, TTL, timestamp, nonce, node, actor, and payload into a canonical HMAC-SHA256 transcript verified in constant time, enforces a generation-stamped fail-closed replay cache watermark under saturation, clones key material per `ServiceProvider` build, and zeroes keys deterministically in `finally`.
- **Full trim & NativeAOT compatibility**: Every shippable package sets `<IsAotCompatible>true</IsAotCompatible>` and `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>`, uses source-generated `System.Text.Json` contexts (`MoneyJsonSerializerContext`, `MqttFxJsonContext`) and `[FastEnum]` code generation with zero reflection in hot paths.

---

## Examples

Run either standalone showcase directly from the repository root:

```powershell
# Core Money, BigMoney, ISO 4217, Penny-Safe Splits, FX Triangulation & Validation
dotnet run --project Examples/Beskar.Money.Example.Core -c Release

# MQTT v5.0 HMAC Cluster Sync, Beskar.Audit SHA-256 Hash Chain & SQLite EF Core Persistence
dotnet run --project Examples/Beskar.Money.Example.ClusterAndAudit -c Release
```

---

## Documentation

| Guide | Topics Covered |
| :--- | :--- |
| [Documentation Index](Documentation/README.md) | Overview and navigation for all core and adapter guides |
| [Money, BigMoney & Registry](Documentation/Core/Money-And-Registry.md) | Value types, ISO 4217 registry, checked math, formatting/parsing, NativeAOT JSON |
| [Penny-Safe Allocation](Documentation/Core/Allocation.md) | Equal, weighted, basis-point, and line splits; Hamilton & Round-Robin strategies |
| [FX Snapshots & Conversion](Documentation/Core/Fx-Snapshots-And-Conversion.md) | Immutable snapshots, SHA-256 fingerprints, rational triangulation, observers |
| [Validation & EF Core](Documentation/Adapters/Validation-And-EntityFrameworkCore.md) | `Beskar.Validation` helpers and EF Core `ComplexProperty` / fail-closed converters |
| [Audit & MQTT Sync](Documentation/Adapters/Audit-And-Mqtt.md) | `Beskar.Audit` SHA-256 trails and MQTT v5.0 HMAC-signed cluster replication |

---

## Performance Benchmarks

Measured with BenchmarkDotNet `v0.16.0-preview.2` on Windows 11, AMD Ryzen 9 9950X3D2 4.29GHz, `.NET 11.0.0` (X64 RyuJIT x86-64-v4), `ShortRun` (`[MemoryDiagnoser]`):

```powershell
dotnet run --project Benchmarks/Beskar.Money.Benchmarks -c Release -- --job short --filter "*"
```

### Core Hot Paths (`MoneyHotPathBenchmarks`)

| Method | Mean | StdDev | Allocated |
| :--- | ---: | ---: | ---: |
| `CurrencyRegistryLookup` | 1.011 ns | 0.0669 ns | 0 B |
| `CurrencyCodeParseSpan` | 1.739 ns | 0.0305 ns | 0 B |
| `MoneyAddChecked` | 3.237 ns | 0.5869 ns | 0 B |
| `MoneyMultiplyBasisPoints` | 9.088 ns | 0.6600 ns | 0 B |
| `MoneyTryFormatUtf8` | 11.558 ns | 0.4522 ns | 0 B |
| `MoneyTryFormatChars` | 12.315 ns | 0.7583 ns | 0 B |
| `MoneyTrySumExact16` | 25.628 ns | 0.1599 ns | 0 B |
| `MoneyTryParseUtf8` | 34.643 ns | 2.6844 ns | 0 B |
| `MoneyJsonSerializeAot` | 42.206 ns | 1.3882 ns | 136 B |
| `MoneyJsonDeserializeAot` | 64.154 ns | 1.4940 ns | 0 B |

### Allocation & FX Engine (`AllocationAndFxBenchmarks`)

| Method | Mean | StdDev | Allocated |
| :--- | ---: | ---: | ---: |
| `FxSnapshotDirectLookup` | 6.372 ns | 0.0959 ns | 0 B |
| `AllocateEvenly12Stack` | 22.468 ns | 1.1839 ns | 0 B |
| `AllocateBasisPoints3Stack` | 53.287 ns | 1.1783 ns | 0 B |
| `FxConvertDirectCore` | 72.283 ns | 1.5768 ns | 0 B |
| `FxConvertInverseCore` | 110.721 ns | 1.3676 ns | 0 B |
| `FxConvertTriangulatedCore` | 143.667 ns | 2.2932 ns | 0 B |
| `AllocateWeights64Hamilton` | 890.887 ns | 4.5315 ns | 0 B |
| `FxSnapshotBuild16Rates` | 1,105.599 ns | 17.2065 ns | 1,640 B |

---

## License

Beskar.Money is free, source-available software licensed under the [MIT + No Capture License (MITNC-1.1)](https://github.com/Beskar-Libraries/Beskar.Money/blob/main/LICENSE.md).

Disclaimer: Beskar.Money is an independent, free, source-available software project and is not affiliated with, endorsed by, or sponsored by The Walt Disney Company or Lucasfilm Ltd.
