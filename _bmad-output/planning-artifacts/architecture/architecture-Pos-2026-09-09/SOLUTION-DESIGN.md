---
name: Beans & Bills Commercial Web Platform Solution Design
type: solution-design
status: final
created: 2026-09-09
architecture: ARCHITECTURE-SPINE.md
ux:
  - ../../ux-designs/ux-Pos-2026-09-09/DESIGN.md
  - ../../ux-designs/ux-Pos-2026-09-09/EXPERIENCE.md
---

# Solution Design — Beans & Bills Commercial Web Platform

This document projects the binding rules in [ARCHITECTURE-SPINE.md](ARCHITECTURE-SPINE.md) into team-facing C4 views, module ownership, workflows, deployment, and implementation sequencing. If prose here conflicts with an `AD-*` rule, the spine wins.

## 1. System Context

```mermaid
graph LR
  Prospect[Prospect]
  Customer[Customer Owner / Billing / Technical]
  Staff[Internal Commercial / Support / Content Admin]
  Partner[Implementation Partner]
  Platform[Beans & Bills Commercial Platform]
  POS[Beans & Bills Desktop POS]
  IDP[OIDC Identity Provider]
  PSP[Online Payment Provider]
  Bank[Assisted Bank Transfer]
  Mail[Transactional Email Provider]
  Evidence[Release and UAT Evidence Sources]
  Cloud[Pos.Cloud Health Projection]

  Prospect -->|discover, fit, demo, offer| Platform
  Customer -->|trial, buy, license, onboard, support, renew| Platform
  Staff -->|govern, reconcile, assist, approve| Platform
  Partner -->|scoped onboarding handoff| Platform
  Platform -->|authorization code + PKCE| IDP
  Platform -->|payment intent / authenticated webhook| PSP
  Platform -->|record and reconcile| Bank
  Platform -->|notifications| Mail
  Platform -->|ingest governed status only| Evidence
  Platform -.->|allowlisted versioned health API| Cloud
  POS -->|redeem grant, download, validate entitlement| Platform
  Platform -->|signed License / update metadata| POS
```

### Trust boundaries

1. Public browser traffic crosses WAF/CDN before Web.
2. Authenticated browser traffic uses an opaque BFF session; browser code is not an OAuth token holder.
3. POS activation is a machine-facing API with grant proof, Device challenge, idempotency, and rate limiting; it is not a Portal cookie endpoint.
4. Payment webhook traffic is untrusted until provider signature, timestamp, and replay checks pass and the raw event is persisted.
5. Diagnostic objects are untrusted until promoted from quarantine.
6. Managed signing is a privileged operation reached only by the Entitlements signer workload identity.

## 2. Container View

```mermaid
graph TB
  Browser[Browser]
  Desktop[Desktop POS]

  subgraph Commercial[Commercial deployment]
    Web[Commercial.Web\nSSR/BFF + HTTP APIs]
    Worker[Commercial.Worker\nrole-selected jobs]
    Migrator[Migration Job]
    Modules[Commercial module library]
    Infra[Infrastructure adapters]
  end

  PG[(PostgreSQL\nmodule schemas + RLS)]
  Bus[(Service Bus)]
  Blob[(Blob Storage\nquarantine / trusted / downloads)]
  KV[Key Vault\nkeys + secrets]
  Monitor[OpenTelemetry / Azure Monitor]
  External[OIDC / Payment / Email / Evidence / Pos.Cloud]

  Browser --> Web
  Desktop --> Web
  Web --> Modules
  Worker --> Modules
  Modules --> Infra
  Infra --> PG
  Infra --> Bus
  Infra --> Blob
  Infra --> KV
  Infra --> External
  Migrator --> PG
  Web --> Monitor
  Worker --> Monitor
```

| Container | Responsibility | Scales by | Stateful dependency |
| --- | --- | --- | --- |
| `Pos.Commercial.Web` | Public SSR, Portal/admin BFF, antiforgery, machine APIs, webhook ingress, direct-upload grants | HTTP concurrency | PostgreSQL session store and module data |
| `Pos.Commercial.Worker` | Outbox dispatch, inbox consumers, payment reconciliation, entitlement signing, diagnostics scanning, notifications, retention | Queue depth/role | PostgreSQL, Service Bus, storage, Key Vault |
| Migration job | One-time forward-only module migrations and RLS policy verification | One instance | PostgreSQL |
| PostgreSQL | Module-owned transactional state, BFF sessions, inbox/outbox, local audit facts | Managed service | PITR/zone-resilience |
| Service Bus | Durable cross-module and adapter delivery; never source of truth | Queue/topic load | Duplicate delivery expected |
| Blob Storage | Quarantine, trusted diagnostics, governed downloads and immutable artifacts | Object load | Versioning, retention, encryption |

