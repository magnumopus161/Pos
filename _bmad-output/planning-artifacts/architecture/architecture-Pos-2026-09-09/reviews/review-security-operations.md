# Security and Operations Review

## Verdict

**Pass with required control clarifications.** The spine selects sound primitives: OIDC, server-side BFF, PostgreSQL RLS, append-only finance, managed non-exportable signing, quarantine, immutable audit facts, and fail-closed release evidence.

## Control Review

- **Authentication:** external OIDC is appropriate; require Authorization Code + PKCE, issuer/audience/nonce validation, opaque local session IDs, server-side token storage, MFA/recent-auth checks, antiforgery, secure same-site cookies, and shared Data Protection keys.
- **Authorization:** endpoint and handler checks plus current membership and RLS provide defense in depth. Organization ownership recovery and privilege elevation must enforce separation of duties and reasoned audit.
- **Tenant isolation:** `SET LOCAL` is safe only inside an explicit transaction. Service roles should be task-specific and never expose general `BYPASSRLS` to Web.
- **Financial integrity:** append-only provider evidence and monotonic state are correct. The purchase gate version and provider-event evidence hash should be retained with each Order.
- **Signing:** P-256 is compatible with the desktop baseline. Managed-key sign operation must be asynchronous and idempotently finalized; key rotation requires active/retiring/revoked states and signed trust-bundle distribution.
- **Diagnostics:** direct quarantine upload is correct. Require content-length plus streamed byte limits, archive entry/ratio/depth limits, normalized paths, symlink rejection, MIME/magic-byte verification, scan timeout, and delete-on-failure.
- **Secrets:** managed references only; secret values and signed grant/license payloads never enter logs or traces. Sensitive configuration reads and rotations are audited.
- **Observability:** define trace/log retention independently from domain retention and prohibit customer identifiers as metric dimensions.
- **Availability:** Web must keep public governed snapshots readable during Portal/session/provider outages. Commerce and entitlement mutations fail closed; existing desktop offline entitlement remains unaffected.
- **Recovery:** application rollback with forward-compatible schema is correct. Exercise PostgreSQL PITR, object-version restore, outbox replay, and key/certificate recovery before GA.

## Required Evidence Before Pilot/GA

1. RLS isolation and connection-pool leakage tests.
2. Threat model and abuse-case review for account recovery, Trial farming, payment webhooks, activation, diagnostics, and Partner access.
3. Key rotation and revoked-key drill without invalidating legitimately issued offline entitlement.
4. Restore exercise including inbox/outbox replay and duplicate-effect proof.
5. Load/soak evidence for SSR sessions, outbox backlog, webhook bursts, and diagnostics scanning.
6. Independent WCAG, privacy/legal, payment-provider, and production identity configuration approval.
