using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Observers;

namespace Beskar.Money.Fx;

/// <summary>
/// Lock-free read, bounded-history in-memory FX rate snapshot store enforcing monotonic version progression.
/// </summary>
public sealed class InMemoryFxRateStore : IMutableFxRateStore
{
   private readonly Lock _publishLock = new();
   private readonly ConcurrentDictionary<string, IFxRateSnapshot> _history = new(StringComparer.Ordinal);
   private readonly Queue<(string SnapshotId, long Version)> _evictionOrder = new();
   private readonly int _maxRetainedSnapshots;
   private readonly TimeProvider _timeProvider;
   private readonly MoneyObserverDispatcher _dispatcher;

   private IFxRateSnapshot? _current;

   /// <summary>Initializes a new <see cref="InMemoryFxRateStore"/>.</summary>
   public InMemoryFxRateStore(
      int maxRetainedSnapshots = 128,
      TimeProvider? timeProvider = null,
      MoneyObserverDispatcher? dispatcher = null)
   {
      if (maxRetainedSnapshots < 1)
      {
         throw new ArgumentOutOfRangeException(nameof(maxRetainedSnapshots), "MaxRetainedSnapshots must be at least 1.");
      }

      _maxRetainedSnapshots = maxRetainedSnapshots;
      _timeProvider = timeProvider ?? TimeProvider.System;
      _dispatcher = dispatcher ?? new MoneyObserverDispatcher();
   }

   /// <inheritdoc />
   public IFxRateSnapshot? GetCurrentSnapshot() => Volatile.Read(ref _current);

   /// <inheritdoc />
   public bool TryGetSnapshot(string snapshotId, [NotNullWhen(true)] out IFxRateSnapshot? snapshot)
   {
      if (string.IsNullOrEmpty(snapshotId))
      {
         snapshot = null;
         return false;
      }

      return _history.TryGetValue(snapshotId, out snapshot);
   }

   /// <inheritdoc />
   public async ValueTask<Result<IFxRateSnapshot, MoneyError>> PublishAsync(
      IFxRateSnapshot snapshot,
      string? actorId = null,
      CancellationToken ct = default)
   {
      ArgumentNullException.ThrowIfNull(snapshot);

      var validationError = ValidateSnapshot(snapshot);

      if (validationError.HasValue)
      {
         if (_dispatcher.HasObservers)
         {
            await _dispatcher.DispatchAsync(
               new MoneyEvent(
                  TimestampUtc: _timeProvider.GetUtcNow(),
                  Operation: MoneyOperationKind.FxSnapshotPublished,
                  Succeeded: false,
                  ErrorCode: validationError.Value.Code,
                  ErrorMessage: validationError.Value.Message,
                  SnapshotId: snapshot.SnapshotId,
                  SnapshotVersion: snapshot.Version,
                  SnapshotFingerprint: snapshot.FingerprintSha256Hex,
                  ActorId: actorId),
               ct).ConfigureAwait(false);
         }

         return new Result<IFxRateSnapshot, MoneyError>(validationError.Value);
      }

      MoneyError? failure = null;

      lock (_publishLock)
      {
         var current = _current;

         if (current is not null && snapshot.Version <= current.Version)
         {
            failure = MoneyError.Create(
               MoneyErrorCode.FxVersionRegression,
               $"Incoming FX snapshot version {snapshot.Version.ToString(CultureInfo.InvariantCulture)} is not newer than active version {current.Version.ToString(CultureInfo.InvariantCulture)}.");
         }
         else
         {
            Volatile.Write(ref _current, snapshot);
            _history[snapshot.SnapshotId] = snapshot;
            _evictionOrder.Enqueue((snapshot.SnapshotId, snapshot.Version));

            while (_history.Count > _maxRetainedSnapshots && _evictionOrder.TryDequeue(out var oldest))
            {
               if (_history.TryGetValue(oldest.SnapshotId, out var existing)
                   && existing.Version == oldest.Version
                   && !ReferenceEquals(existing, snapshot))
               {
                  _history.TryRemove(oldest.SnapshotId, out _);
               }
            }

            while (_evictionOrder.Count > _maxRetainedSnapshots * 2 && _evictionOrder.TryPeek(out var head))
            {
               if (_history.TryGetValue(head.SnapshotId, out var live) && live.Version == head.Version)
               {
                  break;
               }

               _evictionOrder.Dequeue();
            }
         }
      }

      if (failure.HasValue)
      {
         if (_dispatcher.HasObservers)
         {
            await _dispatcher.DispatchAsync(
               new MoneyEvent(
                  TimestampUtc: _timeProvider.GetUtcNow(),
                  Operation: MoneyOperationKind.FxSnapshotPublished,
                  Succeeded: false,
                  ErrorCode: failure.Value.Code,
                  ErrorMessage: failure.Value.Message,
                  SnapshotId: snapshot.SnapshotId,
                  SnapshotVersion: snapshot.Version,
                  SnapshotFingerprint: snapshot.FingerprintSha256Hex,
                  ActorId: actorId),
               ct).ConfigureAwait(false);
         }

         return new Result<IFxRateSnapshot, MoneyError>(failure.Value);
      }

      if (_dispatcher.HasObservers)
      {
         await _dispatcher.DispatchAsync(
            new MoneyEvent(
               TimestampUtc: _timeProvider.GetUtcNow(),
               Operation: MoneyOperationKind.FxSnapshotPublished,
               Succeeded: true,
               SnapshotId: snapshot.SnapshotId,
               SnapshotVersion: snapshot.Version,
               SnapshotFingerprint: snapshot.FingerprintSha256Hex,
               ActorId: actorId,
               Detail: snapshot.Source),
            ct).ConfigureAwait(false);
      }

      return new Result<IFxRateSnapshot, MoneyError>(snapshot);
   }

   private static MoneyError? ValidateSnapshot(IFxRateSnapshot snapshot)
   {
      if (string.IsNullOrWhiteSpace(snapshot.SnapshotId))
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot SnapshotId cannot be empty.");
      }

      if (snapshot.Version <= 0)
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot Version must be strictly positive.");
      }

      if (snapshot.ExpiresAtUtc.UtcTicks <= snapshot.AsOfUtc.UtcTicks)
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot ExpiresAtUtc must be strictly later than AsOfUtc.");
      }

      if (snapshot.Count <= 0)
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot must contain at least one rate.");
      }

      return null;
   }
}
