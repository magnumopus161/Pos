---
name: Beans & Bills Commercial Web Platform
type: architecture-spine
purpose: build-substrate
altitude: initiative
paradigm: modular-monolith-vertical-slices-transactional-outbox
scope: Public Website, customer Portal, internal administration, commerce, entitlement, onboarding, support, and desktop-POS integration
status: final
created: 2026-09-09
updated: 2026-09-09
binds:
  - FR-1..FR-38
  - NFR-1..NFR-8
sources:
  - ../../prds/prd-Pos-2026-09-09/prd.md
  - ../../prds/prd-Pos-2026-09-09/addendum.md
  - ../../ux-designs/ux-Pos-2026-09-09/DESIGN.md
  - ../../ux-designs/ux-Pos-2026-09-09/EXPERIENCE.md
  - ../../../../src/Pos.Core/Distribution.cs
companions:
  - SOLUTION-DESIGN.md
---

# Architecture Spine — Beans & Bills Commercial Web Platform

## Design Paradigm

**Modular monolith with vertical slices and a transactional outbox.** One Commercial codebase produces Web, Worker, and migration-job process roles. Business modules expose contracts, own their PostgreSQL schemas, and do not reference another module's internals. Cross-module and external workflows are asynchronous unless one module owns the whole consistency boundary.

```mermaid
graph LR
  Browser --> Web[Commercial.Web]
  Web --> Modules[Commercial modules]
  Worker[Commercial.Worker] --> Modules
  Modules --> Contracts[Module public contracts]
  Modules --> PG[(PostgreSQL schemas)]
  Modules --> Outbox[(Outbox / Inbox)]
  Worker --> External[External adapters]
  Desktop[Desktop POS] --> Dist[Pos.Distribution.Contracts]
  Modules --> Dist

  PosCloud[Pos.Cloud] -. versioned health API .-> Modules
```

Dependency rules:

- Web may compose module public queries; Web and Worker do not access module persistence directly.
- A module may depend on `Pos.Commercial.Contracts`, shared platform primitives, and published event schemas, never another module's domain, DbContext, or tables. A command handler never synchronously mutates another module.
- `Pos.Commercial.Contracts` and `Pos.Distribution.Contracts` depend on no application or infrastructure project.
- `Pos.App`, `Pos.Cloud`, and Commercial projects do not share databases.

## Invariants & Rules

### AD-1 — Module ownership [ADOPTED]

- **Binds:** FR-1..FR-38, all Commercial source units
- **Prevents:** Shared-table mutation, cyclic module dependencies, and accidental expansion of `Pos.Cloud` into a second commercial core.
- **Rule:** The Commercial monolith contains `IdentityAccess`, `Organizations`, `ProductTruth`, `CommercialCatalog`, `Qualification`, `Commerce`, `Entitlements`, `Onboarding`, `Support`, and `Platform` modules. Each owns its domain, schema, migrations, commands, queries, and adapters. Cross-module IDs, query contracts, and event envelopes live in dependency-free `Pos.Commercial.Contracts`; module internals are enforced by architecture tests. Web may compose published queries, but command handlers integrate through events rather than synchronous cross-module mutation. `Pos.Cloud` remains separately deployed and exposes only a versioned allowlisted health API.

### AD-2 — SSR-first BFF presentation

- **Binds:** FR-1..FR-16, FR-19, FR-21..FR-38, NFR-1, NFR-4, NFR-5
- **Prevents:** Divergent Website/Portal clients, browser token storage, and unnecessary client-runtime cost on public pages.
- **Rule:** Build Website, Portal, and staff administration as ASP.NET Core Razor Components with static SSR and progressive enhancement by default. The browser receives only an opaque `Secure`, `HttpOnly`, appropriately `SameSite` session cookie; provider tokens remain encrypted in a server-side PostgreSQL session store, and all replicas share a protected Data Protection key ring. Use OIDC Authorization Code with PKCE and antiforgery on every browser mutation. Interactive islands are permitted only for bounded Fit and synthetic Demo behavior. UI must inherit both UX spines and use `Unpoly.Blazor.Shadcn` equivalents.

### AD-3 — Federated identity, local authorization

