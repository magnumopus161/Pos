---
stepsCompleted:
  - step-01-validate-prerequisites
  - step-02-design-epics
  - step-03-create-stories
  - step-04-final-validation
inputDocuments:
  - _bmad-output/planning-artifacts/prds/prd-Pos-2026-09-09/prd.md
  - _bmad-output/planning-artifacts/prds/prd-Pos-2026-09-09/addendum.md
  - _bmad-output/planning-artifacts/architecture/architecture-Pos-2026-09-09/ARCHITECTURE-SPINE.md
  - _bmad-output/planning-artifacts/architecture/architecture-Pos-2026-09-09/SOLUTION-DESIGN.md
  - _bmad-output/planning-artifacts/architecture/architecture-Pos-2026-09-09/reconcile-prd-ux.md
  - _bmad-output/planning-artifacts/ux-designs/ux-Pos-2026-09-09/DESIGN.md
  - _bmad-output/planning-artifacts/ux-designs/ux-Pos-2026-09-09/EXPERIENCE.md
---

# Beans & Bills Commercial Web Platform - Delivery Breakdown

## Overview

This document provides the complete epic and story breakdown for the Beans & Bills Commercial Web Platform, decomposing the requirements from the finalized PRD, UX design contract, and architecture spine into implementable stories.

## Requirements Inventory

### Functional Requirements

FR1: Anonymous visitors can explore task-oriented Beans & Bills POS outcomes by café, restaurant/table-service, and takeaway scenarios and by owner/manager, cashier/service, kitchen, and accountant roles, with optional Modules visibly distinguished from the base Plan.

FR2: Visitors can search and filter a capability catalogue by scenario, role, Module, offline availability, and readiness state, with each result consistently classified as core, optional, conditional, pilot-only, or unavailable.

FR3: Authorized content administrators can publish a material Capability Claim only with scope, status, review date, and supporting Evidence; stale or withdrawn Evidence triggers governed review/unpublication and all claim changes retain audit history.

FR4: Visitors can inspect supported platforms, operating constraints, tested hardware/provider status, known limitations, and unsupported scenarios before Offer acceptance, with “not certified” distinct from “not supported” and material limitations explicitly acknowledged.

FR5: Visitors can run resettable, synthetic browser demonstrations for café counter sale through payment/shift summary and restaurant table order through kitchen dispatch/payment, with summaries distinguishing simulated, supported, conditional, and unavailable behavior and exits into Fit Assessment or Trial.

FR6: Visitors can complete, save, authenticate, and resume a guided Fit Assessment covering shop type, Locations, Devices, service model, volume, workflows, connectivity, hardware, integrations, and deployment preference; recommendations explain their inputs/rules and contradictions route to assisted review or not-suitable.

FR7: The system produces a versioned, explainable Fit Result containing matched capabilities, limitations, blockers, required Readiness Checks, and a safe next action, including an honest “not currently suitable” outcome.

FR8: Visitors can see public VND baseline pricing for Plans, Modules, capacity, services, and support without contact capture, including explicit custom-quote triggers, recurring/one-time separation, tax inclusion, billing term, and effective date.

FR9: Visitors can configure a Plan, compatible Modules, Locations, Devices, and services into a versioned Offer; dependency and incompatibility rules are explained, no optional item is silently added, and price-changing edits create a new version.

FR10: The system presents itemized recurring software, one-time onboarding, hardware/provider estimates, tax, and optional Module costs with assumptions and ranges; accepted Offers snapshot authoritative price/discount/tax rules and VND integer calculations reconcile exactly through Order, payment, and Invoice.

FR11: Visitors or Customer Accounts can create a time-bounded, revocable share link or downloadable Fit Result and Offer summary that contains no auth/activation secrets and shows Offer version and expiry.

FR12: An eligible Customer Account can start one abuse-controlled, Organization-isolated, time-bounded scenario Trial whose scope, expiry, conversion terms, and included capabilities are explicit and whose expiry never creates a paid Order or License.

FR13: Trial participants can complete scenario-appropriate role practice missions for selling, payment, reporting, and recovery and inspect progress without mission completion being represented as production certification.

FR14: An Organization administrator can convert an eligible Trial without repeating the Fit Assessment, after confirming an allowlisted carry-forward manifest; synthetic transactions, practice users, demo credentials, provider secrets, and simulated payments are excluded, and retries do not duplicate Orders or Licenses.

FR15: A person can register, verify, authenticate, sign out, recover, and revoke Customer Account sessions; failures do not disclose account existence and privileged actions require recent or stepped-up authentication.

FR16: Organization administrators can invite/remove members, separate billing/License/support/read-only roles, transfer ownership safely, and use dual-approved audited staff recovery; the last administrator cannot be removed and historical audit remains immutable.

FR17: An authorized buyer can idempotently accept a current valid Offer and create an Order that records the exact Offer, terms, acknowledgements, actor, and time; expired/superseded Offers fail closed.

FR18: An authorized buyer can pay through one configured online provider or assisted/manual Invoice path with distinct pending, paid-provisioning, paid, failed, cancelled, refunded, disputed, and unknown outcomes; one correlation key links the commercial thread and duplicate/out-of-order events cannot duplicate charge, Order, or License.

FR19: Authorized Organization members can view and download immutable commercial Orders, payment status, and invoices whose totals reconcile and whose corrections/refunds preserve originals and explanatory states.

FR20: Authorized operators can request cancellation/refund under published policy and staff can resolve cancellation, partial/full refund, or dispute with append-only audit and disclosed entitlement/grace/capacity effects; offline Locations are not silently terminated.

FR21: Each completed eligible Order issues exactly one correct License showing edition, validity, Location/Device capacity, Modules, and renewal; provisioning failure remains visible/recoverable and no signing keys or reusable secrets are exposed.

FR22: License administrators can view, name, revoke, and replace Devices within capacity, with version/last-validation context, audited exact-Device changes, explicit offline enforcement timing, and capacity release before subsequent activation.

FR23: License administrators can create and revoke a short-lived, single-use Activation Grant bound to Organization, License, platform/Device challenge, expiry, nonce, and capacity; concurrent redemption is atomic, replay/alteration fails closed, plaintext is not retained, and successful redemption notifies the administrator.

FR24: Authorized members can view and retry verified Release downloads permitted by License channel/platform, including version, build, date, compatibility, notes, checksum, and signature status; withdrawn, incompatible, unsigned, expired, or partial artifacts cannot be used as valid Releases.

FR25: Authorized buyers can explicitly renew or request permitted capacity/Module changes with effective date, prorating policy, Total Cost, and entitlement impact visible before acceptance; failed changes do not shorten existing entitlement and reminders are configurable.

FR26: The Portal explains Trial, active, offline-grace, expired, and invalid License states with recovery actions that match actual POS behavior and never suggest clock rollback, tampering, or state deletion as valid extension mechanisms.

FR27: Organization administrators can create and resume a Location-specific onboarding plan from accepted Fit/Offer context; every Readiness Check has status, owner, guidance, optional Evidence, persistence, and required checks cannot be silently removed.

FR28: Onboarding covers conditional device/OS, network, import, menu/configuration, roles/training, backup/recovery, payment/provider, e-invoice, hardware, and launch-support checks, and external certification remains unresolved until required Evidence exists.

FR29: An Organization can grant a bounded internal operator or Partner access to named Organizations, Locations, onboarding tasks, and time windows; customer approval gates diagnostic/sensitive sharing and completion/ownership transfer are audited.

FR30: Authorized customer and deployment operators can record a launch decision and produce a readiness summary; blockers prevent Ready unless a reasoned exception is authorized, and the artifact distinguishes software checks from physical/provider/production certification while recording people, time, limitations, and recovery plan.

FR31: Authorized members can create, track, update, and close Organization-scoped support requests with explicit severity, Location/Device/Release context, consent, attachments, response target, secret redaction/rejection, and immutable status history.

FR32: Customers can preview and attach a consent-bound redacted diagnostic bundle or selected health facts with time-bounded audited access; server controls independently enforce type, archive, malware, redaction, and retention policy and exclude merchant personal/payment secrets absent a separately governed workflow.

FR33: Authorized members can view a commercial health summary combining License, Device, Release, backup-readiness, onboarding, and support state; stale or missing data appears Unknown and absent telemetry is never interpreted as healthy.

FR34: Before renewal, authorized buyers can review source-qualified entitlement usage, readiness work, support history, current price, and available changes; renewal remains explicit and no unapproved automatic renewal occurs.

FR35: Authorized internal staff can manage versioned Plans, Modules, dependencies, prices, discounts, capacity, Offer validity, and commercial policies with preview/publish states, separation of approval for high-impact changes, audit, and no rewriting of accepted Offers.

FR36: Authorized staff can manage and roll back versioned Capability Claims, Evidence, compatibility entries, Release notes, legal content, and translations; publication detects stale, inconsistent, or unsupported claims without deleting history.

FR37: Authorized support staff can locate Organizations, Orders, Licenses, Devices, onboarding records, and support requests with minimized data exposure; sensitive mutations capture reason/actor/time/before-after state and customer impersonation requires explicit consented audited support mode.

FR38: Authorized staff can register Partners and assign/revoke time-bounded Organization engagements without global customer visibility; engagement closure retains handover Evidence, while commissions, payouts, and reseller storefronts remain outside MVP.

