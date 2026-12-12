# Packaging plan for small F&B shops (proposal — not on sale)

**Owner:** Product (commercial decision), Engineering (build/device feasibility), Operations (deployment), Support (warranty),
Legal (contract) · **Applies to:** the current Windows POS candidate and portal · **Updated:** 2026-12-12 · **Evidence:**
[PLAN-FEATURES](PLAN-FEATURES.md), [US-20](../testing/features/US-20-DISTRIBUTION-LICENSE.md),
[US-21](../testing/features/US-21-HARDWARE-SUPPORT.md) · No field pilot exists for the three segments below.

## Positioning and promise boundaries

Target customers: (1) outdoor/beach sellers with flaky connectivity and no fixed POS; (2) small eateries still on paper, taking
money by VietQR or a speaker notification; (3) cafés and milk-tea shops that need sizes, toppings, cup labels and shift control.
The intended advantage is a fast selling loop, local data, optional hardware and a low software price. We do **not** claim parity
with large cloud/chain systems for integrations or support.

**The current product is a Windows application. No standalone Android/iOS/tablet selling app is released.** The LAN waiter
surface and guest self-order QR do not replace a phone cash register: one Windows machine in the shop must run the local and LAN
service. A standalone offline Android register is planned in
[ANDROID-OFFLINE-POS-PLAN.md](ANDROID-OFFLINE-POS-PLAN.md); do not offer phone-only outdoor selling until a signed build, its
distribution, support and field testing exist. Cash selling works offline on Windows; PayOS QR needs the network to create and
verify a payment; a bank/partner VietQR speaker also needs the network and is **not** automatic proof that a bill is paid inside
the app. Never instruct staff to press "money received" from a transfer screenshot. Manual bank transfer with per-order speaker
reconciliation is a requirement to research, design and verify — not an existing feature. Do not promise e-invoicing, online
delivery or live cloud sync without provider verification.

Indicative prices stay those in [PLAN-FEATURES](PLAN-FEATURES.md): Mini 39k, Lite 69k, Standard 99k, Pro 149k per month
(yearly 390k/690k/990k/1490k), first-year service quotes 990k/1490k/1990k/2990k, **no checkout**, not a perpetual licence, and
separate software renewal in year two. Hardware, VAT, third-party fees and support scope must be fixed by quotation; the
subscription pilot is off and tier rights are not enforced. Never infer a bundle margin from a competitor's reference device
price: obtain at least two supplier quotes for the same SKU and conditions before listing a price.

