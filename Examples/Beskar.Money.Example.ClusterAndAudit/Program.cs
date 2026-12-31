using System.Globalization;
using System.Security.Cryptography;
using Beskar.Audit.DependencyInjection;
using Beskar.Money.Audit;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Example.ClusterAndAudit;
using Beskar.Money.Fx;
using Beskar.Money.Mqtt.DependencyInjection;
using Beskar.Money.Mqtt.Sync;
using Beskar.Mqtt.Client;
using Beskar.Mqtt.Common.Builders.Connecting;
using Beskar.Mqtt.Common.Interfaces;
using Beskar.Mqtt.Protocol.Enums;
using Beskar.Mqtt.Server;
using Beskar.Networking.Transports.Memory;
using Beskar.Networking.Transports.Memory.Extensions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

Console.WriteLine("=== Beskar.Money Cluster Sync, Audit & EF Core Showcase ===");
Console.WriteLine();

Console.WriteLine("1. Immutable FX Replication via MQTT v5.0 + Beskar.Audit Hash Chain");
var auditSink = new InMemoryAuditCaptureSink();
var sharedHmacKey = RandomNumberGenerator.GetBytes(32);
var brokerEndpoint = new MemoryEndPoint($"beskar-money-cluster-{Guid.NewGuid():N}");

await using var mqttServer = MqttServerFactory.CreateBuilder()
   .UseMemory(brokerEndpoint)
   .WithDefaultClientIdGenerator()
   .Build();

var serverStart = await mqttServer.StartAsync();

if (serverStart.Failed)
{
   throw new InvalidOperationException($"Failed to start memory MQTT broker: {serverStart.Error.Detail}");
}

await using var publisherClient = MqttClientFactory.Create(new MemoryNetworkClient(new MemoryTransportOptions()));
await using var replicaClient = MqttClientFactory.Create(new MemoryNetworkClient(new MemoryTransportOptions()));

var pubConnect = await publisherClient.ConnectAsync(
   new ConnectOptionsBuilder(brokerEndpoint)
      .WithClientId("citadel-eu-1")
      .WithProtocolVersion(MqttProtocolVersion.V50)
      .WithCleanSession(true)
      .Build());

var repConnect = await replicaClient.ConnectAsync(
   new ConnectOptionsBuilder(brokerEndpoint)
      .WithClientId("citadel-us-2")
      .WithProtocolVersion(MqttProtocolVersion.V50)
      .WithCleanSession(true)
      .Build());

if (pubConnect.Failed || repConnect.Failed)
{
   throw new InvalidOperationException("Failed to connect MQTT example clients.");
}

var publisherServices = new ServiceCollection();
publisherServices.AddSingleton<IMqttClient>(publisherClient);
publisherServices.AddBeskarAudit().AddSink(auditSink);
publisherServices.AddBeskarMoney()
   .UseBeskarAudit(recordConversions: true)
   .UseMqttFxSync(o =>
   {
      o.NodeId = "citadel-eu-1";
      o.Namespace = "prod";
      o.HmacKey = sharedHmacKey;
   });

var replicaServices = new ServiceCollection();
replicaServices.AddSingleton<IMqttClient>(replicaClient);
replicaServices.AddBeskarMoney()
   .UseMqttFxSync(o =>
   {
      o.NodeId = "citadel-us-2";
      o.Namespace = "prod";
      o.HmacKey = sharedHmacKey;
   });

await using var publisherProvider = publisherServices.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
await using var replicaProvider = replicaServices.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

var publisherSync = publisherProvider.GetRequiredService<MqttFxRateClusterSync>();
var replicaSync = replicaProvider.GetRequiredService<MqttFxRateClusterSync>();
var publisherConverter = publisherProvider.GetRequiredService<IFxConverter>();
var replicaConverter = replicaProvider.GetRequiredService<IFxConverter>();

var replicatedTcs = new TaskCompletionSource<IFxRateSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
replicaSync.SnapshotApplied += snap => replicatedTcs.TrySetResult(snap);

await replicaSync.StartAsync();

var now = DateTimeOffset.UtcNow;
var snapshot = FxRateSnapshot.CreateBuilder("ecb-2026-12-31", version: 1, "ECB", now, now.AddHours(24), CurrencyCode.EUR)
   .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.GBP, 0.8420m)
   .AddRate(CurrencyCode.EUR, CurrencyCode.JPY, 162.45m)
   .Build();

var publishResult = await publisherSync.PublishSnapshotAsync(snapshot, actorId: "treasury-bot");

