# Adversarial Architecture Review

## Verdict

**Conditionally pass.** The spine resists the major failure classes, but the fixes below are required before finalization.

## Attack Cases

1. **A payment provider acknowledges payment, the callback repeats out of order, and License signing is unavailable.** Commerce remains Paid from append-only authenticated evidence; Entitlements stays Pending and retries from inbox/outbox. No second charge or License is allowed. Add an explicit customer-visible fulfillment state and operator reconciliation path to the solution design.
2. **Two browser sessions redeem one Activation Grant concurrently.** A unique grant hash plus row lock/compare-and-swap must allow one capacity reservation. Signing must not occur while holding that transaction. Apply the rubric fix to AD-9.
3. **An owner changes Organization context in a route or stale cookie.** AD-3/AD-4 deny because current membership and RLS scope are server-resolved. Ensure every tenant query opens a transaction before `SET LOCAL`; connection-pool state must never be session-scoped.
4. **An emergency Release withdrawal races Offer acceptance.** Current ownership is ambiguous. Commerce must own a local fail-closed PurchaseEligibility projection and snapshot its version into the Order; withdrawal updates that projection through a high-priority inbox and blocks on stale/unknown status.
5. **A Worker with broad RLS bypass is compromised.** Split worker capabilities into constrained process identities/DB roles for reconciliation, diagnostics, and retention even if they deploy from one image. No generic `BYPASSRLS` role is permitted.
6. **A diagnostics ZIP expands into a bomb or contains traversal links.** AD-12 names limits but the solution design must specify streaming inspection, path normalization, symlink rejection, type verification, and quarantine-only parsing.
7. **OIDC is healthy but session storage is unavailable.** BFF authentication must fail closed; public pages remain available. Define opaque browser session IDs and shared protected key/session storage.
8. **Module code directly references another module's EF entity because both are in one project.** Add `Pos.Commercial.Contracts` and architecture tests over namespaces/assemblies. Direct cross-schema SQL is a build/review violation.
9. **A deleted customer asks for erasure while financial/legal hold exists.** AD-12 preserves records, but identifiers must be pseudonymized through a separately controlled subject-key mapping so access can be severed without corrupting ledgers.
10. **A stale CDN page shows purchase available after withdrawal.** The CTA must confirm authoritative Commerce eligibility server-side; cached display is never authorization.

## Required Fixes

- Apply items 1–5 from the rubric review.
- For RLS workers, require named least-privilege DB roles rather than one bypass role.
- Add pseudonymization/subject-key handling and archive bomb/path controls.
- Make stale or unknown PurchaseEligibility fail closed while keeping public reading and existing offline POS entitlement available.
