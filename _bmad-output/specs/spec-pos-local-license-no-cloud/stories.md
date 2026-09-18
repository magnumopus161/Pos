# User stories — Pos Local-first License Portal, no-cloud POS

## Priority summary

| Priority | Stories | Purpose |
|---|---|---|
| P0 | US-L1 → US-L5 | Reposition product, license model, store/device identity, backup/restore and cloud deprecation |
| P1 | US-L6 → US-L9 | License portal, admin console, pricing/download pages and licence payment (gateway webhook or reconciled bank transfer) |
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

## US-L9 [P1] — Payment for a licence purchase

**As a buyer,** I want to pay for a package and receive the licence without manual back-and-forth, **so that** the vendor can sell at low volume without a full commercial platform.

### Acceptance criteria

- The website records each purchase as an order: package, buyer name/phone/optional email, store/organization name, amount, payment state and the issued licence.
- The amount always comes from the published catalogue; no price or amount is accepted from the browser.
- With a payment gateway configured, a hosted payment link is created and payment is confirmed only from a signature-verified provider notification.
- Without a gateway, the buyer sees bank-transfer instructions and the operator confirms the transfer on an operator-only page.
- A notification whose amount differs from the published price never marks the order paid; it is flagged for manual reconciliation.
- Repeated or replayed notifications confirm an order once and never issue a second licence.
- A confirmed payment issues a perpetual `.bblicense` with one year of support/update, the package modules and the published store/device limits, downloadable by the buyer with the order reference and purchase phone.
- Downloading requires a confirmed payment and the order's own token; an unpaid or mismatched request returns no licence.
- The website's data is limited to orders and buyer contact; POS sales data never reaches it.
- Automated tests cover order creation and validation, amount mismatch, duplicate notifications, invalid signatures, operator confirmation, download authorization, licence compatibility with the desktop verifier, and persistence across a restart.

### Implementation record (2026-09-11)

- `POS_PAYMENT_PROVIDER=payos` uses a hosted checkout link plus a checksum-verified webhook; `POS_PAYMENT_PROVIDER=manual` keeps the bank-transfer flow with operator confirmation at `/admin`.
- Orders live in a SQLite file under `POS_PORTAL_DATA_DIR`; licences are signed with the P-256 key in `POS_LICENSE_PRIVATE_KEY_PEM` and stored once so re-downloads stay stable.
- Buyer self-service: `/don-hang` (order reference + phone) and `GET /license/{reference}?token=…`. Operator reconciliation: `/admin` with `POS_PORTAL_ADMIN_TOKEN`.
- Keys, hosting, key custody and vendor-side backup are documented in `docs/deployment/LICENSE-PORTAL-HOSTING.md`; the manual checklist is LICWEB-01…LICWEB-20 in `docs/testing/features/LICENSE-PORTAL-WEBSITE.md`.
- Remaining manual work: device/licence reset, package upgrades, and a clean-profile rehearsal by someone other than the author before General Availability.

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

### Implementation record (2026-09-11)

- The licence website is now the standalone project `src/Pos.Portal.Web`: no `Pos.Core`/`Pos.Data`/`Pos.Cloud` reference, no database, no account login, no OIDC. It builds on its own (`dotnet build src/Pos.Portal.Web/Pos.Portal.Web.csproj`) and serves `/`, `/pricing`, `/download`, `/guides/install`, `/guides/backup`, `/contact`, `/portal` and `/health/live`.
- Deleted from the repository and `Pos.slnx`: `src/Pos.Cloud`, `src/Pos.Commercial`, `src/Pos.Commercial.Contracts`, `src/Pos.Commercial.Infrastructure`, `src/Pos.Commercial.Migrations`, `src/Pos.Commercial.Worker`, `tests/Pos.Commercial.Tests`, `tests/Pos.Commercial.IntegrationTests`, `tests/Pos.Commercial.E2E.Tests`, `tests/Pos.E2E.Tests/WebViewCloudSyncTests.cs`, and `Directory.Packages.props` (central package management existed only for the commercial projects).
- Coverage replacing the removed projects: `tests/Pos.Portal.Web.Tests` (9 tests: portal contracts, standalone-project isolation, deleted-backend regression, no account routes) and `tests/Pos.Core.Tests/PortalPricingTests.cs` (published website prices must equal `Pos.Core.LicensePlans`).
- `POS_COMMERCIAL_DATABASE`, `ConnectionStrings:Commercial`, `Commercial:Database`, all `Commercial:Oidc:*` keys, `POS_CLOUD_*` keys and `POS_E2E_CLOUD_PATH` are retired and recorded as removed in `docs/deployment/CONFIGURATION.md`. No script, workflow or documentation gate references a removed project.
- Remaining accepted gap: manual licence issuance/payment and the customer self-service download flow stay deferred; `docs/testing/features/LICENSE-PORTAL-WEBSITE.md` must be re-run manually because login/authorization cases were removed.
