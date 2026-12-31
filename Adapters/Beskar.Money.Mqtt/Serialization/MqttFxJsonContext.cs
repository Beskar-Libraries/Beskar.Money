using System.Text.Json.Serialization;

namespace Beskar.Money.Mqtt.Serialization;

/// <summary>
/// Source-generated NativeAOT JSON context for <c>Beskar.Money.Mqtt</c> wire payloads.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(FxSnapshotWirePayload))]
[JsonSerializable(typeof(FxSnapshotWireRate))]
internal sealed partial class MqttFxJsonContext : JsonSerializerContext
{
}
