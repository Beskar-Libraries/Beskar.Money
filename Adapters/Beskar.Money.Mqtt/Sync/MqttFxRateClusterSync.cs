using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Fx;
using Beskar.Money.Mqtt.Options;
using Beskar.Money.Mqtt.Security;
using Beskar.Money.Mqtt.Serialization;
using Beskar.Money.Observers;
using Beskar.Mqtt.Common.Builders.Publishing;
using Beskar.Mqtt.Common.Builders.Subscribing;
using Beskar.Mqtt.Common.Builders.Unsubscribing;
using Beskar.Mqtt.Common.Handlers.Contexts;
using Beskar.Mqtt.Common.Interfaces;
using Beskar.Mqtt.Protocol.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beskar.Money.Mqtt.Sync;

/// <summary>
/// Sub-millisecond cluster synchronizer replicating immutable <see cref="IFxRateSnapshot"/> instances over retained MQTT v5.0 topics
/// with canonical HMAC-SHA256 signing, replay protection, and monotonic version enforcement.
/// </summary>
public sealed partial class MqttFxRateClusterSync : IAsyncDisposable, IDisposable
{
   private static readonly byte[] JsonContentTypeUtf8 = "application/json"u8.ToArray();
   private static readonly byte[] HeaderNodeUtf8 = "money.node"u8.ToArray();
   private static readonly byte[] HeaderActorUtf8 = "money.actor"u8.ToArray();

   private readonly IMqttClient _client;
   private readonly IMutableFxRateStore _store;
   private readonly MqttFxRateSyncOptions _options;
   private readonly TimeProvider _timeProvider;
   private readonly MoneyObserverDispatcher _dispatcher;
   private readonly ILogger<MqttFxRateClusterSync> _logger;
   private readonly BoundedReplayNonceCache _replayCache;
   private readonly byte[]? _hmacKey;
   private readonly byte[] _nodeIdUtf8;
   private readonly byte[] _signatureHeaderUtf8;
   private readonly byte[] _timestampHeaderUtf8;
   private readonly byte[] _nonceHeaderUtf8;
   private readonly byte[] _ttlHeaderUtf8;
   private readonly string _snapshotTopic;
   private readonly byte[] _snapshotTopicUtf8;
   private readonly Lock _stateLock = new();
   private readonly Lock _keyLock = new();

   private TaskCompletionSource? _inFlightStart;
   private IDisposable? _handlerRegistration;
   private bool _subscribed;
   private long _totalPublished;
   private long _totalApplied;
   private long _totalRejected;
   private int _disposed;

   /// <summary>Initializes a new <see cref="MqttFxRateClusterSync"/>.</summary>
   public MqttFxRateClusterSync(
      IMqttClient client,
      IMutableFxRateStore store,
      MqttFxRateSyncOptions? options = null,
      TimeProvider? timeProvider = null,
      MoneyObserverDispatcher? dispatcher = null,
      ILogger<MqttFxRateClusterSync>? logger = null)
   {
      ArgumentNullException.ThrowIfNull(client);
      ArgumentNullException.ThrowIfNull(store);

      _client = client;
      _store = store;
      _options = (options ?? new MqttFxRateSyncOptions()).Clone();
      _timeProvider = timeProvider ?? TimeProvider.System;
      _dispatcher = dispatcher ?? new MoneyObserverDispatcher();
      _logger = logger ?? NullLogger<MqttFxRateClusterSync>.Instance;

      try
      {
         _options.Validate();

         var prefix = _options.TopicPrefix.TrimEnd('/');
         var ns = _options.Namespace.Trim('/');

         _snapshotTopic = $"{prefix}/{ns}/fx/current";
         _snapshotTopicUtf8 = Encoding.UTF8.GetBytes(_snapshotTopic);
         _nodeIdUtf8 = Encoding.UTF8.GetBytes(_options.NodeId);
         _signatureHeaderUtf8 = Encoding.UTF8.GetBytes(_options.SignatureHeaderName);
         _timestampHeaderUtf8 = Encoding.UTF8.GetBytes(_options.TimestampHeaderName);
         _nonceHeaderUtf8 = Encoding.UTF8.GetBytes(_options.NonceHeaderName);
         _ttlHeaderUtf8 = Encoding.UTF8.GetBytes(_options.TtlHeaderName);
         _replayCache = new BoundedReplayNonceCache(_options.MaxReplayCacheSize);

         if (_options.HmacKey is { Length: > 0 } key)
         {
            _hmacKey = [.. key];
         }
      }
      catch
      {
         if (_hmacKey is not null)
         {
            CryptographicOperations.ZeroMemory(_hmacKey);
         }

         throw;
      }
      finally
      {
         if (_options.HmacKey is not null)
         {
            CryptographicOperations.ZeroMemory(_options.HmacKey);
            _options.HmacKey = null;
         }
      }
   }