if (publishResult.Failed)
{
   throw new InvalidOperationException(publishResult.Error.Message);
}

var appliedSnapshot = await replicatedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
var usdToJpy = await replicaConverter.ConvertAsync(Money.FromMajor(250.00m, CurrencyCode.USD), CurrencyCode.JPY);
var eurToGbp = await publisherConverter.ConvertAsync(Money.FromMajor(149.97m, CurrencyCode.EUR), CurrencyCode.GBP);

if (usdToJpy.Failed || eurToGbp.Failed)
{
   throw new InvalidOperationException("Cluster FX conversion failed unexpectedly.");
}

Console.WriteLine($"   Published '{snapshot.SnapshotId}' (v{snapshot.Version.ToString(CultureInfo.InvariantCulture)}) on topic '{publisherSync.SnapshotTopic}'");
Console.WriteLine($"   Replica received '{appliedSnapshot.SnapshotId}' (TotalApplied={replicaSync.TotalApplied.ToString(CultureInfo.InvariantCulture)}): {usdToJpy.Success.Source} -> {usdToJpy.Success.Converted} (Pivot={usdToJpy.Success.PivotUsed.ToFastString()})");
Console.WriteLine($"   Publisher converted: {eurToGbp.Success.Source} -> {eurToGbp.Success.Converted} @ {eurToGbp.Success.EffectiveRate.ToString(CultureInfo.InvariantCulture)}");
Console.WriteLine($"   Beskar.Audit hash-chained records captured: {auditSink.Captured.Length.ToString(CultureInfo.InvariantCulture)}");

for (var i = 0; i < auditSink.Captured.Length; i++)
{
   var rec = auditSink.Captured[i];
   Console.WriteLine($"   - [{rec.Severity}] {rec.EventCode}: {rec.Message}");
}

Console.WriteLine();
Console.WriteLine("2. Beskar.Money.EntityFrameworkCore SQLite Persistence");

await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
await sqliteConnection.OpenAsync();

var dbOptions = new DbContextOptionsBuilder<ExampleBillingDbContext>()
   .UseSqlite(sqliteConnection)
   .Options;

await using var db = new ExampleBillingDbContext(dbOptions);
await db.Database.EnsureCreatedAsync();

var treasuryBalance = BigMoney.FromMinor(Int128.Parse("9876543210987654321098765", CultureInfo.InvariantCulture), CurrencyCode.EUR);
var eurUsdRate = new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m);

db.Invoices.AddRange(
   new InvoiceEntity
   {
      InvoiceNumber = "INV-2026-0001",
      Subtotal = Money.FromMajor(149.97m, CurrencyCode.EUR),
      Discount = Money.FromMajor(-10.00m, CurrencyCode.EUR),
      Total = Money.FromMajor(139.97m, CurrencyCode.EUR),
      LedgerRunningTotal = treasuryBalance,
      AppliedFxRate = eurUsdRate,
      ReportingCurrency = CurrencyCode.EUR,
      SettlementCurrency = CurrencyCode.USD
   },
   new InvoiceEntity
   {
      InvoiceNumber = "INV-2026-0002",
      Subtotal = Money.FromMajor(500.00m, CurrencyCode.EUR),
      Discount = null,
      Total = Money.FromMajor(500.00m, CurrencyCode.EUR),
      LedgerRunningTotal = treasuryBalance + Money.FromMajor(500.00m, CurrencyCode.EUR),
      AppliedFxRate = eurUsdRate,
      ReportingCurrency = CurrencyCode.EUR,
      SettlementCurrency = null
   });

await db.SaveChangesAsync();

var loaded = await db.Invoices.AsNoTracking().OrderBy(x => x.InvoiceNumber).ToListAsync();

for (var i = 0; i < loaded.Count; i++)
{
   var inv = loaded[i];
   var discountText = inv.Discount.HasValue ? inv.Discount.Value.ToString("G", CultureInfo.InvariantCulture) : "none";
   var settlementText = inv.SettlementCurrency.HasValue ? inv.SettlementCurrency.Value.ToFastString() : "none";
   Console.WriteLine($"   {inv.InvoiceNumber}: Subtotal={inv.Subtotal}, Discount={discountText}, Total={inv.Total}, FX={inv.AppliedFxRate}, Settlement={settlementText}, Ledger={inv.LedgerRunningTotal}");
}

Console.WriteLine();
Console.WriteLine("Cluster, Audit & EF Core example completed cleanly.");
