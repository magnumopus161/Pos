---
stepsCompleted: ['step-01-load-context']
lastStep: 'manual-full-regression-feature-list'
lastSaved: '2026-09-10'
coverageBasis: 'acceptance_criteria'
oracleConfidence: 'high'
oracleResolutionMode: 'formal_requirements'
oracleSources:
  - '_bmad-output/feature-matrix.md'
  - 'docs/testing/features/*.md'
  - 'src/Pos.App/Components/Layout/NavMenu.razor'
  - 'src/Pos.App/Components/Pages/*.razor'
  - 'src/Pos.Cloud/Components/Pages/*.razor'
  - 'src/Pos.Commercial.Web/Components/Pages/*.razor'
externalPointerStatus: 'not_used'
---

# Full Manual Regression Feature Inventory — POS

Owner: QA / Test Architect  
Scope: Desktop POS app, optional Cloud dashboard, Commercial Web account registration  
Purpose: detailed feature checklist for a full manual retest, including small/secondary features.

## Manual test rules for every feature

For every row below, manually verify these common states unless explicitly not applicable:

- Permission: visible only to allowed roles; blocked roles reach `/access-denied` or safe denial.
- Layout: desktop width, 1024px/tablet, narrow/mobile-like width, 200% zoom where practical.
- Accessibility: keyboard navigation, focus order, screen-reader labels, no keyboard trap, readable errors.
- Persistence: refresh/restart app where the feature stores data.
- Validation: empty, invalid, boundary, duplicate and malformed input.
- Failure/retry: offline/provider unavailable/database conflict/hardware unavailable where applicable.
- Audit/report impact: verify downstream ledger/report/history entry for financial or operational changes.
- Cleanup: restore test data or clearly mark it as test data.

## P0 — Must retest before any commercial release