### NonFunctional Requirements

NFR1: Security — All authenticated/commercial traffic uses secure transport; identity, payment, License, Device, download, diagnostics, and staff operations use least privilege, MFA/recent authentication where privileged, revocable sessions, rate limits, anti-replay, audit, and managed secrets; raw card credentials and private signing material never enter the application boundary.

NFR2: Privacy and data minimization — Anonymous analytics and authenticated data are separated; collection is purpose-limited; personal/diagnostic/commercial data has documented record-class retention, legal hold, access, export, deletion, and anonymization behavior; diagnostics are consent-bound and redacted by default.

NFR3: Reliability and consistency — Commerce, entitlement, renewal, refund, and activation are idempotent and expose recoverable partial-failure states; Platform outages do not invalidate issued offline POS entitlement; authenticated services target 99.5% monthly availability, RTO 4 hours, Portal/commerce/entitlement RPO 15 minutes, governed-content RPO 24 hours, with dependency-specific degraded behavior and exercised recovery before unrestricted GA.

NFR4: Performance — Public pages meet Core Web Vitals “good” at p75 on representative Vietnamese mobile networks and meaningful content within 2.5 seconds p75; Fit/pricing/Portal/License input is acknowledged within 500 ms and ordinary non-provider operations complete within 2 seconds p95; external waits are bounded and visibly recoverable.

NFR5: Accessibility and responsive behavior — Website, Portal, Demo, and administration conform to WCAG 2.2 AA and support keyboard-only, screen readers, 200% zoom, reduced motion, and widths from 320px upward; price, status, error, and certification meaning never depends on color alone.

NFR6: Localization and money — Customer-facing MVP content is Vietnamese; VND uses exact integer accounting and consistent formatting; dates, times, taxes, and legal content identify locale and effective period, while layouts tolerate future English expansion.

NFR7: Observability and supportability — Material failures expose safe correlation IDs; logs redact authentication, payment, License, personal, and diagnostic secrets; monitoring distinguishes Website, Portal, commerce provider, entitlement, downloads, and support integrations; customer status never asserts certainty for unknown dependencies.

NFR8: Content and evidence freshness — Capability, pricing, compatibility, legal, and Release content has ownership/review cadence; authoritative feature/release Evidence requires joint approval; stale/inconsistent inputs fail closed for new or less-restrictive claims while safe last-approved snapshots and historical accepted Offer reproduction remain available.

### Additional Requirements

AR1: Establish the greenfield Commercial structural seed in the existing solution: pin .NET SDK 10.0.303 with `latestPatch`, add dependency-free `Pos.Commercial.Contracts` and `Pos.Distribution.Contracts`, plus `Pos.Commercial`, Infrastructure, Web, Worker, migration, unit/integration/E2E projects, and locked NuGet/npm/Shadcn dependencies.

AR2: Implement a modular monolith containing IdentityAccess, Organizations, ProductTruth, CommercialCatalog, Qualification, Commerce, Entitlements, Onboarding, Support, and Platform; modules own schemas/migrations/contracts and architecture tests prohibit internal references, cross-schema SQL, synchronous cross-module command mutation, and provider-type leakage.

AR3: Use PostgreSQL 18 with one schema per module and `OrganizationId` on each tenant row; every tenant operation explicitly begins a transaction before `SET LOCAL app.organization_id`; RLS and pooled-connection isolation tests are mandatory, Web has no bypass, and Worker duties use separate least-privilege roles.

AR4: Implement SSR-first Razor Components with progressive enhancement and a BFF: the browser holds only an opaque Secure/HttpOnly/SameSite cookie, tokens are encrypted in server-side PostgreSQL sessions, replicas share protected Data Protection keys, OIDC uses Authorization Code + PKCE, and browser mutations require antiforgery.

AR5: Resolve current Actor and Organization scope from server data for every authenticated action; provider identity owns credentials/MFA/recovery, Organizations owns local authorization, and client Organization IDs or stale identity role claims never authorize access.

AR6: Use UUIDv7 IDs, stable idempotency keys, expected versions where races occur, and transactional local audit/outbox writes; consumers persist inbox keys before effects and cross-module processes use monotonic local projections and compensations rather than distributed transactions.

AR7: Use exact `long` minor-unit Money plus ISO currency, VND-only MVP, and immutable Offer snapshots containing complete line, discount, tax, rounding, estimate, limitation, Evidence, validity, eligibility-version, and content-hash data; Commerce never recalculates accepted history from live catalogue state.

AR8: Commerce owns authoritative versioned PurchaseEligibility and append-only Order/payment/Invoice/refund/dispute records; stale, unknown, withdrawn, or non-pilot eligibility blocks acceptance, cached CTA state never authorizes, and authenticated provider webhook evidence is persisted before monotonic reconciliation.

AR9: Extract versioned V1/V2 desktop distribution contracts; production P-256 signatures use a non-exportable managed-key operation, signed payloads include key/audience/nonce/source/validity/capacity, unknown versions fail closed, and key rotation supports active/retiring/revoked trust states.

AR10: Redeem Activation Grants through two asynchronous transactions around managed signing: atomically consume/hash-check grant, reserve capacity, create Pending Device and outbox request; sign idempotently; then store artifact and activate Device, with same-fingerprint retries returning the existing operation/result.

AR11: ProductTruth publishes only immutable approved snapshots with status, Evidence class, owner, review/effective dates, and audit; immediate safety withdrawal may restrict availability, while less-restrictive publication requires approval and accepted Offers retain referenced snapshots.

AR12: Keep browser Demo deterministic/synthetic and merchant-write-free; Trial practice transactions and users stay local to desktop POS, the Platform stores explicit mission/checklist events only, and conversion uses an allowlisted manifest.

AR13: Diagnostics use short-lived direct-upload grants into quarantine and streaming controls for byte size, normalized paths, traversal/symlink rejection, magic-byte validation, archive count/depth/expansion ratio, malware scan, redaction, consent, recipient scope, timeout, retention, trusted promotion, and deletion on failure.

AR14: Sensitive commands append immutable local audit facts with actor, Organization/Location scope, action, target, reason, correlation ID, before/after hashes, and UTC time; Platform builds a centralized authorized projection asynchronously and no secret/raw sensitive payload is audited.

AR15: External identity, payment, email, storage, scanning, Release Evidence, Pos.Cloud, and activation seams use HTTPS or broker ports and `/api/v1` contracts with camelCase JSON, RFC 7807 stable error codes/correlation IDs, RFC 3339 UTC, UUID strings, explicit idempotency, bounded timeout/retry/circuit/degraded/reconciliation policy, and version overlap for breaking changes.

AR16: Emit redacted OpenTelemetry traces, metrics, and structured logs with W3C context; alert on outbox age, unknown payments, pending signing, quarantine age, stale eligibility, RLS denials, session failures, and notification dead letters; customer/personal IDs are prohibited metric dimensions.

AR17: Deploy immutable Web, role-separated Worker, and migration-job images through dev/staging/pilot/production using expand-migrate-contract, point-in-time PostgreSQL recovery, encrypted/versioned objects, workload identity, managed secrets, and rollback that never requires schema rollback.

AR18: First infrastructure projection uses Azure Front Door/CDN/WAF, Container Apps, PostgreSQL Flexible Server, Service Bus, Blob quarantine/trusted containers, Key Vault, and Azure Monitor, while application code remains isolated behind provider-neutral ports and region/residency remains a pre-provisioning gate.

AR19: Implement domain, architecture, real-PostgreSQL Testcontainers, RLS/tenant isolation, provider/signed-contract, component, security, and real Playwright E2E suites; required release tests cannot skip and evidence records commit/image/migration, counts, artifacts, and signer.

AR20: Preserve `Pos.Cloud` as separately deployed read-only health projection with no shared database and only a future versioned allowlisted health API; its failure cannot block commerce, entitlement, or desktop POS operation.

AR21: Implement separately controlled subject-key mapping and pseudonymization for closure while immutable financial/fraud/entitlement/audit records follow approved retention and legal hold.

AR22: Expose explicit degraded states for OIDC, PostgreSQL, payment, signing, Evidence, Pos.Cloud, diagnostics, and total Platform outages; commercial mutations fail closed while governed public snapshots and already-issued offline entitlement remain available where defined.

AR23: Treat exact OIDC/payment/Invoice providers, Azure region/residency, retention periods, and support targets as named pre-production gates; stories must not invent production policy, publish unapproved values, or weaken controlled-pilot eligibility.

### UX Design Requirements

UX-DR1: Implement the Beans & Bills brand token layer using cream `#FAF5EE`, warm ink `#3A302A`, white cards, terracotta `#974817`, sand neutrals, and separate positive/warning/destructive semantic families; dark mode is outside MVP.

UX-DR2: Use EB Garamond only for restrained display headings/totals and Manrope for navigation, forms, tables, prices, status, and body copy; preserve 14px minimum body text, 62–72 character prose measure, and tabular financial numerals.

UX-DR3: Preserve the flat compact visual system: hierarchy through border, tone, spacing, and typography; no shadows, decorative gradients, oversized pills, opacity-reduced disabled text, or decorative dashboard chrome.

UX-DR4: Use `Unpoly.Blazor.Shadcn` equivalents for all available controls; visible persistent labels, searchable dynamic Organization/Location selectors, and shared editor/dialog styling are mandatory.

