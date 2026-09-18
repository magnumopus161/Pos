# PRD and UX Reconciliation

## Sources

- `../../prds/prd-Pos-2026-09-09/prd.md` — final, FR-1..FR-38, NFR-1..NFR-8, UJ-1..UJ-5.
- `../../prds/prd-Pos-2026-09-09/addendum.md` — annual per-Location subscription, Device capacity, Modules, services.
- `../../ux-designs/ux-Pos-2026-09-09/DESIGN.md` — final visual/design-system spine.
- `../../ux-designs/ux-Pos-2026-09-09/EXPERIENCE.md` — final interaction/IA spine.
- Existing distribution contract baseline: `../../../../src/Pos.Core/Distribution.cs`.
- Existing cloud seed: `../../../../src/Pos.Cloud/`.

## Reconciliation Decisions

| Input tension | Resolution |
| --- | --- |
| Existing `Pos.Cloud` is a web app, but PRD requires a commercial platform | Keep `Pos.Cloud` separate because its read-only SQLite projection and environment-password identity are not the Commercial system of record. Integrate only through a future allowlisted versioned health API. |
| Desktop License V1 is simple; PRD requires Organization/Location/Device/Module capacity | Extract a shared versioned distribution contract; overlap V1/V2; unknown versions fail closed. Desktop offline behavior remains independent. |
| UX uses a single responsive Website/Portal language; auth/security needs strict separation | One SSR-first Razor Component BFF host with role-scoped shells and opaque server sessions; machine activation/webhook APIs use separate authentication policies. |
| Offer is public/shareable while pricing and eligibility can change | Publish immutable expiring Offer snapshots; Commerce owns authoritative PurchaseEligibility and snapshots its version on acceptance. |
| Paid Order and License feel like one journey but signing is an external privileged operation | Persist Paid truth first; fulfill License asynchronously and expose `PaidProvisioning`/blocked recovery states. No distributed transaction or unsigned fallback. |
| Trial needs realistic practice, but privacy forbids transaction surveillance/carry-forward | Trial practice data stays local in desktop POS. Platform stores explicit mission/checklist events and an allowlisted conversion manifest only. |
| Diagnostic uploads aid support but can contain secrets/malware | Direct quarantine upload, bounded streamed inspection, redaction, explicit recipient/retention consent, trusted promotion only. |
| Public content should survive dependency failure, while commercial actions must not use stale policy | CDN may serve last approved labeled snapshots; purchase, payment, activation, and privileged changes fail closed on stale/unknown authoritative state. |
| UX permits internal/Partner surfaces; PRD limits Partner scope | Organizations owns explicit time-bounded Partner engagements; no general tenant role or commercial/financial authority is implied. |

## Coverage Result

All FR-1..FR-38 and NFR-1..NFR-8 map to modules and `AD-*` decisions in the architecture spine. UJ-1..UJ-5 are projected into the solution-design workflows and real E2E strategy. No UX spine was replaced by a mockup, and no post-MVP scope was promoted into MVP.

## Explicit Assumptions

- Azure is the first deployment projection, subject to region/residency approval.
- Exact OIDC, online payment, Invoice/tax, and retention-provider choices remain owned gates.
- The pinned Unpoly.Blazor.Shadcn source baseline will be made reproducible as an immutable package or submodule before Commercial CI.