| ID | Feature / journey | Route / surface | Manual checks |
|---|---|---|---|
| P0-001 | First-run administrator setup | `/setup` | Fresh database shows setup gate; create first admin; reject empty/duplicate identity values and empty password; setup cannot be repeated; first admin can log in; restart preserves admin; no protected page bypass before setup. |
| P0-002 | Local login | `/login` | **Manual result 2026-09-10: OK.** Valid username/password succeeds; unknown username/wrong password show generic error; a deactivated account with valid credentials gets an actionable deactivation message; fields clear safely; enter key submits; disabled user cannot enter; refresh preserves session only when expected. |
| P0-003 | Logout | `/logout`, sidebar footer | **Manual result 2026-09-10: OK.** Logout removes session; browser back does not restore protected access; next app start requires login; mobile nav logout works. |
| P0-004 | Failed-login throttling | `/login` | Repeated wrong attempts trigger throttle/lockout; lockout message is generic; valid login after window/administrator reset works; lockout survives restart if expected. |
| P0-005 | Deactivated account rejection | `/login`, active session | Deactivated user cannot log in; valid credentials receive “Tài khoản đã bị vô hiệu hóa” with administrator guidance; wrong password remains generic; already-open session loses protected access after deactivation. |
| P0-006 | Role permissions and access denied | All protected routes, `/access-denied` | Each role sees only allowed nav items; direct URL for denied page blocks; permission changes take effect; no destructive/admin action available to cashier role. |
| P0-007 | User account management | `/users` | Create/edit/deactivate/reactivate users; reset/update role; duplicate username rejected; deactivated account blocked; role editor dialog works; audit/permission visibility correct. |
| P0-008 | Role and permission editors | `/users` dialogs | Create/edit role; assign/remove permissions; cannot remove last critical owner/admin authority; invalid role name rejected; dialog spacing/accessibility consistent. |
| P0-009 | Required shift opening gate | `/open-shift`, protected routes | **Manual result 2026-09-10: OK.** Login không có work session vào open shift; chọn/mở ca thành công; login lại khôi phục ca đang mở và không hỏi chọn lại. |
| P0-010 | Opening cash validation | `/open-shift` | Accept exact nonnegative integer VND; reject empty, decimal, scientific notation, negative, mixed text, overflow; failed validation saves no work session. |
| P0-011 | Automatic shift selection | `/settings`, `/open-shift`, reports | Configure shift templates; reorder/activate/delete; current time selects correct template; no-match/manual state; overnight business date; close reports use immutable shift snapshot after template edit. |
| P0-012 | Sales cart basic flow | `/` | Add product; change quantity; remove line; clear cart; totals update; VAT/discount/service charge display consistent; cart survives expected restart/recovery window. |
| P0-013 | Product search/category browsing | `/` | Search by name; category filters; empty result; unavailable/archived products hidden or disabled; keyboard selection and responsive grid. |
| P0-014 | Product options/toppings | `/` product configurator | Required/optional option groups; min/max constraints; price deltas; notes; invalid configuration blocked; paid order snapshot keeps old option names/prices after catalog edit. |
| P0-015 | Combos | `/`, `/menu-management` | Sell combo; choose components/options; component labels/receipt/kitchen/cup label snapshots; price and VAT correct; invalid component selection blocked. |
| P0-016 | Checkout cash payment | `/checkout` | Cash tendered exact/over/under; change calculation; zero/negative invalid; paid order persisted exactly once; receipt snapshot created; cash ledger sale/change movements correct. |
| P0-017 | Checkout PayOS QR payment | `/checkout` | Select QR; create the exact-amount payment link; verify pending/unknown/mismatch cannot complete; accept only provider-verified exact reference and amount; retry/restart remains idempotent; reports show QR mix. Confirm no manual QR control exists. |
| P0-018 | Checkout cash/card/QR methods | `/checkout` | Cash works locally; independent EDC card requires a non-empty approval reference and explicit terminal-success confirmation; PayOS QR requires provider verification; integrated EDC without an adapter and removed wallet/manual QR remain absent; no false paid state. |
| P0-019 | Split/multi-method payment | `/checkout` | Cash+QR allocation exactly equals total; partial/over allocation rejected; refresh/retry keeps payment session consistent; order paid once. |
| P0-020 | Payment provider unknown/recovery | `/checkout`, restart | Simulate provider timeout/crash; payment attempt becomes Unknown; cashier can reconcile or retry safely; no duplicate paid orders. |
| P0-021 | Order commit idempotency | `/checkout`, restart/fault simulation | Retry after before/inside/after commit fault does not duplicate orders, stock deductions, coupon use, loyalty earn, cash movements or tickets. |
| P0-022 | Orders list | `/orders` | List paid orders; filter/search/page; open detail dialog; totals match checkout; table/customer/payment snapshots shown safely; narrow viewport works. |
| P0-023 | Transaction history | `/history` | Date picker filter; range boundaries; search; pagination; order detail; refund/void indicators; no native date-control regression; restart persistence. |
| P0-024 | Order detail dialog | `/orders`, `/history` | Product lines/options/combos/VAT/discount/payment/table/customer snapshots; print/reprint actions if available; dialog accessible and compact. |
| P0-025 | Cancel open cart / unpaid bill | `/`, `/bills` | Cancel draft or empty payment session; confirm dialog; no paid-order side effects; table state reconciles. |
| P0-026 | Open bills persistence | `/bills`, `/` | Create unpaid bill; assign table/customer; restart app; bill remains editable; revision conflicts handled. |
| P0-027 | Bill transfer | `/bills` | Move bill/table; source/target statuses update; audit exists; invalid occupied/paid/payment-in-progress target blocked. |
| P0-028 | Bill merge | `/bills` | Merge two unpaid bills; totals/VAT/discounts recalc; kitchen quantities/cancellations preserved; paid/payment-in-progress merge blocked. |
| P0-029 | Split bill / split line quantity | `/bills` | Split quantity between bills; invalid zero/over quantity blocked; totals recalc; kitchen/history snapshots preserved. |
| P0-030 | Dining area/table CRUD | `/settings`, `/` | Create/edit/archive areas and tables; duplicate names rejected; active table appears on sales; archived table unavailable for new sale but history remains. |
| P0-031 | Table statuses | `/`, `/settings`, `/bills` | Available/occupied/needs-cleaning status changes; payment sets NeedsCleaning; manual cleaning resets; restart preserves status. |
| P0-032 | Kitchen station setup | `/settings` | Create/edit/archive stations; route categories/products; invalid station config blocked; archived station keeps history but no new routing. |
| P0-033 | Kitchen ticket dispatch | `/`, `/kitchen` | Checkout/send creates immutable ticket with table/item/options/notes; failed dispatch leaves line retryable; duplicate send prevented. |
| P0-034 | Kitchen board progress | `/kitchen` | Move Sent → InProgress → Ready → Served; cancellation/reprint visible; restart preserves progress; narrow board usable. |
| P0-035 | Cup label profile | `/settings` | Disabled/file-preview/TCP profile; validate host/port/copies/dimensions; invalid TSPL injection rejected; restart persists profile. |
| P0-036 | Cup label print/reprint | `/`, line actions | Print full cart and selected line; one label per item/component; overflow handled; reprint marked `IN LẠI`; cart remains unchanged. |
| P0-037 | Menu product CRUD | `/menu-management` | Create/edit/archive product; name/category/price/VAT/availability; duplicate/invalid price rejected; archive hides from sale but history intact. |
| P0-038 | Category management | `/menu-management` | Create/edit/reorder/archive categories; product reassignment; empty category state; sales category filter updates. |
| P0-039 | VAT configuration | `/settings`, `/menu-management`, checkout | Configure 0–100% VAT; invalid rates rejected; product VAT snapshot immutable after payment; reports/receipts reflect VAT. |
| P0-040 | Discount manual line/order | `/`, `/checkout`, `/promotions` | Percent/fixed discount; authorization if required; stacking rules; invalid over-discount blocked; receipt/report source separation. |
| P0-041 | Coupons | `/promotions`, `/checkout` | Create coupon; validate at checkout; reserve/release/consume; duplicate use blocked; failure releases reservation; local-device usage limitation documented. |
| P0-042 | Automatic promotions | `/promotions`, `/` | Create live promo; eligibility; stack/exclusion priority; start/end dates; explanation shown; edit/archive changes future carts only. |
| P0-043 | Loyalty earn | `/`, `/checkout`, customer history | Attach customer; pay order; earn points once; retry does not duplicate; refund/void reverses proportionally. |
| P0-044 | Loyalty redeem | `/checkout` | Permission approval; balance check; apply/release/retry; insufficient points rejected; ledger/audit visible in customer history. |
| P0-045 | Customer CRUD/search | `/settings`, `/`, `/checkout` | Create/edit/archive customer; unique normalized phone; optional email/birthday/notes; search by name/phone; quick create/attach in checkout. |
| P0-046 | Customer PII masking | `/orders`, `/history`, customer dialogs | Cashier-facing phone/email masked; permissioned history shows allowed details; export/report does not leak raw PII unexpectedly. |
| P0-047 | Customer purchase history | Customer dialog | Paid orders list; total spend/order count/latest purchase; restart persistence; void/refund reflected. |
| P0-048 | Ingredient inventory CRUD | `/inventory` | Create/edit/archive ingredient; unit/group/min stock; duplicate validation; archived ingredient not selectable for new recipe/receipt. |
| P0-049 | Stock movements | `/inventory` | Receive/issue/adjust/count; reason required; negative/decimal/unit boundary validation; immutable movement ledger; current stock recalculates. |
| P0-050 | Recipe authoring | `/inventory`, `/menu-management` | Product and option recipes; invalid ingredient/quantity blocked; edit recipe affects future orders only. |
| P0-051 | Recipe stock deduction on paid order | `/checkout`, `/inventory` | Payment atomically deducts product/option recipe stock; retry idempotent; insufficient stock rolls back payment; receipt/order still consistent. |
| P0-052 | Stock reversal on void/refund | `/financial-corrections`, `/inventory` | Full/partial refund creates proportional immutable reversal; original movement preserved; repeated correction idempotent. |
| P0-053 | Stock alerts | `/`, `/inventory` | Low/out-of-stock badge from recipe and thresholds; cache refresh; alert clears after receiving stock. |
| P0-054 | Out-of-stock hard block / override | `/` | Hard block prevents sale; soft warning allows sale; negative-stock override requires permission and audits actor/session/order. |
| P0-055 | Supplier CRUD | `/inventory` | Create/edit/archive supplier; optional phone/email/address/note validation; archived supplier kept on historical receipts. |
| P0-056 | Purchasing receipt and costing | `/inventory` | Add supplier receipt lines; stock increases; unit price/total validation; moving-average valuation updates; date-range margin availability. |
| P0-057 | Cash ledger paid-in/out | `/cash-ledger` | Paid-in/out with reason; approval threshold; invalid amount blocked; history and CSV; permission checks. |
| P0-058 | Close shift | `/close-shift` | System expected cash; enter actual cash; difference/reason; close once; closed shift blocks further sale or starts new shift as expected. |
| P0-059 | Shift revenue report | `/close-shift`, report history | Payment/product/employee/shift breakdown; cash ledger reconciliation; CSV/export; immutable after close. |
| P0-060 | End-of-day revenue report | `/reports/daily` | Date/range/shift/cashier filters; totals/products/options/peak hour/payment mix/discounts; refresh; CSV content; empty/invalid date states. |
| P0-061 | Financial corrections — void | `/financial-corrections` | Void eligible paid order; approval/reason; cash/stock/loyalty/coupon/invoice queue effects; duplicate void blocked. |
| P0-062 | Financial corrections — full refund | `/financial-corrections` | Full refund amount bounded; payment/cash reversal; order status; reports net/gross/adjustment correct. |
| P0-063 | Financial corrections — partial refund | `/financial-corrections` | Line/quantity/amount bounds; cumulative refunds cannot exceed original; proportional stock/loyalty/coupon effects. |
| P0-064 | Backup manual/scheduled | `/data-protection` | Manual backup; scheduled backup config; checksum/version metadata; includes SQLite/config/assets as documented; no Commercial Postgres included. |
| P0-065 | Restore validation | `/data-protection` | Restore good backup; corrupt/wrong-version rejected; pre-restore safety backup; restart-time rollback works. |
| P0-066 | Data export portability | `/data-protection` | CSV export; expected files/columns; masked sensitive fields; readable Vietnamese names; cleanup artifacts. |
| P0-067 | Crash recovery — cart/open bill | Restart app | Open cart/bill recovers within 24-hour scope; stale data ignored; shift state preserved. |
| P0-068 | Crash recovery — payment commit | Restart/fault | Pending provider attempts marked Unknown; paid commit idempotent; no duplicate receipt/ledger/order. |
| P0-069 | E-invoice sandbox/foundation | `/einvoices`, checkout | Invoice workflow creates durable tracking; sandbox clearly not legal invoice; status/detail/email log; retry/idempotency. |
| P0-070 | Production e-invoice / SePay gate | `/einvoices`, configuration | Secret references only; health fingerprint; exact totals; issue/status/correction/replacement; live tenant/legal certification remains manual gate. |
| P0-071 | Integrated payment reconciliation | `/payment-reconciliation` | Poll/callback boundary; exact VND/reference verification; provider-funded commit; mismatches enter exception queue; reconciliation audit/export. |
| P0-072 | Installer/update/licensing | Installer, app start, settings/support | Branded identity; stable data path; license online/offline grace; signed update manifest; payment-safe update block; clean install/upgrade/uninstall-retention evidence. |
| P0-073 | Hardware diagnostics | `/hardware-support` | Receipt printer/label printer/cash drawer/network tests; preview/loopback; timeout/failure messages; redacted diagnostic export; permissions. |
| P0-074 | Physical hardware certification | Real devices | Supported printers/drawers/scanners display correct fonts/cuts/labels; drawer pulse; LAN reliability; record device model/firmware. |
| P0-075 | Support diagnostics | `/support` | Generate diagnostic bundle; logs rotated; PII/secrets redacted; correlation IDs; export size bounded; permission check. |
| P0-076 | Release quality gate | release scripts/tool | Run gate on clean candidate; failures block; evidence files linked; known issues/waivers require owner/expiry; no false PASS. |
| P0-077 | Documentation/UAT gate | docs and `Pos.DocumentationGate` | All feature guides exist; config keys documented; Vietnamese user/trainer docs; clean-machine dry run sign-off; documented `No impact` where applicable. |
| P0-078 | Commercial customer account registration | Commercial Web `/account/register` | Safe return intent; OIDC PKCE challenge; verified email creates one account/link/session; replay idempotent; unverified/provider failure safe Vietnamese message with cid; no token/code/PII leaks. |
| P0-079 | Commercial Web protected portal/journeys | `/portal`, `/fit`, `/fit/resume`, `/offers`, `/trial`, `/activation`, `/support` | Anonymous user redirected/registration-required; authenticated user sees journey placeholder; unsafe returnUrl rejected; responsive/accessibility states. |

