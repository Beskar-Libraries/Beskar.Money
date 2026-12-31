using Beskar.Mqtt.Protocol.Enums;

namespace Beskar.Money.Mqtt.Options;

/// <summary>
/// Configuration options for replicating immutable <c>Beskar.Money</c> FX rate snapshots over MQTT v5.0.
/// </summary>
public sealed class MqttFxRateSyncOptions
{
   /// <summary>Gets or sets the base MQTT topic prefix (default <c>beskar/money</c>).</summary>
   public string TopicPrefix { get; set; } = "beskar/money";

   /// <summary>Gets or sets the logical cluster namespace segment (default <c>default</c>).</summary>
   public string Namespace { get; set; } = "default";

   /// <summary>Gets or sets the unique node identifier used to suppress self-echoes.</summary>
   public string NodeId { get; set; } = Environment.MachineName;

   /// <summary>Gets or sets the shared HMAC-SHA256 key bytes (minimum 16 bytes; 32 bytes recommended; cloned safely per synchronizer).</summary>
   public byte[]? HmacKey { get; set; }

   /// <summary>Gets or sets whether unsigned MQTT sync is explicitly permitted when <see cref="HmacKey"/> is not configured (default <see langword="false"/>, fail closed).</summary>
   public bool AllowUnsignedMessages { get; set; }

   /// <summary>Gets or sets the MQTT QoS level (default <see cref="QualityOfServiceType.AtLeastOnce"/>).</summary>
   public QualityOfServiceType QualityOfService { get; set; } = QualityOfServiceType.AtLeastOnce;

   /// <summary>Gets or sets whether incoming remote snapshots should be applied to the local store.</summary>
   public bool ApplyRemoteSnapshots { get; set; } = true;

   /// <summary>Gets or sets whether incoming FX snapshot messages must carry the MQTT <c>Retain</c> flag.</summary>
   public bool RequireRetainedFlag { get; set; } = true;

   /// <summary>Gets or sets the MQTT v5.0 message expiry interval in seconds (default 3600 seconds).</summary>
   public uint MessageExpirySeconds { get; set; } = 3600;

   /// <summary>Gets or sets the maximum accepted clock skew for incoming signed timestamps (default 2 minutes).</summary>
   public TimeSpan MaxClockSkew { get; set; } = TimeSpan.FromMinutes(2);

   /// <summary>Gets or sets the maximum number of active nonces tracked by the fail-closed replay cache (default 4096).</summary>
   public int MaxReplayCacheSize { get; set; } = 4096;

   /// <summary>Gets or sets the MQTT User Property name for the canonical HMAC-SHA256 signature.</summary>
   public string SignatureHeaderName { get; set; } = "money.sig";

   /// <summary>Gets or sets the MQTT User Property name for the Unix-millisecond publish timestamp.</summary>
   public string TimestampHeaderName { get; set; } = "money.ts";

   /// <summary>Gets or sets the MQTT User Property name for the replay-protection nonce.</summary>
   public string NonceHeaderName { get; set; } = "money.nonce";

   /// <summary>Gets or sets the MQTT User Property name for the canonically bound TTL in seconds.</summary>
   public string TtlHeaderName { get; set; } = "money.ttl";

   /// <summary>Creates a defensive copy with freshly cloned key material so multiple DI builds never share mutable key buffers.</summary>
   public MqttFxRateSyncOptions Clone()
      => new()
      {
         TopicPrefix = TopicPrefix,
         Namespace = Namespace,
         NodeId = NodeId,
         HmacKey = HmacKey is null ? null : [.. HmacKey],
         AllowUnsignedMessages = AllowUnsignedMessages,
         QualityOfService = QualityOfService,
         ApplyRemoteSnapshots = ApplyRemoteSnapshots,
         RequireRetainedFlag = RequireRetainedFlag,
         MessageExpirySeconds = MessageExpirySeconds,
         MaxClockSkew = MaxClockSkew,
         MaxReplayCacheSize = MaxReplayCacheSize,
         SignatureHeaderName = SignatureHeaderName,
         TimestampHeaderName = TimestampHeaderName,
         NonceHeaderName = NonceHeaderName,
         TtlHeaderName = TtlHeaderName
      };

   internal void Validate()
   {
      ArgumentException.ThrowIfNullOrWhiteSpace(TopicPrefix);
      ArgumentException.ThrowIfNullOrWhiteSpace(Namespace);
      ArgumentException.ThrowIfNullOrWhiteSpace(NodeId);
      ArgumentException.ThrowIfNullOrWhiteSpace(SignatureHeaderName);
      ArgumentException.ThrowIfNullOrWhiteSpace(TimestampHeaderName);
      ArgumentException.ThrowIfNullOrWhiteSpace(NonceHeaderName);
      ArgumentException.ThrowIfNullOrWhiteSpace(TtlHeaderName);

      if (ContainsMqttWildcardOrNull(TopicPrefix) || ContainsMqttWildcardOrNull(Namespace))
      {
         throw new ArgumentException("TopicPrefix and Namespace cannot contain MQTT wildcard characters ('+', '#') or NUL.", nameof(TopicPrefix));
      }

      var prefix = TopicPrefix.TrimEnd('/');
      var ns = Namespace.Trim('/');

      if (string.IsNullOrWhiteSpace(prefix) || string.IsNullOrWhiteSpace(ns))
      {
         throw new ArgumentException("TopicPrefix and Namespace must contain non-slash characters.", nameof(TopicPrefix));
      }

      if (MessageExpirySeconds == 0)
      {
         throw new ArgumentOutOfRangeException(nameof(MessageExpirySeconds), "MessageExpirySeconds must be strictly greater than zero.");
      }

      if (MaxClockSkew < TimeSpan.Zero)
      {
         throw new ArgumentOutOfRangeException(nameof(MaxClockSkew), "MaxClockSkew cannot be negative.");
      }

      if (MaxReplayCacheSize < 1)
      {
         throw new ArgumentOutOfRangeException(nameof(MaxReplayCacheSize), "MaxReplayCacheSize must be at least 1.");
      }

      if (AreDuplicateHeaders(SignatureHeaderName, TimestampHeaderName, NonceHeaderName, TtlHeaderName))
      {
         throw new ArgumentException("MQTT sync header names must be distinct (case-insensitive).", nameof(SignatureHeaderName));
      }

      if (HmacKey is { Length: > 0 } key)
      {
         if (key.Length < 16)
         {
            throw new ArgumentException("HmacKey must be at least 16 bytes (128 bits); 32 bytes recommended.", nameof(HmacKey));
         }
      }
      else if (!AllowUnsignedMessages)
      {
         throw new ArgumentException("HmacKey must be configured unless AllowUnsignedMessages is explicitly enabled.", nameof(HmacKey));
      }
   }

   private static bool ContainsMqttWildcardOrNull(string value)
   {
      for (var i = 0; i < value.Length; i++)
      {
         if (value[i] is '+' or '#' or '\0')
         {
            return true;
         }
      }

      return false;
   }

   private static bool AreDuplicateHeaders(string h1, string h2, string h3, string h4)
      => string.Equals(h1, h2, StringComparison.OrdinalIgnoreCase)
         || string.Equals(h1, h3, StringComparison.OrdinalIgnoreCase)
         || string.Equals(h1, h4, StringComparison.OrdinalIgnoreCase)
         || string.Equals(h2, h3, StringComparison.OrdinalIgnoreCase)
         || string.Equals(h2, h4, StringComparison.OrdinalIgnoreCase)
         || string.Equals(h3, h4, StringComparison.OrdinalIgnoreCase);
}
