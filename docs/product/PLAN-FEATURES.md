# POS package matrix — proposal for recurring subscriptions

**Owner:** Product + Security · **Reviewed:** 2026-12-12 · **Applies to:** future package design, **not** an entitlement
enforced by the current build (1.0.0, schema 1) · **Evidence:** [US-20](../testing/features/US-20-DISTRIBUTION-LICENSE.md) and
[PLAN-FEATURE-AUDIT](PLAN-FEATURE-AUDIT.md)

The subscription catalogue is **not** an enforced POS right today. On 2026-10-27 the owner removed licence and trial
enforcement: `SubscriptionAccess.*`, `RequiresModuleGate` and `LicenseStatus.CanStartSale` deliberately gate nothing, a missing
entitlement resolves to `LicenseState.Active` ("no licence required"), and an expired licence displays its state but blocks no
sale. Until enforcement is deliberately reintroduced, the matrix below is a packaging proposal and must never be advertised as
a working capability limit.

## Product decision

Recurring periods for **new** customers, paid per period by the customer through PayOS (no auto-debit promise), monthly or
yearly, with the yearly price equal to ten months. Previously sold perpetual licences keep their rights. The prototype
period licence uses a 7-day grace after expiry. Upgrade/downgrade timing and multi-branch policy are undecided.

**Legend:** ✓ included; — not included; A = depends on a provider, contract, device or separate configuration (not automatic
by buying a plan). Mini targets counters without tables; **Lite is the target volume package** for table-service shops; Standard
is for multi-channel operation; Pro for inventory, advanced administration and small chains. Upper plans inherit lower ones. An
administrator may hide an entitled module with a local feature toggle, but a toggle never replaces a licence check.

**First-year service quotes (not on a checkout form):** self-install Lite 990.000 ₫, remote-install Lite 1.490.000 ₫, Standard
operation 1.990.000 ₫, Pro deployment 2.990.000 ₫; each covers one licence year as described plus the matching deployment work,
and is not a perpetual purchase. Configuration lives in `Portal.ImplementationPackages`. Hardware, compatibility, VAT, support
scope, install-date commitments and the year-two renewal rate must be settled before signing. Hardware purchase from the seller
is never mandatory.

**Reference prices on the portal** from `Portal.SubscriptionPrices` (server-configurable; the yearly price is not necessarily
ten months): Mini 39.000 ₫/month or 390.000 ₫/year; Lite 69.000 ₫/month or 690.000 ₫/year; Standard 99.000 ₫/month or
990.000 ₫/year; Pro F&B 149.000 ₫/month or 1.490.000 ₫/year. Hardware and provider costs are excluded; VAT and PayOS transaction
fees are unresolved and need legal review before publication. Public reference prices checked 2026-09-24: KiotViet from
250.000 ₫/month, iPOS FABi 250.000 ₫/month, Sapo FnB from 249.000 ₫/month, MISA CukCuk from 199.000 ₫/month billed yearly.
Scopes differ, so they are not a like-for-like comparison.