## P1 — Core high-value journeys

| ID | Feature / journey | Route / surface | Manual checks |
|---|---|---|---|
| P1-001 | Reservations CRUD | `/reservations` | Create/edit/cancel/no-show/seat reservation; date/time validation; customer/table link; masked timeline; restart persistence. |
| P1-002 | Reservation conflict override | `/reservations` | Double-book conflict detected; reasoned override requires permission; audit entry; normal user blocked. |
| P1-003 | Waitlist | `/reservations` | Add/edit/promote/remove waitlist entry; contact masking; estimated time; restart persistence. |
| P1-004 | Reservation deposits | `/reservations`, `/checkout`, `/cash-ledger` | Receive/refund/forfeit/apply deposit; liability balance; cash drawer movements; duplicate application blocked. |
| P1-005 | Contextual price books | `/pricing` | Create/edit preview/publish price book; channel/branch/timezone schedule; conflict preview; future effective pricing. |
| P1-006 | Service charges | `/pricing`, `/checkout`, reports | Taxable/non-taxable charge; order snapshot; receipt/report separated totals; invalid percent/amount rejected. |
| P1-007 | Price override | `/pricing`, `/checkout` | Permissioned override reason; audit; immutable paid-order snapshot; denied for cashier. |
| P1-008 | Table QR token management | `/self-orders` | Generate/rotate/expire table token; QR display; expired/unknown token rejected; no cloud dependency. |
| P1-009 | Guest self-order menu | LAN guest `/self-orders` | Public menu reflects POS availability/prices/options; no admin data; mobile layout; invalid option blocked. |
| P1-010 | Staff approval of self-orders | `/self-orders`, `/bills`, `/kitchen` | Approve/reject queue; idempotent request; automatic bill/kitchen routing; source/table audit. |
| P1-011 | Delivery/online channel mapping | `/online-orders` | Map provider items/options to POS catalog; invalid/missing mapping enters exception queue. |
| P1-012 | Online order ingestion | `/online-orders` | Idempotent provider order; pricing/VAT/stock validation; external payment isolation; duplicate provider ID rejected. |
| P1-013 | Online order workflow | `/online-orders`, `/kitchen` | Received → preparing → completed/cancelled; kitchen routing; reports separated by channel. |
| P1-014 | Data import templates | `/data-onboarding` | Download/use versioned CSV template; required columns; Vietnamese instructions; invalid file rejected. |
| P1-015 | Data import preview/validation | `/data-onboarding` | Dry-run validation; duplicate policy; dependency errors; row-level messages; no data saved before commit. |
| P1-016 | Data import atomic commit/rollback | `/data-onboarding` | Commit valid batch; induced failure rolls back all rows; stable keys; restart persistence. |
| P1-017 | Live promotion lifecycle | `/promotions`, checkout | Promotion starts/ends live; coupon reserve/release/consume; loyalty interactions; refund/void reversal. |
| P1-018 | Mobile waiter pairing | LAN waiter flow, `/self-orders` | One-time pairing; hashed revocable session; role changes revoke access; 8-hour expiry; HTTPS/LAN behavior. |
| P1-019 | Mobile waiter order entry | LAN waiter flow, `/bills`, `/kitchen` | POS-authoritative menu/pricing/options; optimistic bill revision; retry dedup; kitchen baseline; audit device/actor. |
| P1-020 | Attendance clock-in/out | `/workforce` | Clock in/out; break start/end; overnight shift; duplicate or invalid sequence blocked; restart persistence. |
| P1-021 | Scheduling | `/workforce` | Create/edit schedule; overlaps/swap; reasoned correction/versioning; employee filter; permission checks. |
| P1-022 | Workforce reporting/export | `/workforce` | Date/employee filters; attendance vs cashier work session distinct; CSV/export; no payroll inference. |
| P1-023 | Cloud sync outbox | `/settings`, local app | Disabled by default; enable; aggregate privacy allowlist; offline failure does not block local sale; retry/backoff. |
| P1-024 | Cloud dashboard login | Cloud `/login` | Auth required; invalid login generic; logout/session expiry; no POS write controls. |
| P1-025 | Cloud remote dashboard | Cloud `/` | Read-only metrics; projected aggregate snapshots idempotent; responsive dashboard; stale/offline status. |

