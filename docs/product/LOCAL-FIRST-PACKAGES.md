# Pos local-first packages

**Applies to:** current development build  
**Owner:** Product  
**Last reviewed:** 2026-09-11

Pos is positioned for small and medium F&B venues that want local/offline operation, one-time purchase, license key activation and customer-owned data. These packages intentionally exclude cloud dashboard and vendor-side POS sales-data sync.

## Package table

| Package | One-time price | Annual support/update after year 1 | Included local modules | Target customer |
|---|---:|---:|---|---|
| Pos Mini | 690,000 VND | 290,000 VND/year | Sales, backup, reports | Very small counter-service shop |
| Pos Lite | 990,000 VND | 390,000 VND/year | Sales, backup, tables, reports | Small cafe/restaurant with basic seating |
| Pos Standard | 1,490,000 VND | 590,000 VND/year | Sales, backup, tables, kitchen/bar, promotions, reports | Small-to-medium F&B venue |
| Pos Pro F&B | 2,490,000 VND | 890,000 VND/year | Sales, backup, tables, kitchen/bar, inventory, loyalty, promotions, reports, file-based multi-branch reports | Larger single store or small local-first chain |

## License model

- Purchase is perpetual for the licensed version/features: the POS keeps working after support/update expiry.
- Support/update renewal is optional and does not block local sales when expired.
- Each branch remains an independent local SQLite installation with its own backup.
- Multi-branch support is file-based reporting and license/store/device identity, not realtime cloud sync.

## Explicit exclusions

- No cloud revenue dashboard in the sellable local-first offer.
- No vendor-hosted POS sales-data storage.
- No realtime cross-branch sync through Pos servers.
- No multi-tenant POS operations database.

## License & Purchase Portal website

The website in `src/Pos.Portal.Web` is the License & Purchase Portal. It is a single standalone project: no `Pos.Core`/`Pos.Data` reference, no external database, no account login and no vendor cloud. It shows prices and sells licences, so it keeps one small orders database of its own (package, buyer contact, payment state, issued licence) and never stores POS operational data. Its published price list (`PortalPlanCatalog`) is a deliberate copy of the in-app catalogue, and `tests/Pos.Core.Tests/PortalPricingTests.cs` fails as soon as the two drift apart.

| Route | Purpose |
|---|---|
| `/` | Local-first landing: offline POS, customer-owned data, package cards and module comparison |
| `/pricing` | One-time prices, included branches/devices, per-plan module comparison, optional support/update renewal |
| `/download` | Minimum Windows/WebView2 requirements plus how the signed installer and `.bblicense` file are delivered after payment confirmation |
| `/guides/install` | Install, activate, set local store identity, configure backup, run a test shift |
| `/guides/backup` | Backup destination choice, automatic schedule, restore to a new machine and Device ID reassignment |
| `/contact` | What to send to support (local identity, correlation ID, redacted diagnostic) and what must never be shared |
| `/portal` | Public page describing the manual purchase flow: choose package, bank transfer, receive `.bblicense` |

Updated 2026-09-11: the portal keeps only licence-purchase records — package, buyer name/phone/optional email, store name, payment state/reference and the issued licence — in `POS_PORTAL_DATA_DIR`, and nothing else. It never holds POS sales data, and a customer installation never depends on it to keep selling. Retention, permissions and backup of that file are in [LICENSE-PORTAL-HOSTING.md](../deployment/LICENSE-PORTAL-HOSTING.md). `docs/user/COMMERCIAL-ACCOUNT-GUIDE.md` describes the website for support staff; `docs/deployment/COMMERCIAL-PLATFORM.md` records the removed SaaS backend and how to decommission an old deployment.

### Payment and licence issuance

The website records the purchase and issues the licence itself:

- `/portal` collects the package, buyer name, phone, optional email and store/organization name. The amount always comes from `PortalPlanCatalog`; nothing is accepted from the browser.
- `POS_PAYMENT_PROVIDER=payos` creates a hosted payment link and confirms payment from a signature-verified webhook. `POS_PAYMENT_PROVIDER=manual` shows bank instructions and lets the operator confirm the transfer in `/admin`.
- A confirmed payment issues a perpetual `.bblicense` signed with the vendor's P-256 key: one year of support/update from the payment date, package modules, and store/device limits taken from the published package. Re-downloads return the same stored file.
- `/don-hang` returns the licence only for the matching order reference **and** the phone number used at purchase; `GET /license/{reference}?token=…` additionally requires the order's download token and a confirmed payment.
- `/admin` (operator only, `POS_PORTAL_ADMIN_TOKEN`) lists recent orders, confirms bank transfers, re-serves a licence link, shows the public verifier key for customer machines, and prints the payment webhook URL.

The website's data stays limited to orders: package, buyer contact, payment state and issued licence. POS sales data never reaches it, and no customer installation depends on it to keep selling. Hosting, key custody, webhook registration and vendor-side backup are documented in [LICENSE-PORTAL-HOSTING.md](../deployment/LICENSE-PORTAL-HOSTING.md).

## Offline multi-branch reporting

Each branch runs its own local SQLite POS and can export a period report file for head office:

- Route in the desktop app: **Báo cáo chi nhánh** (`/branch-reports`).
- Export requires report access; importing/aggregating branch files requires the data-import permission.
- File format: `.posreport`, UTF-8 JSON, maximum 8 MB, containing organization/store/device identity, period, gross/net revenue, order count, VAT, payment mix, cash summary, top products and a SHA-256 content hash.
- Import validates the checksum and schema version, ignores duplicate export IDs so revenue is not counted twice, and lists rejected files with a reason.
- No branch data leaves the shop unless the owner copies the file; Pos never uploads it.

## Implementation reference

Canonical package codes and module names are defined in `src/Pos.Core/Distribution.cs` via `LicensePlans` and `LicenseModules`.
