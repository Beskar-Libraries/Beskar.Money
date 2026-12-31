using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Beskar.Money.Adapters.Tests.Helpers;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Fx;
using Beskar.Money.Mqtt.DependencyInjection;
using Beskar.Money.Mqtt.Options;
using Beskar.Money.Mqtt.Security;
using Beskar.Money.Mqtt.Serialization;
using Beskar.Money.Mqtt.Sync;
using Beskar.Money.Observers;
using Beskar.Mqtt.Common.Builders.Publishing;
using Beskar.Mqtt.Common.Interfaces;
using Beskar.Mqtt.Protocol.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace Beskar.Money.Adapters.Tests;

public sealed class MqttSecurityAndSyncTests
{
   [Test]
   public async Task ConstructorAndDiRegistrationFailClosedOnInvalidOptionsWildcardsAndWeakKeys()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var client = await harness.ConnectClientAsync("ctor-check");
      var store = new InMemoryFxRateStore();

      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1" })).Throws<ArgumentException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", HmacKey = new byte[8] })).Throws<ArgumentException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, MessageExpirySeconds = 0 })).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, MaxClockSkew = TimeSpan.FromSeconds(-1) })).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, MaxReplayCacheSize = 0 })).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, TopicPrefix = "///" })).Throws<ArgumentException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, TopicPrefix = "beskar/+/money" })).Throws<ArgumentException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, Namespace = "prod/#" })).Throws<ArgumentException>();
      await Assert.That(() => new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true, SignatureHeaderName = "money.ts" })).Throws<ArgumentException>();

      var services = new ServiceCollection();
      await Assert.That(() => services.AddBeskarMoney().UseMqttFxSync(o => o.HmacKey = new byte[4])).Throws<ArgumentException>();

      await using var unsignedSync = new MqttFxRateClusterSync(client, store, new MqttFxRateSyncOptions { NodeId = "n1", AllowUnsignedMessages = true });
      await Assert.That(unsignedSync.SnapshotTopic).IsEqualTo("beskar/money/default/fx/current");
   }

   [Test]
   public async Task LateJoiningNodeHydratesRetainedSignedSnapshotAndIgnoresOwnEcho()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var pubClient = await harness.ConnectClientAsync("late-pub");
      var lateClient = await harness.ConnectClientAsync("late-sub");

      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var hmacKey = RandomNumberGenerator.GetBytes(32);

      var pubSignal = new SignalingMoneyObserver();
      var pubStore = new InMemoryFxRateStore(timeProvider: clock, dispatcher: new MoneyObserverDispatcher([pubSignal]));
      await using var pubSync = new MqttFxRateClusterSync(
         pubClient,
         pubStore,
         new MqttFxRateSyncOptions { NodeId = "node-pub", Namespace = "late", HmacKey = hmacKey },
         clock,
         new MoneyObserverDispatcher([pubSignal]));

      await pubSync.StartAsync();

      var v1 = FxRateSnapshot.CreateBuilder("retained-v1", 1, "ECB", clock.GetUtcNow(), clock.GetUtcNow().AddHours(2), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.12m)
         .Build();

      var pubResult = await pubSync.PublishSnapshotAsync(v1, actorId: "treasury");
      await Assert.That(pubResult.HasValue).IsTrue();
      await Assert.That(pubSync.TotalApplied).IsEqualTo(0);

      var lateSignal = new SignalingMoneyObserver();
      var lateDispatcher = new MoneyObserverDispatcher([lateSignal]);
      var lateStore = new InMemoryFxRateStore(timeProvider: clock, dispatcher: lateDispatcher);

      await using var lateSync = new MqttFxRateClusterSync(
         lateClient,
         lateStore,
         new MqttFxRateSyncOptions { NodeId = "node-late", Namespace = "late", HmacKey = hmacKey },
         clock,
         lateDispatcher);

      var appliedTcs = new TaskCompletionSource<IFxRateSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
      lateSync.SnapshotApplied += snap => appliedTcs.TrySetResult(snap);

      await lateSync.StartAsync();

      var hydrated = await appliedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

      await Assert.That(hydrated.SnapshotId).IsEqualTo("retained-v1");
      await Assert.That(lateSync.TotalApplied).IsEqualTo(1);
      await Assert.That(lateStore.GetCurrentSnapshot()?.FingerprintSha256Hex).IsEqualTo(v1.FingerprintSha256Hex);
   }

   [Test]
   public async Task CanonicalSignatureRejectsTamperingOverflowTimestampReplayAndVersionRegression()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var rawSender = await harness.ConnectClientAsync("raw-attacker");
      var subClient = await harness.ConnectClientAsync("hardened-sub");

      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var hmacKey = RandomNumberGenerator.GetBytes(32);

      var subSignal = new SignalingMoneyObserver();
      var subDispatcher = new MoneyObserverDispatcher([subSignal]);
      var subStore = new InMemoryFxRateStore(timeProvider: clock, dispatcher: subDispatcher);

      await using var subSync = new MqttFxRateClusterSync(
         subClient,
         subStore,
         new MqttFxRateSyncOptions { NodeId = "node-b", Namespace = "sec", HmacKey = hmacKey },
         clock,
         subDispatcher);

      await subSync.StartAsync();

      var snapV1 = FxRateSnapshot.CreateBuilder("sec-v1", 1, "ECB", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.09m)
         .Build();

      var validPayload = SerializeSnapshot(snapV1);
      var topicUtf8 = Encoding.UTF8.GetBytes(subSync.SnapshotTopic);
      var tsMs = clock.GetUtcNow().ToUnixTimeMilliseconds();
      var nonce1 = Encoding.ASCII.GetBytes("11111111111111111111111111111111");
      var originA = "node-a"u8.ToArray();
      var actor = "treasury"u8.ToArray();

      var validSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, tsMs, nonce1, originA, actor, validPayload, hmacKey, validSig);

      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 300, tsMs, 300, nonce1, "node-b"u8, actor, validSig));
      var nodeTamperEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 1, TimeSpan.FromSeconds(5));
      await Assert.That(nodeTamperEvent.ErrorCode).IsEqualTo(MoneyErrorCode.SignatureInvalid);

      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 300, tsMs, 300, nonce1, originA, "evil-actor"u8, validSig));
      var actorTamperEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 2, TimeSpan.FromSeconds(5));
      await Assert.That(actorTamperEvent.ErrorCode).IsEqualTo(MoneyErrorCode.SignatureInvalid);

      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: false, expiry: 300, tsMs, 300, nonce1, originA, actor, validSig));
      var nonRetainedEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 3, TimeSpan.FromSeconds(5));
      await Assert.That(nonRetainedEvent.ErrorCode).IsEqualTo(MoneyErrorCode.SignatureInvalid);

      var overflowTs = long.MaxValue;
      var nonceOverflow = Encoding.ASCII.GetBytes("99999999999999999999999999999999");
      var overflowSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, overflowTs, nonceOverflow, originA, actor, validPayload, hmacKey, overflowSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 300, overflowTs, 300, nonceOverflow, originA, actor, overflowSig));
      var overflowEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 4, TimeSpan.FromSeconds(5));
      await Assert.That(overflowEvent.ErrorCode).IsEqualTo(MoneyErrorCode.ReplayDetected);

      var expiredTs = clock.GetUtcNow().AddMinutes(-10).ToUnixTimeMilliseconds();
      var nonceExpired = Encoding.ASCII.GetBytes("22222222222222222222222222222222");
      var expiredSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 60, expiredTs, nonceExpired, originA, actor, validPayload, hmacKey, expiredSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 60, expiredTs, 60, nonceExpired, originA, actor, expiredSig));
      var expiredEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 5, TimeSpan.FromSeconds(5));
      await Assert.That(expiredEvent.ErrorCode).IsEqualTo(MoneyErrorCode.ReplayDetected);

      var appliedV1Tcs = new TaskCompletionSource<IFxRateSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
      subSync.SnapshotApplied += snap => appliedV1Tcs.TrySetResult(snap);

      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 300, tsMs, 300, nonce1, originA, actor, validSig));
      var accepted = await appliedV1Tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
      await Assert.That(accepted.SnapshotId).IsEqualTo("sec-v1");
      await Assert.That(subSync.TotalApplied).IsEqualTo(1);

      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 300, tsMs, 300, nonce1, originA, actor, validSig));
      var replayEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 6, TimeSpan.FromSeconds(5));
      await Assert.That(replayEvent.ErrorCode).IsEqualTo(MoneyErrorCode.ReplayDetected);

      var nonceDowngrade = Encoding.ASCII.GetBytes("33333333333333333333333333333333");
      var downgradeSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, tsMs, nonceDowngrade, originA, actor, validPayload, hmacKey, downgradeSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, validPayload, retain: true, expiry: 300, tsMs, 300, nonceDowngrade, originA, actor, downgradeSig));
      var downgradeEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 7, TimeSpan.FromSeconds(5));
      await Assert.That(downgradeEvent.ErrorCode).IsEqualTo(MoneyErrorCode.FxVersionRegression);

      var badJson = "{broken"u8.ToArray();
      var nonceBadJson = Encoding.ASCII.GetBytes("44444444444444444444444444444444");
      var badJsonSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, tsMs, nonceBadJson, originA, actor, badJson, hmacKey, badJsonSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, badJson, retain: true, expiry: 300, tsMs, 300, nonceBadJson, originA, actor, badJsonSig));
      var badJsonEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 8, TimeSpan.FromSeconds(5));
      await Assert.That(badJsonEvent.ErrorCode).IsEqualTo(MoneyErrorCode.FxSnapshotInvalid);

      var snapV2 = FxRateSnapshot.CreateBuilder("sec-v2", 2, "ECB", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.15m)
         .Build();

      var forgedFpDto = new FxSnapshotWirePayload(
         snapV2.SnapshotId,
         snapV2.Version,
         snapV2.Source,
         snapV2.AsOfUtc,
         snapV2.ExpiresAtUtc,
         snapV2.PivotCurrency,
         "0000000000000000000000000000000000000000000000000000000000000000",
         [new FxSnapshotWireRate(CurrencyCode.EUR, CurrencyCode.USD, 1.15m)]);

      var forgedFpBytes = JsonSerializer.SerializeToUtf8Bytes(forgedFpDto, MqttFxJsonContext.Default.FxSnapshotWirePayload);
      var nonceFp = Encoding.ASCII.GetBytes("55555555555555555555555555555555");
      var fpSig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, tsMs, nonceFp, originA, actor, forgedFpBytes, hmacKey, fpSig);
      await rawSender.PublishAsync(BuildPacket(topicUtf8, forgedFpBytes, retain: true, expiry: 300, tsMs, 300, nonceFp, originA, actor, fpSig));
      var fpEvent = await subSignal.WaitForCountAsync(MoneyOperationKind.FxClusterSyncRejected, 9, TimeSpan.FromSeconds(5));
      await Assert.That(fpEvent.ErrorCode).IsEqualTo(MoneyErrorCode.SignatureInvalid);
      await Assert.That(subSync.TotalRejected).IsEqualTo(9);
   }

   [Test]
   public async Task TransientStoreExceptionRollsBackNonceSoQosRedeliverySucceeds()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var rawSender = await harness.ConnectClientAsync("qos-sender");
      var subClient = await harness.ConnectClientAsync("qos-sub");

      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var hmacKey = RandomNumberGenerator.GetBytes(32);
      var innerStore = new InMemoryFxRateStore(timeProvider: clock);
      var flakyStore = new ThrowingOnceFxRateStore(innerStore);

      await using var subSync = new MqttFxRateClusterSync(
         subClient,
         flakyStore,
         new MqttFxRateSyncOptions { NodeId = "node-qos", Namespace = "qos", HmacKey = hmacKey },
         clock);

      var appliedTcs = new TaskCompletionSource<IFxRateSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
      subSync.SnapshotApplied += snap => appliedTcs.TrySetResult(snap);

      await subSync.StartAsync();

      var snap = FxRateSnapshot.CreateBuilder("qos-v1", 1, "ECB", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.11m)
         .Build();

      var payload = SerializeSnapshot(snap);
      var topicUtf8 = Encoding.UTF8.GetBytes(subSync.SnapshotTopic);
      var tsMs = clock.GetUtcNow().ToUnixTimeMilliseconds();
      var nonce = Encoding.ASCII.GetBytes("77777777777777777777777777777777");
      var origin = "node-origin"u8.ToArray();
      var actor = "treasury"u8.ToArray();
      var sig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];
      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 300, tsMs, nonce, origin, actor, payload, hmacKey, sig);

      await rawSender.PublishAsync(BuildPacket(topicUtf8, payload, retain: true, expiry: 300, tsMs, 300, nonce, origin, actor, sig));
      await rawSender.PublishAsync(BuildPacket(topicUtf8, payload, retain: true, expiry: 300, tsMs, 300, nonce, origin, actor, sig));

      var applied = await appliedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
      await Assert.That(applied.SnapshotId).IsEqualTo("qos-v1");
      await Assert.That(flakyStore.Attempts).IsEqualTo(2);
      await Assert.That(subSync.TotalApplied).IsEqualTo(1);
   }

   [Test]
   public async Task BoundedReplayNonceCacheCoversFutureSkewEvictionAndRollbackGenerations()
   {
      var cache = new BoundedReplayNonceCache(maxCapacity: 2);

      await Assert.That(cache.TryAccept("skewed", messageTimestampMs: 2500, expiresAtMs: 5000, nowUtcMs: 1000)).IsTrue();
      await Assert.That(cache.TryAccept("normal", messageTimestampMs: 1100, expiresAtMs: 6000, nowUtcMs: 1100)).IsTrue();
      await Assert.That(cache.TryAccept("evictor", messageTimestampMs: 1200, expiresAtMs: 7000, nowUtcMs: 1200)).IsTrue();

      await Assert.That(cache.TryAccept("skewed", messageTimestampMs: 2500, expiresAtMs: 5000, nowUtcMs: 1300)).IsFalse();
      await Assert.That(cache.TryAccept("even-newer", messageTimestampMs: 2600, expiresAtMs: 8000, nowUtcMs: 1300)).IsTrue();
      await Assert.That(cache.TryAccept("after-expiry", messageTimestampMs: 1000, expiresAtMs: 9000, nowUtcMs: 6500)).IsTrue();

      var genCache = new BoundedReplayNonceCache(maxCapacity: 2);
      await Assert.That(genCache.TryAccept("same", messageTimestampMs: 1000, expiresAtMs: 2000, nowUtcMs: 1000)).IsTrue();
      genCache.Rollback("same");
      await Assert.That(genCache.TryAccept("same", messageTimestampMs: 1000, expiresAtMs: 5000, nowUtcMs: 1000)).IsTrue();
      await Assert.That(genCache.TryAccept("other", messageTimestampMs: 2500, expiresAtMs: 6000, nowUtcMs: 2500)).IsTrue();
      await Assert.That(genCache.TryAccept("same", messageTimestampMs: 1000, expiresAtMs: 5000, nowUtcMs: 2600)).IsFalse();
   }

   [Test]
   public async Task MqttDiRegistrationClonesKeyMaterialAcrossProvidersAndEnforcesPostDisposeGuard()
   {
      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var client = await harness.ConnectClientAsync("di-key-test");
      var key = RandomNumberGenerator.GetBytes(32);

      var services = new ServiceCollection();
      services.AddSingleton<IMqttClient>(client);
      services.AddBeskarMoney().UseMqttFxSync(o =>
      {
         o.NodeId = "node-di";
         o.HmacKey = key;
      });

      MqttFxRateClusterSync disposedSync;

      await using (var firstProvider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }))
      {
         disposedSync = firstProvider.GetRequiredService<MqttFxRateClusterSync>();
         await Assert.That(disposedSync.SnapshotTopic).IsEqualTo("beskar/money/default/fx/current");
      }

      await Assert.That(async () => await disposedSync.StartAsync()).Throws<ObjectDisposedException>();

      await using var secondProvider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
      var secondSync = secondProvider.GetRequiredService<MqttFxRateClusterSync>();
      var snap = FxRateSnapshot.CreateBuilder("reusable-key", 1, "ECB", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1))
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.08m)
         .Build();

      var res = await secondSync.PublishSnapshotAsync(snap);
      await Assert.That(res.HasValue).IsTrue();
      await Assert.That(secondSync.TotalPublished).IsEqualTo(1);
   }

   [Test]
   public async Task CanonicalSignatureHandlesLongTopicsFixedTimeHelpersAndIdempotentStartDispose()
   {
      var longTopic = "beskar/money/" + new string('a', 300) + "/fx/current";
      var key = RandomNumberGenerator.GetBytes(32);
      var topicUtf8 = Encoding.UTF8.GetBytes(longTopic);
      var nonce = "11111111111111111111111111111111"u8.ToArray();
      var node = "node-long"u8.ToArray();
      var actor = "actor-1"u8.ToArray();
      var payload = "{}"u8.ToArray();
      var sig = new byte[MqttFxCanonicalSignature.SignatureUtf8Length];

      MqttFxCanonicalSignature.WriteSignatureUtf8(topicUtf8, true, 120, 1700000000000, nonce, node, actor, payload, key, sig);

      var validLong = MqttFxCanonicalSignature.VerifySignature(
         longTopic.AsSpan(),
         true,
         120,
         1700000000000,
         nonce,
         node,
         actor,
         payload,
         sig,
         key);
      var invalidShort = MqttFxCanonicalSignature.VerifySignature(
         longTopic.AsSpan(),
         true,
         120,
         1700000000000,
         nonce,
         node,
         actor,
         payload,
         "short"u8,
         key);

      await Assert.That(validLong).IsTrue();
      await Assert.That(invalidShort).IsFalse();

      var longHex = new string('f', 200);
      await Assert.That(MqttFxCanonicalSignature.FixedTimeEqualsAscii(longHex, longHex)).IsTrue();
      await Assert.That(MqttFxCanonicalSignature.FixedTimeEqualsAscii(longHex, null)).IsFalse();
      await Assert.That(MqttFxCanonicalSignature.FixedTimeEqualsAscii("abc", "abcd")).IsFalse();
      await Assert.That(() => new BoundedReplayNonceCache(0)).Throws<ArgumentOutOfRangeException>();

      await using var harness = await MqttMoneyTestHarness.StartMemoryAsync();
      var client = await harness.ConnectClientAsync("idempotent-node");
      var store = new InMemoryFxRateStore();

      var sync = new MqttFxRateClusterSync(
         client,
         store,
         new MqttFxRateSyncOptions { NodeId = "n-idem", AllowUnsignedMessages = true });

      await sync.StartAsync();
      await sync.StartAsync();
      sync.Dispose();
      await sync.DisposeAsync();
   }

   private static byte[] SerializeSnapshot(FxRateSnapshot snapshot)
   {
      var rates = new FxSnapshotWireRate[snapshot.Count];

      for (var i = 0; i < snapshot.Count; i++)
      {
         var r = snapshot.Rates[i];
         rates[i] = new FxSnapshotWireRate(r.BaseCurrency, r.QuoteCurrency, r.Rate);
      }

      var dto = new FxSnapshotWirePayload(
         snapshot.SnapshotId,
         snapshot.Version,
         snapshot.Source,
         snapshot.AsOfUtc,
         snapshot.ExpiresAtUtc,
         snapshot.PivotCurrency,
         snapshot.FingerprintSha256Hex,
         rates);

      return JsonSerializer.SerializeToUtf8Bytes(dto, MqttFxJsonContext.Default.FxSnapshotWirePayload);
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