The Worker is one codebase but each role (`outbox`, `payments`, `signer`, `diagnostics`, `retention`, `notifications`) runs with a separate workload identity, configuration allowlist, and database role.

## 3. Source and Dependency View

```mermaid
graph BT
  Web --> Commercial[Pos.Commercial]
  Worker --> Commercial
  Web --> Infra[Pos.Commercial.Infrastructure]
  Worker --> Infra
  Infra --> Commercial
  Commercial --> CommonContracts[Pos.Commercial.Contracts]
  Commercial --> Distribution[Pos.Distribution.Contracts]
  App[Pos.App] --> Distribution
  Tests --> Web
  Tests --> Worker
  Tests --> Commercial
  Tests --> Infra

  classDef independent fill:#f5ede1,stroke:#9c4a31;
  class CommonContracts,Distribution independent;
```

- `Pos.Commercial.Contracts` contains cross-module ID value types, request/response DTOs intentionally published to Web, integration-event envelopes, and schema-version constants. It contains no EF, provider, host, or UI dependency.
- `Pos.Distribution.Contracts` evolves the existing records in `src/Pos.Core/Distribution.cs` into V1/V2 wire contracts and signature verification policy. Desktop business behavior stays in `Pos.Core`.
- `Pos.Commercial` contains module internals. Internal namespaces are not public API.
- `Pos.Commercial.Infrastructure` implements each module's declared ports. Provider SDK types do not cross into module code.
- Architecture tests fail when module internals, another module's EF configuration, or another module's schema are referenced.

## 4. Module Ownership

| Module / schema | Owns | Publishes / consumes |
| --- | --- | --- |
| `IdentityAccess` / `identity_access` | `CustomerAccount`, federated subject mapping, BFF session metadata, security events | Publishes account status; consumes identity callbacks |
| `Organizations` / `organizations` | `Organization`, `Location`, `Membership`, invitation, role grant, ownership recovery, Partner engagement | Publishes Organization/Location/membership status |
| `ProductTruth` / `product_truth` | Capability, Evidence, compatibility, approved public snapshot, claim review, withdrawal | Publishes approved/withdrawn Evidence versions |
| `CommercialCatalog` / `commercial_catalog` | Plan, Module, Device capacity product, service item, price/tax policy, Offer and Offer share token | Consumes ProductTruth versions; publishes immutable Offer |
| `Qualification` / `qualification` | Fit Assessment/Result, Trial request, mission/checklist, conversion manifest | Requests Trial entitlement; publishes conversion readiness |
| `Commerce` / `commerce` | PurchaseEligibility, Order, accepted Offer snapshot, payment attempt/event, Payment, Invoice, refund/dispute, renewal intent | Consumes eligibility evidence; publishes Paid/Refunded/Disputed Order facts |
| `Entitlements` / `entitlements` | License, capacity, Device, Activation Grant hash, signed artifact metadata, Release/channel/download authorization | Consumes paid/refund events; publishes entitlement status |
| `Onboarding` / `onboarding` | Readiness template/snapshot, requirement result, owner, blocker, handoff, Partner action | Consumes Organization, License and Release facts |
| `Support` / `support` | Support request, diagnostic consent/upload/promotion, health summary, communication timeline | Consumes Organization/License/device facts and allowlisted health |
| `Platform` / `platform` | Central audit projection, notification delivery, policy catalog, operational job checkpoints | Consumes every module's public audit/notification events |

Foreign module identities are values, not database foreign keys across schemas. A module validates external identity through its local event-fed projection or a presentation-only public query. Deleting or renaming another module's record never cascades into owned history.

## 5. Core Data Contracts

### Shared primitives

```text
OrganizationId, LocationId, AccountId, OrderId, LicenseId, DeviceId : UUIDv7
Money : { minorUnits: int64, currency: "VND" }
Instant : RFC 3339 UTC
EventEnvelope : { eventId, schemaVersion, occurredAt, correlationId,
                  causationId, organizationId?, eventType, payload }
ProblemDetails extension : { code, correlationId, fieldErrors? }
```

### Immutable Offer snapshot

```text
OfferSnapshot
  offerId, version, organizationId?, fitResultId?
  effectiveFrom, expiresAt, currency
  recurringLines[] { catalogItemId, version, quantity, unit, unitPrice, subtotal }
  oneTimeLines[]  { catalogItemId, version, quantity, unitPrice, subtotal }
  discountAllocations[], taxLines[], roundingAdjustment
  firstYearTotal, renewalBaseline, thirdPartyEstimates[]
  assumptions[], limitations[], evidenceRefs[]
  purchaseEligibilityVersion
  contentSha256
```

