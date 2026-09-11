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

The website in `src/Pos.Commercial.Web` is the License & Purchase Portal. It only sells and delivers licenses; it never stores POS operational data.

| Route | Purpose |
|---|---|
| `/` | Local-first landing: offline POS, customer-owned data, package cards and module comparison |
| `/pricing` | One-time prices, included branches/devices, per-plan module comparison, optional support/update renewal |
| `/download` | Minimum Windows/WebView2 requirements plus how the signed installer and `.bblicense` file are delivered after payment confirmation |
| `/guides/install` | Install, activate, set local store identity, configure backup, run a test shift |
| `/guides/backup` | Backup destination choice, automatic schedule, restore to a new machine and Device ID reassignment |
| `/contact` | What to send to support (local identity, correlation ID, redacted diagnostic) and what must never be shared |
| `/portal` | Authenticated customer area for account, order/payment status, license file/key retrieval and device reset requests |

Portal data is limited to account, order, payment, license and device-reset records. `docs/user/COMMERCIAL-ACCOUNT-GUIDE.md` describes the account side; `docs/deployment/COMMERCIAL-PLATFORM.md` describes hosting.

## Implementation reference

Canonical package codes and module names are defined in `src/Pos.Core/Distribution.cs` via `LicensePlans` and `LicenseModules`.
