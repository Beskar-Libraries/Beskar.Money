using System.Globalization;
using Beskar.Audit.Contracts.Enums;
using Beskar.Audit.Contracts.Interfaces;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Audit;

/// <summary>
/// Monetary observer forwarding FX snapshot publications, conversions, allocations, and security rejections
/// into the tamper-evident <c>Beskar.Audit</c> SHA-256 hash-chained log.
/// </summary>
public sealed class BeskarAuditMoneyObserver : IMoneyObserver
{
   private const int MaxSanitizedFieldLength = 512;
   private static readonly TimeSpan AuditGraceTimeout = TimeSpan.FromSeconds(5);

   private readonly IAuditRecorder _recorder;
   private readonly bool _recordConversions;

   /// <summary>Initializes a new <see cref="BeskarAuditMoneyObserver"/>.</summary>
   public BeskarAuditMoneyObserver(IAuditRecorder recorder, bool recordConversions = false)
   {
      ArgumentNullException.ThrowIfNull(recorder);
      _recorder = recorder;
      _recordConversions = recordConversions;
   }

   /// <inheritdoc />
   public async ValueTask OnEventAsync(MoneyEvent moneyEvent, CancellationToken ct = default)
   {
      ArgumentNullException.ThrowIfNull(moneyEvent);

      var severity = ClassifySeverity(moneyEvent);

      if (!_recordConversions
          && moneyEvent.Succeeded
          && severity == AuditSeverity.Info
          && moneyEvent.Operation == MoneyOperationKind.FxConversion)
      {
         return;
      }

      var eventCode = GetEventCode(moneyEvent.Operation);
      var sanitizedSnapshotId = string.IsNullOrWhiteSpace(moneyEvent.SnapshotId)
         ? string.Empty
         : SanitizeField(moneyEvent.SnapshotId, 128);
      var snapshotId = string.IsNullOrWhiteSpace(sanitizedSnapshotId) ? "none" : sanitizedSnapshotId;

      var sanitizedActorId = string.IsNullOrWhiteSpace(moneyEvent.ActorId)
         ? null
         : SanitizeField(moneyEvent.ActorId, 256);
      var actorId = string.IsNullOrWhiteSpace(sanitizedActorId) ? null : sanitizedActorId;

      try
      {
         using var auditCts = new CancellationTokenSource(AuditGraceTimeout);

         await _recorder.RecordRawAsync(
            eventCode: eventCode,
            scopeType: "money",
            scopeId: snapshotId,
            actorId: actorId,
            targetId: snapshotId,
            fields: (ref fields) =>
            {
               fields.Add("operation", moneyEvent.Operation.ToFastString());
               fields.Add("succeeded", moneyEvent.Succeeded);
               fields.Add("event_timestamp_utc", moneyEvent.TimestampUtc.ToString("O", CultureInfo.InvariantCulture));

               if (moneyEvent.SourceCurrency != CurrencyCode.None)
               {
                  fields.Add("source_currency", moneyEvent.SourceCurrency.ToFastString());
                  fields.Add("source_minor_units", moneyEvent.SourceMinorUnits);
               }

               if (moneyEvent.TargetCurrency != CurrencyCode.None)
               {
                  fields.Add("target_currency", moneyEvent.TargetCurrency.ToFastString());
                  fields.Add("target_minor_units", moneyEvent.TargetMinorUnits);
               }

               if (!string.IsNullOrWhiteSpace(sanitizedSnapshotId))
               {
                  fields.Add("snapshot_id", snapshotId);
                  fields.Add("snapshot_version", moneyEvent.SnapshotVersion);
               }

               if (!string.IsNullOrEmpty(moneyEvent.SnapshotFingerprint))
               {
                  var sanitizedFingerprint = SanitizeField(moneyEvent.SnapshotFingerprint, 128);

                  if (!string.IsNullOrWhiteSpace(sanitizedFingerprint))
                  {
                     fields.Add("snapshot_fingerprint", sanitizedFingerprint);
                  }
               }

               if (!string.IsNullOrEmpty(moneyEvent.Detail))
               {
                  var sanitizedDetail = SanitizeField(moneyEvent.Detail, MaxSanitizedFieldLength);

                  if (!string.IsNullOrWhiteSpace(sanitizedDetail))
                  {
                     fields.Add("detail", sanitizedDetail);
                  }
               }

               if (!moneyEvent.Succeeded)
               {
                  fields.Add("error_code", moneyEvent.ErrorCode.ToFastString());

                  if (!string.IsNullOrEmpty(moneyEvent.ErrorMessage))
                  {
                     var sanitizedError = SanitizeField(moneyEvent.ErrorMessage, MaxSanitizedFieldLength);

                     if (!string.IsNullOrWhiteSpace(sanitizedError))
                     {
                        fields.Add("error_message", sanitizedError);
                     }
                  }
               }
            },
            message: moneyEvent.Succeeded
               ? $"Money operation {moneyEvent.Operation.ToFastString()} succeeded (snapshot {snapshotId})."
               : $"Money operation {moneyEvent.Operation.ToFastString()} failed ({moneyEvent.ErrorCode.ToFastString()}).",
            severity: severity,
            category: "money",
            ct: auditCts.Token).ConfigureAwait(false);
      }
      catch
      {
         // ignored
      }
   }

