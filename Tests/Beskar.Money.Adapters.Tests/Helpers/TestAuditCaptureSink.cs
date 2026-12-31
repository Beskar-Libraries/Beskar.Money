using System.Collections.Concurrent;
using Beskar.Audit.Contracts.Interfaces;
using Beskar.Audit.Contracts.Models;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class TestAuditCaptureSink : IAuditSink
{
   private readonly ConcurrentQueue<AuditRecord> _records = new();

   public AuditRecord[] Records => [.. _records];

   public ValueTask WriteAsync(AuditRecord record, CancellationToken ct = default)
   {
      _records.Enqueue(record);
      return ValueTask.CompletedTask;
   }
}
