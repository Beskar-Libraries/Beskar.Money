using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Beskar.Audit.Contracts.Enums;
using Beskar.Audit.Contracts.Interfaces;
using Beskar.Audit.DependencyInjection;
using Beskar.Money.Adapters.Tests.Helpers;
using Beskar.Money.Audit;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.EntityFrameworkCore.Converters;
using Beskar.Money.EntityFrameworkCore.Extensions;
using Beskar.Money.Fx;
using Beskar.Money.Mqtt.Options;
using Beskar.Money.Mqtt.Security;
using Beskar.Money.Mqtt.Sync;
using Beskar.Money.Observers;
using Beskar.Money.Validation;
using Beskar.Mqtt.Common.Builders.Publishing;
using Beskar.Mqtt.Protocol.Enums;
using Beskar.Validation.Contracts.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Beskar.Money.Adapters.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class AdversarialAdapterRegressionTests
{
   [Test]
   public async Task MqttRejectsReservedHeaderCollisionsExactBoundaryExpiryNullRateEntriesAndDuplicateHeaders()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var rawSender = await harness.ConnectClientAsync("adv-sender");
      var subClient = await harness.ConnectClientAsync("adv-sub");
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var hmacKey = RandomNumberGenerator.GetBytes(32);

      var store = new InMemoryFxRateStore(timeProvider: clock);
      await Assert.That(() => new MqttFxRateClusterSync(subClient, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, NonceHeaderName = "money.node" })).Throws<ArgumentException>();
      await Assert.That(() => new MqttFxRateClusterSync(subClient, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, SignatureHeaderName = "MONEY.ACTOR" })).Throws<ArgumentException>();

      var signal = new SignalingMoneyObserver();
      var dispatcher = new MoneyObserverDispatcher([signal]);
      var subStore = new InMemoryFxRateStore(timeProvider: clock, dispatcher: dispatcher);
      await using var subSync = new MqttFxRateClusterSync(
         subClient,
         subStore,
         new MqttFxRateSyncOptions { NodeId = "node-sub", Namespace = "adv", HmacKey = hmacKey },
         clock,
         dispatcher);

      await subSync.StartAsync();

      var topicUtf8 = Encoding.UTF8.GetBytes(subSync.SnapshotTopic);
      var origin = "node-origin"u8.ToArray();
      var actor = "treasury"u8.ToArray();

      var exactBoundaryTs = clock.GetUtcNow().AddSeconds(-60).ToUnixTimeMilliseconds();
      var boundaryNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"u8.ToArray();
      var validSnap = FxRateSnapshot.CreateBuilder("boundary-v1", 1, "ECB", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.09m)
         .Build();
      var validPayload = Encoding.UTF8.GetBytes(
         $$$"""{"snapshotId":"boundary-v1","version":1,"source":"ECB","asOfUtc":"{{{validSnap.AsOfUtc:O}}}","expiresAtUtc":"{{{validSnap.ExpiresAtUtc:O}}}","pivotCurrency":"EUR","fingerprintSha256Hex":"{{{validSnap.FingerprintSha256Hex}}}","rates":[{"baseCurrency":"EUR","quoteCurrency":"USD","rate":1.09}]}""");

      var boundarySig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 60, exactBoundaryTs, boundaryNonce, origin, actor, validPayload, hmacKey, boundarySig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, true, 60, exactBoundaryTs, 60, boundaryNonce, origin, actor, boundarySig));
      var boundaryEvent = await signal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 1, TimeSpan.FromSeconds(5));
      await Assert.That(boundaryEvent.ErrorCode).IsEqualTo(MoneyErrorCode.ReplayDetected);

      var nowTs = clock.GetUtcNow().ToUnixTimeMilliseconds();
      var nullRatePayload = Encoding.UTF8.GetBytes(
         $$$"""{"snapshotId":"null-rate","version":1,"source":"ECB","asOfUtc":"{{{validSnap.AsOfUtc:O}}}","expiresAtUtc":"{{{validSnap.ExpiresAtUtc:O}}}","pivotCurrency":"EUR","fingerprintSha256Hex":"abcd","rates":[null]}""");
      var nullRateNonce = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"u8.ToArray();
      var nullRateSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, nowTs, nullRateNonce, origin, actor, nullRatePayload, hmacKey, nullRateSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, nullRatePayload, true, 300, nowTs, 300, nullRateNonce, origin, actor, nullRateSig));
      var nullRateEvent = await signal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 2, TimeSpan.FromSeconds(5));
      await Assert.That(nullRateEvent.ErrorCode).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var dupHeaderPacket = BuildPacket(topicUtf8, validPayload, true, 300, nowTs, 300, "cccccccccccccccccccccccccccccccc"u8, origin, actor, boundarySig);
      dupHeaderPacket.UserProperties.Add("money.ts"u8, Encoding.ASCII.GetBytes(nowTs.ToString(CultureInfo.InvariantCulture)));
      await rawSender.PublishAsync(dupHeaderPacket);
      var dupTsEvent = await signal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 3, TimeSpan.FromSeconds(5));
      await Assert.That(dupTsEvent.ErrorCode).IsEqualTo(MoneyErrorCode.ReplayDetected);

      var ttlMismatchNonce = "dddddddddddddddddddddddddddddddd"u8.ToArray();
      var ttlMismatchSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 60, nowTs, ttlMismatchNonce, origin, actor, validPayload, hmacKey, ttlMismatchSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, true, 120, nowTs, 60, ttlMismatchNonce, origin, actor, ttlMismatchSig));
      var ttlMismatchEvent = await signal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 4, TimeSpan.FromSeconds(5));
      await Assert.That(ttlMismatchEvent.ErrorCode).IsEqualTo(MoneyErrorCode.SignatureInvalid);

      var zeroExpiryPacket = BuildPacket(topicUtf8, validPayload, true, 0, nowTs, 60, ttlMismatchNonce, origin, actor, ttlMismatchSig);
      await rawSender.PublishAsync(zeroExpiryPacket);
      var zeroExpiryEvent = await signal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 5, TimeSpan.FromSeconds(5));
      await Assert.That(zeroExpiryEvent.ErrorCode).IsEqualTo(MoneyErrorCode.SignatureInvalid);
   }

   [Test]
   public async Task BoundedReplayNonceCacheProtectsGenerationsOnRollbackAndCompactsHeapOnRepeatedRollbacks()
   {
      var cache = new BoundedReplayNonceCache(maxCapacity: 4);

      await Assert.That(cache.TryAccept("n1", 1000, 5000, 1000, out var gen1)).IsTrue();
      cache.Rollback("n1", gen1);
      await Assert.That(cache.TryAccept("n1", 1000, 5000, 1000, out var gen2)).IsTrue();
      cache.Rollback("n1", gen1);
      await Assert.That(cache.TryAccept("n1", 1000, 5000, 1000, out _)).IsFalse();
      cache.Rollback("n1", gen2);
      await Assert.That(cache.TryAccept("n1", 1000, 5000, 1000, out _)).IsTrue();

      var compactCache = new BoundedReplayNonceCache(maxCapacity: 4);

      for (var i = 0; i < 200; i++)
      {
         var key = $"nonce-{i.ToString(CultureInfo.InvariantCulture)}";
         await Assert.That(compactCache.TryAccept(key, 1000, 100_000, 1000, out var gen)).IsTrue();
         compactCache.Rollback(key, gen);
      }

      await Assert.That(compactCache.HeapCount).IsLessThanOrEqualTo(16);
   }

   [Test]
   public async Task MqttConcurrentStartAsyncCompletesCleanlyAndAuditHandlesBlankFieldsAndCancelledToken()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var client = await harness.ConnectClientAsync("concurrent-start");
      var store = new InMemoryFxRateStore();
      await using var sync = new MqttFxRateClusterSync(
         client,
         store,
         new MqttFxRateSyncOptions { NodeId = "n-conc", AllowUnsignedMessages = true });

      var t1 = sync.StartAsync().AsTask();
      var t2 = sync.StartAsync().AsTask();
      var t3 = sync.StartAsync().AsTask();
      await Task.WhenAll(t1, t2, t3);

      var sink = new TestAuditCaptureSink();
      var services = new ServiceCollection();
      services.AddBeskarAudit().AddSink(sink);
      services.AddSingleton(sp => new BeskarAuditMoneyObserver(sp.GetRequiredService<IAuditRecorder>(), recordConversions: false));
      services.AddBeskarMoney()
         .UseBeskarAudit(recordConversions: true)
         .UseBeskarAudit(recordConversions: true);

      await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
      var observers = provider.GetServices<IMoneyObserver>().ToArray();
      await Assert.That(observers.Length).IsEqualTo(1);

      var auditObserver = provider.GetRequiredService<BeskarAuditMoneyObserver>();
      using var cancelledCts = new CancellationTokenSource();
      await cancelledCts.CancelAsync();

      await auditObserver.OnEventAsync(
         new MoneyEvent(
            TimestampUtc: new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero),
            Operation: MoneyOperationKind.FxClusterSyncRejected,
            Succeeded: false,
            ErrorCode: MoneyErrorCode.SignatureInvalid,
            ErrorMessage: "\r\n\u202E\uD800",
            SnapshotId: "snap-1",
            SnapshotFingerprint: "\t\r\n",
            Detail: "\u2028\u2029\u200E"),
         cancelledCts.Token);

      await Assert.That(sink.Records.Length).IsEqualTo(1);
      var rec = sink.Records[0];
      await Assert.That(rec.Severity).IsEqualTo(AuditSeverity.Security);
      await Assert.That(rec.PayloadJson.Contains("\"detail\"", StringComparison.Ordinal)).IsFalse();
      await Assert.That(rec.PayloadJson.Contains("\"error_message\"", StringComparison.Ordinal)).IsFalse();
      await Assert.That(rec.PayloadJson.Contains("\"snapshot_fingerprint\"", StringComparison.Ordinal)).IsFalse();
      await Assert.That(rec.PayloadJson.Contains("\"error_code\"", StringComparison.Ordinal)).IsTrue();
   }

   [Test]
   public async Task ValidationAdapterBigMoneyParityAndAllowlistConfigGuardsWorkCorrectly()
   {
      var minBig = BigMoney.FromMinor(100, CurrencyCode.EUR);
      var maxBig = BigMoney.FromMinor(1000, CurrencyCode.EUR);

      var errors = RunValidation((ref ctx) =>
      {
         ctx.ValidateBigMoneyRange("InRange", BigMoney.FromMinor(500, CurrencyCode.EUR), minBig, maxBig);
         ctx.ValidateBigMoneyRange("OutOfRange", BigMoney.FromMinor(2000, CurrencyCode.EUR), minBig, maxBig);
         ctx.ValidateBigMoneyRange("Mismatch", BigMoney.FromMinor(500, CurrencyCode.USD), minBig, maxBig);
         ctx.ValidateBigMoneyRange("Invalid", default, minBig, maxBig);

         ctx.ValidateBigMoneyAllowedCurrencies("AllowedOk", BigMoney.FromMinor(500, CurrencyCode.EUR), [CurrencyCode.EUR, CurrencyCode.USD]);
         ctx.ValidateBigMoneyAllowedCurrencies("NotAllowed", BigMoney.FromMinor(500, CurrencyCode.JPY), [CurrencyCode.EUR, CurrencyCode.USD]);
         ctx.ValidateBigMoneyAllowedCurrencies("InvalidAllowed", default, [CurrencyCode.EUR]);
      });

      await Assert.That(errors.Length).IsEqualTo(5);
      await Assert.That(errors[0].Code).IsEqualTo(MoneyValidationErrorCodes.OutOfRange);
      await Assert.That(errors[1].Code).IsEqualTo(MoneyValidationErrorCodes.CurrencyMismatch);
      await Assert.That(errors[2].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);
      await Assert.That(errors[3].Code).IsEqualTo(MoneyValidationErrorCodes.CurrencyNotAllowed);
      await Assert.That(errors[4].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);

      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateMoneyAllowedCurrencies("X", Money.FromMinor(10, CurrencyCode.EUR), []))).Throws<ArgumentException>();
      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateMoneyAllowedCurrencies("X", Money.FromMinor(10, CurrencyCode.EUR), [CurrencyCode.None]))).Throws<InvalidCurrencyException>();
      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateBigMoneyAllowedCurrencies("X", BigMoney.FromMinor(10, CurrencyCode.EUR), []))).Throws<ArgumentException>();
      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateBigMoneyAllowedCurrencies("X", BigMoney.FromMinor(10, CurrencyCode.EUR), [(CurrencyCode)9999]))).Throws<InvalidCurrencyException>();
      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateBigMoneyRange("X", BigMoney.FromMinor(10, CurrencyCode.EUR), default, maxBig))).Throws<InvalidCurrencyException>();
      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateBigMoneyRange("X", BigMoney.FromMinor(10, CurrencyCode.EUR), minBig, BigMoney.FromMinor(1000, CurrencyCode.USD)))).Throws<CurrencyMismatchException>();
      await Assert.That(() => RunValidation((ref ctx) =>
         ctx.ValidateBigMoneyRange("X", BigMoney.FromMinor(10, CurrencyCode.EUR), maxBig, minBig))).Throws<ArgumentException>();
   }

   [Test]
   public async Task EntityFrameworkCorePersistsNullableFxRateHandlesPaddedCharAndRejectsDuplicateColumns()
   {
      await using var connection = new SqliteConnection("Data Source=:memory:");
      await connection.OpenAsync();

      var options = new DbContextOptionsBuilder<TestBillingDbContext>()
         .UseSqlite(connection)
         .Options;

      var requiredRate = new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.085m);
      var optionalRate = new FxRate(CurrencyCode.GBP, CurrencyCode.JPY, 192.5m);

      await using (var writeDb = new TestBillingDbContext(options))
      {
         await writeDb.Database.EnsureCreatedAsync();

         writeDb.Entries.AddRange(
            new TestBillingEntity
            {
               Reference = "FX-1",
               Amount = Money.FromMajor(10m, CurrencyCode.EUR),
               LedgerTotal = BigMoney.FromMinor(1000, CurrencyCode.EUR),
               AppliedRate = requiredRate,
               OptionalRate = optionalRate,
               ReportingCurrency = CurrencyCode.EUR
            },
            new TestBillingEntity
            {
               Reference = "FX-2",
               Amount = Money.FromMajor(20m, CurrencyCode.EUR),
               LedgerTotal = BigMoney.FromMinor(2000, CurrencyCode.EUR),
               AppliedRate = requiredRate,
               OptionalRate = null,
               ReportingCurrency = CurrencyCode.EUR
            });

         await writeDb.SaveChangesAsync();
      }

      await using var readDb = new TestBillingDbContext(options);
      var rows = await readDb.Entries.AsNoTracking().OrderBy(x => x.Reference).ToListAsync();
      await Assert.That(rows[0].OptionalRate).IsEqualTo(optionalRate);
      await Assert.That(rows[1].OptionalRate).IsNull();

      var strConverter = new CurrencyCodeToStringConverter();
      var fromStr = strConverter.ConvertFromProviderExpression.Compile();
      await Assert.That(fromStr("EUR   ")).IsEqualTo(CurrencyCode.EUR);

      var modelBuilder = new ModelBuilder();
      var entity = modelBuilder.Entity<TestBillingEntity>();
      await Assert.That(() => entity.ComplexProperty(x => x.Amount).HasMoneyColumns("Same", "same")).Throws<ArgumentException>();
      await Assert.That(() => entity.ComplexProperty(x => x.LedgerTotal).HasBigMoneyColumns("Same", "SAME")).Throws<ArgumentException>();
      await Assert.That(() => entity.ComplexProperty(x => x.AppliedRate).HasFxRateColumns("a", "A", "c")).Throws<ArgumentException>();
   }

   private delegate void ValidationAction(ref ValidationContext context);

   private static ValidationError[] RunValidation(ValidationAction action)
   {
      var ctx = new ValidationContext(options: ValidationOptions.Default);
      action(ref ctx);
      using var result = ctx.Complete();
      return [.. result.Errors];
   }

   private static PublishOptions BuildPacket(
      byte[] topicUtf8,
      byte[] payload,
      bool retain,
      uint expiry,
      long tsMs,
      uint declaredTtl,
      ReadOnlySpan<byte> nonce,
      ReadOnlySpan<byte> node,
      ReadOnlySpan<byte> actor,
      ReadOnlySpan<byte> sig)
   {
      var pub = new PublishOptions(512)
      {
         TopicUtf8Bytes = topicUtf8,
         Payload = new ReadOnlySequence<byte>(payload),
         QualityOfService = QualityOfServiceType.AtLeastOnce,
         Retain = retain,
         MessageExpiryInterval = expiry
      };

      pub.UserProperties.Add("money.ts"u8, Encoding.ASCII.GetBytes(tsMs.ToString(CultureInfo.InvariantCulture)));
      pub.UserProperties.Add("money.ttl"u8, Encoding.ASCII.GetBytes(declaredTtl.ToString(CultureInfo.InvariantCulture)));
      pub.UserProperties.Add("money.nonce"u8, nonce);
      pub.UserProperties.Add("money.node"u8, node);
      pub.UserProperties.Add("money.actor"u8, actor);
      pub.UserProperties.Add("money.sig"u8, sig);
      return pub;
   }
}