Commerce verifies version, hash, expiry, currency, authoritative PurchaseEligibility, and server-resolved Organization before acceptance. It persists the full snapshot in the Order; later catalogue or tax edits cannot alter it.

### Distribution V2

```text
SignedEnvelopeV2
  schemaVersion, keyId, algorithm, audience
  issuedAt, expiresAt, nonce
  payloadBase64, signatureBase64

LicenseEntitlementV2
  licenseId, organizationId, orderId, edition
  locations[] { locationId, validFrom, validUntil }
  deviceCapacity, modules[]
  offlineGraceDays, releaseChannels[]

DeviceEntitlementV2
  licenseId, deviceId, locationId, devicePublicKeyThumbprint
  modules[], releaseChannel, validUntil, offlineGraceDays
```

The exact UTF-8 payload bytes are signed; verification occurs before deserialization. Unknown schema/algorithm/key/audience fails closed. Trust bundles name active, retiring, and revoked verification keys. Rotation overlap must exceed maximum legitimate offline period.

## 6. Principal Workflows

### 6.1 Discover → Fit → Offer → resume

```mermaid
sequenceDiagram
  actor P as Prospect
  participant W as Web/BFF
  participant Q as Qualification
  participant C as CommercialCatalog
  participant I as OIDC

  P->>W: Submit fit answers
  W->>Q: CreateAssessment(idempotencyKey)
  Q-->>W: FitResult + explanation + evidence versions
  W->>C: CreateOffer(FitResult ref)
  C-->>W: Immutable OfferSnapshot
  P->>W: Continue / share / sign in
  W->>I: Authorization Code + PKCE
  I-->>W: Verified callback
  W->>Q: Attach resumable journey to Account/Organization
  W-->>P: Portal summary and next action
```

Anonymous resume/share tokens are random, hashed at rest, purpose-limited, expiring, revocable, and rate-limited. Attaching to an Account rotates the token.

### 6.2 Offer acceptance → payment → License

```mermaid
sequenceDiagram
  actor O as Organization Owner
  participant W as Web
  participant C as Commerce
  participant P as Payment Provider
  participant B as Bus
  participant E as Entitlements
  participant S as Signer Worker

  O->>W: Accept Offer and start payment
  W->>C: CreateOrder(offer snapshot, eligibility version, idem key)
  C->>C: Verify hash, expiry, current membership and gate
  C-->>W: Order + payment correlation
  W->>P: Create provider intent
  P-->>W: Provider handoff
  P->>W: Signed webhook
  W->>C: Persist raw webhook inbox
  C->>C: Reconcile monotonic payment state
  C->>B: OrderPaid (transactional outbox)
  B->>E: OrderPaid
  E->>E: Inbox + create Pending License + sign request
  E->>B: LicenseSigningRequested
  B->>S: Sign request
  S->>S: Key Vault sign operation
  S->>E: Complete signing (idempotent)
  E-->>W: License Active / downloads available
```

Customer-visible fulfillment states are `PaymentPending`, `PaymentUnknown`, `PaidProvisioning`, `LicenseActive`, `ProvisioningBlocked`, `RefundPending`, and `Refunded`. Support can reconcile from durable provider evidence without editing history. Entitlement failure never reverses the recorded Payment; it creates a blocked fulfillment case and retry path. Refund/revocation policy appends adjustments and preserves governed grace.

### 6.3 Activation Grant redemption

```mermaid
sequenceDiagram
  participant POS as Desktop POS
  participant W as Activation API
  participant E as Entitlements
  participant B as Bus
  participant S as Signer

  POS->>W: grant + device challenge + idem key
  W->>E: RedeemGrant(hash, fingerprint)
  E->>E: Tx 1: consume grant, reserve capacity, Pending Device, outbox
  E-->>POS: 202 Pending + operationId
  B->>S: DeviceSigningRequested
  S->>S: Managed P-256 sign
  S->>E: Complete(operationId, signed bytes)
  E->>E: Tx 2: artifact ref + Active Device + outbox
  POS->>W: Poll same operation
  W-->>POS: DeviceEntitlementV2
```

A concurrent different fingerprint receives conflict. A same-fingerprint retry returns the existing operation. If signing fails, capacity remains visibly reserved by a Pending Device until bounded retry or an audited cancellation compensates it.

### 6.4 Diagnostic upload

