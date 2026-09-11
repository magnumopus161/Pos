# User stories — Pos Local-first License Portal, no-cloud POS

## Priority summary

| Priority | Stories | Purpose |
|---|---|---|
| P0 | US-L1 → US-L5 | Reposition product, license model, store/device identity, backup/restore and cloud deprecation |
| P1 | US-L6 → US-L9 | License portal, admin console, pricing/download pages and manual payment flow |
| P2 | US-L10 → US-L12 | Multi-branch offline reporting, activation reset workflow and optional future expansion guardrails |

---

## US-L1 [P0] — Product repositioning to local-first, no-cloud POS

**As the product owner,** I want Pos to be clearly repositioned as a local/offline POS for small and medium F&B businesses, **so that** customers understand the product is low-cost, one-time-purchase friendly and not a cloud POS.

### Acceptance criteria

- Pricing, docs and product copy state that Pos does not upload store sales data to vendor cloud.
- Cloud dashboard and cloud sync are not advertised in the sellable offer.
- Target market is documented as small/medium cafes, restaurants, take-away shops and small branch chains.
- Large enterprise/cloud-chain requirements are documented as out of scope for first commercial phase.
- Website messaging highlights offline operation, license key, data ownership and backup/restore.

## US-L2 [P0] — Extended signed license entitlement

**As the vendor,** I want a signed license payload with plan, modules, store limits, device limits and support period, **so that** Pos can enforce packages without a cloud POS backend.

### Acceptance criteria

- `LicenseEntitlement` supports at least: license id, customer id, organization id/name, edition, modules, store limit, device limit, issued at, support until, expires at nullable, perpetual flag and offline grace days.
- Existing signed-envelope verification remains fail-closed for invalid signatures.
- Perpetual licenses continue to allow sales after support/update expiry.
- Subscription licenses, if used, can block new sales only after expiry/grace.
- POS UI displays plan, license state, support/update expiry and relevant warnings.
- Automated tests cover perpetual active, support expired but usable, subscription expired, invalid signature and old license migration/default behavior.

## US-L3 [P0] — Local organization/store/device identity

**As a multi-branch customer,** I want every installation to identify its organization, branch and device, **so that** each branch can run locally while reports/backups remain attributable.

### Acceptance criteria

- Local settings store organization id/name, store id/code/name, device id/name and license id.
- First-run or activation flow collects/derives store and device identity.
- Identity is persisted locally and survives restart.
- Identity is included in backup metadata and report exports.
- App prevents accidental reuse of the same device identity after restore unless user confirms clone/replacement intent.
- Tests cover first setup, restart, restore to new machine and identity display.

## US-L4 [P0] — Backup/restore as the primary data safety promise

**As a store owner,** I want reliable customer-owned backups and restore to a new machine, **so that** I do not lose POS data when a device fails.

### Acceptance criteria

- User can choose a backup folder.
- User can run backup now.
- App performs automatic daily backup and backup on close-shift.
- App performs backup before update/migration when applicable.
- Backup includes SQLite database and metadata: app version, schema, organization, store, device, created time and checksum.
- Restore validates checksum/schema compatibility before replacing data.
- App warns when no backup is configured or last valid backup is stale.
- Documentation explains recommended backup destinations: USB, secondary drive, OneDrive/Google Drive synced folder or NAS.
- Tests cover successful backup, corrupt backup rejection, stale warning, restore to clean profile and restart after restore.

## US-L5 [P0] — Hide/deprecate cloud dashboard and POS cloud sync

**As the product owner,** I want cloud dashboard/sync removed from the sellable product path, **so that** the app stays simple and does not create cloud support obligations.

### Acceptance criteria

- Cloud sync settings are hidden from normal customer UI or disabled behind an internal/dev feature flag.
- Public docs and pricing do not present cloud dashboard as an included feature.
- Existing cloud tests/docs are marked as legacy/internal/not part of local-first offer, or moved to a future optional spec.
- Removing/hiding cloud does not break checkout, reports, backup, license, settings or startup.
- Any removed environment/config keys are reflected in deployment configuration docs.

