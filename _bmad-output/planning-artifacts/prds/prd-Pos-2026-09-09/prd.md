---
title: Beans & Bills Commercial Web Platform
status: final
created: 2026-09-09
updated: 2026-09-09
---

# PRD: Beans & Bills Commercial Web Platform

## 0. Document Purpose

This PRD defines the launch-level product requirements for the public website and authenticated commercial platform used to discover, evaluate, purchase, activate, onboard, support, and renew Beans & Bills POS. It is intended for product, UX, commercial, operations, security, and downstream architecture teams. It builds on the autonomous brainstorming record at `../../../brainstorming/brainstorm-commercial-pos-website-autonomous-2026-09-09/.memlog.md`, the repository feature matrix, and the existing signed distribution and license foundation. Requirements describe capabilities rather than implementation choices. Inferred decisions are tagged `[ASSUMPTION: …]` and indexed in §15.

## 1. Vision

Beans & Bills needs a web presence that can convert a cautious food-and-beverage operator into a prepared, licensed customer without hiding price, overstating product readiness, or making the operator depend on a salesperson. The platform must explain the product in the language of daily shop operations, demonstrate credible workflows, disclose compatibility and limitations, recommend an appropriate package, and preserve a path to human help.

The platform is not merely a marketing brochure. It is a **trust and readiness platform** spanning public proof, fit assessment, pricing, customer identity, commerce, entitlement, activation, onboarding, releases, support, and renewal. Self-service and assisted sales must be two entrances to the same resumable commercial journey.

The durable center is the **Customer Account** and its **Organization**: purchases, Locations, Licenses, Devices, downloads, invoices, onboarding status, and support context remain available as the customer grows or changes hardware. The commercial promise is confidence rather than feature volume: buyers can establish fit, know the total expected cost, understand operational limitations, and launch with explicit readiness evidence.

## 2. Why Now

The desktop POS now covers a broad F&B capability set and includes a signed installer, protected entitlement model, update channels, backup/restore, diagnostics, and release evidence foundations. However, the product remains suitable only for controlled paid pilots while several physical, provider, and independent release gates remain incomplete. A governed commercial platform is needed before wider sales so that marketing claims cannot outrun verified product evidence and license issuance does not rely on ad-hoc manual handling.

## 3. Target Users

### 3.1 Jobs To Be Done

- A single-location owner needs to decide quickly whether the POS fits their operating model and budget without learning technical terminology.
- A restaurant manager needs to verify table, kitchen, shift, inventory, and service workflows before disrupting live operations.
- A buyer or accountant needs a complete, explainable cost view, invoice trail, commercial terms, and product evidence.
- An existing customer administrator needs to manage Licenses, Devices, downloads, updates, invoices, and renewal from one place.
- A deployment or support operator needs to understand readiness, compatibility, version, and customer-approved diagnostic context before taking action.
- A reseller or implementation partner needs consistent commercial rules and handover context without gaining inappropriate access to customer secrets or operational data.

### 3.2 Non-Users for MVP

- Consumers ordering food from a merchant; table QR ordering remains part of the POS product, not this commercial platform.
- Businesses outside the supported F&B operating profiles unless the Fit Assessment explicitly confirms support.
- Buyers seeking an unverified promise that every payment provider, e-invoice tenant, or hardware model is certified.
- Anonymous users attempting to access Licenses, Devices, invoices, onboarding records, or support diagnostics.

### 3.3 Key User Journeys

- **UJ-1. Linh proves fit before risking her first café.**
  - **Persona + context:** Linh is opening a single-location café and has limited time, cash, and technical confidence.
  - **Entry state:** Anonymous visitor arriving from search or a referral.
  - **Path:** She selects café, one Location, two Devices, counter service, and optional inventory; reviews the recommended Offer, Total Cost, hardware requirements, offline behavior, and limitations; runs a Checkout Demo; then saves the result.
  - **Climax:** Linh sees a plain-language Fit Result with a transparent estimated cost and no hidden mandatory module.
  - **Resolution:** She starts a Trial or requests assisted deployment without re-entering her answers.
  - **Edge case:** If required hardware or provider certification is absent, the platform returns a qualified limitation or “not currently suitable” result instead of a purchase CTA.

- **UJ-2. Minh validates restaurant operations with his team.**
  - **Persona + context:** Minh manages a busy restaurant and must avoid service disruption.
  - **Entry state:** Signed-in prospect with a saved Fit Assessment.
  - **Path:** He launches a sample restaurant Trial, assigns role-specific practice tasks, walks through table service, kitchen dispatch, payment, and shift close, then reviews Readiness Checks with the implementation lead.
  - **Climax:** A rehearsal completes with explicit passed checks and unresolved blockers.
  - **Resolution:** The same Organization moves from Trial to paid pilot while retaining configuration and onboarding progress where supported.

- **UJ-3. Huy approves a purchase with defensible evidence.**
  - **Persona + context:** Huy handles finance and procurement for a small chain.
  - **Entry state:** Invited Organization member with commercial read permission.
  - **Path:** He reviews the Offer, recurring and one-time charges, optional modules, taxes, terms, compatibility evidence, data export policy, support targets, and a shareable procurement summary; he completes payment or records an approved assisted order.
  - **Climax:** The platform issues a payment outcome and Invoice without silently changing the Offer.
  - **Resolution:** Huy can retrieve the immutable order record while an administrator proceeds to activation.
  - **Edge case:** Unknown or failed payment states do not create duplicate orders or Licenses; recovery guidance is explicit.