```mermaid
sequenceDiagram
  actor T as Technical Owner
  participant W as Web
  participant Q as Quarantine Blob
  participant D as Diagnostics Worker
  participant S as Support

  T->>W: Record consent and request upload
  W-->>T: Short-lived scoped upload grant
  T->>Q: Stream archive directly
  Q-->>D: Object-created event
  D->>D: Size/path/type/archive/malware/redaction checks
  alt approved
    D->>S: Promote trusted redacted asset + metadata
    S-->>T: Available to named recipients until expiry
  else rejected/timeout
    D->>Q: Delete object
    D->>S: Record safe failure reason
  end
```

Support UI never previews quarantine objects. Downloads are authorized per request and use short-lived URLs. Access is audited.

## 7. Authorization Matrix Shape

Authorization is policy-based and rechecked in handlers.

| Action family | Customer Owner | Billing | Technical | Partner | Internal Commercial | Internal Support | Evidence Admin |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Organization ownership/roles | yes + recent auth | no | no | no | dual-approved recovery only | no | no |
| Accept Offer/order | yes | yes if granted | no | no | assisted, audited | no | no |
| Payment/Invoice view | yes | yes | masked status only | no | scoped | scoped when case-bound | no |
| License/Device/Release | yes | view | manage if granted | scoped handoff | view | support scope | no |
| Readiness/handoff | yes | view | manage | engagement scope | view | scoped | no |
| Diagnostics | consent/manage | no | consent/manage | engagement scope only | no | named case scope | no |
| Claims/Evidence publish | no | no | no | no | draft only | view | joint approval |

Ownership recovery, less-restrictive Evidence publication, refund exceptions, manual payment confirmation, and high-impact entitlement changes require separation of duties and a reason.

## 8. Data Protection

- Classify fields as Public, Account Personal, Organization Confidential, Financial, Entitlement Secret, Diagnostic Restricted, or Audit.
- Managed database/storage encryption and TLS are mandatory. Highly sensitive tokens are hashed or envelope-encrypted with a managed key.
- Email/phone search uses normalized keyed hashes or narrowly scoped indexes; UI projections mask values unless the action and role require disclosure.
- Browser/server/provider tokens, Activation Grants, download grants, diagnostic URLs, and signed payload bytes are excluded from logs, traces, analytics, and error details.
- Customer closure deletes the separately controlled subject-key mapping and pseudonymizes eligible references. Financial, fraud, entitlement, and audit facts remain under their policy class and legal hold.
- Metrics never use account, Organization, email, device, License, or order identifiers as dimensions.

## 9. Reliability and Degraded Modes

| Dependency/state | Public Website | Portal reads | Mutations |
| --- | --- | --- | --- |
| OIDC unavailable | Governed public snapshots available | Existing valid BFF sessions read until server expiry | Sign-in/recent-auth actions unavailable |
| PostgreSQL unavailable | CDN-approved public snapshots only | Unavailable with clear status | Fail closed; no queued browser writes |
| Payment provider unavailable | Offer/fit available | Order and existing status available | Payment start paused; bank-transfer path only if independently healthy |
| Payment outcome unknown | Available | Shows unknown/reconciliation state | Duplicate payment disabled |
| Signing unavailable | Available | Paid Order shows provisioning delay | Payment remains recorded; signing retries; no unsigned entitlement |
| Product/Release Evidence stale | Last approved content labeled stale where allowed | Historical records available | PurchaseEligibility fails closed |
| Pos.Cloud unavailable | Commercial functions available | Health marked unavailable/stale | No effect on commerce or entitlement |
| Diagnostics scanner unavailable | Support text/status available | Existing trusted assets available | New uploads remain inaccessible in quarantine then expire/delete |
| Commercial Platform unavailable | No new web flows | Unavailable | Already-issued desktop entitlement remains valid offline within policy |

Outbox backlog age, unknown payment count, pending signing age, quarantine age, stale eligibility, RLS denials, session failures, and notification dead letters have alerts and operator runbooks.

## 10. Deployment and Recovery

```mermaid
graph LR
  Dev --> Staging --> Pilot --> Production
  Source --> Build[Reproducible build + SBOM + signing]
  Build --> Migrate[Expand migration job]
  Migrate --> Canary[Web/Worker canary]
  Canary --> Promote[Progressive promotion]
  Promote --> Contract[Later contract migration]
```