UX-DR5: Implement the public Website as mobile-first and Portal/admin as desktop-primary but fully functional from 320px, with capped public content, single-column narrow layouts, table-to-labeled-card transformations, and no lost capabilities.

UX-DR6: Implement a public header with role/scenario navigation, one primary Fit CTA, current-section exposure, and focus-trapped Shadcn Sheet navigation that restores focus on narrow screens.

UX-DR7: Implement hero sections with one promise, qualification sentence, primary and lower-commitment actions, and a reachable status/limitation cue; do not use generic café stock photography as product proof.

UX-DR8: Implement the scenario selector as three flat bordered static choices whose selected state uses tint plus a visible marker and whose content changes only on activation, never hover.

UX-DR9: Implement the capability filter with multi-filter controls, URL-preserved state, applied-filter summary/chips, result count, `Xóa bộ lọc`, and controlled search that does not lose typed values.

UX-DR10: Implement Evidence disclosure with readable collapsed claim/status and expanded scope, review date, source category, limitations, and owner; certification meaning must never be icon-only.

UX-DR11: Implement the Fit stepper with one decision group per step, visible progress, vertical narrow behavior, signed-in autosave after valid non-commercial changes, and device-local anonymous progress until account consent.

UX-DR12: Implement accessible Choice cards as one radio/checkbox target containing description and price; selection changes border/tint rather than size.

UX-DR13: Implement the Fit Result panel with exact outcome first, followed by matched needs, limitations, blockers, cost, and one state-appropriate CTA; not-suitable results cannot expose purchase.

UX-DR14: Implement Price breakdown with stable separate rows for recurring, one-time, third-party estimate, tax, discount, and payable total; totals reconcile visually/programmatically and are announced once to screen readers.

UX-DR15: Implement Eligibility gate inline beside the decision, explicitly showing self-service, approval-required, quote-only, or unavailable and changing the CTA label/availability accordingly.

UX-DR16: Implement Status timeline with textual and structural completed/current/blocked/pending states, inspectable correlation-grouped repeated events, and no color-only meaning.

UX-DR17: Implement a searchable Organization/Location switcher preceding Portal navigation; switching warns on unsaved work and never changes the scope of a submitted operation.

UX-DR18: Implement a stable role-scoped Portal sidebar on desktop and a Sheet on narrow widths, always retaining visible Organization/Location context and excluding unauthorized/internal routes from discovery.

UX-DR19: Implement Data table/list patterns with captions, filters, pagination, empty/no-result/error states, keyboard-accessible overflow where comparison tables remain, and labeled mobile cards where appropriate; no infinite scroll.

UX-DR20: Implement Sensitive action dialogs using the product-editor reference surface and consequence-first copy, affected object, effective timing, required reason, recent-auth state, explicit confirmation, focus trap, and trigger focus restoration.

UX-DR21: Implement Activation Grant reveal as a one-time bordered monospace panel with equally prominent expiry, accessible copy confirmation, no history/log redisplay, and persistent revoke action.

UX-DR22: Implement Diagnostic preview listing included/excluded categories, redaction, size, retention, recipients, and consent expiry before submission.

UX-DR23: Implement persistent Inline alerts for money, entitlement, Evidence, privacy, unknown outcomes, and next actions; toasts may confirm but cannot be the sole evidence of important state.

UX-DR24: Implement Empty states with business meaning and at most one primary action plus documentation, and distinguish them from filtered zero-result states that preserve filters and offer reset.

UX-DR25: Implement compact Pagination with explicit previous/next, current page, and total/page count; commercial and audit lists cannot use infinite scroll.

UX-DR26: Implement all universal states: skeleton initial load, empty, no results, field-plus-summary validation, saving, in-place success, recoverable error with correlation ID, unknown outcome with duplicate action frozen, permission denied, session expiry/resume, offline, and stale concurrent edit.

UX-DR27: Use the exact Vietnamese product-truth vocabulary `Đã xác minh`, `Có điều kiện`, `Chỉ pilot`, `Chưa chứng nhận`, `Không hỗ trợ`, `Đã hết hạn`, and `Đã thu hồi`, preserving conditional/pilot qualifications even in positive styling.

UX-DR28: Use the explicit commerce lifecycle from draft through accepted/payment/reconciliation/provisioning/completed plus cancellation/failure/refund/dispute; unknown provider outcome must never return an enabled pay action.

UX-DR29: Make Trial/conversion show expiry, missions, eligibility, and data class; conversion groups data as `Sẽ giữ lại`, `Sẽ xóa`, and `Cần xuất thủ công` and requires acknowledgement before destructive cleanup.

UX-DR30: Separate Portal License/Device status from offline enforcement timing and show Activation Grant bound target and unused/redeemed/revoked state without plaintext redisplay.

UX-DR31: Preserve one safe next action in calm operational Vietnamese, naming the object and state and explicitly warning what not to repeat for unknown outcomes; do not use false urgency, unsupported savings, certification, or generic success language.

UX-DR32: Support browser Back restoring prior filters, scroll, and Fit step without mutation resubmission; permit autosave only for non-commercial drafts and require explicit confirmation for Offers, payments, refunds, entitlement, ownership, and publication.

UX-DR33: Enforce one modal layer, no hover-only/drag-only/gesture-only actions, no autoplay or countdown urgency, and no commercial submission on blur or selection change.

UX-DR34: Meet the accessibility floor with one named `main` and visible `h1` per route, skip link, structured headings, programmatic labels/errors, visible focus, focus trap/restoration, polite live regions, accessible tables, 44px targets except constrained repeated controls, keyboard/screen-reader Demo transcript, reduced motion, and 400%/320px reflow.

UX-DR35: Preserve authentication/payment state across external-browser transitions from social-app webviews and restore the interrupted Fit, Offer, Trial, activation, or support intent after successful authentication.

UX-DR36: Make staff and Partner access Organization-scoped, purpose/time-bounded, and visible to administrators; diagnostic consent and Organization closure surfaces must explain recipients, retained record classes, export availability, pending obligations, and immediate access effects.

UX-DR37: Prioritize Portal commercial status, blockers, and next action over analytics; no dashboard or metric appears without a journey-specific decision and no absent telemetry is rendered as healthy.

UX-DR38: Create real responsive and accessibility coverage for UJ-1 through UJ-5 and failure branches at 320, 390, 1024, and 1440 widths, including keyboard-only, screen-reader semantics, reduced motion, validation, permissions, persistence/restart, unknown outcomes, and no skipped required E2E tests.

### FR Coverage Map

FR1: Epic 2 - Explore task-oriented product outcomes by scenario and role.
FR2: Epic 2 - Search and filter the governed capability catalogue.
FR3: Epic 2 - Publish material Capability Claims only with current Evidence and audit history.
FR4: Epic 2 - Inspect supported platforms, tested compatibility, limitations, and unsupported scenarios.
FR5: Epic 2 - Run resettable synthetic café and restaurant demonstrations.
FR6: Epic 3 - Complete, save, authenticate, and resume a guided Fit Assessment.
FR7: Epic 3 - Receive a versioned, explainable Fit Result with safe next action.
FR8: Epic 3 - View public VND baseline pricing without contact capture.
FR9: Epic 3 - Configure compatible Plans, Modules, Locations, Devices, and services into a versioned Offer.
FR10: Epic 3 - Review exact recurring, one-time, third-party, tax, discount, and total costs.
FR11: Epic 3 - Create revocable Fit Result and Offer share links or downloads.
FR12: Epic 4 - Start one eligible, abuse-controlled, Organization-isolated Trial.
FR13: Epic 4 - Complete and inspect scenario-appropriate Trial missions.
FR14: Epic 4 - Convert eligible Trial data through an explicit carry-forward manifest.
FR15: Epic 1 - Register, verify, authenticate, recover, sign out, and revoke sessions securely.
FR16: Epic 1 - Manage Organization membership, scoped roles, ownership, and audited recovery.
FR17: Epic 5 - Accept a current eligible Offer and create an idempotent commercial Order.
FR18: Epic 5 - Pay online or use assisted invoicing with explicit reconciled outcomes.
FR19: Epic 5 - View immutable Orders, payment status, invoices, corrections, and refunds.
FR20: Epic 5 - Request and resolve cancellations, refunds, and disputes with governed entitlement effects.
FR21: Epic 6 - Issue exactly one correct License for an eligible completed Order.
FR22: Epic 6 - View, name, revoke, and replace Devices within License capacity.
FR23: Epic 6 - Create, redeem, and revoke secure single-use Activation Grants.
FR24: Epic 6 - View and download compatible, verified, License-authorized Releases.
FR25: Epic 6 - Renew or change capacity and Modules with explicit costs and effective dates.
FR26: Epic 6 - Understand Trial, active, grace, expired, and invalid License states and recovery actions.
FR27: Epic 7 - Create and resume Location-specific onboarding plans and Readiness Checks.
FR28: Epic 7 - Complete conditional deployment, provider, hardware, configuration, and training readiness.
FR29: Epic 7 - Grant bounded internal operator or Partner onboarding access.
FR30: Epic 7 - Record an auditable launch decision and readiness summary.
FR31: Epic 8 - Create and manage Organization-scoped support requests.
FR32: Epic 8 - Preview and attach consent-bound, quarantined, redacted diagnostics.
FR33: Epic 8 - View a trustworthy commercial health summary with explicit unknown states.
FR34: Epic 8 - Review source-qualified status and options before explicit renewal.
FR35: Epic 9 - Govern versioned Plans, Modules, prices, discounts, capacity, and policies.
FR36: Epic 9 - Govern Capability Claims, Evidence, compatibility, Releases, legal content, and translations.
FR37: Epic 9 - Locate and support customer records with minimized, audited access.
FR38: Epic 9 - Register Partners and govern bounded Organization engagements.

