# Beskar.Money

Exact fixed-point `Money` (64-bit) and `BigMoney` (128-bit) for `.NET 11`, backed by an O(1) ISO 4217 `[FastEnum]` registry, penny-safe proportional allocation, and immutable FX rate snapshots with pivot triangulation. Zero reflection and NativeAOT-ready.

![.NET 11](https://img.shields.io/badge/.NET-11.0-blueviolet)
![Code Poetry](https://img.shields.io/badge/code-is_poetry-orange)
[![License: MITNC-1.1](https://img.shields.io/badge/License-MITNC--1.1-red.svg)](https://github.com/Beskar-Libraries/Beskar.Money/blob/main/LICENSE.md)

## Packages

| Package | Description |
| :--- | :--- |
| `Beskar.Money.Contracts` | Zero-dependency contracts: ISO 4217 `CurrencyCode` `[FastEnum]`, blittable 16-byte `Money`, 128-bit `BigMoney`, `FxRate`, NativeAOT JSON converters, and interfaces. |
| `Beskar.Money` | Core engine: `MoneyAllocator`, immutable `FxRateSnapshot`, `InMemoryFxRateStore`, `FxConverter`, and DI extensions. |
| `Beskar.Money.Validation` | Zero-allocation `Beskar.Validation` adapter for `Money`, `BigMoney`, `CurrencyCode`, `FxRate`, and allocation weights. |
| `Beskar.Money.Audit` | Tamper-evident `Beskar.Audit` SHA-256 hash-chained observer for FX snapshot publications, conversions, and security rejections. |
| `Beskar.Money.Mqtt` | Retained MQTT v5.0 cluster FX snapshot replication with canonical HMAC-SHA256 signing, replay protection, and monotonic version checks. |
| `Beskar.Money.EntityFrameworkCore` | NativeAOT-friendly EF Core value converters and `ComplexProperty` column mappings for `Money`, `BigMoney`, `FxRate`, and `CurrencyCode`. |

## License

Free, source-available software licensed under the [MIT + No Capture License (MITNC-1.1)](LICENSE.md).

Disclaimer: Beskar is an independent source-available software project licensed under the [MIT + No Capture License (MITNC-1.1)](LICENSE.md) and is not affiliated with, endorsed by, or sponsored by The Walt Disney Company or Lucasfilm Ltd.