- **UJ-4. Lan activates and manages a licensed Location.**
  - **Persona + context:** Lan owns an existing shop and is replacing a Device after a failure.
  - **Entry state:** Authenticated Organization administrator with an active License.
  - **Path:** She reviews License capacity, revokes the failed Device, downloads the approved Release for her channel, creates a short-lived Activation Grant, and activates the replacement Device.
  - **Climax:** The new Device is bound while the old Device can no longer consume entitlement.
  - **Resolution:** The License Console records the change and exposes recovery/support actions without displaying reusable secrets.

- **UJ-5. Quang takes over an assisted deployment without losing context.**
  - **Persona + context:** Quang is an authorized implementation partner supporting a low-connectivity customer.
  - **Entry state:** Partner user assigned to a specific Organization engagement.
  - **Path:** He receives the approved Fit Assessment, Offer, compatibility notes, and Readiness Checks; schedules deployment; completes handover evidence; and returns operational ownership to the customer.
  - **Climax:** The customer signs off on readiness and knows which limitations remain.
  - **Resolution:** Partner access expires or is reduced automatically while the Organization retains all commercial records.

## 4. Glossary

- **Activation Grant** — A short-lived, single-purpose authorization used to bind one Device to one License; it is not a permanent License secret.
- **Capability Claim** — A public statement about product behavior linked to scope, status, date, and supporting Evidence.
- **Customer Account** — A human identity used to authenticate to the Commercial Platform.
- **Commercial Platform** — The public Website plus authenticated Portal defined by this PRD.
- **Device** — A registered POS installation consuming capacity from a License.
- **Evidence** — A dated artifact or approval supporting a Capability Claim, compatibility status, or release status.
- **Fit Assessment** — A saved qualification record describing a prospect’s operating profile, requirements, compatibility, and blockers.
- **Fit Result** — The explainable outcome of a Fit Assessment: suitable, suitable with limitations, assisted review required, or not currently suitable.
- **Invoice** — A commercial billing document for an Order; it is distinct from a merchant’s POS sales receipt or production e-invoice workflow.
- **License** — A signed commercial entitlement associated with an Organization, edition, validity period, and permitted capacity.
- **License Console** — The Portal surface for Licenses, Devices, Activation Grants, Releases, renewal, and recovery.
- **Location** — A merchant operating site owned by one Organization.
- **Offer** — A versioned selection of Plan, Modules, capacity, services, price, taxes, assumptions, and validity period.
- **Order** — A commercial purchase record created from an accepted Offer; it is distinct from a merchant’s POS customer order.
- **Organization** — The commercial customer entity that owns Locations, Licenses, Orders, invoices, and memberships.
- **Plan** — The base recurring or term-priced product package.
- **Module** — An optional priced capability added to a Plan where dependencies permit.
- **Partner** — An approved third party assigned time-bounded access to specific Organization onboarding or support work.
- **Portal** — The authenticated portion of the Commercial Platform.
- **Readiness Check** — A named launch prerequisite with status, owner, Evidence, and remediation guidance.
- **Release** — A downloadable, versioned POS package for a permitted release channel.
- **Support Request** — An Organization-scoped, auditable request for commercial or technical assistance.
- **Trial** — A time-bounded evaluation entitlement governed by explicit conversion and expiry rules.
- **Total Cost** — The itemized estimate of recurring software, one-time service, hardware, provider, tax, and optional Module costs.
- **Website** — The public, anonymous portion of the Commercial Platform.

## 5. Features

### 5.1 Public Product Experience and Governed Proof

**Description:** The Website communicates outcomes by operating role and shop scenario, while allowing technical depth through progressive disclosure. Material Capability Claims must be governed so unverified features, provider integrations, and hardware certification are not represented as production-ready. Realizes UJ-1 and UJ-3.

#### FR-1: Role- and scenario-led product discovery

An anonymous visitor can explore product outcomes by shop type and role.

**Consequences:**
- At minimum, café, restaurant/table service, and takeaway scenarios are represented.
- Owner/manager, cashier/service, kitchen, and accountant views use task-oriented language.
- Optional Modules are visually distinct from the base Plan.

#### FR-2: Searchable capability catalogue

A visitor can search and filter capabilities by scenario, role, Module, offline availability, and readiness status.

**Consequences:**
- Each result identifies whether it is core, optional, conditional, pilot-only, or unavailable.
- Capability status remains consistent across product, pricing, and compatibility surfaces.

#### FR-3: Governed Capability Claims

A content administrator can publish a material Capability Claim only with scope, status, review date, and Evidence reference.

**Consequences:**
- Expired or withdrawn Evidence causes affected claims to be flagged for review or unpublished according to policy.
- Public pages cannot label software-preview, loopback, sandbox, or test-signed evidence as physical/provider/production certification.
- Claim changes retain an audit history.

#### FR-4: Compatibility and limitation disclosure

A visitor can inspect supported platforms, operating constraints, tested hardware/provider status, known limitations, and unsupported scenarios before accepting an Offer.

**Consequences:**
- “Not certified” and “not supported” are distinct states.
- Material limitations affecting a saved Fit Result or Offer are acknowledged before purchase.

#### FR-5: Interactive product demonstration

A visitor can run a browser-accessible guided demonstration of representative workflows without installing the POS.