- Pin SDK and dependency locks; build immutable images once and promote by digest.
- Run schema compatibility, RLS, backup, migration, rollback, and outbox replay checks before canary.
- Readiness checks prove required database/schema and configuration; liveness does not depend on optional external providers.
- Web replicas share a protected Data Protection key ring and PostgreSQL BFF sessions.
- Secrets and signing permissions use workload identity; no production secret is a deployment variable value.
- Roll back application image without rolling back schema. Destructive contract migration waits until no rollback image depends on old fields.
- PostgreSQL PITR, encrypted object versioning, and configuration-as-code are restored in exercises. Exercises include inbox/outbox replay and proof that duplicates do not repeat financial or entitlement effects.
- Unrestricted GA remains blocked until RTO 4h, portal/commerce/entitlement RPO 15m, governed-content RPO 24h, security, accessibility, payment, US-20, US-30, legal, and no-Sev-1/2 gates are signed.

## 11. Testing Strategy

1. **Domain:** Offer arithmetic/rounding, transitions, capacity, Trial policy, Evidence state, retention decisions.
2. **Architecture:** project dependency direction, internal namespace leakage, module schema ownership, no cross-schema SQL, no forbidden UI/native control patterns.
3. **PostgreSQL integration:** real migrations, RLS, explicit transaction/`SET LOCAL`, pooled-connection leakage, unique/idempotency races, inbox/outbox crash recovery.
4. **Contracts:** OpenAPI snapshots; payment webhook fixtures; OIDC claims; signed V1/V2 License and Device artifacts; key rotation/revocation; Pos.Cloud health schema.
5. **Security:** cross-Organization access, stale membership, recent-auth, CSRF, replay, enumeration, Trial abuse, archive bomb/traversal/symlink, redaction, rate limits.
6. **Components:** every state in the UX state vocabulary, keyboard focus, validation summaries, narrow layouts, masked data, role/disabled variants.
7. **Real E2E:** UJ-1..UJ-5 and failure branches across 320/390/1024/1440, with authentic PostgreSQL and test adapters or provider sandboxes. Restart/retry cases reuse no disposed locators and prove persistence.
8. **Operational:** load/soak, webhook burst, outbox backlog, signing outage, OIDC outage, PITR/object restore, deployment rollback, and no-duplicate replay.

Required release tests may not skip. Test evidence records commit/image/database migration versions, execution counts, artifacts, and signer.

## 12. Delivery Sequence

| Slice | Build first | Exit proof |
| --- | --- | --- |
| 0. Foundation | `global.json`, locked dependencies, Commercial projects, Contracts projects, module boundary tests, PostgreSQL/Testcontainers, migrations, RLS, Actor/Organization context, outbox/inbox, telemetry | Cross-tenant and crash-replay tests pass |
| 1. Truthful public funnel | ProductTruth publication, public SSR, fit, synthetic Demo, CommercialCatalog Offer | Versioned Evidence and VND Offer reproduction; CWV/accessibility baseline |
| 2. Account/Trial | OIDC adapter, BFF session, Organization/membership, Trial entitlement/bootstrap, mission state | MFA/recent-auth, one-Trial concurrency, restart and abuse tests |
| 3. Controlled commerce | PurchaseEligibility, Order, online provider port, bank transfer, webhook inbox, Invoice record, unknown/reconciliation UI | No duplicate charge/order; unknown and retry drills |
| 4. Entitlement/downloads | Paid process manager, managed signing, License/Device/capacity, grants, V1/V2 desktop compatibility, Release authorization | Key rotation, concurrent redemption, offline-grace and desktop contract tests |
| 5. Onboarding/support | Readiness/handoff, Partner scope, support request, quarantine, health summary, renewal actions | Role isolation, archive attacks, consent/expiry, degraded-mode tests |
| 6. Administration/GA evidence | Commercial and Evidence admin, audit export, retention/closure, operational dashboards/runbooks | Signed pilot evidence and all PRD unrestricted-GA gates |

Do not begin unrestricted self-service purchasing in Slice 3; the Commerce gate remains controlled-pilot-only until Slice 6 evidence and the PRD's external gates are approved.

## 13. Decision-Gate Assumptions

These do not block story decomposition but do block named implementation moments:

- **OIDC provider:** choose before production IdentityAccess adapter; local test issuer is allowed only in non-production.
- **Online payment provider:** choose before provider adapter; Commerce state machine and port are provider-neutral.
- **Invoice/tax/e-contract provider and policy:** choose before production Invoice publication.
- **Azure region/residency:** choose before provisioning; logical ports and module boundaries are fixed.
- **Retention periods and support response targets:** owners approve before pilot customer data.

A change to modular-monolith ownership, PostgreSQL/RLS tenancy, SSR/BFF authentication, immutable Offer/financial snapshots, asynchronous signing, or desktop offline entitlement is an architecture change, not a story-local implementation choice.
