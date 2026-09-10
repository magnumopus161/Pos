# Architecture Spine Rubric Review

## Verdict

**Adequate with three high-impact seams to tighten before final.** The paradigm, module ownership, data engine, operational envelope, capability map, and deployment boundaries are complete. Mechanical lint passes.

## Findings

1. **High — Activation signing is described as part of one transaction although signing is an external managed-key call** (`AD-9`). Holding a database transaction through Key Vault is unsafe; signing before commit races capacity. **Autofix:** make grant claim/capacity reservation and sign-request outbox atomic, then let Worker sign and finalize in a second idempotent transaction; return pending/result by fingerprint.
2. **High — Purchase eligibility has no unambiguous owner** (`AD-7`, `AD-10`). ProductTruth can withdraw a claim while Commerce accepts an Offer against stale eligibility. **Autofix:** make Commerce own the fail-closed acceptance gate and consume signed/versioned release/product eligibility projections; every accepted Order snapshots the gate version.
3. **High — BFF session storage and key sharing are underspecified for multiple Web replicas** (`AD-2`, `AD-17`). Two compliant units could use self-contained cookies or divergent Data Protection key rings. **Autofix:** opaque cookie ID, server-side encrypted session/token store, shared protected Data Protection key ring, antiforgery on mutations.
4. **Medium — Public contract ownership needs a physical project boundary** (`AD-1`, Structural Seed). A single `Pos.Commercial` project permits internal types to leak. **Autofix:** add `Pos.Commercial.Contracts` for IDs, envelopes, module contracts, and integration-event schemas; architecture tests reject cross-module internal namespace references.
5. **Medium — UI dependency is reproducible only by a sibling working copy** (`Stack`, Structural Seed). **Autofix:** require an exact package or pinned submodule; never a floating `../../../Unpoly.Blazor.Shadcn` path in CI.
6. **Low — Internal bulk-operation partial failures remain deferred by UX review.** Keep deferred unless a story introduces bulk administration.