**Consequences:**
- Demo data is synthetic and isolated.
- MVP includes two guided scenarios: a café counter sale through payment and shift summary, and a restaurant table order through kitchen dispatch and payment.
- Each scenario ends with an explicit completion summary naming simulated, supported, conditional, and unavailable behavior.
- The demonstration clearly identifies simulated behavior and does not imply unsupported production integration.
- A visitor can reset the scenario and continue into a Fit Assessment or Trial.

### 5.2 Fit Assessment, Plans, and Total Cost

**Description:** The Commercial Platform converts operating needs into an explainable Fit Result and versioned Offer. It does not force a buyer into a sales call to learn baseline pricing. Realizes UJ-1 and UJ-3.

#### FR-6: Guided Fit Assessment

A visitor can describe shop type, Locations, Devices, service model, transaction volume, required workflows, connectivity, hardware, integrations, and deployment preference.

**Consequences:**
- The visitor can save and resume after authentication.
- Each recommendation identifies the inputs and rules that produced it.
- Contradictory or unsupported requirements trigger an assisted-review or not-suitable outcome.

#### FR-7: Explainable Fit Result

The system produces one Fit Result with matched capabilities, limitations, blockers, required Readiness Checks, and recommended next action.

**Consequences:**
- A Fit Result can honestly return “not currently suitable.”
- Changes to inputs recompute the result and preserve prior versions for an accepted Offer.

#### FR-8: Public baseline pricing

A visitor can view baseline Plan, Module, capacity, service, and support pricing without providing contact information. `[ASSUMPTION: Baseline prices will be publicly listed rather than withheld behind lead capture.]`

**Consequences:**
- Custom-quote triggers are explicit.
- Recurring and one-time charges are separated.
- Currency, tax inclusion, billing term, and effective date are visible.

#### FR-9: Configurable Offer and dependency rules

A visitor can configure a Plan, permitted Modules, Locations, Devices, and services into an Offer.

**Consequences:**
- Module dependencies and incompatible combinations are enforced and explained.
- No optional Module is silently added.
- Price-changing edits create a new Offer version.

#### FR-10: Total Cost presentation

The system presents itemized recurring software, one-time onboarding, estimated hardware, provider, tax, and optional Module costs.

**Consequences:**
- Estimates expose their assumptions and ranges.
- Third-party charges are labeled separately from Beans & Bills charges.
- Accepted Offers snapshot authoritative prices, discounts, tax treatment, and effective dates.
- VND calculation defines the order of discount allocation, tax calculation, and integer rounding; the payable amount reconciles exactly to Order lines, tax, payment, and Invoice.

#### FR-11: Shareable commercial summary

A visitor or Customer Account can generate a time-bounded share link or downloadable summary of the Fit Result and Offer.

**Consequences:**
- The summary contains no authentication or activation secret.
- Revoked or expired links fail closed.
- The summary shows Offer version and expiry.

### 5.3 Trial and Conversion

**Description:** Prospects can evaluate realistic scenarios and move from Trial to paid pilot without being dropped into an empty environment. Realizes UJ-1 and UJ-2.

#### FR-12: Scenario-based Trial provisioning

An eligible Customer Account can start a Trial preconfigured for a supported operating scenario. `[ASSUMPTION: MVP provides one active Trial per Organization with abuse controls.]`

**Consequences:**
- Trial start, expiry, included capabilities, and conversion terms are explicit.
- Trial data is separated from other Organizations.
- Privacy-reviewed quotas and abuse signals limit repeated Trials without relying on invasive device fingerprinting; rejected prospects have an assisted-review path.
- Trial expiry does not create an Order or paid License automatically.

#### FR-13: Trial progress and practice missions

A Trial participant can complete short role-based practice missions and inspect progress.

**Consequences:**
- Missions cover representative selling, payment, reporting, and recovery workflows appropriate to the chosen scenario.
- Completion is not represented as formal production certification.

#### FR-14: Trial conversion

An Organization administrator can convert an eligible Trial to an accepted Offer without repeating the Fit Assessment.

**Consequences:**
- Organization identity, Fit Assessment, accepted Offer, Location profile, onboarding progress, and explicitly approved catalogue/configuration exports may carry forward.
- Synthetic transactions, practice users, demo credentials, provider secrets, and simulated payment records never carry into production.
- The administrator sees and confirms the carry-forward manifest before conversion.
- Trial expiry or conversion retries do not duplicate Orders or Licenses.

### 5.4 Customer Identity, Organization, and Commerce

**Description:** The Portal creates a durable commercial identity and safe purchase record. Commercial Orders and invoices remain distinct from transactions processed inside the POS. Realizes UJ-3 and UJ-4.

#### FR-15: Customer Account authentication and recovery

A person can register, verify, authenticate, sign out, and recover a Customer Account.

**Consequences:**
- Sensitive Portal actions require recent or stepped-up authentication.
- Authentication failures do not disclose whether another person owns an identifier.
- Sessions can be revoked.

#### FR-16: Organization membership and roles

An Organization administrator can invite, remove, and assign least-privilege roles to members.

**Consequences:**
- Commercial billing, License administration, support, and read-only roles can be separated.
- Removing a member revokes future access without deleting audit history.
- The last Organization administrator cannot be removed without controlled ownership transfer.
- Ownership recovery, dispute, suspension, export, and closure use verified evidence, dual approval for staff-assisted transfer, and immutable audit.

#### FR-17: Offer acceptance and Order creation

An authorized buyer can accept a valid Offer and create an Order.