| Segment | What the customer wants | What the current build can demo (verify on the customer's machine) | Gap / precondition before selling | Plan to research |
| --- | --- | --- | --- | --- |
| Outdoor | Phone/tablet, no internet, no POS | Only Windows offline + cash, in a dry place with stable power | A real offline mobile build with local storage/recovery, sunlight, battery/heat/sand/water, network loss, no LAN server; QR/speaker are not offline | Not on sale; Mini only after a mobile pilot |
| Paper-based eatery using VietQR | Take orders, tables, collect money, see the day | Windows menu/bill/table/reports; PayOS only with network and a merchant account | A verified manual-transfer flow with duplicate protection and reconciliation; the bank speaker is **not** integrated by default; train staff to keep paper as fallback | Lite when the device and payment scenario are met |
| Café / milk tea | Sizes/toppings, cup labels, shifts, stock | Windows options/combos, shifts, label templates, recipes/stock by tier | Per-device real testing of printers, paper and drivers; recipes, stock, workforce and reports after a restart | Lite/Standard/Pro by need, never a default upsell |

## Packaging workstreams — mark done only with evidence

| Item / owner | Required deliverable | Acceptance criteria / evidence | Priority |
| --- | --- | --- | --- |
| **Device kit** — Engineering + Procurement | BOM by SKU/model, OS, RAM/storage, battery/power, print port, LAN/Bluetooth; three configurations: existing Windows PC + optional printer; Windows counter + receipt printer; drinks counter + label printer. Keep an outdoor mobile kit separate and **unsold**. Publish supported and excluded device lists. | Two supplier quotes; fit/print/restart/power-loss/network-loss testing on the exact model with driver versions and sample receipts; serial, accessory and condition documentation at handover. Never replace a non-compatible device with a promise. | P0 Windows; Android P0 under its own plan |
| **Bundle pricing** — Product + Finance | Line-by-line sheet: device cost, delivery, VAT, installation, training, first-year licence, device warranty, support labour, return reserve; a year-two sheet with licence and support only. | The difference between the bundle and the same hardware sold separately is explained by cost lines and discounts, with no perpetual-purchase ambiguity, and a post-warranty margin approved by the owner. Do not list a device price without a valid quote. | P0 |
| **Warranty & SLA** — Support + Legal | Handover form with serial, receiving location, term and warranty provider per device; classification of device/driver/network/software faults, support channels and hours, expected response time, shipping and loaner policy; data procedure before any device swap. | Rehearse printer-not-printing, dead device, device swap and recovery from a verified backup; teach the owner to sell on paper temporarily and reconcile afterwards; never promise on-site or 24/7 support without the capacity. | P0 |
| **Documentation** — Docs + Support | A one-page owner card (open shift, sell, count cash, end of day, backup), a staff action card, network/printer/QR troubleshooting, the canonical configuration reference, update/rollback, and a recovery/data-retention guide for service cancellation. | A non-author performs the steps with synthetic data on a clean machine and records app/schema/version, verification date, limits and owner; no real PII or secrets. Link [MANAGER-GUIDE](../user/MANAGER-GUIDE.md), [RUNBOOKS](../support/RUNBOOKS.md), [CONFIGURATION](../deployment/CONFIGURATION.md). | P0 |
| **Sales kit** — Product + Sales | Three segment one-pagers, packages and hardware listed separately, a discovery questionnaire, a five-minute demo per shop type, a quote template, an FAQ on network loss/VietQR/data/year two, and a comparison table limited to proven facts. | Sales never claim "runs on a phone" or "the speaker confirms orders" for the Windows build; rehearse the demo from open shift → order → conditional payment → end of day and mark which steps need the network. | P0 |
| **Training** — Operations | A 60–90 minute owner plan and a 30-minute staff plan, exercises on a wrong/edited/cancelled order, a missed backup, a shift handover and an unverified transfer; short videos, a signed attendance sheet and paper fallback material. | The owner sells three sample orders, opens a report and creates/restores a test backup unaided; staff handle cash and a network-loss scenario; record each person's result with no real money. | P0 |
| **Legal / contract** — Legal + Product | Contract/order template naming the parties, devices/SKU/serial and warranty party, the period licence and renewal policy, install/support scope, tax and provider fees, local data and backup responsibility, security, refunds/cancellation, QR/network risk, dispute handling and end-of-contract handover. | Legal approves the exact text in use; the customer signs the year-one/year-two prices and the hardware exceptions; terms promise no auto-debit and no support for an unreleased platform. | P0 |
| **Deployment process** — Operations + QA | Preflight of device, Windows rights, network and drivers; menu/table/recipe discovery; old-data backup; install the signed build and import a valid licence; sample data then customer data; print/shift/bill/QR tests; training; acceptance; support code handover; rollback plan. | A record with version, schema, licence status, serials, network-loss/restart results, backup plus restore test, permission checklist and signatures; never delete old data. Store MSIX/Android and pilot billing are not ready, so do not record a completed commercial deployment. | P0 |
| **After-sales care** — Support + Product | D+1/D+7/D+30 real-usage checks, incident classification, RMA, backup/renewal reminders and feedback collection; an incident log without tokens or PII. | Each case has an owner, ticket, response/resolution times, faulty version and shop confirmation; price or SLA changes only with the owner's agreement. | P1 |

## Gates

1. **G0 — scope lock (Product/Engineering):** survey at least three shops per segment; count orders/hour, users, tables, menu size,
   power, on-site network, devices and how transfers are confirmed. Choose one feasible Windows segment first; phone-only outdoor
   selling is the Android P0 goal and cannot run on the current build.
2. **G1 — demo ready (Engineering/QA):** finish the BOM, compatibility list, offline guide, and the shift/order/print/backup/
   network-loss/restart tests; draw the exact line between PayOS payment and the VietQR manual process; never use the speaker as
   in-app confirmation without a verified integration.
3. **G2 — commercial package (Product/Legal/Support):** approve line-by-line quotes, contract, a deliverable SLA, device-swap and
   recovery procedures, sales kit, training and renewal prices. Verify licence/tier billing and the deployment package before
   taking money; a quote form is not a checkout.
4. **G3 — supervised pilot (Operations/QA):** at least one small eatery and one drinks shop, clean machines, signed build, tester
   who is not the author; record acceptance feedback, print/QR defects, backups and recovery situations. Unit or WebView passes are
   not a manual PASS. Outdoor mobile pilots only after an offline mobile build exists and is tested in real conditions.
5. **G4 — expansion:** measure install/training time, support-call rate, RMA, downtime and net profit per bundle; fix BOM/price/SLA
   before advertising broadly.

**No impact at this planning stage:** no configuration, secret, schema, supported-device policy, signed warranty policy, POS right
or data path changes. The portal needs a deploy and a 320/390/1440 px check; a draft is not a contract, device certification or
mobile guarantee. On real delivery, update configuration/deployment, manual guides, operator guide, support runbooks and the
feature matrix together, and move every affected `PASS` to `RETEST REQUIRED` per `AGENTS.md`.
