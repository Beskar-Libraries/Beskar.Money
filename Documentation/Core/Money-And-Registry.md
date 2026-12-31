# Money, BigMoney & ISO 4217 Registry

## Blittable Fixed-Point Value Types

`Beskar.Money.Contracts` ships two blittable, allocation-free monetary structs with `[StructLayout(LayoutKind.Sequential)]`:

| Type | Minor Units | Struct Size | Primary Use Case |
| :--- | :--- | ---: | :--- |
| `Money` | `long` (Int64) | 16 bytes | Prices, invoices, checkout totals, FX results, allocations, SQL columns |
| `BigMoney` | `Int128` (Int128) | 24 bytes | Overflow-free ledger aggregation (`Money.TrySumExact`), treasury rollups, extreme scales |

Both types pair exact integer minor units with an ISO 4217 `CurrencyCode` (`[FastEnum]`, backed by `ushort` official ISO 4217 numeric codes such as `EUR = 978`, `USD = 840`, `JPY = 392`).

### Constructing Values Safely

```csharp
using System.Globalization;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

// Direct minor units (zero rounding ambiguity)
var exact = Money.FromMinor(1999, CurrencyCode.EUR); // 19.99 EUR

// Major-unit decimal with explicit rounding mode
var rounded = Money.FromMajor(19.995m, CurrencyCode.EUR, MoneyRoundingMode.AwayFromZero); // 20.00 EUR

// Exact major-unit conversion failing closed on sub-minor digits
var eurCheck = Money.TryFromMajorExact(10.005m, CurrencyCode.EUR); // PrecisionLoss (EUR has 2 digits)
var kwdCheck = Money.TryFromMajorExact(10.005m, CurrencyCode.KWD); // 10.005 KWD (KWD has 3 digits)
```

### Checked Arithmetic & Mixed-Currency Protection

Every operator (`+`, `-`, `*`, `<`, `<=`, `>`, `>=`) and non-throwing `Try*` method enforces two invariants:

1. **Same-currency enforcement**: Combining two distinct currencies throws `CurrencyMismatchException` (operators) or returns `MoneyErrorCode.CurrencyMismatch` (`Try*` methods).
2. **Checked integer bounds**: Overflow never wraps around silently. Negating `long.MinValue` or `Int128.MinValue` fails closed with `OverflowException` or `MoneyErrorCode.Overflow`.

Use `Money.TrySumExact(ReadOnlySpan<Money>)` to accumulate large batches into `BigMoney` (`Int128`) without `Int64` overflow, then narrow back safely via `big.TryToMoney()`.

### Exact Basis-Points Ratios

`TryMultiplyBasisPoints(int basisPoints, MoneyRoundingMode rounding = MoneyRoundingMode.ToEven)` computes `(Int128)MinorUnits * basisPoints / 10_000` with exact rational rounding (`MoneyRounding.RoundRational`) and zero floating-point drift.

## O(1) ISO 4217 Currency Registry

`CurrencyRegistry` indexes all 165 registered ISO 4217 currencies (0, 2, 3, and 4 minor-unit digits plus precious-metal/testing pseudo-currencies) in a flat 1,000-slot numeric lookup table and a `FrozenDictionary<int, CurrencyCode>` packed 3-letter ASCII index:

- `CurrencyRegistry.IsDefined(CurrencyCode)` - O(1) validation rejecting `CurrencyCode.None` and undefined values.
- `CurrencyRegistry.TryGetMetadata(CurrencyCode, out CurrencyMetadata)` - O(1) metadata (`MinorUnitDigits`, `MinorUnitFactor`, `Symbol`, `EnglishName`, `NumericCode`, `IsPseudoCurrency`).
- `CurrencyRegistry.TryFromNumericCode(ushort, out CurrencyCode)` - O(1) numeric ISO 4217 lookup (`978 -> EUR`).
- `CurrencyRegistry.TryParseCode(ReadOnlySpan<char> | ReadOnlySpan<byte>, out CurrencyCode)` - case-insensitive, zero-allocation 3-letter ASCII lookup.

## Span & UTF-8 Formatting and Parsing

Both `Money` and `BigMoney` implement `ISpanFormattable`, `IUtf8SpanFormattable`, `ISpanParsable<T>`, and `IUtf8SpanParsable<T>`.

| Specifier | Example (`-1234` EUR) | Description |
| :--- | :--- | :--- |
| `G` (default) | `-12.34 EUR` | Major decimal followed by ISO 4217 code |
| `I` | `EUR -12.34` | ISO 4217 code followed by major decimal |
| `C` | `-€12.34` | Display currency symbol with major decimal |
| `N` | `-12.34` | Major decimal amount only |
| `M` | `-1234 EUR` | Raw integer minor units with ISO 4217 code |

Uninitialized `default(Money)` / `default(BigMoney)` values fail closed with `InvalidCurrencyException` in `TryFormat` and `ToString` (preventing `DefaultInterpolatedStringHandler` buffer-growth loops), while `[DebuggerDisplay]` renders uninitialized values safely in IDE debuggers.

Parsing (`TryParse`, `TryParseResult`) accepts both `"123.45 EUR"` and `"EUR 123.45"` forms with strict minor-unit digit validation (`"10.005 EUR"` returns `MoneyErrorCode.PrecisionLoss`).

## NativeAOT JSON Serialization

`MoneyJsonConverter`, `BigMoneyJsonConverter`, and `CurrencyCodeJsonConverter` are reflection-free and registered in `MoneyJsonSerializerContext`:

- `Money`: `{"minorUnits":14997,"currency":"EUR"}` (also accepts `"149.97 EUR"` strings or numeric ISO 4217 currency codes on read).
- `BigMoney`: `{"minorUnits":"9876543210987654321098765","currency":"USD"}` (string-encoded `Int128` minor units prevent precision loss in IEEE 754 JSON parsers).
- **Security hardening**: Duplicate `minorUnits` or `currency` keys in a single JSON object are rejected with `JsonException` to prevent parameter-pollution attacks. Unescaped single-segment strings use zero-allocation `Utf8JsonReader.ValueSpan` fast paths with safe fallback for JSON-escaped or multi-segment sequences.

## Note for Code Inside `namespace Beskar.*`

External applications (`namespace MyApp.*`) import `Beskar.Money.Contracts.Models` and use `Money` directly with zero conflict. Code located inside a `namespace Beskar.*` hierarchy (such as sibling `Beskar.*` libraries) resolves `Money` to `namespace Beskar.Money` first; place `using Money = Beskar.Money.Contracts.Models.Money;` after the file-scoped `namespace` declaration (or in a `global using`).