**Consequences:**
- Acceptance records the exact Offer, terms, acknowledgements, actor, and time.
- Expired or superseded Offers cannot be accepted.
- Duplicate submissions are idempotent.

#### FR-18: Commercial payment processing

An authorized buyer can pay an Order using configured commercial payment methods. `[ASSUMPTION: MVP launches with one online payment provider plus an assisted/manual invoice path.]`

**Consequences:**
- Pending, paid-provisioning, paid, failed, cancelled, refunded, disputed, and unknown outcomes are distinguishable.
- One commercial transaction key links Offer acceptance, Order, provider attempts/events, payment, Invoice, and License fulfillment.
- Duplicate or out-of-order provider events are deduplicated and may advance only through permitted monotonic state transitions.
- An unknown outcome never creates a duplicate charge, Order, or License.
- Payment-provider references are retained for reconciliation without exposing credentials.

#### FR-19: Invoice and purchase history

An authorized Organization member can view and download commercial Orders, payment status, and invoices.

**Consequences:**
- Monetary totals reconcile across Offer, Order, payment, and Invoice.
- Corrected or refunded records preserve originals and explanatory status.

#### FR-20: Cancellation, refund, and dispute workflow

An authorized operator can request cancellation or refund under published commercial policy, and staff can resolve the request with audit history.

**Consequences:**
- Entitlement effective date, grace behavior, Device over-capacity resolution, and customer notice are disclosed before confirmation.
- Partial and full outcomes update balances and append entitlement adjustments without rewriting the original Order or License history.
- Chargeback or refund processing cannot silently terminate an offline operating Location; the governed grace and recovery policy applies.

### 5.5 License Console, Devices, and Releases

**Description:** The License Console turns a successful purchase into secure, understandable entitlement operations while reusing the POS product’s signed-license boundary. Realizes UJ-4.

#### FR-21: License issuance and visibility

A completed eligible Order results in the correct License being issued to the Organization exactly once.

**Consequences:**
- The License shows edition, validity, Location/Device capacity, included Modules, and renewal date.
- Issuance failure leaves the paid Order recoverable and visible to support.
- Portal display never exposes signing keys or reusable raw secrets.

#### FR-22: Device registration and revocation

An Organization License administrator can view, name, and revoke Devices within License capacity.

**Consequences:**
- Device identity includes last validation and version context without collecting unrelated merchant transaction data.
- Revocation is audited and cannot silently revoke a different Device.
- The confirmation explains that an offline Device enforces revocation at its next successful signed entitlement validation or bounded offline-grace expiry, not instantly.
- Capacity changes are reflected before another Device is activated.

#### FR-23: Secure Activation Grant

An Organization License administrator can create a short-lived Activation Grant for one permitted Device activation.

**Consequences:**
- Activation Grants expire, are single-use, and can be revoked before use.
- A grant is bound to Organization, License, intended platform or Device challenge, expiry, nonce, and permitted capacity.
- Concurrent redemption is atomic, replay or alteration fails closed, and the administrator is notified of successful redemption.
- Grant display and delivery avoid permanent plaintext License keys.

#### FR-24: Release discovery and verified downloads

An authorized member can view and download Releases allowed by the License channel and platform.

**Consequences:**
- Each Release shows version, build, publish date, compatibility, release notes, checksum, and signature status.
- Withdrawn, incompatible, unsigned, or expired Releases are unavailable.
- Interrupted downloads can be retried without treating a partial file as valid.

#### FR-25: License renewal and capacity change

An authorized buyer can renew a License or request a permitted capacity/Module change.

**Consequences:**
- Effective date, prorating policy, Total Cost, and entitlement impact are visible before acceptance.
- A failed change does not shorten an existing valid entitlement.
- Renewal reminders are configurable and do not become spam.

#### FR-26: Offline and expiry guidance

The Portal explains Trial, active, offline-grace, expired, and invalid License states and provides recovery actions.

**Consequences:**
- Guidance matches actual POS behavior: existing protected recovery/support access is not misrepresented as new-sale access.
- Clock rollback, state tampering, and deleted local state are not presented as valid ways to extend entitlement.

### 5.6 Guided Onboarding and Readiness

**Description:** A customer can convert purchase intent into a launch plan that makes blockers visible before a live shift. Self-service and assisted execution update the same record. Realizes UJ-2 and UJ-5.

#### FR-27: Resumable onboarding plan

An Organization administrator can create a Location-specific onboarding plan from the accepted Fit Result and Offer.

**Consequences:**
- Each Readiness Check has status, owner, guidance, and optional Evidence.
- Required checks cannot be silently removed after Offer acceptance.
- Progress survives sign-out and handoff.

#### FR-28: Readiness domains

The onboarding plan covers supported device/OS, network, data import, menu/configuration, roles/training, backup/recovery, payment/provider, e-invoice where applicable, hardware, and launch support.

**Consequences:**
- Conditional checks appear only when their associated capability is selected.
- External certification checks remain unresolved until the required external Evidence exists.

#### FR-29: Assisted handoff

An Organization can grant a bounded internal operator or Partner access to selected onboarding tasks.

**Consequences:**
- Access is scoped to named Organizations, Locations, tasks, and time windows.
- Customer approval is required before diagnostic or sensitive business context is shared.
- Completion and ownership transfer are audited.

#### FR-30: Launch decision and certificate

An authorized customer and deployment operator can record a launch decision and produce a readiness summary.

