using Microsoft.Extensions.Logging;

namespace Beskar.Money.Mqtt.Sync;

public sealed partial class MqttFxRateClusterSync
{
   [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Published FX snapshot '{SnapshotId}' (v{Version}) to MQTT topic '{Topic}'.")]
   private static partial void LogSnapshotPublished(ILogger logger, string snapshotId, long version, string topic);

   [LoggerMessage(EventId = 1002, Level = LogLevel.Information, Message = "Applied remote FX snapshot '{SnapshotId}' (v{Version}) from node '{OriginNode}'.")]
   private static partial void LogSnapshotApplied(ILogger logger, string snapshotId, long version, string originNode);

   [LoggerMessage(EventId = 1003, Level = LogLevel.Warning, Message = "Rejected incoming MQTT FX snapshot ({ErrorCode}): {Reason}")]
   private static partial void LogSnapshotRejected(ILogger logger, string errorCode, string reason);
}