   /// <summary>Gets the canonical MQTT topic used for retained FX snapshot replication.</summary>
   public string SnapshotTopic => _snapshotTopic;

   /// <summary>Gets the total number of retained FX snapshots published by this node.</summary>
   public long TotalPublished => Volatile.Read(ref _totalPublished);

   /// <summary>Gets the total number of remote FX snapshots applied on this node.</summary>
   public long TotalApplied => Volatile.Read(ref _totalApplied);

   /// <summary>Gets the total number of incoming FX messages rejected by security, replay, or schema checks.</summary>
   public long TotalRejected => Volatile.Read(ref _totalRejected);

   /// <summary>Raised after a remote FX snapshot has been verified, committed to the store, and counted in <see cref="TotalApplied"/>.</summary>
   public event Action<IFxRateSnapshot>? SnapshotApplied;

   /// <summary>Subscribes to the retained FX snapshot topic and hydrates any existing retained snapshot.</summary>
   public async ValueTask StartAsync(CancellationToken ct = default)
   {
      ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

      if (!_options.ApplyRemoteSnapshots)
      {
         return;
      }

      while (true)
      {
         Task? pendingStart = null;
         TaskCompletionSource? ownStart = null;

         lock (_stateLock)
         {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            if (_subscribed)
            {
               return;
            }

            if (_inFlightStart is not null)
            {
               pendingStart = _inFlightStart.Task;
            }
            else
            {
               ownStart = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
               _inFlightStart = ownStart;
            }
         }

         if (pendingStart is not null)
         {
            await pendingStart.WaitAsync(ct).ConfigureAwait(false);
            continue;
         }

         IDisposable? registration = null;

         try
         {
            registration = _client.AddMessageReceiveHandler(HandleIncomingMessageAsync);

            var subOptions = SubscribeOptions.Create()
               .WithTopicFilter(
                  _snapshotTopic,
                  _options.QualityOfService,
                  noLocal: false,
                  retainAsPublished: true,
                  retainHandling: RetainHandlingType.SendAtSubscription)
               .Build();

            var subResult = await _client.SubscribeAsync(subOptions, ct).ConfigureAwait(false);

            if (subResult.Failed)
            {
               registration.Dispose();
               registration = null;
               throw new InvalidOperationException($"Failed to subscribe to MQTT FX topic '{_snapshotTopic}': {subResult.Error.Detail}");
            }

            var shouldCleanup = false;

            lock (_stateLock)
            {
               if (Volatile.Read(ref _disposed) != 0)
               {
                  shouldCleanup = true;
               }
               else
               {
                  _handlerRegistration = registration;
                  registration = null;
                  _subscribed = true;
               }
            }

            if (shouldCleanup)
            {
               registration?.Dispose();
               registration = null;
               await TryUnsubscribeQuietlyAsync().ConfigureAwait(false);
               throw new ObjectDisposedException(nameof(MqttFxRateClusterSync));
            }

            return;
         }
         catch
         {
            registration?.Dispose();
            throw;
         }
         finally
         {
            lock (_stateLock)
            {
               if (ReferenceEquals(_inFlightStart, ownStart))
               {
                  _inFlightStart = null;
               }
            }

            ownStart?.TrySetResult();
         }
      }
   }