**Consequences:**
- Blocking checks prevent a “ready” status unless an authorized, reasoned exception policy applies.
- The summary distinguishes software checks from physical/provider/production certification.
- The artifact records responsible people, time, outstanding limitations, and recovery plan.

### 5.7 Support, Health, and Renewal Relationship

**Description:** The Portal remains useful after activation by combining approved commercial context, release state, support, and value review. It must not become unrestricted telemetry collection. Realizes UJ-4 and UJ-5.

#### FR-31: Support request management

An authorized member can create, track, update, and close a support request.

**Consequences:**
- Severity, affected Location/Device/Release, consent, attachments, and response target are explicit.
- Secrets and prohibited sensitive fields are rejected or redacted.
- Support status history is immutable.

#### FR-32: Consent-bound diagnostic context

A customer can attach a redacted diagnostic bundle or selected health facts to a support request.

**Consequences:**
- The customer previews the categories shared before submission.
- Access is time-bounded and auditable.
- Server-side controls enforce file-type allowlists, archive size/depth limits, malware quarantine, redaction, and retention expiry independently of client preview.
- Merchant customer/employee/payment secrets are excluded unless a separately governed workflow explicitly permits them.

#### FR-33: Commercial health summary

An authorized Organization member can view License, Device, Release, backup-readiness, onboarding, and support states in one summary.

**Consequences:**
- Missing or stale data is shown as unknown, not healthy.
- The summary does not infer operational performance from absent telemetry.

#### FR-34: Renewal value review

Before renewal, an authorized buyer can review entitlement usage, completed readiness work, support history, current price, and available changes.

**Consequences:**
- Value claims identify their data source and limitations.
- Renewal remains an explicit action unless separately agreed terms permit automatic renewal. `[ASSUMPTION: MVP does not silently enable automatic renewal.]`

### 5.8 Partner and Commercial Administration

**Description:** Internal commercial operators govern content, pricing, customers, evidence, Orders, entitlement exceptions, support, and Partners with separation of duties. Partner self-service is deliberately limited in MVP.

#### FR-35: Commercial administration

Authorized internal staff can manage Plans, Modules, dependency rules, price versions, Offer validity, and commercial policies.

**Consequences:**
- Published price changes are versioned and do not rewrite accepted Offers.
- High-impact changes require approval separation and audit.
- Preview and publish states are distinguishable.

#### FR-36: Evidence and content administration

Authorized internal staff can manage Capability Claims, Evidence, compatibility entries, release notes, legal content, and translations.

**Consequences:**
- Publication identifies stale, inconsistent, or unsupported claims.
- Material claim changes can be rolled back without deleting history.

#### FR-37: Customer support administration

Authorized staff can locate Organizations, Orders, Licenses, Devices, onboarding records, and support requests according to role.

**Consequences:**
- Search results minimize exposed personal and commercial data.
- Sensitive mutations require reason, actor, time, and before/after state.
- Staff cannot impersonate a customer without an explicit, consented, audited support mode.

#### FR-38: Partner engagement management

Authorized staff can register Partners and assign time-bounded Organization engagements. `[NON-GOAL for MVP: self-service partner commissions and payout automation.]`

**Consequences:**
- Partner access never grants global customer visibility.
- Engagement close revokes access while retaining handover evidence.

## 6. Information Architecture

### 6.1 Website

- Home and role/scenario landing pages
- Capabilities
- Pricing and Total Cost estimator
- Fit Assessment and Fit Result
- Demo and Trial entry
- Compatibility, Evidence, security, offline behavior, and limitations
- Support commitments, documentation, contact, legal, and “not for you” guidance
- Sign in and registration

### 6.2 Portal

- Overview
- Organization and Locations
- Offers, Orders, payments, and invoices
- Licenses, Devices, Activation Grants, and Releases
- Trial and onboarding Readiness Checks
- Support requests and diagnostic sharing
- Members and roles
- Renewal and commercial settings

### 6.3 Internal Administration

- Product content and Capability Claims
- Plans, Modules, pricing, and Offer policy
- Organizations, Orders, payments, Licenses, and exceptions
- Evidence, compatibility, Releases, and incident notices
- Onboarding engagements, Partners, and support operations
- Audit and operational reporting

## 7. Monetization and Commercial Policy

### 7.1 Launch model

- `[ASSUMPTION: The launch model is an annual term subscription priced per active Location, with separately priced Device capacity, optional Modules, and one-time onboarding or deployment services.]`
- Usage-based billing and perpetual entitlement are excluded from MVP.
- `[ASSUMPTION: Public baseline pricing is displayed in VND and custom quotes are reserved for multi-location, Partner-led, or nonstandard deployments.]`
- Renewal is explicit; automatic renewal is not enabled in MVP.
- Third-party hardware and provider charges must be clearly separated from Beans & Bills charges.
- Cancellation, refund, Trial conversion, renewal, taxes, and entitlement consequences must be published before Offer acceptance.
- Discounting must be authorized, versioned, bounded, and visible in the accepted Offer.

### 7.2 Purchase eligibility

- `[ASSUMPTION: MVP supports a time-bounded Trial and controlled paid pilot; General Availability claims remain blocked until applicable product release gates are complete.]`
- Every Offer has a purchase-eligibility state: self-service, approval-required, quote-only, or unavailable.
- Before General Availability, payment and License issuance are available only to approved controlled-pilot Organizations; other suitable prospects can save a Fit Result or request review.
- Unrestricted self-service purchase can be enabled only after the fail-closed release decision is Go, US-20 production-certificate clean-machine installation/upgrade evidence is approved, US-30 independent clean-profile/database UAT is signed, legal/commercial policies are approved, and no Sev-1/2 release issue is open.
- If eligibility is withdrawn, new Offer acceptance stops immediately; in-flight payments enter reconciliation, already-paid Orders continue to safe fulfillment or refund, and open Offers require revalidation before acceptance.