   private static AuditSeverity ClassifySeverity(MoneyEvent moneyEvent)
   {
      if (moneyEvent.Operation == MoneyOperationKind.FxClusterSyncRejected
          || moneyEvent.ErrorCode is MoneyErrorCode.SignatureInvalid
             or MoneyErrorCode.ReplayDetected
             or MoneyErrorCode.FxVersionRegression)
      {
         return AuditSeverity.Security;
      }

      return moneyEvent.Succeeded ? AuditSeverity.Info : AuditSeverity.Warning;
   }

   private static string GetEventCode(MoneyOperationKind operation)
      => operation switch
      {
         MoneyOperationKind.FxSnapshotPublished => "money.fx_snapshot_published",
         MoneyOperationKind.FxConversion => "money.fx_conversion",
         MoneyOperationKind.Allocation => "money.allocation",
         MoneyOperationKind.FxClusterSyncRejected => "money.fx_cluster_sync_rejected",
         _ => "money.unknown"
      };

   private static string SanitizeField(string? value, int maxLength)
   {
      if (string.IsNullOrEmpty(value))
      {
         return string.Empty;
      }

      var len = Math.Min(value.Length, maxLength);

      if (len < value.Length && len > 0 && char.IsHighSurrogate(value[len - 1]))
      {
         len--;
      }

      if (len == 0)
      {
         return string.Empty;
      }

      var needsClean = len < value.Length;

      if (!needsClean)
      {
         for (var i = 0; i < len; i++)
         {
            var ch = value[i];

            if (IsUnsafeAuditChar(ch) || IsUnpairedSurrogate(value, i, len))
            {
               needsClean = true;
               break;
            }
         }
      }

      if (!needsClean)
      {
         return value;
      }

      return string.Create(len, value, static (span, src) =>
      {
         for (var i = 0; i < span.Length; i++)
         {
            var ch = src[i];
            span[i] = IsUnsafeAuditChar(ch) || IsUnpairedSurrogate(src, i, span.Length) ? ' ' : ch;
         }
      });
   }

   private static bool IsUnsafeAuditChar(char ch)
      => ch < 0x20
         || (ch >= 0x7F && ch <= 0x9F)
         || ch is '\u2028' or '\u2029' or '\u200E' or '\u200F' or '\u061C'
         || (ch >= '\u202A' && ch <= '\u202E')
         || (ch >= '\u2066' && ch <= '\u2069');

   private static bool IsUnpairedSurrogate(string source, int index, int length)
   {
      var ch = source[index];

      if (char.IsHighSurrogate(ch))
      {
         return index + 1 >= length || !char.IsLowSurrogate(source[index + 1]);
      }

      if (char.IsLowSurrogate(ch))
      {
         return index == 0 || !char.IsHighSurrogate(source[index - 1]);
      }

      return false;
   }
}