## Delivery Plan

# Epic 1: Secure Customer Accounts and Organizations

Customers can register, authenticate securely, create or join Organizations, manage role-scoped membership, and recover access safely.

### Story 1.1: Register and Verify a Customer Account

As a prospective customer,
I want to register and verify my email address,
So that I can securely save my commercial journey and access Organization features.

**Requirements:** FR15; AR1, AR2, AR4, AR5

**Acceptance Criteria:**

**Given** implementation starts from the existing solution
**When** the first Commercial vertical slice is established
**Then** the pinned .NET SDK, dependency-free contracts, Commercial domain/infrastructure/Web/Worker/migration/test projects, locked dependencies, and architecture-boundary tests required by AR1 and AR2 are added
**And** only the IdentityAccess and Platform persistence needed by this story is migrated.

**Given** a visitor is not authenticated
**When** they register through the configured OIDC provider
**Then** email verification is required before privileged access
**And** any safe Fit, Offer, Trial, activation, or support return intent is preserved.

**Given** the provider returns a verified identity through Authorization Code with PKCE
**When** the callback is validated
**Then** one local Customer Account is linked idempotently to the provider subject
**And** only an opaque Secure, HttpOnly, SameSite session cookie reaches the browser.

**Given** callback or registration validation fails
**When** the result is displayed
**Then** no session is created, account existence is not disclosed, and safe guidance includes a correlation ID
**And** tokens, codes, personal secrets, and raw claims are absent from logs.

**Given** registration is used at 320px, by keyboard, screen reader, 200% zoom, or reduced motion
**When** the visitor completes the flow
**Then** it remains fully operable under the shared visual and accessibility contract.

### Story 1.2: Authenticate and End Secure Sessions

As a verified customer,
I want to sign in and sign out securely,
So that I can access my authorized commercial workspace without exposing credentials or tokens.

**Requirements:** FR15

**Acceptance Criteria:**

**Given** a verified customer is signed out
**When** they sign in
**Then** the Platform validates OIDC state, nonce, issuer, audience, code, and PKCE before creating a rotated server-side session
**And** MFA is required when provider policy or the requested action requires it.

**Given** the customer signs out
**When** sign-out completes
**Then** the server-side session is revoked and the browser cookie is cleared
**And** authenticated routes require a new login.

**Given** a session is expired, revoked, or invalid
**When** an authenticated route or mutation is requested
**Then** the operation is rejected before business effects and a resumable session-expired state is shown.

**Given** requests move between application replicas
**When** the session remains valid
**Then** shared protected session and Data Protection state preserve access
**And** no bearer token is stored in browser-accessible storage.

### Story 1.3: Recover Access and Revoke Sessions

As a customer,
I want to recover access and revoke active sessions,
So that I can regain and protect my account without revealing whether it exists.

**Requirements:** FR15

**Acceptance Criteria:**

**Given** any visitor submits an account-recovery request
**When** the provider accepts the request
**Then** the Platform presents the same neutral response whether or not the account exists
**And** rate limiting prevents enumeration and automated abuse.

**Given** recovery succeeds or credentials are reset
**When** the customer returns
**Then** previous local sessions are revoked according to policy
**And** a fresh authenticated session is required.

**Given** an authenticated customer views active sessions
**When** they revoke another session or all sessions
**Then** the selected sessions stop authorizing subsequent requests
**And** the action records actor, target, time, and correlation ID without session secrets.

**Given** recovery cannot be completed automatically
**When** support escalation is offered
**Then** the customer receives safe guidance
**And** support cannot bypass governed ownership-recovery controls.

### Story 1.4: Create and Select an Organization Context

As a verified customer,
I want to create or select an Organization,
So that my commercial data and actions occur in the correct tenant scope.

**Requirements:** FR16

**Acceptance Criteria:**

**Given** an eligible verified customer has no Organization
**When** they create one with valid required details
**Then** the Organization and initial administrator membership are committed atomically
**And** retries do not create duplicates.

**Given** the customer belongs to multiple Organizations
**When** they select an Organization
**Then** the selected context is resolved from server-side membership and displayed before Portal navigation
**And** a client-supplied Organization ID never grants access.

**Given** the customer attempts to access another Organization
**When** RLS and authorization evaluate the request
**Then** tenant data is not returned or mutated
**And** pooled-connection tests prove scope does not leak between transactions.

**Given** unsaved work exists
**When** the customer changes Organization context
**Then** the Platform warns before discarding work
**And** a submitted operation retains its original server-resolved scope.

### Story 1.5: Invite Members and Manage Roles

As an Organization administrator,
I want to invite members and manage bounded roles,
So that billing, License, support, and read-only duties are separated safely.

**Requirements:** FR16

**Acceptance Criteria:**

**Given** an administrator enters a valid email and allowed role set
**When** they send an invitation
**Then** a single-use, expiring, Organization-bound invitation is created
**And** duplicate retries do not create multiple active invitations.

**Given** the invitee verifies the intended identity
**When** they accept an active invitation
**Then** membership is created only for the named Organization with the approved roles
**And** expired, revoked, replayed, or altered invitations fail closed.

**Given** an administrator changes or removes a member
**When** recent authentication and authorization succeed
**Then** subsequent requests use the new permissions and affected sessions are refreshed or revoked
**And** the last Organization administrator cannot be removed or demoted.

**Given** a user lacks Organization administration permission
**When** they inspect navigation or submit a membership mutation
**Then** controls are not discoverable and the server rejects the request before mutation.

### Story 1.6: Transfer Ownership and Govern Account Recovery

As an Organization owner,
I want to transfer ownership or request governed recovery,
So that control can change safely without a single staff member taking over my Organization.

**Requirements:** FR16

**Acceptance Criteria:**

**Given** the owner starts a transfer to an eligible administrator
**When** both parties complete recent authentication and explicit confirmation
**Then** ownership changes atomically and the Organization retains at least one administrator
**And** both parties are notified with no secret data.

**Given** either party cancels or the transfer expires
**When** the transfer is evaluated
**Then** ownership remains unchanged
**And** replay cannot complete the expired request.

**Given** normal owner recovery is unavailable
**When** staff-assisted recovery is requested
**Then** two independently authorized approvers, a reason, supporting Evidence, and a bounded effective window are required
**And** no single operator or impersonation session can approve and execute the recovery.

**Given** transfer or recovery completes
**When** audit history is viewed by an authorized party
**Then** actor, approvers, reason, time, target, and before/after hashes are visible
**And** immutable historical audit survives member removal and Organization closure.

# Epic 2: Governed Product Discovery and Interactive Proof

Visitors can explore truthful role/scenario-based capabilities, inspect Evidence and limitations, and use synthetic product demonstrations.

### Story 2.1: Explore Product Outcomes by Scenario and Role

As a visitor,
I want to explore outcomes relevant to my shop and role,
So that I can quickly understand whether Beans & Bills addresses my work.

**Requirements:** FR1

**Acceptance Criteria:**

**Given** a visitor opens public discovery
**When** they choose café, restaurant/table service, or takeaway and an owner, cashier/service, kitchen, or accountant role
**Then** the page presents task-oriented outcomes for that combination
**And** base Plan capabilities remain distinct from optional Modules.

**Given** a capability is conditional, pilot-only, unavailable, or unsupported
**When** it appears in discovery
**Then** its exact governed status and limitation are visible near the claim
**And** positive styling does not remove the qualification.

**Given** discovery is used on a narrow or wide viewport
**When** navigation and scenario choices adapt
**Then** all content and actions remain available without hover-only interaction
**And** browser Back restores scenario, role, and scroll state.

### Story 2.2: Search and Filter the Capability Catalogue

As a visitor,
I want to search and filter capabilities,
So that I can verify support for my specific workflows and constraints.

**Requirements:** FR2

**Acceptance Criteria:**

**Given** the capability catalogue is loaded
**When** the visitor filters by scenario, role, Module, offline availability, readiness state, or search text
**Then** matching results, applied filters, and result count update consistently
**And** the state is encoded in the URL for Back, refresh, and sharing.

**Given** combined filters return no results
**When** the zero-result state appears
**Then** filters remain visible and a `Xóa bộ lọc` action resets them to documented defaults
**And** the state is distinguished from an empty catalogue or loading failure.

**Given** results span multiple pages
**When** the visitor navigates pagination
**Then** previous/next, current page, and total/page count are accessible
**And** no infinite scroll is used.

### Story 2.3: Publish Evidence-Backed Capability Claims

As an authorized content administrator,
I want to govern material Capability Claims with Evidence,
So that public product statements remain truthful and reviewable.

**Requirements:** FR3

**Acceptance Criteria:**

**Given** a draft material claim lacks scope, status, owner, review date, or supporting Evidence
**When** publication is requested
**Then** publication fails with field-level and summary validation
**And** no less-restrictive claim becomes public.