   /// <summary>Publishes <paramref name="snapshot"/> locally and broadcasts it as a canonically signed retained MQTT v5.0 message.</summary>
   public async ValueTask<Result<IFxRateSnapshot, MoneyError>> PublishSnapshotAsync(
      IFxRateSnapshot snapshot,
      string? actorId = null,
      CancellationToken ct = default)
   {
      ArgumentNullException.ThrowIfNull(snapshot);
      ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

      var localPublish = await _store.PublishAsync(snapshot, actorId, ct).ConfigureAwait(false);

      if (localPublish.Failed)
      {
         return localPublish;
      }

      await BroadcastSnapshotAsync(snapshot, actorId, ct).ConfigureAwait(false);
      return localPublish;
   }

   /// <summary>Broadcasts an already-created <paramref name="snapshot"/> to the MQTT broker with canonical HMAC signing.</summary>
   public async ValueTask BroadcastSnapshotAsync(
      IFxRateSnapshot snapshot,
      string? actorId = null,
      CancellationToken ct = default)
   {
      ArgumentNullException.ThrowIfNull(snapshot);
      ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

      var ratesSpan = snapshot.Rates;

      if (string.IsNullOrWhiteSpace(snapshot.SnapshotId)
          || string.IsNullOrWhiteSpace(snapshot.Source)
          || snapshot.Version <= 0
          || snapshot.ExpiresAtUtc.UtcTicks <= snapshot.AsOfUtc.UtcTicks
          || ratesSpan.IsEmpty)
      {
         throw new ArgumentException("Snapshot metadata or rates are invalid for broadcast.", nameof(snapshot));
      }

      var wireRates = new FxSnapshotWireRate[ratesSpan.Length];

      for (var i = 0; i < ratesSpan.Length; i++)
      {
         var r = ratesSpan[i];

         if (!r.IsValid)
         {
            throw new ArgumentException("Snapshot contains an invalid FX rate entry.", nameof(snapshot));
         }

         wireRates[i] = new FxSnapshotWireRate(r.BaseCurrency, r.QuoteCurrency, r.Rate);
      }

      var wirePayload = new FxSnapshotWirePayload(
         snapshot.SnapshotId,
         snapshot.Version,
         snapshot.Source,
         snapshot.AsOfUtc,
         snapshot.ExpiresAtUtc,
         snapshot.PivotCurrency,
         snapshot.FingerprintSha256Hex,
         wireRates);

      var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(wirePayload, MqttFxJsonContext.Default.FxSnapshotWirePayload);
      var timestampMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
      var ttlSeconds = _options.MessageExpirySeconds;

      Span<byte> nonceRaw = stackalloc byte[16];
      Span<byte> nonceHex = stackalloc byte[32];
      RandomNumberGenerator.Fill(nonceRaw);
      Convert.TryToHexStringLower(nonceRaw, nonceHex, out _);

      var publishOptions = new PublishOptions(512)
      {
         TopicUtf8Bytes = _snapshotTopicUtf8,
         Payload = new ReadOnlySequence<byte>(payloadBytes),
         QualityOfService = _options.QualityOfService,
         Retain = true,
         MessageExpiryInterval = ttlSeconds,
         PayloadFormat = PayloadFormat.CharacterData,
         ContentTypeUtf8Bytes = JsonContentTypeUtf8
      };

      publishOptions.UserProperties.Add(HeaderNodeUtf8, _nodeIdUtf8);

      var actorUtf8 = string.IsNullOrEmpty(actorId) ? [] : Encoding.UTF8.GetBytes(actorId);

      if (actorUtf8.Length > 0)
      {
         publishOptions.UserProperties.Add(HeaderActorUtf8, actorUtf8);
      }

      Span<byte> tsUtf8 = stackalloc byte[24];
      timestampMs.TryFormat(tsUtf8, out var tsLen, provider: CultureInfo.InvariantCulture);
      publishOptions.UserProperties.Add(_timestampHeaderUtf8, tsUtf8[..tsLen]);

      Span<byte> ttlUtf8 = stackalloc byte[16];
      ttlSeconds.TryFormat(ttlUtf8, out var ttlLen, provider: CultureInfo.InvariantCulture);
      publishOptions.UserProperties.Add(_ttlHeaderUtf8, ttlUtf8[..ttlLen]);

      publishOptions.UserProperties.Add(_nonceHeaderUtf8, nonceHex);

      AppendSignatureIfConfigured(publishOptions, true, ttlSeconds, timestampMs, nonceHex, _nodeIdUtf8, actorUtf8, payloadBytes);

      var publishResult = await _client.PublishAsync(publishOptions, ct).ConfigureAwait(false);

      if (publishResult.Failed || publishResult.Success.ReasonCode >= PubAckReasonCode.UnspecifiedError)
      {
         throw new InvalidOperationException($"Failed to publish FX snapshot '{snapshot.SnapshotId}' to MQTT topic '{_snapshotTopic}'.");
      }

      Interlocked.Increment(ref _totalPublished);
      LogSnapshotPublished(_logger, snapshot.SnapshotId, snapshot.Version, _snapshotTopic);
   }