- **Binds:** FR-15, FR-16, FR-29, FR-35..FR-38, NFR-1, NFR-2
- **Prevents:** Password custody in Commercial code, stale role claims, cross-Organization access, and unaudited support impersonation.
- **Rule:** A production OpenID Connect provider owns credentials, verified email, MFA, recovery, and identity-session revocation. `IdentityAccess` maps issuer plus subject to `CustomerAccount`; `Organizations` owns memberships, roles, ownership, invitations, and Partner engagement grants. Every authenticated operation resolves current `ActorContext` and `OrganizationScope` from server data. Sensitive operations require recent-auth evidence. Client-supplied Organization IDs and long-lived identity role claims never authorize access.

### AD-4 — Tenant isolation in application and database

- **Binds:** FR-12..FR-38, NFR-1, NFR-2, NFR-3
- **Prevents:** One application-layer omission exposing another Organization's commercial, support, or entitlement data.
- **Rule:** Use one managed PostgreSQL database, one schema per module, and `OrganizationId` on every tenant-owned row. Every tenant database operation opens an explicit transaction before setting `app.organization_id` with `SET LOCAL`; PostgreSQL row-level-security policies enforce it without leaking state through pooled connections. Public/global tables use separate policies. Web has no RLS bypass. Reconciliation, diagnostics, retention, and migration duties use separate named least-privilege identities and database roles; no generic Worker `BYPASSRLS` role is permitted. Tenant-isolation tests must prove cross-Organization denial for every new tenant-owned aggregate.

### AD-5 — One writer, idempotent commands, asynchronous cross-boundary effects

- **Binds:** FR-3, FR-7, FR-9, FR-12, FR-14, FR-17, FR-18, FR-21..FR-25, FR-29..FR-38, NFR-3
- **Prevents:** Duplicate actions, lost updates, dual writers, and false exactly-once guarantees across external systems.
- **Rule:** State changes use app-generated UUIDv7 identifiers, a stable idempotency key, and expected aggregate version where edits can race. The owning module commits aggregate changes, local audit fact, and outbox messages in one transaction. Consumers persist inbox keys before effects and tolerate at-least-once delivery. Cross-module workflows are explicit process managers over local projections, monotonic states, and compensating commands; stale/unknown policy projections fail closed for mutation. No distributed transaction or synchronous cross-module mutation is permitted.

### AD-6 — Versioned immutable commercial calculation

- **Binds:** FR-6..FR-11, FR-17, FR-19, FR-25, FR-34, FR-35, NFR-6, NFR-8
- **Prevents:** Accepted totals changing with live catalogue edits, mismatched rounding, and unreproducible Orders.
- **Rule:** Money is signed 64-bit minor units with an ISO 4217 currency; MVP permits `VND` only. `CommercialCatalog` is the sole pricing authority and emits an immutable versioned Offer snapshot containing line identities, quantities, recurring/one-time classification, discount allocation, tax, integer-rounding result, third-party estimates, assumptions, Evidence versions, effective interval, and content hash. `Commerce` accepts that exact valid snapshot and never recalculates it from current catalogue data.

### AD-7 — Append-only commerce and provider reconciliation

- **Binds:** FR-17..FR-21, FR-25, NFR-1, NFR-3, NFR-6
- **Prevents:** Rewritten financial history, duplicate charges or Licenses, and retrying an unknown payment outcome.
- **Rule:** Orders, Offer acceptances, payment attempts/events, payments, invoices, refunds, disputes, and balance adjustments are append-only with permitted monotonic transitions. Corrections append compensating records. `Commerce` owns the authoritative PurchaseEligibility gate, consumes versioned release/product eligibility Evidence, blocks acceptance when status is stale, unknown, withdrawn, or outside controlled-pilot policy, and snapshots the gate version with the Offer in every Order. Cached public CTA state is never authorization. Every provider callback is authenticated and persisted first in a deduplicated raw webhook inbox, then reconciled by one commercial correlation ID. Unknown outcomes disable new payment attempts until reconciliation. Manual bank transfer implements the same state machine through its own adapter.

### AD-8 — Isolated signing and versioned distribution contract [ADOPTED]