## P2/P3 — Secondary, small, polish and support features that still need manual smoke

| ID | Feature / journey | Route / surface | Manual checks |
|---|---|---|---|
| S-001 | Main navigation | Sidebar/mobile sheet | Every nav item routes correctly; active state; collapsed/icon tooltip; mobile sheet closes after navigation. |
| S-002 | Not found page | `/not-found`, bad URL | Friendly message; navigation back/home; no stack trace. |
| S-003 | Error page | App and Commercial `/error` | Safe generic error; correlation ID if present; no secret/PII/stack in production mode. |
| S-004 | Access denied copy | `/access-denied` | Vietnamese copy clear; back/home action; no privileged controls. |
| S-005 | Shared date picker | Reports/history/reservations/workforce | Calendar selection updates data; keyboard usable; no native date control where shared picker expected. |
| S-006 | Shared combobox/search selectors | Product/customer/supplier/table/employee selectors | Search, empty state, keyboard select, clear value, no native select for dynamic lists. |
| S-007 | Dialog visual consistency | Product/role/customer/order/promotion dialogs | Flat white surface, compact density, no shadows, consistent footer/action sizing. |
| S-008 | Pagination and filters | Orders/history/menu/report pages | Page size/count correct; filter reset; empty results; no stale selected row. |
| S-009 | CSV export formatting | Reports/ledger/history/workforce/export | UTF-8 readable Vietnamese; stable columns; numeric formatting; date boundaries; no PII leak unless authorized. |
| S-010 | Reduced motion | All major pages | Animations disabled/reduced; no motion-dependent interaction. |
| S-011 | 200% zoom | All major POS screens | No hidden primary action; horizontal overflow acceptable only for tables with clear scroll. |
| S-012 | Narrow viewport | All major POS screens | Checkout, kitchen, reports, inventory, dialogs remain usable at narrow width. |
| S-013 | Startup health/readiness | App/Commercial services | Missing required config fails closed with safe message/log; health endpoint/status reflects DB/provider dependencies. |
| S-014 | Configuration documentation match | `docs/deployment/CONFIGURATION.md` | Every env/config key in app is documented with default, sensitivity, restart requirement. |
| S-015 | Backup/rollback documentation | Deployment docs | Manual tester can follow install/update/backup/rollback steps on clean machine without author help. |
| S-016 | Training guides | `docs/user/*` | Cashier/manager/operator guides match current UI labels and screenshots/copy. |
| S-017 | Commercial home page | Commercial `/` | CTA links to registration and fit journey; responsive; Vietnamese/brand consistency. |
| S-018 | Commercial registration failed page | Commercial `/account/registration-failed` | Safe cid display; retry link; no account/provider detail; layout accessible. |
| S-019 | Commercial registration required page | Commercial protected routes | Anonymous guidance; safe register CTA; no broken route. |
| S-020 | Worker host smoke — **removed 2026-09-11** | `Pos.Commercial.Worker` (deleted) | Project was a no-op placeholder (`"no jobs are enabled"`) and was deleted as unused. Do not run; retained as a historical row only. |