**Given** a complete claim and Evidence are approved by required owners
**When** the immutable snapshot is published
**Then** public readers see status, scope, review date, Evidence category, and limitations
**And** the audit records actor, approvals, content hash, and effective time.

**Given** Evidence expires, is withdrawn, or becomes inconsistent
**When** freshness evaluation runs
**Then** affected new claims fail closed and existing claims enter governed review or safe unpublication
**And** historical accepted Offer reproduction remains available.

### Story 2.4: Inspect Compatibility and Known Limitations

As a prospective buyer,
I want to inspect tested compatibility and known limitations,
So that I can identify deployment risks before accepting an Offer.

**Requirements:** FR4

**Acceptance Criteria:**

**Given** a visitor opens compatibility information
**When** platform, OS, hardware, provider, or operating constraints are displayed
**Then** each entry identifies scope, tested status, Evidence date, limitation, and owner
**And** `Chưa chứng nhận` is distinct from `Không hỗ trợ`.

**Given** a material limitation applies to a contemplated Offer
**When** the visitor proceeds through Fit or Offer configuration
**Then** the limitation remains visible and requires explicit acknowledgement where defined
**And** purchase eligibility cannot bypass it.

**Given** compatibility Evidence is unknown or stale
**When** status is rendered
**Then** the UI does not infer support or health
**And** the visitor is directed to an honest assisted-review action.

### Story 2.5: Run the Café Counter Demonstration

As a café operator,
I want to try a synthetic counter-sale demonstration,
So that I can understand the supported sale-to-payment workflow without creating merchant data.

**Requirements:** FR5

**Acceptance Criteria:**

**Given** a visitor starts the café demo
**When** they add synthetic items, complete a simulated payment, and inspect a shift summary
**Then** the deterministic demo shows supported, simulated, conditional, and unavailable behavior explicitly
**And** it writes no merchant, commercial, License, or provider records.

**Given** the visitor resets or repeats the demo
**When** reset is activated
**Then** the demo returns to its known initial state
**And** repeated runs produce no cross-session data leakage.

**Given** the demo is keyboard- or screen-reader-operated
**When** state changes occur
**Then** focus order, live announcements, labels, transcript, and reduced-motion behavior remain accessible
**And** exits to Fit Assessment and Trial are available.

### Story 2.6: Run the Restaurant Service Demonstration

As a restaurant operator,
I want to try a synthetic table-to-kitchen demonstration,
So that I can understand service and kitchen coordination before a Trial.

**Requirements:** FR5

**Acceptance Criteria:**

**Given** a visitor starts the restaurant demo
**When** they open a table order, add synthetic items, dispatch to a simulated kitchen, and complete payment
**Then** the deterministic journey exposes each state and actor handoff
**And** simulated outcomes are never presented as production certification.

**Given** a conditional or unsupported workflow is reached
**When** the demo explains it
**Then** the applicable limitation and next safe action are visible
**And** the visitor cannot convert a simulated event into a commercial record.

**Given** the visitor leaves and returns through browser navigation
**When** the safe demo state is restored
**Then** no mutation is resubmitted
**And** reset and exits to Fit Assessment or Trial remain available.

# Epic 3: Fit Assessment, Pricing, and Explainable Offers

Visitors can determine product fit, understand transparent costs, configure a versioned Offer, and save or share their result.

### Story 3.1: Complete and Resume a Fit Assessment

As a prospective customer,
I want to complete and resume a guided Fit Assessment,
So that recommendations reflect my real operating context without making me start over.

**Requirements:** FR6

**Acceptance Criteria:**

**Given** a visitor begins an assessment
**When** they provide shop type, Locations, Devices, service model, volume, workflows, connectivity, hardware, integrations, and deployment preference
**Then** one accessible decision group appears per step with visible progress and validation
**And** browser Back restores the prior step without submitting a mutation.

**Given** the visitor is anonymous
**When** valid progress changes
**Then** it remains device-local until explicit account consent
**And** no personal account is silently created.

**Given** the visitor authenticates or returns as a customer
**When** saved progress is resumed
**Then** the latest valid assessment is restored idempotently
**And** contradictory inputs are preserved for assisted review rather than silently normalized.

### Story 3.2: Receive an Explainable Fit Result

As a prospective customer,
I want an explainable Fit Result,
So that I understand matches, limitations, blockers, and the safest next action.

**Requirements:** FR7

**Acceptance Criteria:**

**Given** a valid assessment is submitted
**When** deterministic qualification rules run
**Then** a versioned result records inputs, rule version, matched capabilities, limitations, blockers, required Readiness Checks, and outcome
**And** retries return the same result for the same versioned input.

**Given** requirements contradict support or eligibility
**When** the result is rendered
**Then** `not currently suitable` or assisted review is shown honestly
**And** no purchase action is exposed for an ineligible result.

**Given** a result is displayed
**When** assistive technology reads it
**Then** outcome appears first, followed by matches, limitations, blockers, cost context, and one safe next action
**And** status meaning does not depend on color.

### Story 3.3: View Public VND Pricing

As a visitor,
I want to view public baseline pricing without providing contact details,
So that I can estimate affordability before engaging sales.

**Requirements:** FR8

**Acceptance Criteria:**

**Given** approved pricing is effective
**When** the public pricing page loads
**Then** Plans, Modules, capacity, services, and support show VND integer amounts, billing term, tax treatment, and effective date
**And** recurring, one-time, optional, and third-party estimates remain distinct.

**Given** an item requires a custom quote
**When** it is displayed
**Then** the trigger and known price range or unavailable amount are explicit
**And** no invented total or false savings claim appears.

**Given** pricing is stale, inconsistent, or withdrawn
**When** publication eligibility is evaluated
**Then** new less-restrictive pricing fails closed
**And** safe last-approved public content may remain with an explicit review state.

### Story 3.4: Configure a Compatible Versioned Offer

As a prospective buyer,
I want to configure a Plan and compatible options,
So that I can review an Offer suited to my Locations and Devices.

**Requirements:** FR9

**Acceptance Criteria:**

**Given** a valid Fit context or direct configuration journey
**When** the buyer selects Plan, Modules, Locations, Devices, and services
**Then** dependencies and incompatibilities are validated server-side and explained beside the choice
**And** no optional item is selected silently.

**Given** a price-affecting selection changes
**When** the configuration is saved
**Then** a new immutable Offer version is created with validity and PurchaseEligibility version
**And** prior versions remain reproducible.

**Given** the Offer is pilot-only, approval-required, quote-only, or unavailable
**When** eligibility is rendered
**Then** the status and corresponding allowed action are visible inline
**And** cached client state cannot authorize purchase.

### Story 3.5: Reconcile Authoritative Offer Totals

As a prospective buyer,
I want a transparent and exact cost breakdown,
So that I know what I will pay and why.

**Requirements:** FR10

**Acceptance Criteria:**

**Given** a versioned Offer is calculated
**When** totals are presented
**Then** recurring software, one-time onboarding, hardware/provider estimates, Modules, discount, tax, rounding, and payable total are separate stable rows
**And** all VND values use exact integer arithmetic and reconcile programmatically.

**Given** authoritative tax, discount, or rounding rules change
**When** a new Offer is calculated
**Then** the new rules apply only to the new Offer version
**And** accepted historical Offers retain their original complete snapshot.

**Given** totals are viewed on narrow screens or by a screen reader
**When** the breakdown changes
**Then** labels remain adjacent to values and the final total is announced once
**And** no horizontal layout hides commercial meaning.

### Story 3.6: Share or Download a Fit and Offer Summary

As a prospective buyer,
I want to share a bounded Fit Result and Offer summary,
So that stakeholders can review the same commercial context safely.

**Requirements:** FR11

**Acceptance Criteria:**

**Given** an authorized owner chooses to share
**When** they select expiry and create the share
**Then** a random, time-bounded, revocable link references the exact Fit and Offer versions
**And** the payload excludes authentication, activation, provider, and reusable secrets.

**Given** a recipient opens an active share or download
**When** content is rendered
**Then** version, expiry, pricing assumptions, eligibility, Evidence status, and limitations are visible
**And** the recipient receives no broader Organization access.

**Given** the link expires or is revoked
**When** it is reused
**Then** access fails closed with safe guidance
**And** revocation does not alter the original Fit Result or Offer history.

# Epic 4: Guided Trial and Safe Conversion

Eligible Organizations can start an isolated Trial, complete practice missions, and convert approved data safely into a commercial journey.

### Story 4.1: Start an Eligible Organization Trial

As an Organization administrator,
I want to start an eligible scenario Trial,
So that my team can evaluate realistic workflows without creating a paid commitment.

**Requirements:** FR12

**Acceptance Criteria:**

**Given** an Organization has an eligible Fit Result and no active or abuse-linked Trial
**When** an administrator confirms Trial scope and terms
**Then** one isolated, time-bounded Trial is created idempotently with capabilities, expiry, and conversion terms
**And** no paid Order or License is created.

**Given** eligibility is unknown, blocked, expired, or abuse controls reject the request
**When** Trial creation is attempted
**Then** it fails before provisioning with an explainable outcome and safe next action.

**Given** the Trial is active
**When** members access it
**Then** Organization isolation and role authorization apply
**And** synthetic Trial data cannot appear in production commercial records.

### Story 4.2: Complete Trial Practice Missions

