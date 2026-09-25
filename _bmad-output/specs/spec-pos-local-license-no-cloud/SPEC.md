---
id: SPEC-pos-local-license-no-cloud
companions:
  - stories.md
sources:
  - README.md
  - src/Pos.Core/Distribution.cs
  - src/Pos.App/Components/Pages/SupportDiagnostics.razor
  - src/Pos.App/Components/Pages/DataProtection.razor
  - src/Pos.Core/CloudSync.cs
  - src/Pos.Portal.Web/PortalPlanCatalog.cs
  - src/Pos.Portal.Web/PortalCheckout.cs
  - docs/deployment/LICENSE-PORTAL-HOSTING.md
  - docs/deployment/BACKUP-RESTORE.md
  - docs/testing/features/US-20-DISTRIBUTION-LICENSE.md
status: draft
created: 2026-09-11
---

# Pos Local-first License Portal, no-cloud POS strategy

## Product decision

`Pos` will target small and medium food & beverage operators that want a low-cost, one-time-purchase POS which works offline and does not require vendor-hosted cloud. The product will not compete head-on with large enterprise/cloud POS vendors in the first commercial phase.

Primary positioning:

> Pos is a local/offline POS for small and medium cafes, restaurants and food shops. Customers buy a license key, run the app locally, keep their own data, and protect it with reliable backup/restore.

## Goals

1. Replace the previous cloud-first commercial direction with a simple license-sales model.
2. Keep POS business data local to each store/device.
3. Provide a basic public website for pricing, plan comparison, download, installation and backup instructions.
4. Provide a customer license portal where users can buy a plan and receive a license key/file.
5. Provide an admin license console for manual payment confirmation, license generation, renewal and activation reset.
6. Support multi-branch customers without vendor cloud by using organization/store/device identity, per-store local databases and export/import reporting.
7. Make backup/restore the main safety feature so customers can recover after device failure.

## Non-goals

The first commercial phase must not include:

- Vendor-hosted cloud dashboard for POS sales data.
- Cloud sync of orders, menu, inventory, customers or shifts.
- Realtime HQ dashboard.
- Multi-tenant POS data storage.
- Complex subscription automation as a launch blocker.
- Marketplace/delivery integrations as a launch blocker.

Existing cloud-sync/dashboard code should be hidden or deprecated from the sellable product until a separate future spec reintroduces it.

## Target segment

### Primary customers

- Independent cafes, milk tea shops, bakeries, small restaurants, take-away food shops.
- Small chains with 2–10 branches that accept branch-local operation and periodic file-based reporting.
- Customers who prefer one-time purchase over monthly SaaS.
- Customers who may buy hardware from third-party sellers and need affordable POS software.

### Explicit non-target for first phase

- Large national chains needing realtime HQ visibility, centralized menu push, centralized inventory, SLA-backed cloud uptime or deep ERP integration.
- Customers that require provider-hosted cloud backup as a mandatory compliance requirement.

## Pricing direction

The pricing should be 40–60% of common bundled hardware/software competitors so Pos is not rejected immediately on price.

| Plan | One-time price target | Intended user |
|---|---:|---|
| Pos Mini | 690,000 VND | Very small counter/take-away shop |
| Pos Lite | 990,000 VND | Small shop needing core POS and simple management |
| Pos Standard | 1,490,000 VND | Cafe/restaurant needing tables, options and combos |
| Pos Pro F&B | 2,490,000 VND | Store needing kitchen/bar, inventory, QR self-order and loyalty |

Support/update renewal after the first included period is optional. If not renewed, perpetual licenses continue to run on the installed version.

| Plan | Optional annual support/update |
|---|---:|
| Mini | 290,000 VND/year |
| Lite | 390,000 VND/year |
| Standard | 590,000 VND/year |
| Pro F&B | 890,000 VND/year |

Multi-branch add-ons:

- Additional branch/store: 50–70% of the base plan price.
- Additional device: fixed one-time device fee or plan-specific limit.
- Offline branch report aggregator: optional one-time add-on.

## Plan capability boundaries

### Pos Mini

- Counter sales.
- Basic product/category management.
- VAT.
- Receipt printing.
- Open/close shift.
- Transaction history.
- Daily revenue report.
- One device.
- Basic local backup.

Excluded: tables, kitchen, inventory, QR self-order, loyalty, cloud.

### Pos Lite

Includes Mini plus:

- Role/permission basics.
- Cash, provider-verified PayOS QR, and independent-EDC card payment records.
- Basic customer management.
- Basic promotions.
- Automated backup and restore to a new machine.
- One main device plus one secondary device, subject to license policy.

### Pos Standard

Includes Lite plus:

- Dining tables and open bills.
- Product options/toppings.
- Combos.
- Kitchen/bar basics.
- Line notes.
- Better operational reporting.
- Two devices.

### Pos Pro F&B

Includes Standard plus:

- LAN/local QR self-order if stable and documented.
- Ingredient inventory.
- Recipes and stock deduction.
- Stock alerts.
- Loyalty/points.
- Reservations/waitlist/deposits if stable.
- Workforce/attendance.
- Cash ledger.
- Manual payment reconciliation.
- Three devices.