### 7.3 Launch operating defaults

- `[ASSUMPTION: MVP uses one selected online payment provider and an assisted bank-transfer/manual-Invoice path behind one provider-neutral payment contract.]`
- `[ASSUMPTION: Customer Accounts use verified email authentication; Organization administrators, billing administrators, and License administrators require MFA and recent authentication for sensitive actions.]`
- `[ASSUMPTION: MVP Partner scope is implementation and onboarding handoff only; lead registration, resale storefronts, commissions, and payouts are deferred.]`

## 8. Cross-Cutting Non-Functional Requirements

### NFR-1: Security

- All authenticated and commercial traffic uses current secure transport.
- Authentication, payment, License, Device, download, diagnostic, and staff actions use least privilege, rate limits, audit, and anti-replay controls appropriate to risk.
- Private signing keys, provider credentials, and production secrets never appear in source, client payloads, logs, URLs, or downloadable artifacts.
- Sensitive actions support session revocation and stepped-up authentication.
- Account recovery cannot bypass MFA for privileged Organization roles without a separately audited staff-assisted proof process.

### NFR-2: Privacy and data minimization

- Anonymous analytics and authenticated operational data are separated.
- Only data required for commerce, entitlement, readiness, support, and legal obligations is collected.
- Personal, diagnostic, and commercial data has documented purpose, record-class retention, legal-hold, access, portable export, deletion, and anonymization handling.
- Customer-facing deletion outcomes identify financial, License, fraud, and audit records that must be retained by law or contract.
- Diagnostic sharing is consent-bound and redacted by default.

### NFR-3: Reliability and consistency

- Order, payment, License issuance, renewal, refund, and activation operations are idempotent.
- Partial failures surface a recoverable state rather than silently diverging commercial and entitlement records.
- Maintenance or Portal outage must not invalidate already-issued offline-capable POS entitlement.
- `[ASSUMPTION: MVP targets 99.5% monthly availability for authenticated Portal, commerce, entitlement, and support operations, excluding announced maintenance.]`
- `[ASSUMPTION: Portal/commerce/entitlement recovery targets are RTO 4 hours and RPO 15 minutes; public governed content targets RTO 4 hours and RPO 24 hours.]`
- Recovery exercises must prove the targets before unrestricted General Availability.
- External payment, email, and download dependencies define their own timeout, retry, degraded-mode, customer-message, and reconciliation behavior; meeting the platform RTO alone is insufficient.

### NFR-4: Performance

- Public content pages should meet Core Web Vitals “good” thresholds at the 75th percentile on representative Vietnamese mobile networks.
- Primary public pages should render meaningful content within 2.5 seconds at the 75th percentile under the agreed mobile test profile.
- Fit, pricing, Portal navigation, and License Console actions should acknowledge input within 500 ms and complete ordinary operations that do not call an external provider within 2 seconds at the 95th percentile.
- Slow external providers must use bounded waits and visible recoverable status.

### NFR-5: Accessibility and responsive behavior

- Public and authenticated surfaces conform to WCAG 2.2 AA.
- Complete critical journeys work with keyboard-only navigation, screen readers, 200% zoom, reduced motion, and widths from 320 px upward.
- Price, status, error, and certification meaning never depends on color alone.

### NFR-6: Localization and money

- `[ASSUMPTION: Customer-facing MVP content supports Vietnamese; English is deferred unless required for Partners or Evidence.]`
- VND amounts use exact integer accounting and consistent formatting.
- Dates, times, taxes, and legal text identify locale and effective period.

### NFR-7: Observability and supportability

- Material failures have a correlation identifier suitable for customer support.
- Logs redact authentication, payment, License, personal, and diagnostic secrets.
- Health monitoring distinguishes the Website, Portal, commerce provider, entitlement service, downloads, and support integrations.
- Customer-facing status avoids false certainty when a dependency is unknown.

### NFR-8: Content and evidence freshness

- Capability, pricing, compatibility, legal, and release content has ownership and review cadence.
- The repository feature matrix and signed release-gate evidence are the authoritative technical status inputs; publication requires joint Product and QA/release approval, plus Security or Legal approval where applicable.
- Stale, unavailable, or inconsistent inputs fail closed for new or less-restrictive claims while preserving the last approved public version; safety withdrawals may take effect immediately with audit.
- Expired Evidence and inconsistent product status produce actionable publication failures.
- Historical accepted Offers and Orders remain reproducible after public content changes.

## 9. Constraints and Guardrails

### 9.1 Product truth

- The Commercial Platform must consume or reconcile against the governed product capability and release evidence source; it must not maintain unreviewed contradictory claims.
- Controlled-pilot, test-signed, sandbox, software-preview, loopback, uncertified hardware, and pending external approval states must remain visible where material.
- Product status may become more restrictive immediately for safety; less restrictive public claims require approved Evidence.

### 9.2 Commercial safety

- No paid Order may be considered fulfilled until payment and License issuance reach a reconciled state.
- Price, tax, discount, refund, and entitlement changes preserve immutable business history.
- Manual overrides require role, reason, and audit.

### 9.3 Operational independence