   /// <inheritdoc />
   public void Dispose()
      => DisposeAsync().AsTask().GetAwaiter().GetResult();

   /// <inheritdoc />
   public async ValueTask DisposeAsync()
   {
      if (Interlocked.Exchange(ref _disposed, 1) != 0)
      {
         return;
      }

      IDisposable? registration;
      bool wasSubscribed;

      lock (_stateLock)
      {
         registration = _handlerRegistration;
         _handlerRegistration = null;
         wasSubscribed = _subscribed;
         _subscribed = false;
      }

      try
      {
         registration?.Dispose();

         if (wasSubscribed)
         {
            await TryUnsubscribeQuietlyAsync().ConfigureAwait(false);
         }
      }
      finally
      {
         lock (_keyLock)
         {
            if (_hmacKey is not null)
            {
               CryptographicOperations.ZeroMemory(_hmacKey);
            }
         }
      }
   }

   private async ValueTask TryUnsubscribeQuietlyAsync()
   {
      if (!_client.IsConnected)
      {
         return;
      }

      try
      {
         var unsubOptions = UnsubscribeOptions.Create()
            .WithTopicFilter(_snapshotTopic)
            .Build();

         await _client.UnsubscribeAsync(unsubOptions).ConfigureAwait(false);
      }
      catch
      {
         // ignored
      }
   }

   private void AppendSignatureIfConfigured(
      PublishOptions options,
      bool retain,
      uint ttlSeconds,
      long timestampMs,
      ReadOnlySpan<byte> nonceUtf8,
      ReadOnlySpan<byte> originNodeUtf8,
      ReadOnlySpan<byte> actorUtf8,
      ReadOnlySpan<byte> payloadUtf8)
   {
      if (_hmacKey is null)
      {
         return;
      }

      Span<byte> sig = stackalloc byte[MqttFxCanonicalSignature.SignatureUtf8Length];

      try
      {
         lock (_keyLock)
         {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            MqttFxCanonicalSignature.WriteSignatureUtf8(
               _snapshotTopicUtf8,
               retain,
               ttlSeconds,
               timestampMs,
               nonceUtf8,
               originNodeUtf8,
               actorUtf8,
               payloadUtf8,
               _hmacKey,
               sig);
         }

         options.UserProperties.Add(_signatureHeaderUtf8, sig);
      }
      finally
      {
         CryptographicOperations.ZeroMemory(sig);
      }
   }