As a Trial participant,
I want guided role-specific missions,
So that I can evaluate selling, payment, reporting, and recovery workflows.

**Requirements:** FR13

**Acceptance Criteria:**

**Given** an active Trial and participant role
**When** missions are listed
**Then** only scenario-appropriate missions, prerequisites, progress, and expected outcomes are shown
**And** mission events are explicit checklist facts rather than inferred merchant telemetry.

**Given** a mission is completed or retried
**When** progress is recorded
**Then** updates are idempotent and auditable within the Trial
**And** completion is labeled as practice, not production certification.

**Given** a mission cannot continue because a dependency is unavailable
**When** the failure appears
**Then** progress remains recoverable and the dependency-specific degraded state provides a safe retry or support action.

### Story 4.3: Expire or Revoke a Trial Safely

As an Organization administrator,
I want clear Trial expiry and revocation behavior,
So that access ends predictably without an accidental purchase.

**Requirements:** FR12

**Acceptance Criteria:**

**Given** a Trial approaches expiry
**When** reminders are sent
**Then** scope, remaining time, export/conversion options, and consequences are explicit
**And** no false urgency or automatic renewal claim is used.

**Given** a Trial expires or is revoked
**When** access is evaluated
**Then** new Trial mutations are blocked while allowed review/export remains available for the defined period
**And** no Order, payment, License, or renewal is created automatically.

**Given** cleanup becomes due
**When** retention processing runs
**Then** Trial data follows documented retention and legal-hold rules
**And** immutable audit facts are preserved without retaining unnecessary personal data.

### Story 4.4: Preview the Trial Conversion Manifest

As an Organization administrator,
I want to preview exactly what conversion will retain or remove,
So that I can make an informed, reversible decision before cleanup.

**Requirements:** FR14

**Acceptance Criteria:**

**Given** an eligible Trial is selected for conversion
**When** the preview is generated
**Then** data is grouped as `Sẽ giữ lại`, `Sẽ xóa`, and `Cần xuất thủ công`
**And** synthetic transactions, practice users, demo credentials, provider secrets, and simulated payments are excluded.

**Given** the manifest contains unsupported, stale, or ambiguous data
**When** validation runs
**Then** conversion is blocked or routed to assisted review
**And** no silent carry-forward occurs.

**Given** the administrator changes the selection or declines acknowledgement
**When** conversion is requested
**Then** no destructive action occurs
**And** the Trial remains in its prior valid state.

### Story 4.5: Convert a Trial Idempotently

As an Organization administrator,
I want to convert approved Trial context safely,
So that I can continue without repeating qualification or duplicating commercial records.

**Requirements:** FR14

**Acceptance Criteria:**

**Given** an eligible, acknowledged, versioned conversion manifest
**When** conversion begins with a stable idempotency key
**Then** approved Fit and configuration context is carried forward once
**And** no duplicate Offer, Order, License, Organization, or conversion record is created on retry.

**Given** conversion partially fails
**When** the workflow is resumed
**Then** monotonic status shows the completed and pending steps
**And** compensation or retry proceeds without restoring excluded secrets or synthetic data.

**Given** conversion completes
**When** the administrator returns to the Portal
**Then** the resulting commercial next action and retained-data summary are visible
**And** the original Trial and conversion audit remain inspectable.

# Epic 5: Controlled Purchase, Payment, and Billing

Authorized buyers can accept eligible Offers, complete payment or assisted invoicing, inspect financial records, and request refunds or cancellation.

### Story 5.1: Accept an Eligible Offer and Create an Order

As an authorized buyer,
I want to accept a current eligible Offer,
So that my Organization has an exact and auditable commercial commitment.

**Requirements:** FR17

**Acceptance Criteria:**

**Given** the buyer has recent authentication and an authorized role
**When** they review a current Offer
**Then** exact version, totals, terms, limitations, acknowledgements, and PurchaseEligibility are shown before acceptance
**And** submission requires explicit confirmation.

**Given** the Offer is current and eligible
**When** acceptance is submitted with an idempotency key
**Then** one append-only Order records the full Offer snapshot, terms, actor, Organization, and UTC time
**And** retries return the existing result.

**Given** the Offer is expired, superseded, withdrawn, stale, or ineligible
**When** acceptance is attempted
**Then** no Order is created and the server returns a stable problem code and safe next action.

### Story 5.2: Initiate an Online Payment

As an authorized buyer,
I want to pay an accepted Order online,
So that I can complete payment through the configured provider safely.

**Requirements:** FR18

**Acceptance Criteria:**

**Given** an unpaid eligible Order
**When** the buyer initiates payment
**Then** one provider-neutral payment attempt and correlation thread are persisted before redirect or provider interaction
**And** raw card credentials never enter the application boundary.

**Given** initiation is retried
**When** the same idempotency key and request fingerprint are received
**Then** the existing attempt is returned
**And** key reuse with a different fingerprint is rejected.

**Given** the provider is unavailable or times out
**When** initiation cannot be confirmed
**Then** the attempt becomes a visible recoverable or unknown state
**And** duplicate payment actions are frozen until reconciliation permits them.

### Story 5.3: Reconcile Provider Payment Outcomes

As a buyer,
I want payment outcomes reconciled reliably,
So that delayed, duplicated, or out-of-order provider events do not duplicate charges or entitlements.

**Requirements:** FR18

**Acceptance Criteria:**

**Given** an authenticated provider webhook arrives
**When** signature, timestamp, replay, amount, currency, and merchant context pass validation
**Then** the raw allowlisted Evidence is durably recorded before acknowledgement
**And** inbox idempotency prevents duplicate effects.

**Given** duplicate or out-of-order events arrive
**When** monotonic reconciliation runs
**Then** payment status never regresses and one commercial thread links Order, attempts, payment, and provisioning
**And** one successful charge can authorize at most one provisioning request.

**Given** browser return and webhook evidence disagree or remain incomplete
**When** status is shown
**Then** it is `unknown` or `pending reconciliation`, not paid or failed by assumption
**And** bounded retry and operator reconciliation are available with a correlation ID.

### Story 5.4: Use Assisted Bank Transfer or Manual Invoicing

As an authorized buyer,
I want an assisted Invoice path,
So that my Organization can purchase when online payment is unsuitable.

**Requirements:** FR18

**Acceptance Criteria:**

**Given** an Order is eligible for assisted payment
**When** the buyer requests an Invoice
**Then** an immutable Invoice records exact Order lines, VND totals, tax treatment, due terms, and payment instructions
**And** Invoice creation does not provision entitlement.

**Given** authorized staff records external payment Evidence
**When** maker-checker approval and reconciliation succeed
**Then** the payment becomes confirmed once and provisioning is requested idempotently
**And** staff cannot rewrite Order or Invoice totals.

**Given** Evidence is missing, ambiguous, duplicated, or mismatched
**When** review occurs
**Then** status remains pending or disputed
**And** no License is issued from unconfirmed manual evidence.

### Story 5.5: Review Orders, Payments, and Invoices

As an authorized Organization member,
I want to inspect and download financial records,
So that I can reconcile what was ordered, paid, corrected, and invoiced.

**Requirements:** FR19

**Acceptance Criteria:**

**Given** an authorized member opens commercial history
**When** they filter or paginate Orders, payments, and Invoices
**Then** Organization-scoped immutable records show exact versions, totals, statuses, and correlation thread
**And** unauthorized roles receive no record discovery.

**Given** an Invoice or summary is downloaded
**When** it is generated
**Then** line totals, discounts, tax, rounding, and payable total reconcile exactly to the accepted Offer and Order
**And** corrections reference originals rather than overwriting them.

**Given** the list is empty, filtered to zero, unavailable, or stale
**When** rendered at 320px or wider
**Then** each state is distinct, accessible, and offers only a safe relevant action.

### Story 5.6: Request and Resolve Cancellation, Refund, or Dispute

As an authorized buyer,
I want to request cancellation or refund and track disputes,
So that financial and entitlement consequences remain explicit and auditable.

**Requirements:** FR20

**Acceptance Criteria:**

**Given** a buyer selects an eligible Order or payment
**When** they request cancellation or refund
**Then** policy, permitted amount, effective timing, entitlement/offline-grace impact, and required reason appear before explicit confirmation.

**Given** authorized staff resolves cancellation, partial/full refund, or dispute
**When** approval rules succeed
**Then** append-only financial events preserve originals and publish idempotent entitlement-change requests
**And** offline Locations are not silently terminated.

**Given** provider or entitlement outcomes are unknown
**When** resolution is displayed
**Then** status remains unknown/reconciling, repeat actions are frozen, and bounded recovery uses the same correlation thread.

**Given** the requester lacks permission or recent authentication
**When** the mutation is submitted
**Then** it is rejected before provider or financial effects
**And** an immutable audit event records the safe reason and actor context.

# Epic 6: License, Device, Activation, and Release Management

Customers can receive and manage Licenses, Devices, secure activations, compatible Releases, renewals, capacity changes, and offline entitlement states.

### Story 6.1: Provision a License from a Paid Order

As a buyer,
I want the correct License issued after eligible payment,
So that my Organization receives exactly the entitlement it purchased.

**Requirements:** FR21

**Acceptance Criteria:**

