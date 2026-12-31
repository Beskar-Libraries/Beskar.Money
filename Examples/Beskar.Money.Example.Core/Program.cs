using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Beskar.Money.Allocation;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Fx;
using Beskar.Money.Serialization;
using Beskar.Money.Validation;
using Beskar.Validation.Contracts.Models;
using Microsoft.Extensions.DependencyInjection;

Console.WriteLine("=== Beskar.Money Core & Validation Showcase ===");
Console.WriteLine();

Console.WriteLine("1. Blittable Fixed-Point Money, BigMoney & ISO 4217 Registry");
var isBlittable = !RuntimeHelpers.IsReferenceOrContainsReferences<Money>();
var sizeBytes = Unsafe.SizeOf<Money>();
var eurMeta = CurrencyRegistry.GetMetadata(CurrencyCode.EUR);
var jpyMeta = CurrencyRegistry.GetMetadata(CurrencyCode.JPY);
var kwdMeta = CurrencyRegistry.GetMetadata(CurrencyCode.KWD);
var clfMeta = CurrencyRegistry.GetMetadata(CurrencyCode.CLF);

var unitPrice = Money.FromMajor(49.99m, CurrencyCode.EUR);
var subtotal = unitPrice * 3;
var feeResult = subtotal.TryMultiplyBasisPoints(250);

if (feeResult.Failed)
{
   throw new InvalidOperationException(feeResult.Error.Message);
}

var grossTotal = subtotal + feeResult.Success;
var parsed = Money.Parse("149.97 EUR", CultureInfo.InvariantCulture);
var json = JsonSerializer.Serialize(subtotal, MoneyJsonSerializerContext.Default.Money);
var roundtripped = JsonSerializer.Deserialize(json, MoneyJsonSerializerContext.Default.Money);
var bigTreasury = BigMoney.FromMinor(Int128.Parse("9876543210987654321098765", CultureInfo.InvariantCulture), CurrencyCode.USD);

Console.WriteLine($"   Blittable={isBlittable}, Size={sizeBytes.ToString(CultureInfo.InvariantCulture)}B, Registered ISO 4217 Currencies={CurrencyRegistry.All.Length.ToString(CultureInfo.InvariantCulture)}");
Console.WriteLine($"   Minor digits -> JPY:{jpyMeta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)}, EUR:{eurMeta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)}, KWD:{kwdMeta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)}, CLF:{clfMeta.MinorUnitDigits.ToString(CultureInfo.InvariantCulture)}");
Console.WriteLine($"   3 x {unitPrice.ToString("C", CultureInfo.InvariantCulture)} = {subtotal} + 2.50% fee ({feeResult.Success}) = {grossTotal} (Parse match: {parsed == subtotal})");
Console.WriteLine($"   NativeAOT JSON: {json} -> {roundtripped.ToString("I", CultureInfo.InvariantCulture)}");
Console.WriteLine($"   BigMoney (Int128): {bigTreasury.ToString("G", CultureInfo.InvariantCulture)}");
Console.WriteLine();

Console.WriteLine("2. Penny-Safe Splits (Marketplace Payouts, Discounts & Subscriptions)");
Span<Money> payoutSplits = stackalloc Money[3];
int[] marketplaceBps = [8450, 1250, 300];
var payoutResult = MoneyAllocator.AllocateByBasisPoints(
   Money.FromMajor(49.99m, CurrencyCode.EUR),
   marketplaceBps,
   payoutSplits,
   AllocationRemainderStrategy.LargestRemainder);

if (payoutResult.Failed)
{
   throw new InvalidOperationException(payoutResult.Error.Message);
}

var payoutSum = Money.TrySumExact(payoutSplits);

if (payoutSum.Failed)
{
   throw new InvalidOperationException(payoutSum.Error.Message);
}

Console.WriteLine($"   49.99 EUR (84.50% / 12.50% / 3.00% bps) -> Seller={payoutSplits[0]}, Platform={payoutSplits[1]}, PSP={payoutSplits[2]} | Sum={payoutSum.Success}");

ReadOnlySpan<Money> invoiceLines =
[
   Money.FromMajor(120.00m, CurrencyCode.USD),
   Money.FromMajor(80.00m, CurrencyCode.USD),
   Money.FromMajor(50.00m, CurrencyCode.USD)
];
Span<Money> discountShares = stackalloc Money[3];
var discountResult = MoneyAllocator.AllocateProportionally(
   Money.FromMajor(-25.00m, CurrencyCode.USD),
   invoiceLines,
   discountShares,
   AllocationRemainderStrategy.LargestRemainder);

