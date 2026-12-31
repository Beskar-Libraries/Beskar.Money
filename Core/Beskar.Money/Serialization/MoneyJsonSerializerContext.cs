using System.Text.Json.Serialization;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Serialization;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Source-generated NativeAOT <see cref="JsonSerializerContext"/> for <c>Beskar.Money</c> core value types, errors, and FX results.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(Money))]
[JsonSerializable(typeof(Money[]))]
[JsonSerializable(typeof(BigMoney))]
[JsonSerializable(typeof(BigMoney[]))]
[JsonSerializable(typeof(CurrencyCode))]
[JsonSerializable(typeof(FxRate))]
[JsonSerializable(typeof(FxRate[]))]
[JsonSerializable(typeof(FxConversionResult))]
[JsonSerializable(typeof(MoneyError))]
public sealed partial class MoneyJsonSerializerContext : JsonSerializerContext
{
}
