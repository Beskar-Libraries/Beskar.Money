using Beskar.Money.Contracts.Enums;

namespace Beskar.Money.Mqtt.Serialization;

/// <summary>
/// Wire DTO representing a single directional FX quote inside an MQTT snapshot payload.
/// </summary>
public sealed record FxSnapshotWireRate(
   CurrencyCode BaseCurrency,
   CurrencyCode QuoteCurrency,
   decimal Rate);