- **Binds:** FR-21..FR-26, NFR-1, NFR-3, existing `src/Pos.Core/Distribution.cs`
- **Prevents:** Private-key exposure, incompatible License meanings, replayed grants, and desktop-to-cloud project coupling.
- **Rule:** Extract dependency-free `Pos.Distribution.Contracts`; both desktop POS and `Entitlements` depend on it. Production P-256 signatures execute through a non-exportable managed-key operation; Web and Worker identities cannot read private material. Signed payloads carry schema version, key ID, audience, nonce, source Order, issue/expiry times, and bound capacity. Desktop accepts V1 during migration, supports V2 Organization/Location/Device/Module capacity, and fails closed on unknown versions. Key rotation uses overlapping public verification keys and explicit retirement evidence.

### AD-9 — Atomic Activation Grant redemption

- **Binds:** FR-22, FR-23, FR-25, FR-26
- **Prevents:** Concurrent capacity overrun, reusable plaintext grants, wrong-Device activation, and grant replay.
- **Rule:** Persist only a cryptographic hash of a randomly generated Activation Grant. Redemption binds Organization, License, platform or Device challenge, nonce, and expiry. The first Entitlements transaction consumes the unused grant, reserves capacity, creates a Pending Device, records the local audit fact, and writes a sign-request outbox message. Worker performs the managed-key operation idempotently; a second transaction stores the signed artifact reference, marks the Device Active, and emits completion. The endpoint returns Pending or the completed artifact; same-fingerprint retries return the original state/result, while a different fingerprint is rejected.

### AD-10 — Governed publication snapshots [ADOPTED]

- **Binds:** FR-1..FR-4, FR-8..FR-11, FR-24, FR-35, FR-36, NFR-8
- **Prevents:** Public claims outrunning Evidence, historical Offer drift, and unsafe cache fallback.
- **Rule:** `ProductTruth` publishes immutable approved snapshots. Every material Capability, compatibility, legal, pricing, and Release claim records status, Evidence reference/category, owner, review time, effective interval, and approval. Safety withdrawal may become immediately more restrictive; publication of a new or less-restrictive claim requires valid approval. CDN/cache serves only the last approved snapshot with freshness metadata. Accepted Offers retain their referenced snapshots.

### AD-11 — Synthetic Demo and local Trial boundary

- **Binds:** FR-5, FR-12..FR-14, FR-27..FR-30, NFR-2, NFR-3
- **Prevents:** Demo data entering customer records, Trial telemetry becoming merchant surveillance, and unsafe data carry-forward.
- **Rule:** The browser Demo is deterministic synthetic client state and has no merchant-data write path. A Trial is a signed time-bounded entitlement plus scenario bootstrap manifest; practice transactions and identities remain local to the Trial POS. `Qualification` stores explicit mission/checklist events only. Conversion uses an allowlisted manifest and excludes synthetic transactions, practice identities, credentials, provider secrets, and simulated payments.

### AD-12 — Quarantined diagnostics and policy-owned retention

- **Binds:** FR-31, FR-32, FR-37, NFR-1, NFR-2, NFR-7
- **Prevents:** Unscanned archive exposure, over-broad support access, secret retention, and deletion of legally required records.
- **Rule:** Diagnostic uploads use short-lived, single-purpose direct-upload grants into quarantine storage. Inspection streams bounded bytes, normalizes entry paths, rejects traversal/symlinks, verifies magic bytes, caps entry count/depth/expansion ratio, and applies malware scanning, server redaction, consent, recipient, timeout, and retention checks before promotion to trusted storage; failures are deleted from quarantine. Record-class retention and legal hold are policy data. Closure severs a separately controlled subject-key mapping and pseudonymizes eligible retained data while immutable financial, fraud, entitlement, and audit records follow approved retention.

### AD-13 — Local audit facts and centralized projection

- **Binds:** FR-3, FR-16..FR-25, FR-29..FR-38, NFR-1, NFR-7
- **Prevents:** Sensitive mutation without evidence and a cross-module Audit service becoming a synchronous shared writer.
- **Rule:** Every sensitive command appends a local immutable audit fact in its owning transaction: actor, effective Organization/Location scope, action, target, reason, correlation ID, before/after hashes, and UTC time. Secrets and raw sensitive payloads are prohibited. `Platform` builds the authorized searchable Audit projection from outbox events; projection lag cannot invalidate the local fact.