- A Commercial Platform outage cannot stop an already-valid offline-capable POS from operating within its signed entitlement and grace rules.
- Website analytics are not a dependency for installation, activation recovery, backup, or support escalation.

### 9.4 Legal and compliance

- Payment-card data handling must be delegated to a compliant provider boundary; the Commercial Platform must not store raw card credentials.
- Terms, privacy notice, cookie choices, refund policy, Trial terms, and data-processing responsibilities require legal approval before production.
- Tax and commercial Invoice requirements for the seller must be confirmed for the operating jurisdiction. `[NOTE FOR PM: Legal counsel must determine exact Vietnam commerce, privacy, tax, and electronic-contract obligations.]`

## 10. Non-Goals

- Rebuilding the desktop POS product inside the Website.
- Providing consumer food ordering or merchant marketplace discovery.
- Claiming universal hardware, payment, e-invoice, or production certification.
- Storing merchant sales, employee, or customer-level operational data merely for marketing analytics.
- Building full CRM, accounting, payroll, or reseller payout systems in MVP.
- Automatically installing POS updates without explicit operator control.
- Allowing a Website outage to revoke a valid offline License prematurely.
- Supporting arbitrary currencies, countries, and tax regimes in MVP.

## 11. MVP Scope

### 11.1 In Scope

- Vietnamese public Website with role/scenario positioning, capability catalogue, pricing, compatibility, limitations, and governed Evidence.
- Guided Fit Assessment, Fit Result, Offer configuration, Total Cost, and shareable summary.
- Customer Account, Organization membership, baseline commercial roles, and secure recovery.
- One online commercial payment provider plus assisted bank-transfer/manual-Invoice handling behind a provider-neutral commercial payment contract.
- Commercial Orders, payment status, invoices, cancellation/refund request flow, and immutable audit.
- License issuance, License Console, Device visibility/revocation, Activation Grants, Release downloads, and renewal workflow.
- Scenario-based Trial entry and lightweight practice progress.
- Location onboarding, Readiness Checks, assisted handoff, and launch summary.
- Support request workflow and customer-controlled redacted diagnostic attachment.
- Internal administration for content, claims, evidence, prices, customers, entitlement exceptions, and support.

### 11.2 Out of Scope for MVP

- Automated Partner commission calculation and payout — defer until direct commercial operations are stable.
- Full reseller self-service storefront — defer; provide bounded engagement access first.
- Multi-country currency, tax, localization, and legal regimes — defer beyond the initial Vietnam launch.
- Usage-based billing — defer until usage measurement, consent, dispute, and cost-ceiling policy are validated.
- Automatic renewal by default — defer until legal, notification, and payment-recovery policy is confirmed.
- Customer-configurable SSO — defer unless a launch customer makes it a sales blocker.
- Full browser digital twin using a prospect’s imported production data — use isolated synthetic demo scenarios in MVP.
- Public customer-review marketplace — use governed case studies and references initially.

## 12. Success Metrics

`[ASSUMPTION: Numerical success targets are provisional until baseline traffic and pilot conversion data exist.]`

### Primary

- **SM-1: Qualified self-service completion** — at least 60% of visitors who start a Fit Assessment reach an explainable Fit Result without staff intervention. Validates FR-6 and FR-7.
- **SM-2: Commercial conversion** — at least 15% of suitable or suitable-with-limitations Fit Results start a Trial, accept an Offer, or request an assisted deployment within 30 days. Validates FR-11 through FR-18.
- **SM-3: Activation success** — at least 95% of paid, eligible Orders produce a usable License or an explicitly recoverable support state within five minutes. Validates FR-21 and FR-23.
- **SM-4: Prepared launch** — at least 90% of controlled-pilot Locations complete all blocking Readiness Checks before their declared live date. Validates FR-27 through FR-30.

### Secondary

- **SM-5: Pricing clarity** — fewer than 10% of sales/support contacts from qualified prospects concern undisclosed mandatory charges. Validates FR-8 through FR-10.
- **SM-6: Fit integrity** — fewer than 5% of accepted Offers require cancellation because a disclosed required environment or capability was unsupported. Validates FR-4, FR-6, and FR-7.
- **SM-7: Device self-service** — at least 80% of routine Device replacement activations complete without staff intervention. Validates FR-22 and FR-23.
- **SM-8: Support context quality** — at least 80% of technical support requests include sufficient version/Device/correlation context at first triage without exposing prohibited secrets. Validates FR-31 through FR-33.
- **SM-9: Accessibility quality** — zero critical accessibility violations in release-gated core journeys and no unresolved blocker preventing keyboard or screen-reader completion. Validates NFR-5.

### Counter-Metrics

- **SM-C1: Poor-fit conversion** — do not maximize purchase conversion by suppressing “not suitable” outcomes, limitations, or Total Cost. Counterbalances SM-2.
- **SM-C2: Support burden** — do not maximize Trial starts if more than 25% fail before a representative workflow due to empty setup or unclear guidance. Counterbalances SM-2.
- **SM-C3: Claim velocity** — do not maximize published feature count at the expense of stale or unsupported Capability Claims. Counterbalances product-page engagement.
- **SM-C4: License friction** — do not reduce fraud by making legitimate activation recovery unreasonably dependent on synchronous staff availability. Counterbalances FR-23 security.
- **SM-C5: Data collection** — do not increase analytics completeness by collecting merchant operational or personal data without a defined purpose and consent basis. Counterbalances optimization metrics.

