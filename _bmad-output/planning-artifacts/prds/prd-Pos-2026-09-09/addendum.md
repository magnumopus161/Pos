# Addendum: Beans & Bills Commercial Web Platform

This addendum preserves technical and source-level context that informs downstream architecture but does not belong in the capability-focused PRD.

## Source Inputs

- Brainstorming record: `_bmad-output/brainstorming/brainstorm-commercial-pos-website-autonomous-2026-09-09/.memlog.md`
- Visual keepsake: `_bmad-output/brainstorming/brainstorm-commercial-pos-website-autonomous-2026-09-09/brainstorm.html`
- Current product status: `_bmad-output/feature-matrix.md`
- Existing installer/license implementation artifact: `_bmad-output/implementation-artifacts/spec-us-20-installer-upgrade-rollback-license.md`
- Existing entitlement contracts: `src/Pos.Core/Distribution.cs`

## Existing Product Boundary

The repository already defines:

- `SignedEnvelope` using ECDSA P-256 with SHA-256 verification.
- `LicenseEntitlement` with License ID, edition, issue/expiry dates, and offline-grace days.
- Trial, active, offline-grace, expired, and invalid License states.
- Pilot and stable Release channels.
- Verified update manifests and package checksums.
- Local authorization around distribution status, update, download, License import, and deferral.
- A branded MSIX, stable data path, update/license support UI, and release evidence scripts.

The Commercial Platform should integrate with or extend these contracts rather than introduce an incompatible entitlement vocabulary. Exact transport, service decomposition, identity provider, database, hosting, payment provider, and secret-management choices remain architecture decisions.

## Product-Truth Constraint

The feature matrix currently states that the product is suitable only for controlled paid pilots. General Availability is blocked by applicable P0 gates, including external production/provider, clean-machine upgrade, physical-hardware, independent security/rollback, and documentation/UAT evidence. Therefore:

- MVP commerce may enroll controlled paid pilots before unrestricted General Availability.
- Public Capability Claims must preserve distinctions among implemented software, test evidence, sandbox/loopback evidence, physical certification, provider certification, and final release approval.
- The Commercial Platform cannot itself convert missing external evidence into a completed product gate.

## Commercial Model Decision

The finalized PRD selects an annual term subscription priced per active Location, with separately priced Device capacity, optional Modules, and one-time onboarding/deployment services. Usage-based billing, silent automatic renewal, and perpetual entitlement are excluded from MVP. One online payment provider and an assisted bank-transfer/manual-Invoice path sit behind a provider-neutral payment boundary.

Exact prices, provider contract, legal policy, and support targets remain named pre-production approval gates in PRD §15.2. Architecture must support versioned commercial policy and cannot invent or publish values before owner approval.

## Integration Domains for Architecture

- Public content and governed Capability Claim publication
- Customer identity, Organization membership, and authorization
- Product catalogue, Plans, Modules, dependency rules, pricing, and Offer versioning
- Commercial Order, payment, Invoice, refund, and reconciliation
- License issuance/signing boundary, Device identity, activation, revocation, and renewal
- Release metadata and signed package distribution
- Trial provisioning and conversion
- Onboarding Readiness Checks and partner handoff
- Support requests and consent-bound diagnostic uploads
- Audit, observability, data retention, and legal records

## Research Note

Automated live competitor-page extraction was attempted during PRD discovery but the local browser agent was unavailable. No competitor-specific claim has therefore been treated as evidence in the PRD. A dedicated market/competitive recon should verify current pricing patterns, trial terms, hardware bundles, contract practices, and support positioning before pricing policy is finalized.