### AD-14 — Versioned external seams

- **Binds:** FR-11, FR-15, FR-18..FR-25, FR-31..FR-34, NFR-3, NFR-7
- **Prevents:** Database coupling, provider-specific domain leakage, unbounded retries, and incompatible clients.
- **Rule:** Identity, payment, email, object storage, malware scanning, Release Evidence, `Pos.Cloud`, and POS activation cross HTTPS or broker ports only. HTTP APIs use `/api/v1`, camel-case JSON, RFC 7807 Problem Details with stable error code and correlation ID, RFC 3339 UTC timestamps, UUID strings, and explicit idempotency keys. Adapters define bounded timeout, retry, circuit-breaker, degraded-mode, and reconciliation policy. Breaking contracts require a new version and measured overlap window.

### AD-15 — Observable, reversible operations

- **Binds:** NFR-3, NFR-4, NFR-7, all deployment units
- **Prevents:** Partial rollout without diagnosis, schema rollback damage, and a nominal backup that cannot meet recovery targets.
- **Rule:** Emit OpenTelemetry traces, metrics, and structured logs with W3C trace context and mandatory redaction. Deploy immutable Web and Worker containers through dev, staging, pilot, and production. A gated one-shot job runs forward-only expand-migrate-contract database changes before rollout; application rollback never requires schema rollback. Use point-in-time database recovery and versioned encrypted objects; scheduled restore exercises must prove RTO 4h/RPO 15m before unrestricted GA. Feature and purchase gates default closed.

### AD-16 — Evidence-driven verification [ADOPTED]

- **Binds:** FR-1..FR-38, NFR-1..NFR-8, release pipeline
- **Prevents:** Mock-backed integration confidence, skipped E2E being reported as passing, and untested tenant/security boundaries.
- **Rule:** Require pure domain tests, PostgreSQL integration tests against the production engine, provider and signed-contract tests, authorization and RLS isolation tests, component tests, and real Playwright journeys with accessibility at 320, 390, 1024, and 1440 widths. Release Evidence records executed/pass/fail/skip counts and artifacts; any required skip or unsigned manual gate is No-Go.

### AD-17 — Azure first deployment projection [ASSUMPTION]

- **Binds:** NFR-1..NFR-4, NFR-7, production infrastructure
- **Prevents:** Each epic selecting incompatible hosting, broker, storage, key, and observability services.
- **Rule:** The first production projection uses Azure Front Door/CDN/WAF, Azure Container Apps for Web/Worker/jobs, Azure Database for PostgreSQL Flexible Server, Service Bus, Blob Storage with separate quarantine/trusted containers, Key Vault managed keys/secrets, and Azure Monitor. Application code targets the ports fixed in AD-14; provider SDK types stay inside Infrastructure adapters. Revisit region and residency before provisioning, not the logical boundaries.

## Consistency Conventions

| Concern | Convention |
| --- | --- |
| Projects | `Pos.Commercial.*` for new platform units; dependency-free `Pos.Commercial.Contracts`; `Pos.Distribution.Contracts` for desktop/cloud-shared entitlement wire types |
| Modules | Singular PascalCase module names; internal types stay under `Pos.Commercial.Modules.<Module>`; only `.Contracts` namespaces are cross-module |
| Vertical slices | `<Module>/Features/<Capability>/<Command|Query|Handler|Validator|Endpoint>`; no generic repository layer |
| Identifiers | `Guid` created with UUIDv7 in application code; external IDs retain provider namespace and never become primary keys |
| Time | `DateTimeOffset` in UTC for instants; IANA timezone ID on Location; no server-local business decisions |
| Money | `long MinorUnits` + three-letter currency; VND only in MVP; no floating point or implicit decimal rounding |
| Persistence | EF Core configurations and migrations live with the owning module schema; schema/table names are snake_case |
| Commands | Verb-object names, idempotency key, actor/scope context, expected version where mutable, typed result |
| Events | Past-tense names with event ID, schema version, occurred-at, correlation/causation IDs, Organization ID where applicable |
| Errors | RFC 7807 body, stable lowercase dotted code, safe Vietnamese message, correlation ID; details never expose secrets |
| Authorization | Policy at endpoint and handler; handler is authoritative; current membership and scope loaded server-side |
| Configuration | Typed options validated at startup; secrets by managed reference; production fails closed when required config is absent |
| Dependencies | `global.json` SDK pin; central locked NuGet graph; checked-in npm lockfile; UI library from immutable package digest or pinned submodule, never a floating sibling path |
| Logging | Structured semantic fields; no interpolation of personal, payment, License, grant, token, or diagnostic payloads |
| Caching | Only immutable published snapshots and non-sensitive reference data; mutation authorization and commercial status never depend on cache |