**Given** a completed eligible payment or approved manual payment
**When** the Commerce outbox request is consumed
**Then** exactly one License records edition, validity, Location/Device capacity, Modules, renewal, source Order, and contract version
**And** inbox and business keys prevent duplicate issuance.

**Given** signing or provisioning is delayed or fails
**When** the buyer views status
**Then** `paid—provisioning`, retryable failure, or support action is shown truthfully
**And** immutable commerce history remains unchanged.

**Given** signed entitlement is produced
**When** its contract is inspected
**Then** it uses the supported V1/V2 schema, audience, nonce, validity, capacity, and key identifier
**And** private signing material and reusable activation secrets are never exposed.

### Story 6.2: View and Manage Devices

As a License administrator,
I want to view, name, revoke, and replace Devices,
So that I can control License capacity across real installations.

**Requirements:** FR22

**Acceptance Criteria:**

**Given** a License administrator views Devices
**When** the list loads
**Then** each Device shows safe name, platform/version, state, last validation, capacity use, and offline enforcement timing
**And** no raw activation credential is displayed.

**Given** the administrator revokes or replaces a Device
**When** recent authentication, reason, and confirmation succeed
**Then** the exact Device changes state atomically and capacity is released according to policy
**And** the action is audited and notified.

**Given** concurrent changes target the same capacity
**When** expected-version validation detects a race
**Then** stale mutation fails without over-allocation
**And** the administrator can refresh and retry safely.

### Story 6.3: Create and Revoke an Activation Grant

As a License administrator,
I want to create a short-lived Activation Grant,
So that a specific Device can activate without exposing a reusable License secret.

**Requirements:** FR23

**Acceptance Criteria:**

**Given** available capacity and an authorized recently authenticated administrator
**When** a bound Device challenge is confirmed
**Then** one random, single-use grant is created for Organization, License, platform/Device challenge, expiry, nonce, and capacity
**And** only its hash is retained after one-time reveal.

**Given** the grant is revealed
**When** the administrator copies it
**Then** accessible confirmation and equally prominent expiry are shown
**And** plaintext cannot be redisplayed from history or logs.

**Given** an unused grant is revoked or expires
**When** redemption is attempted
**Then** it fails closed without reserving capacity
**And** grant state and revocation audit remain visible.

### Story 6.4: Redeem an Activation Grant Atomically

As a deployment operator,
I want to redeem a bound Activation Grant,
So that the intended Device receives signed entitlement exactly once.

**Requirements:** FR23

**Acceptance Criteria:**

**Given** a valid unused grant and matching Device challenge
**When** redemption begins
**Then** the transaction atomically consumes the grant, reserves capacity, creates a Pending Device, and emits an idempotent signing request.

**Given** managed P-256 signing succeeds
**When** the result is committed
**Then** the signed artifact is stored, the Device becomes active, and the administrator is notified
**And** the private key remains non-exportable.

**Given** the same fingerprint retries
**When** redemption is already pending or complete
**Then** the existing operation or result is returned
**And** replay, altered challenge, capacity race, unknown contract, or expired grant fails closed.

### Story 6.5: Download a Verified Compatible Release

As an authorized Organization member,
I want to download a compatible verified Release,
So that I can install software approved for my License and Device.

**Requirements:** FR24

**Acceptance Criteria:**

**Given** an entitled License and compatible platform/channel
**When** Releases are listed
**Then** version, build, date, compatibility, notes, checksum, signature, and withdrawal state are shown
**And** unauthorized or incompatible artifacts are unavailable.

**Given** a permitted download is requested
**When** a short-lived delivery grant is issued
**Then** the complete artifact is checksum- and signature-verifiable
**And** partial, expired, redirected-to-unsafe, or altered content cannot be treated as valid.

**Given** a Release is withdrawn or Evidence becomes invalid
**When** a new download is requested
**Then** it fails closed with safe guidance
**And** historical records remain visible without offering the unsafe artifact.

### Story 6.6: Renew or Change Licensed Capacity

As an authorized buyer,
I want to renew or change capacity and Modules,
So that entitlement evolves with explicit cost and timing.

**Requirements:** FR25

**Acceptance Criteria:**

**Given** an active License
**When** the buyer configures renewal or an allowed change
**Then** current entitlement, requested delta, effective date, proration policy, recurring/one-time costs, tax, and offline impact are shown before acceptance.

**Given** the resulting Offer is accepted and paid
**When** entitlement change is processed
**Then** a new append-only License version becomes effective according to policy
**And** prior versions and active entitlement continuity remain auditable.

**Given** payment or provisioning fails
**When** status is evaluated
**Then** existing entitlement is not shortened
**And** retry or support actions do not create duplicate capacity or charges.

### Story 6.7: Understand License and Offline-Grace States

As an Organization administrator,
I want clear License-state and recovery guidance,
So that I can respond safely without tampering with offline POS state.

**Requirements:** FR26

**Acceptance Criteria:**

**Given** a License is Trial, active, offline-grace, expired, invalid, revoked, or unknown
**When** status is displayed
**Then** the exact state, source timestamp, Device impact, offline enforcement timing, and safe next action are explicit
**And** missing telemetry is not treated as healthy.

**Given** the Portal or Platform is unavailable
**When** an already-issued valid offline entitlement is evaluated by POS
**Then** Platform outage alone does not invalidate it
**And** documented grace and recovery behavior remains deterministic.

**Given** entitlement is expired or protected state appears tampered
**When** guidance is shown
**Then** it never recommends clock rollback, file editing, or state deletion
**And** support and approved backup/recovery access remain available as policy permits.

# Epic 7: Onboarding, Deployment Readiness, and Launch

Organizations and bounded implementation Partners can complete Location-specific onboarding, provide readiness Evidence, and record an auditable launch decision.

### Story 7.1: Create and Resume a Location Onboarding Plan

As an Organization administrator,
I want a Location-specific onboarding plan,
So that deployment work starts from the accepted Fit and Offer context.

**Requirements:** FR27

**Acceptance Criteria:**

**Given** an accepted Offer and Location
**When** onboarding is created
**Then** a versioned plan imports applicable Fit limitations, purchased capabilities, owners, and required checks once
**And** retries do not duplicate tasks.

**Given** an authorized participant returns later
**When** the plan is opened
**Then** progress, blockers, owners, Evidence, and next action resume from persisted state
**And** Organization and Location context remain visible.

**Given** commercial configuration changes
**When** onboarding reconciliation runs
**Then** affected checks are added or reopened with explanation
**And** completed historical Evidence is not rewritten.

### Story 7.2: Complete Assigned Readiness Checks

As an onboarding participant,
I want to complete assigned Readiness Checks with guidance and Evidence,
So that launch preparation is accountable and recoverable.

**Requirements:** FR27

**Acceptance Criteria:**

**Given** an assigned check
**When** the participant updates status, owner, notes, or Evidence
**Then** validation enforces the check’s required fields and expected version
**And** the change persists with actor and time.

**Given** a required check is blocked or failed
**When** the plan is summarized
**Then** the blocker and one safe next action are prominent
**And** the check cannot be silently removed or marked complete without required Evidence.

**Given** concurrent edits occur
**When** a stale update is submitted
**Then** it is rejected before overwriting newer work
**And** the participant receives an accessible refresh-and-reconcile flow.

### Story 7.3: Verify Conditional Deployment Readiness

As a deployment operator,
I want scenario-specific readiness checks,
So that software validation is not confused with hardware or provider certification.

**Requirements:** FR28

**Acceptance Criteria:**

**Given** the Location’s purchased scope and Fit result
**When** checks are generated
**Then** applicable device/OS, network, import, menu, role/training, backup, payment, e-invoice, hardware, and launch-support checks are included.

**Given** external hardware, provider, or production certification lacks approved Evidence
**When** status is evaluated
**Then** it remains unresolved or conditional
**And** software-only checks cannot mark it certified.

**Given** Evidence expires or a dependency changes
**When** freshness processing runs
**Then** affected readiness reopens or becomes blocked
**And** prior signed Evidence remains in immutable history.

### Story 7.4: Grant Bounded Onboarding Access

As an Organization administrator,
I want to grant bounded access to an operator or Partner,
So that they can assist with named onboarding work without broad customer visibility.

**Requirements:** FR29

**Acceptance Criteria:**

**Given** an administrator selects a verified operator or registered Partner
**When** they grant access
**Then** named Organization, Locations, tasks, purpose, start, expiry, and allowed data are required
**And** access outside that scope fails closed.

**Given** diagnostic or sensitive data is requested
**When** consent is absent or expired
**Then** the data remains unavailable
**And** ordinary onboarding access does not imply diagnostic consent.

**Given** access expires, is revoked, or work is handed over
**When** subsequent requests occur
**Then** access stops immediately while immutable activity and handover Evidence remain auditable.

### Story 7.5: Record a Launch Decision and Readiness Summary

As an authorized customer or deployment operator,
I want to record a launch decision,
So that readiness, blockers, limitations, and recovery ownership are explicit.

**Requirements:** FR30

**Acceptance Criteria:**

**Given** required checks are complete with current Evidence
**When** an authorized operator records Ready
**Then** the signed summary captures people, time, Location, versions, Evidence, limitations, support/recovery plan, and certification boundaries.

**Given** required blockers remain
**When** Ready is requested
**Then** it is rejected unless a permitted reasoned exception has required approval
**And** exceptions remain prominent in the launch artifact.