| Capability present in the app | Mini | Lite | Standard | Pro F&B | Contract/technical note |
| --- | :---: | :---: | :---: | :---: | --- |
| Catalogue, variants, combos, options, basic price books | ✓ | ✓ | ✓ | ✓ | `sales`; menu, selling and orders share one core right |
| Counter POS, open bills, cash/PayOS QR when configured, orders/history | ✓ | ✓ | ✓ | ✓ | PayOS needs its own merchant account; provider fees excluded |
| Shifts, cash ledger, payment/QR reconciliation, permissioned void/refund with audit | ✓ | ✓ | ✓ | ✓ | Financial safety should never be plan-gated |
| Basic sales reports and operational export | ✓ | ✓ | ✓ | ✓ | `reports`; **not** branch reports |
| Users/roles, settings, backup/restore, CSV menu import, diagnostics/support, updates | ✓ | ✓ | ✓ | ✓ | Operational base and data ownership belong to every plan |
| Receipt printer, cup labels, scanner and compatible hardware | A | A | A | A | Adapters/options exist; devices, drivers and hardware tests are separate; hardware excluded |
| Tables/areas, bill transfer/split/merge | — | ✓ | ✓ | ✓ | `tables`; Lite covers table-service needs |
| Reservations, waitlist, deposits | — | — | ✓ | ✓ | `ReservationsEnabled`; **no licence code yet** |
| Promotions and coupons | — | ✓ | ✓ | ✓ | `promotions` from Lite; route/store checks needed before selling |
| Advanced pricing and service charges | — | — | ✓ | ✓ | `advanced-pricing` in the subscription catalogue; not enforced yet |
| Customers and basic profiles | — | ✓ | ✓ | ✓ | `CustomersEnabled`; profiles differ from loyalty at Pro |
| Guest self-order QR and LAN waiter devices | — | — | ✓ | ✓ | Requires a LAN and phone testing; not a vendor cloud |
| Workforce/attendance and exception approval | — | — | ✓ | ✓ | Only granted actions; `WorkforceEnabled` has no licence code |
| Online orders from an integrated adapter | — | — | A | A | Neutral local adapter exists; Grab/ShopeeFood is **not certified** |
| Inventory, suppliers, receipts/counts, alerts, recipes/cost | — | — | — | ✓ | `inventory`; one group of sub-toggles; no supplier integration |
| Points earn/redeem and customer ledger adjustments | — | — | — | ✓ | `loyalty` |
| Offline multi-branch report aggregation | — | — | — | ✓ | `multi-branch-reports`; no realtime sync; the current licence states 1 branch/2 devices — decide and test before promising more |
| E-invoicing through a certified provider | A | A | A | A | Tax compliance should not be plan-gated; live provider and fees separate, **not confirmed ready** |
| Branch/device limits | TBD | TBD | TBD | TBD | Old perpetual numbers are not subscription policy; never print them on a pricing card |

`kitchen`/bar-kitchen still exists in code and in old purchased licences, but the product owner confirmed it is **no longer
offered**: it was removed from all four subscription catalogues and pricing cards. Do not delete old data or licences without a
compatibility plan.

## Required before announcing subscriptions

1. **Identity and data:** signup/sign-in on the **same** `Pos.Portal.Web`, email/phone verification, recovery, session
   cookie/CSRF/rate limiting, safe linking of old orders, membership rights, data deletion; the site stores only accounts,
   orders, payments and licences, **never** POS data. Today the site supports guest purchase only, and guest one-time checkout is
   already closed.
2. **Recurring billing:** connect the chosen price/period to an invoice, consent to charging, cancellation before renewal,
   up/downgrade, retry/dunning and duplicate handling; create a fresh PayOS link per period unless the provider confirms
   auto-debit/tokenisation. The webhook must verify signature, amount and period and stay idempotent; **never** renew on a browser
   redirect or a button press.
3. **Offline licence:** the server signs a dated entitlement with proper version/time; the POS verifies signature and deadline,
   allows a published limited offline grace, never switches off mid-shift, and fails closed at expiry while still allowing the
   customer's data to be exported and backed up. Any perpetual-to-subscription conversion needs agreement, migration and tests.
4. **Enforcement:** extend module codes to the features that still lack them and check them at **route and store/action**, not by
   hiding menus; combine staff permission **with** the licence limit; define downgrade behaviour and data recovery for a used
   module; keep the POS and portal catalogues in sync. Today the signed `Modules` list does **not** gate consistently.
5. **New E2E:** signup/login/verify/forgot, first order → paid webhook with the right reference/amount → licence → import into a
   signed POS, second period payment/renewal plus native restart/offline, expired token/grace/failed renewal, duplicate
   callback, refused actions per Mini/Lite/Standard/Pro at the store layer, up/downgrade/cancel, restore/rollback, provider
   outage, mobile/desktop, and an independent clean-machine run. Existing coverage proves only a synthetic one-time transfer, not
   a subscription.

**No impact at this stage:** no schema, environment variable, Windows right, data path, backup format or shipped build changes.
Legal review of payment/renewal terms, refund rights, pre-renewal notice, tax, PII handling and operator training is required
before selling. Before a published price changes, the pricing page, licence, configuration/deployment/update/rollback docs, manual
guide, support runbook, feature matrix and `MEMORY.md` must change together, and every affected `PASS` becomes
`RETEST REQUIRED`.