## 13. Risks and Mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| Marketing claims outrun certified product status | Refunds, reputational harm, unsafe deployments | Govern Capability Claims with Evidence, status, expiry, and publication gates |
| Pricing complexity recreates hidden-cost distrust | Abandonment and sales disputes | Public baseline pricing, itemized Total Cost, explicit quote triggers, immutable Offer versions |
| Payment and License records diverge | Paid customer cannot operate or duplicate entitlement is issued | Idempotency, recoverable intermediate states, reconciliation, audited manual exception handling |
| Commercial Platform outage affects shop operations | Revenue interruption | Signed offline-capable License behavior remains independent; bounded grace and recovery paths |
| Trial abuse or expensive demo provisioning | Cost and security exposure | Eligibility, isolation, quotas, one active Trial assumption, synthetic data, expiry |
| Partner access leaks customer context | Privacy and trust failure | Scoped engagement, customer approval, least privilege, expiry, audit |
| Hardware/provider readiness is misunderstood | Failed launch | Explicit certification states, Fit blockers, conditional Readiness Checks, no universal claims |
| Portal becomes an uncontrolled telemetry system | Privacy and adoption harm | Data minimization, consent-bound diagnostics, unknown states instead of inferred health |
| Overlarge MVP delays basic sellability | No commercial feedback | Sequence trust/pricing, commerce/license, then readiness/support; preserve deferred boundaries |

## 14. Delivery Slices

1. **Trust foundation** — governed content, capabilities, compatibility, limitations, baseline pricing, Fit Assessment, and assisted-contact handoff.
2. **Minimum sellable thread** — Customer Account, Organization, versioned Offer, assisted bank-transfer/manual Invoice, reconciled Order, License issuance, verified download, and baseline onboarding.
3. **Self-service commerce** — selected online payment provider, idempotent recovery, invoices, refunds, renewal, Device management, and Activation Grants.
4. **Evaluation and readiness** — guided Demo, Trial, carry-forward manifest, role missions, Readiness Checks, and launch decision.
5. **Lifecycle operations** — support requests, consent-bound diagnostics, commercial health, and value review.
6. **Bounded Partner handoff** — scoped implementation engagements after the direct customer flow is stable.

Each slice must deliver a usable end-to-end outcome; later slices cannot weaken product-truth, commercial-record, entitlement, or offline-independence constraints established earlier.

## 15. Decisions, Launch Gates, and Assumptions Index

### 15.1 Decisions made for this PRD

- Annual term subscription per active Location, with separately priced Device capacity, optional Modules, and one-time services; no usage billing or perpetual License in MVP.
- Controlled-pilot Offer eligibility gates purchase until the named General Availability evidence is approved.
- Provider-neutral commercial payment boundary with one online provider and assisted bank-transfer/manual-Invoice path.
- Verified email Customer Accounts with MFA and recent authentication for privileged commercial and License roles.
- Trial carry-forward is allowlisted and excludes synthetic transactions, practice identities, credentials, provider secrets, and simulated payments.
- Authoritative technical claims come from the feature matrix and signed release evidence, with joint approval.
- MVP customer content is Vietnamese; English and broader localization are deferred.
- Partner scope is bounded implementation/onboarding handoff.

### 15.2 Pre-production gates with owners

- **Commercial/Product:** publish exact Plan, Module, capacity, price, discount, refund, and support-tier catalogue before Offer publication.
- **Finance/Procurement:** select and contract the online payment provider; approve bank-transfer reconciliation and commercial Invoice operations before accepting payment.
- **Legal:** approve Vietnam terms, privacy, cookies, electronic acceptance, tax, Invoice, Trial, cancellation, and refund policy before public commerce.
- **Security:** approve identity, MFA, recovery, signing-key, payment, diagnostic, and staff-support controls before production access.
- **Operations:** approve hosting region, data residency, retention schedule, availability monitoring, backup, and demonstrated RTO/RPO before production.
- **Product + QA/Release:** approve Capability Claims and keep unrestricted purchase disabled until the §7.2 General Availability gate passes.
- **Support:** publish operating hours, severity definitions, escalation path, and response targets before controlled paid pilots.

These are release gates, not unresolved permission to invent behavior during implementation. Failure to approve any gate keeps the affected capability unavailable.

### 15.3 Assumptions index

- §5.2 FR-8 — baseline pricing is public rather than gated behind lead capture.
- §5.3 FR-12 — MVP permits one active Trial per Organization with abuse controls.
- §5.4 FR-18 and §7.3 — MVP uses one online payment provider plus assisted bank-transfer/manual-Invoice handling.
- §5.7 FR-34 and §7.1 — MVP does not silently enable automatic renewal.
- §7.1 — annual Location subscription with separate Device capacity, optional Modules, and one-time services.
- §7.1 — public baseline pricing is in VND; custom quotes cover nonstandard deployments.
- §7.2 — launch begins with a time-bounded Trial and controlled paid pilot rather than unrestricted General Availability.
- §7.3 — verified email plus MFA/recent authentication protects privileged Organization roles.
- §7.3 — Partner scope is limited to implementation/onboarding handoff.
- §8 NFR-3 — 99.5% monthly authenticated-service availability, RTO 4 hours, Portal RPO 15 minutes, and governed-content RPO 24 hours.
- §8 NFR-6 — Vietnamese is required for MVP; English is deferred unless a Partner or Evidence need makes it necessary.
- §12 — numerical success targets are provisional until pilot baselines exist.