## US-L6 [P1] — Public pricing and download website

**As a prospective customer,** I want a simple website showing plans, prices, features and download instructions, **so that** I can decide whether Pos fits my shop.

### Acceptance criteria

- Public pages include home, pricing, feature comparison, download, installation guide, backup/restore guide and contact/support.
- Plan prices match the local-first strategy: Mini, Lite, Standard, Pro F&B.
- Feature comparison clearly shows no mandatory cloud and no vendor-hosted POS data.
- Pages are responsive at mobile widths and keyboard accessible.
- No production secrets, real customer data or internal endpoints are shown.

## US-L7 [P1] — Customer license portal

**As a customer,** I want to log in and view/copy/download my license, **so that** I can activate Pos or recover my license later.

### Acceptance criteria

- Customer can register/login with email/password or configured identity provider; passwords, if used, are hashed securely.
- Customer can view orders, purchased plan, support/update period and license state.
- Customer can copy license key.
- Customer can download signed license file for offline activation.
- Customer cannot see another customer’s orders/licenses.
- Portal stores only commercial/license data and no POS sales/menu/inventory/customer data.

## US-L8 [P1] — Admin license console

**As an administrator,** I want to create orders, confirm payments and issue licenses, **so that** I can sell Pos without manual file editing.

### Acceptance criteria

- Admin can create customer/order for a selected plan.
- Admin can mark payment as paid/cancelled with audit reason.
- Admin can generate signed license entitlement.
- Admin can revoke/suspend/reactivate license.
- Admin can extend support/update period.
- Admin can reset activations for machine replacement.
- All admin actions write audit log with actor, time, action and entity reference.

## US-L9 [P1] — Simple manual payment flow

**As the vendor,** I want to support manual bank transfer confirmation before automated payment integrations, **so that** launch is simpler.

### Acceptance criteria

- Order has unique transfer content/reference.
- Customer sees bank transfer instructions after placing order.
- Admin can confirm payment after checking bank transaction manually.
- License is issued only after paid confirmation.
- Duplicate confirmation is idempotent and does not create duplicate licenses.
- Payment instructions never include secret server credentials.

## US-L10 [P2] — Offline multi-branch license support

**As a small chain owner,** I want one organization license to cover multiple branches, **so that** I can deploy Pos without cloud.

### Acceptance criteria

- License defines `storeLimit` and `deviceLimit`.
- Each branch installation has a distinct `StoreId` and `StoreName`.
- Activation flow prevents exceeding store/device limits when online activation is available.
- Offline file activation clearly warns that license misuse may require support reset/reissue.
- POS screens/reports identify the current branch.
- Documentation describes that branches do not sync realtime without cloud.

## US-L11 [P2] — Branch report export for offline HQ aggregation

**As a chain owner,** I want each branch to export period reports as files, **so that** I can aggregate results without cloud.

### Acceptance criteria

- Branch can export a period report file containing organization/store identity, period, revenue totals, order count, payment mix, VAT summary, cash summary and top products.
- Export contains no unnecessary customer PII.
- Export includes checksum/signature or tamper-evident hash.
- HQ/import tool can import multiple branch report files and show aggregate totals.
- Duplicate report imports are detected by store/period/export id.
- Export/import documentation explains limitations versus realtime cloud dashboard.

## US-L12 [P2] — Safe removal or split of old Commercial/Cloud projects

**As a maintainer,** I want old commercial/cloud projects removed or repurposed only after the new license portal works, **so that** the repo does not break during transition.

### Acceptance criteria

- New license portal project builds independently.
- POS activation works with licenses generated by the portal/admin console.
- Tests for license core and portal authorization pass.
- Old cloud-only worker/migrations/infrastructure are removed from solution only after replacement coverage exists, or documented as future/internal.
- CI/build scripts no longer reference removed projects.
- Documentation and configuration catalog reflect removed/deprecated environment variables.
