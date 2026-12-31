using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Mqtt.Serialization;

/// <summary>
/// Wire DTO serializing an immutable <c>FxRateSnapshot</c> over MQTT v5.0 JSON payloads.
/// </summary>
public sealed record FxSnapshotWirePayload(
   string SnapshotId,
   long Version,
   string Source,
   DateTimeOffset AsOfUtc,
   DateTimeOffset ExpiresAtUtc,
   CurrencyCode PivotCurrency,
   string FingerprintSha256Hex,
   FxSnapshotWireRate[] Rates);
