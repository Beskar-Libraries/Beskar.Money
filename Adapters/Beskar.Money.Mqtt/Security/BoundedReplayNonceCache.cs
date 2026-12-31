namespace Beskar.Money.Mqtt.Security;

/// <summary>
/// Thread-safe, generation-stamped bounded replay nonce store that tracks a fail-closed active-eviction watermark rather than silently failing open under saturation.
/// </summary>
internal sealed class BoundedReplayNonceCache
{
   private readonly Lock _lock = new();
   private readonly Dictionary<string, (long TimestampMs, long ExpiresAtMs, long Generation)> _entries;
   private readonly PriorityQueue<(string Nonce, long Generation), long> _expiryHeap;
   private readonly int _maxCapacity;

   private long _generation;
   private long _evictedActiveWatermarkTimestampMs = long.MinValue;
   private long _evictedWatermarkExpiresAtMs = long.MinValue;

   public BoundedReplayNonceCache(int maxCapacity)
   {
      if (maxCapacity < 1)
      {
         throw new ArgumentOutOfRangeException(nameof(maxCapacity), "Replay cache capacity must be at least 1.");
      }

      _maxCapacity = maxCapacity;
      _entries = new Dictionary<string, (long, long, long)>(Math.Min(maxCapacity, 256), StringComparer.Ordinal);
      _expiryHeap = new PriorityQueue<(string, long), long>(Math.Min(maxCapacity, 256));
   }

   internal int HeapCount
   {
      get
      {
         lock (_lock)
         {
            return _expiryHeap.Count;
         }
      }
   }

   public bool TryAccept(string nonce, long messageTimestampMs, long expiresAtMs, long nowUtcMs)
      => TryAccept(nonce, messageTimestampMs, expiresAtMs, nowUtcMs, out _);

   public bool TryAccept(string nonce, long messageTimestampMs, long expiresAtMs, long nowUtcMs, out long generation)
   {
      lock (_lock)
      {
         PurgeExpiredLocked(nowUtcMs);

         if (nowUtcMs < _evictedWatermarkExpiresAtMs && messageTimestampMs <= _evictedActiveWatermarkTimestampMs)
         {
            generation = 0;
            return false;
         }

         if (_entries.ContainsKey(nonce))
         {
            generation = 0;
            return false;
         }

         while (_entries.Count >= _maxCapacity)
         {
            if (!_expiryHeap.TryDequeue(out var oldest, out var oldestExpiry))
            {
               break;
            }

            if (_entries.TryGetValue(oldest.Nonce, out var stored) && stored.Generation == oldest.Generation)
            {
               _entries.Remove(oldest.Nonce);

               if (oldestExpiry > nowUtcMs)
               {
                  var evictedWatermark = Math.Max(nowUtcMs, stored.TimestampMs);

                  if (evictedWatermark > _evictedActiveWatermarkTimestampMs)
                  {
                     _evictedActiveWatermarkTimestampMs = evictedWatermark;
                  }

                  if (oldestExpiry > _evictedWatermarkExpiresAtMs)
                  {
                     _evictedWatermarkExpiresAtMs = oldestExpiry;
                  }
               }
            }
         }

         var gen = ++_generation;
         _entries[nonce] = (messageTimestampMs, expiresAtMs, gen);
         _expiryHeap.Enqueue((nonce, gen), expiresAtMs);
         CompactHeapIfBloatedLocked();
         generation = gen;
         return true;
      }
   }

   public void Rollback(string nonce)
   {
      lock (_lock)
      {
         _entries.Remove(nonce);
         CompactHeapIfBloatedLocked();
      }
   }

   public void Rollback(string nonce, long generation)
   {
      lock (_lock)
      {
         if (_entries.TryGetValue(nonce, out var stored) && stored.Generation == generation)
         {
            _entries.Remove(nonce);
            CompactHeapIfBloatedLocked();
         }
      }
   }

   private void PurgeExpiredLocked(long nowUtcMs)
   {
      while (_expiryHeap.TryPeek(out var candidate, out var candidateExpiry) && candidateExpiry <= nowUtcMs)
      {
         _expiryHeap.Dequeue();

         if (_entries.TryGetValue(candidate.Nonce, out var stored) && stored.Generation == candidate.Generation)
         {
            _entries.Remove(candidate.Nonce);
         }
      }

      if (nowUtcMs >= _evictedWatermarkExpiresAtMs)
      {
         _evictedActiveWatermarkTimestampMs = long.MinValue;
         _evictedWatermarkExpiresAtMs = long.MinValue;
      }
   }

   private void CompactHeapIfBloatedLocked()
   {
      var threshold = Math.Max((long)_maxCapacity * 2L, 16L);

      if (_expiryHeap.Count <= threshold)
      {
         return;
      }

      _expiryHeap.Clear();

      foreach (var kvp in _entries)
      {
         _expiryHeap.Enqueue((kvp.Key, kvp.Value.Generation), kvp.Value.ExpiresAtMs);
      }
   }
}