## Stack

| Name | Version |
| --- | --- |
| .NET SDK | 10.0.303 (`latestPatch` roll-forward) |
| .NET / ASP.NET Core LTS | 10.0.12 |
| Razor Components | 10.0.12 |
| Entity Framework Core | 10.0.12 |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.3 |
| PostgreSQL | 18.6 |
| Tailwind CSS CLI | 4.3.3 |
| Unpoly.Blazor.Shadcn source baseline | 17f821d38fa20c80f8659ff55d128253e0e19b58 |
| Microsoft.Playwright | 1.62.0 |
| Testcontainers.PostgreSql | 4.15.0 |

## Structural Seed

```text
global.json                         # SDK 10.0.303, latestPatch only
src/
  Pos.Distribution.Contracts/       # Versioned signed entitlement/release wire contracts only
  Pos.Commercial.Contracts/         # Cross-module IDs, queries, event envelopes and schemas
  Pos.Commercial/                    # Domain/application module internals
    Modules/
      IdentityAccess/
      Organizations/
      ProductTruth/
      CommercialCatalog/
      Qualification/
      Commerce/
      Entitlements/
      Onboarding/
      Support/
      Platform/
  Pos.Commercial.Infrastructure/     # EF, broker, OIDC, provider, storage, signing adapters
  Pos.Commercial.Web/                # Razor Component BFF host and HTTP endpoints
  Pos.Commercial.Worker/             # Outbox, reconciliation, scanning, retention, notifications
tests/
  Pos.Commercial.Tests/              # Domain/application/component/architecture tests
  Pos.Commercial.IntegrationTests/   # PostgreSQL/provider/contract/isolation tests
  Pos.Commercial.E2E.Tests/          # Real browser journeys and accessibility
infra/
  commercial/                        # Environment modules and immutable deployment definitions
vendor/ or packages.lock.json       # Immutable Shadcn dependency; never a floating sibling checkout
```

```mermaid
graph TB
  subgraph Edge
    FD[Front Door / CDN / WAF]
  end
  subgraph ContainerApps[Container Apps environment]
    WEB[Commercial Web]
    WORKER[Commercial Worker]
    MIGRATE[Migration Job]
  end
  subgraph ManagedData[Managed data plane]
    PG[(PostgreSQL)]
    BUS[(Service Bus)]
    Q[(Blob quarantine)]
    T[(Blob trusted/download)]
    KV[Key Vault keys/secrets]
    MON[Azure Monitor]
  end
  IDP[OIDC provider]
  PAY[Payment provider]
  MAIL[Email provider]
  POS[Desktop POS]
  CLOUD[Pos.Cloud]

  FD --> WEB
  WEB --> PG
  WEB --> BUS
  WEB --> IDP
  WORKER --> PG
  WORKER --> BUS
  WORKER --> PAY
  WORKER --> MAIL
  WEB --> Q
  WORKER --> Q
  WORKER --> T
  WORKER --> KV
  MIGRATE --> PG
  POS --> FD
  WEB -. allowlisted health .-> CLOUD
  WEB --> MON
  WORKER --> MON
```