## Architecture overview

```text
Pos desktop/mobile app
  - MAUI Blazor Hybrid
  - local SQLite per store
  - offline-first sales and back-office
  - signed license key/file
  - store/device identity
  - customer-owned backup/restore
  - optional export files for HQ reporting

Pos License Portal
  - public pricing and download pages
  - customer login
  - order/payment/license pages
  - admin license console
  - no POS order/menu/inventory/customer data
```

## License model

The current `LicenseEntitlement` should be extended from only `LicenseId`, `Edition`, `IssuedAt`, `ExpiresAt`, `OfflineGraceDays` to include commercial plan and future branch/device identity.

Required fields:

```json
{
  "licenseId": "lic_...",
  "customerId": "cus_...",
  "organizationId": "org_...",
  "organizationName": "Cafe Example",
  "edition": "STANDARD",
  "modules": ["sales", "reports", "tables", "options", "backup"],
  "storeLimit": 1,
  "deviceLimit": 2,
  "issuedAt": "2026-09-11T00:00:00Z",
  "supportUntil": "2027-09-11T00:00:00Z",
  "expiresAt": null,
  "perpetual": true,
  "offlineGraceDays": 3650
}
```

Rules:

- Perpetual license: app continues to run after `supportUntil`; only update/support eligibility changes.
- Subscription license, if offered: app blocks new sales only after `expiresAt` plus configured grace.
- License controls modules and limits, not customer POS data ownership.
- App must run offline after activation/import.
- Offline activation through signed license file must be supported.

## Store and device identity

Each local installation must have identity metadata:

```text
OrganizationId
OrganizationName
StoreId
StoreCode
StoreName
DeviceId
DeviceName
LicenseId
```

Every branch has its own local database and backup path. The identity should be included in backups and report exports. New orders and business records should either carry `StoreId` directly or be resolvable to the current local store identity in a forward-compatible way.

## Multi-branch without cloud

Supported model:

```text
Organization A
  Store 1: local Pos DB, local backup, optional report export
  Store 2: local Pos DB, local backup, optional report export
  Store 3: local Pos DB, local backup, optional report export

HQ/owner:
  imports signed report exports from stores for period summary
```

Capabilities:

- Multi-store license.
- Per-store installation and activation.
- Per-store backup/restore.
- Per-store report export.
- Optional HQ report import/aggregation by file.

Limitations that must be disclosed:

- No realtime remote revenue dashboard.
- No central menu push.
- No realtime inter-branch inventory.
- No automatic cloud backup from vendor.
- The customer must maintain backup media/folder discipline.

## Backup/restore requirements

Backup/restore replaces cloud as the primary data safety promise.

Required capabilities:

- User chooses backup folder.
- Backup now.
- Automatic daily backup.
- Backup on close-shift.
- Backup before update.
- Backup retention: recent daily/weekly/monthly policy.
- Restore to new machine.
- Integrity/checksum validation.
- Backup metadata includes app version, schema version, organization, store, device and timestamp.
- UI warning if no valid backup exists or last backup is stale.

Recommended customer-owned destinations:

- USB drive.
- Secondary local drive.
- OneDrive/Google Drive synced folder.
- NAS/local network share.

## License Portal scope

Portal stores only commercial/license data.

Tables/entities:

```text
Customers
Plans
Orders
Payments
Licenses
LicenseActivations
AuditLogs
```

Portal must not store:

- Store orders.
- Store revenue details.
- Menu/catalog.
- Store customer/loyalty data.
- Inventory.
- Work shifts.
- POS database backups.

## Migration/deprecation of current cloud direction

1. Hide cloud sync/dashboard from the sellable UI and pricing.
2. Mark remote dashboard/cloud sync documentation as not part of the Local-first commercial offer.
3. Keep code behind feature flags until removed or split into a future optional product.
4. Create/replace Commercial Web with License Portal scope only.
5. Remove worker/migration/infrastructure projects only after replacement portal builds and tests pass.

## Success metrics

- A new customer can install Pos, activate a license, configure store/device identity and perform first sale without cloud.
- A customer can back up and restore to a clean machine in a documented test.
- Admin can issue a signed license without editing files manually.
- Customer can view/copy/download their license from the portal.
- Multi-branch customer can activate at least two stores under one organization license.
- A branch export contains enough identity and period totals for offline HQ aggregation.

## Risks and mitigations

| Risk | Mitigation |
|---|---|
| Customer expects cloud dashboard like large vendors | Position clearly: local-first, one-time purchase, no mandatory cloud, data ownership |
| Customer loses data by not configuring backup | Onboarding must require backup setup or show persistent warning |
| Future branch needs break schema | Add organization/store/device identity now |
| License abuse/copying | Signed license, activation records, device limit, reset workflow |
| Support burden after one-time sale | First-year support only; optional annual support/update renewal |
| Cloud code confuses product | Hide/deprecate from UI/docs and split portal scope |
