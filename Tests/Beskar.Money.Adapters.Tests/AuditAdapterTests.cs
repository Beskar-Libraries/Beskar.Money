using Beskar.Audit.Contracts.Enums;
using Beskar.Audit.Contracts.Interfaces;
using Beskar.Audit.DependencyInjection;
using Beskar.Money.Adapters.Tests.Helpers;
using Beskar.Money.Audit;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Fx;
using Microsoft.Extensions.DependencyInjection;

namespace Beskar.Money.Adapters.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class AuditAdapterTests
{
   [Test]
   public async Task AuditObserverRecordsPublishesConversionsFailuresSecurityEventsAndSanitizesControlChars()
   {
      var sink = new TestAuditCaptureSink();
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

      var services = new ServiceCollection();
      services.AddSingleton<TimeProvider>(clock);
      services.AddBeskarAudit().AddSink(sink);
      services.AddBeskarMoney()
         .UseBeskarAudit(recordConversions: false)
         .UseBeskarAudit(recordConversions: true);

      await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
      var store = provider.GetRequiredService<IMutableFxRateStore>();
      var converter = provider.GetRequiredService<IFxConverter>();
      var observer = provider.GetRequiredService<BeskarAuditMoneyObserver>();

      var asOf = clock.GetUtcNow();
      var snap = FxRateSnapshot.CreateBuilder("ecb-2026\r\n\u202E", 1, "ECB", asOf, asOf.AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.10m)
         .Build();

      await store.PublishAsync(snap, actorId: "bot\t\u202Eadmin");
      await store.PublishAsync(snap, actorId: "replay-bot");
      await converter.ConvertAsync(Money.FromMajor(10m, CurrencyCode.EUR), CurrencyCode.USD);

      await observer.OnEventAsync(new MoneyEvent(
         TimestampUtc: asOf,
         Operation: MoneyOperationKind.FxClusterSyncRejected,
         Succeeded: false,
         ErrorCode: MoneyErrorCode.SignatureInvalid,
         ErrorMessage: "Forged\r\nsig\uD800",
         SnapshotId: "\r\n\u202E",
         ActorId: "\r\n\t",
         Detail: new string('a', 600)));

      await observer.OnEventAsync(new MoneyEvent(
         TimestampUtc: asOf,
         Operation: MoneyOperationKind.Allocation,
         Succeeded: true,
         SourceCurrency: CurrencyCode.EUR,
         SourceMinorUnits: 100));

      var records = sink.Records;
      await Assert.That(records.Length).IsEqualTo(5);
      await Assert.That(records[0].EventCode).IsEqualTo("money.fx_snapshot_published");
      await Assert.That(records[0].Severity).IsEqualTo(AuditSeverity.Info);
      await Assert.That(records[0].ScopeId).IsNotNull();
      await Assert.That(records[0].ScopeId?.Contains('\r') ?? false).IsFalse();
      await Assert.That(records[0].ScopeId?.Contains('\u202E') ?? false).IsFalse();

      await Assert.That(records[1].EventCode).IsEqualTo("money.fx_snapshot_published");
      await Assert.That(records[1].Severity).IsEqualTo(AuditSeverity.Security);

      await Assert.That(records[2].EventCode).IsEqualTo("money.fx_conversion");
      await Assert.That(records[2].Severity).IsEqualTo(AuditSeverity.Info);

      await Assert.That(records[3].EventCode).IsEqualTo("money.fx_cluster_sync_rejected");
      await Assert.That(records[3].Severity).IsEqualTo(AuditSeverity.Security);
      await Assert.That(records[3].ScopeId).IsEqualTo("none");
      await Assert.That(records[3].ActorId).IsNull();

      await Assert.That(records[4].EventCode).IsEqualTo("money.allocation");
      await Assert.That(records[4].Severity).IsEqualTo(AuditSeverity.Info);
   }

   [Test]
   public async Task AuditObserverSuppressesSuccessfulConversionsByDefaultAndShieldsSinkFaults()
   {
      var sink = new TestAuditCaptureSink();
      var services = new ServiceCollection();
      services.AddBeskarAudit().AddSink(sink);
      services.AddBeskarMoney().UseBeskarAudit(recordConversions: false);

      await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
      var store = provider.GetRequiredService<IMutableFxRateStore>();
      var converter = provider.GetRequiredService<IFxConverter>();

      var now = DateTimeOffset.UtcNow;
      var snap = FxRateSnapshot.CreateBuilder("audit-quiet", 1, "ECB", now, now.AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.10m)
         .Build();

      await store.PublishAsync(snap);
      await converter.ConvertAsync(Money.FromMajor(10m, CurrencyCode.EUR), CurrencyCode.USD);
      await converter.ConvertAsync(Money.FromMajor(10m, CurrencyCode.EUR), CurrencyCode.JPY);

      await Assert.That(sink.Records.Length).IsEqualTo(2);
      await Assert.That(sink.Records[0].EventCode).IsEqualTo("money.fx_snapshot_published");
      await Assert.That(sink.Records[1].EventCode).IsEqualTo("money.fx_conversion");
      await Assert.That(sink.Records[1].Severity).IsEqualTo(AuditSeverity.Warning);

      var throwingServices = new ServiceCollection();
      throwingServices.AddBeskarAudit().AddSink(new ThrowingAuditSink());
      await using var throwingProvider = throwingServices.BuildServiceProvider();
      var throwingObserver = new BeskarAuditMoneyObserver(throwingProvider.GetRequiredService<IAuditRecorder>(), recordConversions: true);

      await throwingObserver.OnEventAsync(new MoneyEvent(
         now,
         MoneyOperationKind.FxConversion,
         Succeeded: true,
         SourceCurrency: CurrencyCode.EUR,
         TargetCurrency: CurrencyCode.USD,
         SourceMinorUnits: 100,
         TargetMinorUnits: 110));
   }
}