```mermaid
erDiagram
  CUSTOMER_ACCOUNT ||--o{ MEMBERSHIP : holds
  ORGANIZATION ||--o{ MEMBERSHIP : grants
  ORGANIZATION ||--o{ LOCATION : owns
  ORGANIZATION ||--o{ FIT_ASSESSMENT : evaluates
  FIT_ASSESSMENT ||--o{ FIT_RESULT : versions
  FIT_RESULT ||--o{ OFFER : informs
  OFFER ||--o| COMMERCIAL_ORDER : accepted_as
  COMMERCIAL_ORDER ||--o{ PAYMENT_ATTEMPT : reconciles
  COMMERCIAL_ORDER ||--o{ INVOICE : records
  COMMERCIAL_ORDER ||--o{ LICENSE : fulfills
  LICENSE ||--o{ DEVICE : permits
  LICENSE ||--o{ ACTIVATION_GRANT : issues
  LOCATION ||--o{ READINESS_CHECK : requires
  ORGANIZATION ||--o{ SUPPORT_REQUEST : opens
  SUPPORT_REQUEST ||--o{ DIAGNOSTIC_ASSET : consents_to
  CAPABILITY_CLAIM }o--o{ EVIDENCE : supported_by
```

## Capability → Architecture Map

| Capability / Area | Lives in | Governed by |
| --- | --- | --- |
| FR-1..FR-4 public discovery, claims, compatibility | ProductTruth + Web | AD-2, AD-10 |
| FR-5 guided Demo | Qualification client island | AD-2, AD-11 |
| FR-6..FR-7 Fit Assessment/Result | Qualification | AD-5, AD-11 |
| FR-8..FR-11 pricing, Offer, Total Cost, sharing | CommercialCatalog | AD-6, AD-10, AD-14 |
| FR-12..FR-14 Trial and conversion | Qualification + Entitlements | AD-5, AD-8, AD-11 |
| FR-15 identity/recovery | IdentityAccess + OIDC adapter | AD-2, AD-3 |
| FR-16 Organizations/roles | Organizations | AD-3, AD-4 |
| FR-17..FR-20 Order/payment/Invoice/refund and PurchaseEligibility | Commerce | AD-5, AD-6, AD-7 |
| FR-21..FR-26 License/Device/Grant/Release | Entitlements | AD-5, AD-8, AD-9, AD-14 |
| FR-27..FR-30 readiness and handoff | Onboarding | AD-3, AD-5, AD-13 |
| FR-31..FR-34 support, diagnostics, health, renewal | Support + Commerce + Entitlements | AD-7, AD-12, AD-14 |
| FR-35 commercial administration | CommercialCatalog + Commerce | AD-5, AD-6, AD-13 |
| FR-36 Evidence/content administration | ProductTruth | AD-10, AD-13 |
| FR-37 support administration | Support | AD-3, AD-12, AD-13 |
| FR-38 Partner engagements | Organizations + Onboarding | AD-3, AD-4, AD-13 |
| NFR-1 security | all | AD-3, AD-4, AD-8, AD-12, AD-14 |
| NFR-2 privacy | all tenant modules | AD-3, AD-4, AD-11, AD-12 |
| NFR-3 reliability | all mutation paths | AD-5, AD-7, AD-15 |
| NFR-4 performance | Web + Infrastructure | AD-2, AD-14, AD-15 |
| NFR-5 accessibility/responsive | Web | AD-2, AD-16 |
| NFR-6 localization/money | CommercialCatalog + Commerce + Web | AD-6 |
| NFR-7 observability/supportability | Platform + Infrastructure | AD-12..AD-15 |
| NFR-8 evidence freshness | ProductTruth + CommercialCatalog | AD-6, AD-10 |

## Deferred

- **Production OIDC provider:** choose at the Security/Procurement gate before implementing production authentication; it must satisfy AD-3 without changing local authorization ownership.
- **Online payment provider:** choose at the Finance/Procurement gate before its adapter; Commerce state and webhook contracts proceed under AD-7.
- **Invoice/tax implementation:** Finance and Legal must approve Vietnam Invoice, tax, and electronic-contract behavior before production Invoice publication; AD-6 and AD-7 remain fixed.
- **Azure region and residency:** Operations and Legal select region and prove zone/service availability before infrastructure provisioning; AD-17 is otherwise the first projection.
- **Exact retention periods and support targets:** policy owners populate versioned classes before pilot data enters production; AD-12 fixes enforcement shape.
- **Microservice extraction:** revisit only when measured independent scaling, deployment ownership, or failure isolation exceeds modular-monolith operations; module contracts and ownership become extraction seams.
- **Multi-country/currency, SSO, usage billing, automatic renewal, reseller payouts:** defer to post-MVP product decisions; do not generalize MVP code ahead of approved requirements.
