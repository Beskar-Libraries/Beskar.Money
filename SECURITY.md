# Security Policy

## Supported Versions

We actively provide security updates for the latest release series of `Beskar.Money`.

## Reporting a Vulnerability

We take the security of `Beskar.Money` seriously. If you discover a potential security vulnerability, please do not disclose it publicly via GitHub issues. Instead, follow this process:

1. **Private Report:** Submit a private vulnerability report via [GitHub Security Advisories](https://github.com/Beskar-Libraries/Beskar.Money/security/advisories/new).
2. **Details to Include:**
   * A clear description of the vulnerability and affected package/component.
   * Potential impact and attacker model.
   * Minimal reproduction steps or a Proof of Concept (PoC).
3. **Response Time:** You can expect an acknowledgment within 48-72 hours.

## Our Approach to Security Changes

* The maintainer reserves the **exclusive right** to determine whether a reported issue constitutes a security vulnerability.
* We reserve the right to accept, reject, or modify any proposed security patches or PRs.
* Security-related PRs opened without prior private coordination may be closed to prevent premature disclosure.

## Best Practices for Users

When deploying **Beskar.Money** in production:
* Always configure a cryptographically strong `HmacKey` (32 bytes recommended) on `Beskar.Money.Mqtt`; never enable `AllowUnsignedMessages = true` in production clusters.
* Keep `AllowExpiredSnapshot = false` (default) on `FxConversionOptions` so stale FX feeds fail closed instead of silently settling at outdated rates.
* Pair `Beskar.Money.Audit` to record FX snapshot publications, version regressions, and cluster signature/replay rejections in a tamper-evident SHA-256 hash chain.
* Validate inbound checkout amounts, ranges, and allowed currencies at API boundaries with `Beskar.Money.Validation`.

## Code Integrity

To maintain the security of the codebase, ensure all contributions follow `CodeStyle.md`:
* **Indentation:** 3 spaces.
* **Language:** C# (English comments).

---
*Thank you for helping keep Beskar.Money secure.*
