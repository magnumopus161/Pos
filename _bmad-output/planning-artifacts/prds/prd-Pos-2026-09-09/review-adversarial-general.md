# Adversarial Review — Beans & Bills Commercial Web Platform

1. **Location:** FR-16 / Organization lifecycle
   - **Trigger condition:** An owner leaves, dies, loses email access, or disputes Organization control.
   - **Guard snippet:** Define verified ownership transfer, last-admin recovery, Organization suspension/export/closure, and dispute handling with dual approval.
   - **Potential consequence:** A legitimate customer can lose access or support staff can transfer commercial assets to the wrong person.

2. **Location:** FR-20 / FR-25
   - **Trigger condition:** A refund, chargeback, renewal failure, or capacity downgrade affects an active offline License.
   - **Guard snippet:** Define the entitlement effective date, grace behavior, Device over-capacity resolution, notification, and immutable adjustment record for each commercial outcome.
   - **Potential consequence:** Customers retain unpaid entitlement indefinitely or lose operating access unexpectedly.

3. **Location:** FR-22 / FR-26
   - **Trigger condition:** A Device is revoked while it remains offline.
   - **Guard snippet:** State that revocation becomes enforceable at the next successful signed entitlement validation or bounded offline-grace expiry, and expose that limitation before confirmation.
   - **Potential consequence:** The Portal implies immediate revocation that cannot technically occur.

4. **Location:** FR-23
   - **Trigger condition:** An Activation Grant is copied, phished, or presented concurrently from two Devices.
   - **Guard snippet:** Bind the grant to Organization, License, intended platform/device challenge, expiry, nonce, and atomic one-time redemption; notify the administrator of redemption.
   - **Potential consequence:** A stolen short-lived grant still consumes entitlement on an attacker-controlled Device.

5. **Location:** FR-17 through FR-21
   - **Trigger condition:** Payment succeeds but the response times out, the provider sends duplicate/out-of-order callbacks, or License issuance is delayed.
   - **Guard snippet:** Define one commercial transaction key, provider-event deduplication, monotonic state transitions, reconciliation ownership, and a customer-visible “paid—provisioning” state.
   - **Potential consequence:** Duplicate fulfillment or a paid customer stranded in an ambiguous state.

6. **Location:** FR-8 through FR-10 / NFR-6
   - **Trigger condition:** Tax inclusion, rounding, discount allocation, or third-party estimates differ between displayed Total Cost and charged Order.
   - **Guard snippet:** Define authoritative price snapshot, integer-VND rounding order, tax inclusion labels, discount allocation, estimate expiry, and a hard reconciliation invariant.
   - **Potential consequence:** Financial disputes and invalid Invoice totals.

7. **Location:** FR-3 / NFR-8
   - **Trigger condition:** The feature matrix or signed Evidence source is stale, unavailable, or internally inconsistent during publication.
   - **Guard snippet:** Fail closed for new or less-restrictive claims, preserve the last approved public version, and allow immediate safety withdrawal with audit.
   - **Potential consequence:** Publishing unsupported claims or taking all product information offline unnecessarily.

8. **Location:** FR-12 through FR-14
   - **Trigger condition:** The same business repeatedly creates accounts or Organizations to reset Trials.
   - **Guard snippet:** Add privacy-reviewed abuse signals, human review, bounded quotas, and an appeal path without treating invasive device fingerprinting as the default.
   - **Potential consequence:** Unbounded Trial cost or overcollection of identifying data.

9. **Location:** FR-31 / FR-32
   - **Trigger condition:** An uploaded diagnostic bundle contains malware, oversized archives, nested archive bombs, customer data, or secrets missed by client-side preview.
   - **Guard snippet:** Enforce server-side allowlists, size/depth limits, malware scanning, quarantine, redaction, retention expiry, and access audit.
   - **Potential consequence:** Support compromise or unauthorized disclosure.

10. **Location:** NFR-2 / Organization closure
    - **Trigger condition:** A customer requests export or deletion while tax, payment, License, fraud, or audit records must be retained.
    - **Guard snippet:** Define a record-class retention schedule, legal hold, deletion/anonymization behavior, export format, and customer-visible exceptions.
    - **Potential consequence:** Impossible privacy promises or unlawful deletion of financial evidence.

11. **Location:** §7.2 Purchase eligibility
    - **Trigger condition:** General Availability is later revoked after an incident while Offers are open or payments are in flight.
    - **Guard snippet:** Define whether existing Offers can complete, which states are frozen, and how emergency safety withdrawal differs from ordinary commercial disablement.
    - **Potential consequence:** Inconsistent treatment of buyers and unreconciled payments during an incident.

12. **Location:** NFR-3 / §15.2
    - **Trigger condition:** A third-party payment or email provider is unavailable longer than the Portal RTO.
    - **Guard snippet:** Set dependency-specific degraded modes, bounded retry/queue policy, customer messaging, and reconciliation procedure rather than applying one platform-wide target.
    - **Potential consequence:** The nominal RTO is met while critical purchase or recovery journeys remain unusable.