**Given** the summary is downloaded or reviewed later
**When** source Evidence has changed
**Then** the original decision remains reproducible and current freshness is shown separately
**And** it does not claim unrestricted GA, physical certification, or provider approval without Evidence.

# Epic 8: Support, Diagnostics, and Commercial Health

Customers can manage support requests, share consent-bound diagnostics, view trustworthy commercial health, and prepare for renewal.

### Story 8.1: Create a Contextual Support Request

As an authorized Organization member,
I want to create a support request with relevant context,
So that the issue can be triaged without oversharing sensitive information.

**Requirements:** FR31

**Acceptance Criteria:**

**Given** an authorized member starts a request
**When** they provide severity, Location/Device/Release context, summary, consent, and allowed attachments
**Then** one Organization-scoped request is created with response target, correlation ID, and immutable initial status.

**Given** an attachment or field contains a prohibited secret or unsupported type
**When** validation runs
**Then** submission rejects or redacts it according to policy before trusted storage
**And** safe guidance identifies what can be provided instead.

**Given** the same submission retries
**When** its idempotency key matches
**Then** the existing request is returned
**And** no duplicate ticket or notification is created.

### Story 8.2: Track and Resolve Support Work

As an authorized customer or support operator,
I want to track support status and communication,
So that ownership, response expectations, and resolution remain clear.

**Requirements:** FR31

**Acceptance Criteria:**

**Given** a support request exists
**When** an authorized actor comments, assigns, changes severity/status, or closes it
**Then** append-only history records actor, time, reason, customer visibility, and correlation ID
**And** prohibited transitions fail before mutation.

**Given** response targets are approaching or breached
**When** status is displayed or notifications run
**Then** the target and escalation path are explicit
**And** no unsupported guarantee is shown.

**Given** a request is closed
**When** the customer reviews it
**Then** resolution, retained attachments, consent expiry, and reopen policy are visible
**And** closure does not delete immutable history.

### Story 8.3: Preview and Upload Redacted Diagnostics

As a customer,
I want to preview and consent to diagnostic sharing,
So that support receives useful evidence without unnecessary secrets or personal data.

**Requirements:** FR32

**Acceptance Criteria:**

**Given** diagnostics are available
**When** preview opens
**Then** included/excluded categories, redaction, recipients, purpose, size, retention, and consent expiry are displayed before upload.

**Given** the customer confirms bounded consent
**When** direct upload begins
**Then** a short-lived grant writes only to quarantine and the server independently enforces size, paths, magic bytes, archive count/depth/ratio, malware scan, redaction, and timeout.

**Given** validation, scanning, or redaction fails
**When** processing ends
**Then** content is never promoted to trusted storage, partial data is deleted, and the customer receives safe status with a correlation ID.

**Given** trusted diagnostics are accessed
**When** a consented authorized recipient views or downloads them
**Then** purpose, actor, time, scope, and expiry are audited
**And** expired consent or retention prevents further access.

### Story 8.4: View Trustworthy Commercial Health

As an Organization administrator,
I want a consolidated commercial health summary,
So that I can identify actionable License, Device, Release, backup, onboarding, and support risks.

**Requirements:** FR33

**Acceptance Criteria:**

**Given** source projections are current
**When** health loads
**Then** each domain reports source, freshness, state, limitation, and one safe next action
**And** the summary remains read-only.

**Given** a source is delayed, missing, unavailable, or stale
**When** health is calculated
**Then** that domain displays Unknown or stale rather than healthy
**And** unrelated available domains remain usable.

**Given** the summary is used at 320px or by assistive technology
**When** cards and status are rendered
**Then** commercial blockers precede analytics and status meaning is textual and structural, not color-only.

### Story 8.5: Review Renewal Readiness

As an authorized buyer,
I want to review renewal context before making a decision,
So that renewal remains explicit and informed.

**Requirements:** FR34

**Acceptance Criteria:**

**Given** a License approaches renewal
**When** the review is opened
**Then** current entitlement, source-qualified usage, readiness work, support history, price version, available changes, limitations, and Evidence freshness are shown.

**Given** usage or health data is stale or unavailable
**When** the review is presented
**Then** it is marked Unknown and cannot be represented as positive usage or health
**And** the buyer can inspect the source and freshness.

**Given** the buyer takes no action
**When** the renewal date arrives
**Then** no unapproved automatic renewal or charge occurs
**And** configurable reminders and safe renewal or support actions remain available.

# Epic 9: Governed Commercial and Operational Administration

Authorized staff can govern Plans, Modules, pricing, product Evidence, Releases, customer operations, support access, and Partner engagements.

### Story 9.1: Govern Plans, Modules, Pricing, and Policies

As an authorized commercial administrator,
I want to version and publish commercial catalogue changes,
So that future Offers use approved rules without rewriting accepted history.

**Requirements:** FR35

**Acceptance Criteria:**

**Given** a staff member drafts Plan, Module, dependency, price, discount, capacity, Offer-validity, or policy changes
**When** preview runs
**Then** impacted public pricing, Fit rules, Offer totals, compatibility, and effective date are shown
**And** exact VND arithmetic is validated.

**Given** a high-impact change is submitted
**When** required independent approval succeeds
**Then** one immutable version is published at its effective time
**And** the author cannot self-approve where separation is required.

**Given** an accepted Offer references an older version
**When** catalogue changes publish or roll back
**Then** the accepted Offer remains exactly reproducible
**And** rollback creates a new governed version rather than deleting history.

### Story 9.2: Govern Product Evidence and Published Content

As an authorized content administrator,
I want to manage Capability Claims, Evidence, compatibility, Releases, legal content, and translations,
So that customer-facing truth remains current, approved, and reversible.

**Requirements:** FR36

**Acceptance Criteria:**

**Given** governed content is drafted or translated
**When** validation runs
**Then** owner, scope, status, review/effective dates, Evidence links, limitations, and source-language version are required as applicable.

**Given** required product and Evidence owners approve publication
**When** content becomes effective
**Then** the immutable snapshot and content hash are published consistently across Website, Fit, Offer, Portal, and Release surfaces.

**Given** content is stale, inconsistent, unsupported, withdrawn, or legally superseded
**When** governance evaluates it
**Then** new less-restrictive publication fails closed and safe withdrawal or rollback is available
**And** audit and accepted historical snapshots remain intact.

### Story 9.3: Locate Customer Records and Enter Audited Support Mode

As an authorized support operator,
I want to locate relevant customer records with minimized access,
So that I can resolve issues without unrestricted customer visibility.

**Requirements:** FR37

**Acceptance Criteria:**

**Given** an operator searches by permitted Organization, Order, License, Device, onboarding, or support identifiers
**When** authorization succeeds
**Then** only the minimum role- and purpose-scoped fields are returned
**And** sensitive personal data is masked unless explicitly required and authorized.

**Given** a sensitive mutation or customer-context support mode is needed
**When** the operator requests it
**Then** customer consent, purpose, bounded duration, recent authentication, and required approval are enforced
**And** the UI visibly indicates support mode and affected Organization.

**Given** support mode expires or is revoked
**When** another request occurs
**Then** customer-context access stops immediately
**And** actor, approver, reason, before/after hashes, and time remain immutable in audit.

### Story 9.4: Register Partners and Assign Engagements

As an authorized Partner administrator,
I want to register Partners and assign bounded engagements,
So that implementation help is controlled without global customer access.

**Requirements:** FR38

**Acceptance Criteria:**

**Given** a Partner record is created or updated
**When** validation succeeds
**Then** legal/display identity, status, approved contacts, capabilities, and audit metadata are stored
**And** inactive Partners cannot receive new engagements.

**Given** an engagement is assigned
**When** the administrator names Organizations, Locations, tasks, purpose, start, expiry, and allowed data
**Then** access is limited exactly to that scope
**And** commissions, payouts, reseller pricing, and storefront behavior are not created.

**Given** an engagement closes, expires, or is revoked
**When** access is re-evaluated
**Then** Partner access ends while completion and handover Evidence remain available to authorized customer and staff users.

### Story 9.5: Audit and Monitor Privileged Administration

As a security or compliance reviewer,
I want immutable, searchable evidence of privileged actions,
So that commercial and customer-impacting administration can be independently reviewed.

**Requirements:** FR37

**Acceptance Criteria:**

**Given** a sensitive administrative command is accepted or rejected
**When** it is processed
**Then** local audit records actor, Organization/Location scope, action, target, reason, correlation ID, before/after hashes, and UTC time in the same transaction where applicable
**And** raw secrets and unnecessary personal payloads are excluded.

**Given** local audit events are projected centrally
**When** duplicate, delayed, or out-of-order messages arrive
**Then** inbox idempotency and monotonic projection preserve a complete non-regressing view
**And** source records remain authoritative.

**Given** an authorized reviewer filters or exports audit history
**When** results are returned
**Then** access is purpose- and role-scoped, pagination is explicit, and export is itself audited
**And** Organization closure or member removal does not erase retained financial, entitlement, fraud, or audit obligations.

**Given** outbox age, unknown payments, pending signing, quarantine age, stale eligibility, RLS denials, session failures, or notification dead letters exceed thresholds
**When** monitoring evaluates them
**Then** redacted alerts identify the service and correlation context without customer IDs as metric dimensions
**And** customer-facing status does not claim certainty before reconciliation.
