# Audit & MQTT Cluster Sync Adapters

## `Beskar.Money.Audit`

`BeskarAuditMoneyObserver` connects `Beskar.Money` lifecycle events into `Beskar.Audit`'s tamper-evident SHA-256 hash chain via `IAuditRecorder` (depending only on `Beskar.Audit.Contracts`).

### Event Classification & Security Hygiene

| Operation / Condition | Event Code | Severity | Recorded by Default |
| :--- | :--- | :--- | :--- |
| `FxSnapshotPublished` (success) | `money.fx_snapshot_published` | `Info` | Always |
| `FxSnapshotPublished` (version regression) | `money.fx_snapshot_published` | `Security` | Always |
| `FxConversion` (success) | `money.fx_conversion` | `Info` | Opt-in (`recordConversions: true`) |
| `FxConversion` (failure / expired) | `money.fx_conversion` | `Warning` | Always |
| `Allocation` | `money.allocation` | `Info` / `Warning` | Always |
| `FxClusterSyncRejected` / `SignatureInvalid` / `ReplayDetected` | `money.fx_cluster_sync_rejected` | `Security` | Always |

- **Control & Bidi Sanitization**: Strips ASCII control characters, C1 controls, Unicode line separators (`U+2028`, `U+2029`), bidi overrides, and unpaired UTF-16 surrogates, bounding field lengths and normalizing blank control-only fields.
- **Post-Cancellation Durability**: Uses an isolated 5-second grace `CancellationTokenSource` so audit writes complete even if the originating HTTP request cancels.
- **Fault Isolation**: Observer exceptions are shielded and never disrupt monetary logic.

```csharp
services.AddBeskarAudit().AddSink(auditSink);
services.AddBeskarMoney()
   .UseBeskarAudit(recordConversions: true);
```

## `Beskar.Money.Mqtt`

`MqttFxRateClusterSync` replicates immutable `IFxRateSnapshot` instances across distributed API/worker nodes over retained MQTT v5.0 topics (`<TopicPrefix>/<Namespace>/fx/current`).

### Security Model (Fail-Closed by Default)

1. **Canonical HMAC-SHA256 Binding**: Every broadcast signs a length-prefixed binary transcript binding:
   - MQTT topic UTF-8 bytes
   - `Retain` flag (`1` / `0`)
   - Declared TTL (`money.ttl`, verified against MQTT `MessageExpiryInterval` so brokers/attackers cannot extend or strip expiry)
   - Publish timestamp in Unix milliseconds (`money.ts`)
   - Per-message 128-bit cryptographic nonce (`money.nonce`)
   - Origin node (`money.node`) and optional actor (`money.actor`)
   - Raw UTF-8 JSON payload bytes
   Verified via `CryptographicOperations.FixedTimeEquals`; duplicate user properties on any security header are rejected.
2. **Fail-Closed Key Policy & Safe Disposal**: Requires `HmacKey.Length >= 16` (32 bytes recommended) unless `AllowUnsignedMessages = true` is explicitly set. `UseMqttFxSync` clones key material per `ServiceProvider` build so multiple provider builds never corrupt each other, and `DisposeAsync` deterministically zeroes `_hmacKey` in a `finally` block.
3. **Generation-Stamped Fail-Closed Replay Cache**: `BoundedReplayNonceCache` rejects replayed nonces, tracks a fail-closed active-eviction watermark (covering forward clock skew) if saturated so flooding never fails open, and rolls back nonces on invalid/transiently failed dispatches so legitimate QoS 1 redeliveries succeed.
4. **End-to-End Snapshot Integrity**: Reconstructed snapshots verify their SHA-256 fingerprint in constant time against the wire fingerprint and enforce monotonic version progression in `IMutableFxRateStore`.
5. **Retained Hydration & Deterministic Events**: Subscribes with `retainAsPublished: true` and `RetainHandlingType.SendAtSubscription` before registering completion, and raises `SnapshotApplied` strictly after committing to the store and incrementing `TotalApplied`.

```csharp
services.AddBeskarMoney()
   .UseMqttFxSync(o =>
   {
      o.NodeId = "api-eu-1";
      o.Namespace = "prod";
      o.HmacKey = shared32ByteKey;
      o.MessageExpirySeconds = 3600;
      o.MaxClockSkew = TimeSpan.FromMinutes(2);
   });
```
