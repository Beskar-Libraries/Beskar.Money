using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Beskar.Memory.Results;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Contracts.Registry;
using Beskar.Money.Observers;

namespace Beskar.Money.Fx;

/// <summary>
/// Lock-free read, bounded-history in-memory FX rate snapshot store enforcing monotonic version progression.
/// </summary>
public sealed class InMemoryFxRateStore : IMutableFxRateStore
{
   private readonly Lock _publishLock = new();
   private readonly ConcurrentDictionary<string, IFxRateSnapshot> _history = new(StringComparer.Ordinal);
   private readonly LinkedList<string> _evictionList = new();
   private readonly Dictionary<string, LinkedListNode<string>> _evictionNodes = new(StringComparer.Ordinal);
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
            _history[snapshot.SnapshotId] = snapshot;

            if (_evictionNodes.TryGetValue(snapshot.SnapshotId, out var existingNode))
            {
               _evictionList.Remove(existingNode);
               _evictionList.AddLast(existingNode);
            }
            else
            {
               var node = _evictionList.AddLast(snapshot.SnapshotId);
               _evictionNodes[snapshot.SnapshotId] = node;
            }

            Volatile.Write(ref _current, snapshot);

            while (_evictionList.Count > _maxRetainedSnapshots && _evictionList.First is { } oldestNode)
            {
               if (string.Equals(oldestNode.Value, snapshot.SnapshotId, StringComparison.Ordinal))
               {
                  break;
               }

               _evictionList.RemoveFirst();
               _evictionNodes.Remove(oldestNode.Value);
               _history.TryRemove(oldestNode.Value, out _);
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

      if (snapshot is FxRateSnapshot)
      {
         return null;
      }

      if (string.IsNullOrWhiteSpace(snapshot.Source))
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot Source cannot be empty.");
      }

      if (string.IsNullOrWhiteSpace(snapshot.FingerprintSha256Hex))
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot FingerprintSha256Hex cannot be empty.");
      }

      if (snapshot.PivotCurrency != CurrencyCode.None && !CurrencyRegistry.IsDefined(snapshot.PivotCurrency))
      {
         return MoneyError.InvalidCurrency(snapshot.PivotCurrency);
      }

      var rates = snapshot.Rates;

      if (rates.Length != snapshot.Count)
      {
         return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot Count does not match Rates length.");
      }

      HashSet<uint>? seenPairs = rates.Length > 1 ? new HashSet<uint>(rates.Length) : null;

      for (var i = 0; i < rates.Length; i++)
      {
         var rate = rates[i];

         if (!rate.IsValid)
         {
            return MoneyError.Create(MoneyErrorCode.FxSnapshotInvalid, "FX snapshot contains an uninitialized or invalid rate entry.");
         }

         if (seenPairs is not null && !seenPairs.Add(FxRateSnapshot.PackPairKey(rate.BaseCurrency, rate.QuoteCurrency)))
         {
            return MoneyError.Create(
               MoneyErrorCode.FxSnapshotInvalid,
               $"Duplicate FX pair '{rate.BaseCurrency.ToFastString()}/{rate.QuoteCurrency.ToFastString()}' in snapshot.",
               rate.BaseCurrency,
               rate.QuoteCurrency);
         }
      }

      return null;
   }
}