   private async ValueTask HandleIncomingMessageAsync(MessageReceiveContext context, CancellationToken ct)
   {
      if (Volatile.Read(ref _disposed) != 0)
      {
         return;
      }

      var message = context.Message;

      if (!string.Equals(message.Topic, _snapshotTopic, StringComparison.Ordinal))
      {
         return;
      }

      if (_options.RequireRetainedFlag && !message.Retain)
      {
         await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot message did not carry required Retain flag.", ct).ConfigureAwait(false);
         return;
      }

      if (!MqttFxCanonicalSignature.TryGetSingleUserPropertyString(message.UserProperties, _timestampHeaderUtf8, out var tsText, out var tsDup)
          || tsDup
          || !long.TryParse(tsText, NumberStyles.None, CultureInfo.InvariantCulture, out var timestampMs)
          || timestampMs <= 0)
      {
         await RejectAsync(MoneyErrorCode.ReplayDetected, "Incoming FX snapshot message had missing, duplicate, or malformed timestamp header.", ct).ConfigureAwait(false);
         return;
      }

      if (!MqttFxCanonicalSignature.TryGetSingleUserPropertyString(message.UserProperties, _ttlHeaderUtf8, out var ttlText, out var ttlDup)
          || ttlDup
          || !uint.TryParse(ttlText, NumberStyles.None, CultureInfo.InvariantCulture, out var declaredTtlSeconds)
          || declaredTtlSeconds == 0)
      {
         await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot message had missing, duplicate, or invalid TTL header.", ct).ConfigureAwait(false);
         return;
      }

      if (message.MessageExpiryInterval == 0 || message.MessageExpiryInterval > declaredTtlSeconds)
      {
         await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot MQTT MessageExpiryInterval violated declared signed TTL.", ct).ConfigureAwait(false);
         return;
      }

      if (!MqttFxCanonicalSignature.TryGetSingleUserPropertyValue(message.UserProperties, _nonceHeaderUtf8, out var nonceBytes, out var nonceDup)
          || nonceDup
          || nonceBytes.Length is < 16 or > 128
          || !Utf8.IsValid(nonceBytes.Span))
      {
         await RejectAsync(MoneyErrorCode.ReplayDetected, "Incoming FX snapshot message had missing, duplicate, or invalid nonce header.", ct).ConfigureAwait(false);
         return;
      }

      var hasNodeHeader = MqttFxCanonicalSignature.TryGetSingleUserPropertyValue(message.UserProperties, HeaderNodeUtf8, out var originNodeBytes, out var nodeDup);

      if (nodeDup)
      {
         await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot message had duplicate node header.", ct).ConfigureAwait(false);
         return;
      }

      var hasActorHeader = MqttFxCanonicalSignature.TryGetSingleUserPropertyValue(message.UserProperties, HeaderActorUtf8, out var actorBytes, out var actorDup);

      if (actorDup)
      {
         await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot message had duplicate actor header.", ct).ConfigureAwait(false);
         return;
      }

      if (_hmacKey is not null)
      {
         if (!MqttFxCanonicalSignature.TryGetSingleUserPropertyValue(message.UserProperties, _signatureHeaderUtf8, out var candidateSig, out var sigDup)
             || sigDup)
         {
            await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot message had missing or duplicate HMAC signature header.", ct).ConfigureAwait(false);
            return;
         }

         bool verified;

         lock (_keyLock)
         {
            if (Volatile.Read(ref _disposed) != 0)
            {
               return;
            }

            verified = MqttFxCanonicalSignature.VerifySignature(
               message.Topic.AsSpan(),
               message.Retain,
               declaredTtlSeconds,
               timestampMs,
               nonceBytes.Span,
               hasNodeHeader ? originNodeBytes.Span : [],
               hasActorHeader ? actorBytes.Span : [],
               message.Payload.Span,
               candidateSig.Span,
               _hmacKey);
         }

         if (!verified)
         {
            await RejectAsync(MoneyErrorCode.SignatureInvalid, "Incoming FX snapshot failed canonical HMAC-SHA256 verification.", ct).ConfigureAwait(false);
            return;
         }
      }

      var originNode = hasNodeHeader ? Encoding.UTF8.GetString(originNodeBytes.Span) : null;

      if (string.Equals(originNode, _options.NodeId, StringComparison.Ordinal))
      {
         return;
      }

      var nowUtcMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
      var maxSkewMs = (long)_options.MaxClockSkew.TotalMilliseconds;
      var ttlMs = (long)declaredTtlSeconds * 1000L;

      if (timestampMs > long.MaxValue - ttlMs)
      {
         await RejectAsync(MoneyErrorCode.ReplayDetected, "Incoming FX snapshot message timestamp overflowed valid expiry window.", ct).ConfigureAwait(false);
         return;
      }

      var expiresAtMs = timestampMs + ttlMs;

      if ((Int128)timestampMs - nowUtcMs > maxSkewMs || nowUtcMs >= expiresAtMs)
      {
         await RejectAsync(MoneyErrorCode.ReplayDetected, "Incoming FX snapshot message timestamp fell outside valid TTL or clock-skew window.", ct).ConfigureAwait(false);
         return;
      }

      var nonceKey = Encoding.UTF8.GetString(nonceBytes.Span);

      if (!_replayCache.TryAccept(nonceKey, timestampMs, expiresAtMs, nowUtcMs, out var nonceGeneration))
      {
         await RejectAsync(MoneyErrorCode.ReplayDetected, "Incoming FX snapshot nonce was rejected by replay protection.", ct).ConfigureAwait(false);
         return;
      }

      FxSnapshotWirePayload? wire;

      try
      {
         wire = JsonSerializer.Deserialize(message.Payload.Span, MqttFxJsonContext.Default.FxSnapshotWirePayload);
      }
      catch (JsonException)
      {
         _replayCache.Rollback(nonceKey, nonceGeneration);
         await RejectAsync(MoneyErrorCode.FxSnapshotInvalid, "Incoming FX snapshot JSON payload was malformed.", ct).ConfigureAwait(false);
         return;
      }

      if (wire is null || wire.Rates is null)
      {
         _replayCache.Rollback(nonceKey, nonceGeneration);
         await RejectAsync(MoneyErrorCode.FxSnapshotInvalid, "Incoming FX snapshot payload was empty.", ct).ConfigureAwait(false);
         return;
      }

      var builder = FxRateSnapshot.CreateBuilder(
         wire.SnapshotId,
         wire.Version,
         wire.Source,
         wire.AsOfUtc,
         wire.ExpiresAtUtc,
         wire.PivotCurrency);

      for (var i = 0; i < wire.Rates.Length; i++)
      {
         var r = wire.Rates[i];

         if (r is null)
         {
            _replayCache.Rollback(nonceKey, nonceGeneration);
            await RejectAsync(MoneyErrorCode.FxSnapshotInvalid, "Incoming FX snapshot payload contained a null rate entry.", ct).ConfigureAwait(false);
            return;
         }

         builder.AddRate(r.BaseCurrency, r.QuoteCurrency, r.Rate);
      }

      var built = builder.TryBuild();

      if (built.Failed)
      {
         _replayCache.Rollback(nonceKey, nonceGeneration);
         await RejectAsync(built.Error.Code, built.Error.Message, ct).ConfigureAwait(false);
         return;
      }

      var snapshot = built.Success;

      if (!MqttFxCanonicalSignature.FixedTimeEqualsAscii(snapshot.FingerprintSha256Hex, wire.FingerprintSha256Hex))
      {
         _replayCache.Rollback(nonceKey, nonceGeneration);
         await RejectAsync(MoneyErrorCode.SignatureInvalid, "Reconstructed FX snapshot fingerprint did not match wire fingerprint.", ct).ConfigureAwait(false);
         return;
      }

      var actorId = hasActorHeader ? Encoding.UTF8.GetString(actorBytes.Span) : null;
      Result<IFxRateSnapshot, MoneyError> publishOutcome;

      try
      {
         publishOutcome = await _store.PublishAsync(snapshot, actorId ?? $"mqtt:{originNode ?? "remote"}", ct).ConfigureAwait(false);
      }
      catch
      {
         _replayCache.Rollback(nonceKey, nonceGeneration);
         throw;
      }

      if (publishOutcome.Failed)
      {
         if (publishOutcome.Error.Code != MoneyErrorCode.FxVersionRegression)
         {
            _replayCache.Rollback(nonceKey, nonceGeneration);
         }

         await RejectAsync(publishOutcome.Error.Code, publishOutcome.Error.Message, ct).ConfigureAwait(false);
         return;
      }

      Interlocked.Increment(ref _totalApplied);
      LogSnapshotApplied(_logger, snapshot.SnapshotId, snapshot.Version, originNode ?? "remote");

      try
      {
         SnapshotApplied?.Invoke(snapshot);
      }
      catch
      {
         // ignored
      }
   }

   private async ValueTask RejectAsync(MoneyErrorCode code, string reason, CancellationToken ct)
   {
      Interlocked.Increment(ref _totalRejected);
      LogSnapshotRejected(_logger, code.ToFastString(), reason);

      if (!_dispatcher.HasObservers)
      {
         return;
      }

      await _dispatcher.DispatchAsync(
         new MoneyEvent(
            TimestampUtc: _timeProvider.GetUtcNow(),
            Operation: MoneyOperationKind.FxClusterSyncRejected,
            Succeeded: false,
            ErrorCode: code,
            ErrorMessage: reason,
            Detail: _snapshotTopic),
         ct).ConfigureAwait(false);
   }
}