## Suggested full manual execution order

1. Environment/build/config smoke: P0-072, P0-076, P0-077, S-013–S-016.
2. Auth/session/permissions: P0-001–P0-011, S-001–S-004.
3. Catalog/menu/pricing/tax setup: P0-037–P0-039, P1-005–P1-007.
4. Core sale/payment/order/history: P0-012–P0-025.
5. Table/open bill/kitchen/label: P0-026–P0-036.
6. Customers/promotions/loyalty: P0-040–P0-047, P1-017.
7. Inventory/recipe/supplier/stock: P0-048–P0-056.
8. Cash/close/report/corrections/recovery: P0-057–P0-068.
9. External/optional operations: P0-069–P0-075, P1-001–P1-025.
10. Commercial Web registration and cloud: P0-078–P0-079, P1-023–P1-025, S-017–S-020.
11. Universal UI/accessibility pass: S-005–S-012 across all routes.

## Quality gate recommendation for manual retest planning

Gate: CONCERNS until the manual suite above is executed and evidence is attached.

Rationale: automated evidence exists for many Done slices, but the requested activity is a full manual retest. P0 production gates still require human/physical/provider evidence: e-invoice tenant certification, signed installer clean-machine upgrade, physical hardware certification, release/security approval, and independent documentation dry run.