if (discountResult.Failed)
{
   throw new InvalidOperationException(discountResult.Error.Message);
}

Console.WriteLine($"   -25.00 USD discount across [120, 80, 50] -> [{discountShares[0]}, {discountShares[1]}, {discountShares[2]}]");

Span<Money> monthlyInstallments = stackalloc Money[12];
var installmentResult = MoneyAllocator.AllocateEvenly(
   Money.FromMajor(100.00m, CurrencyCode.EUR),
   monthlyInstallments,
   AllocationRemainderStrategy.DeterministicRoundRobin,
   roundRobinSeed: 42);

if (installmentResult.Failed)
{
   throw new InvalidOperationException(installmentResult.Error.Message);
}

var installmentSum = Money.TrySumExact(monthlyInstallments);

if (installmentSum.Failed)
{
   throw new InvalidOperationException(installmentSum.Error.Message);
}

Console.WriteLine($"   100.00 EUR / 12 months (seed=42) -> M1={monthlyInstallments[0]}, M7={monthlyInstallments[6]}, M12={monthlyInstallments[11]} | Exact Sum={installmentSum.Success}");
Console.WriteLine();

Console.WriteLine("3. Immutable FX Rate Snapshots & Direct / Inverse / Pivot-Triangulated Conversion");
var services = new ServiceCollection();
services.AddBeskarMoney();

await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
var fxStore = provider.GetRequiredService<IMutableFxRateStore>();
var fxConverter = provider.GetRequiredService<IFxConverter>();

var now = DateTimeOffset.UtcNow;
var snapshot = FxRateSnapshot.CreateBuilder("ecb-2026-12-31", version: 1, "ECB", now, now.AddHours(24), CurrencyCode.EUR)
   .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.GBP, 0.8420m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.45m)
   .Build();

var publishResult = await fxStore.PublishAsync(snapshot, actorId: "treasury-feed");

if (publishResult.Failed)
{
   throw new InvalidOperationException(publishResult.Error.Message);
}

var direct = await fxConverter.ConvertAsync(Money.FromMajor(100.00m, CurrencyCode.EUR), CurrencyCode.USD);
var inverse = await fxConverter.ConvertAsync(Money.FromMajor(108.50m, CurrencyCode.USD), CurrencyCode.EUR);
var triangulated = await fxConverter.ConvertAsync(Money.FromMajor(250.00m, CurrencyCode.GBP), CurrencyCode.JPY);

if (direct.Failed || inverse.Failed || triangulated.Failed)
{
   throw new InvalidOperationException("FX conversion failed unexpectedly.");
}

Console.WriteLine($"   Snapshot '{snapshot.SnapshotId}' SHA-256: {snapshot.FingerprintSha256Hex[..16]}...");
Console.WriteLine($"   Direct:       {direct.Success.Source} -> {direct.Success.Converted} @ {direct.Success.EffectiveRate.ToString(CultureInfo.InvariantCulture)}");
Console.WriteLine($"   Inverse:      {inverse.Success.Source} -> {inverse.Success.Converted} (Inverted={inverse.Success.WasInverted})");
Console.WriteLine($"   Triangulated: {triangulated.Success.Source} -> {triangulated.Success.Converted} (Pivot={triangulated.Success.PivotUsed.ToFastString()})");
Console.WriteLine();

Console.WriteLine("4. Beskar.Money.Validation Adapter");
var validationContext = new ValidationContext(options: ValidationOptions.Default);
validationContext.ValidateMoney("Subtotal", subtotal, expectedCurrency: CurrencyCode.EUR, requirePositive: true);
validationContext.ValidateMoneyRange("Subtotal", subtotal, Money.FromMajor(10m, CurrencyCode.EUR), Money.FromMajor(500m, CurrencyCode.EUR));
validationContext.ValidateBasisPoints("MarketplaceSplit", marketplaceBps);
validationContext.ValidateMoneyAllowedCurrencies("Settlement", Money.FromMajor(5000m, CurrencyCode.JPY), [CurrencyCode.EUR, CurrencyCode.USD]);

using (var validationResult = validationContext.Complete())
{
   Console.WriteLine($"   Validation errors found: {validationResult.Errors.Length.ToString(CultureInfo.InvariantCulture)}");

   for (var i = 0; i < validationResult.Errors.Length; i++)
   {
      var err = validationResult.Errors[i];
      Console.WriteLine($"   - [{err.Code}] {err.PropertyPath}: {err.Message}");
   }
}

Console.WriteLine();
Console.WriteLine("Core & Validation example completed cleanly.");
