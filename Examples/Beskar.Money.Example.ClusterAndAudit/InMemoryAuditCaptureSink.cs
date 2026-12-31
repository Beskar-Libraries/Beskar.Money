using System.Collections.Concurrent;
using Beskar.Audit.Contracts.Interfaces;
using Beskar.Audit.Contracts.Models;

namespace Beskar.Money.Example.ClusterAndAudit;

/// <summary>
/// Thread-safe in-memory <see cref="IAuditSink"/> capturing hash-chained audit records for the cluster and audit example.
/// </summary>
public sealed class InMemoryAuditCaptureSink : IAuditSink
{
   private readonly ConcurrentQueue<AuditRecord> _records = new();

   /// <summary>Gets all captured hash-chained audit records.</summary>
   public AuditRecord[] Captured => [.. _records];

   /// <inheritdoc />
   public ValueTask WriteAsync(AuditRecord record, CancellationToken ct = default)
   {
      _records.Enqueue(record);
      return ValueTask.CompletedTask;
   }
}
