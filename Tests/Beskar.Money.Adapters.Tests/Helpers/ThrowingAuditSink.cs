using Beskar.Audit.Contracts.Interfaces;
using Beskar.Audit.Contracts.Models;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class ThrowingAuditSink : IAuditSink
{
   public ValueTask WriteAsync(AuditRecord record, CancellationToken ct = default)
      => throw new InvalidOperationException("Simulated audit sink failure.");
}
