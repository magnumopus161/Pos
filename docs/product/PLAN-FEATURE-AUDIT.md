# Feature inventory before finalising subscription packages

**Owner:** Product + QA · **Reviewed:** 2026-12-12 · **Applies to:** the current development POS/portal, not a released
subscription entitlement · **Evidence:** the Uno E2E classes below and [`../testing/UNO-E2E-STATUS.md`](../testing/UNO-E2E-STATUS.md)

An existing test is not proof of a current passing release test, a production provider or enforced entitlement. Since the
2026-10-27 decision to remove licence/trial enforcement, no subscription right is checked anywhere in the app.

## Capabilities present in the app with coverage

| Capability group | Uno E2E class(es) that establish current scope | Proposed packaging |
| --- | --- | --- |
| Menu, catalogue, variants, options, combos, cart, open bills, orders, payment | `UnoProductOptionsAndCombosTests`, `UnoSalesCartAndCheckoutTests`, `UnoVatPolicyAndCheckoutEdgeTests`, `UnoOrdersHistoryAndReportsTests` | Mini+; the whole selling loop is one module, not separate rights |
| Shifts, cash ledger, void/refund, PayOS reconciliation, basic reports | `UnoReportsShiftCloseAndCashLedgerTests`, `UnoFinancialCorrectionsAndReconciliationTests`, `UnoFinanceAndComplianceTests` | Mini+; transaction and data safety must never be a plan limit |
| Backup/restore, menu import, users/roles, diagnostics | `UnoBackupAndReceiptPrintTests`, `UnoSettingsHardwareAndBackupTests`, `UnoUsersWorkforceAndPermissionsTests`, `UnoRoleMatrixTests`, `UnoRolesAndPermissionsTests` | Mini+; operational rights stay role-based |
| Tables/areas, transfer/split/merge, service modes | `UnoServiceModesAndTableBillsTests`, `UnoDiningKitchenAndServiceTests` | Lite+ |
| Customer profiles, lookup, attach to order/receipt | `UnoCustomersPromotionsPricingTests` | Lite+; profiles differ from points |
| Promotions, coupons, loyalty | `UnoDiscountsPromotionsLoyaltyTests`, `UnoCustomersPromotionsPricingTests` | Promotions Lite+, loyalty Pro+ |
| Reservations, waitlist, deposits | covered with the table/service classes plus a reservations class in the same folder | Standard+ |
| Guest self-order QR and LAN waiter | `UnoLanAndSelfOrderTests` | Standard+; needs real phones and a LAN |
| LAN multi-register shared sales/checkout | `UnoLanTwoProcessTests`, `UnoLanTwoDeviceWorkflowTests` | Development-only, acceptance incomplete: a Client draft is Server-priced with current price books and service charges, promotions/coupon rules and inventory preflight apply, loyalty is intent-only with a Server-created hold, settlement records stock atomically, and combos, override approvals and kitchen-sent line changes stay fail-closed |
| Workforce and attendance | `UnoUsersWorkforceAndPermissionsTests` | Standard+ |
| Price books and service charges | `UnoCustomersPromotionsPricingTests`, `UnoVatPolicyAndCheckoutEdgeTests` | Standard+; `advanced-pricing` is a proposal, not enforced |
| Inventory, ingredients, suppliers, receipts/counts, recipes/cost | `UnoInventoryAndStockDeductionTests`, `UnoBackofficeManagementTests` | Pro+; several flows, no unit-conversion promise |
| Points earn/redeem | `UnoDiscountsPromotionsLoyaltyTests` | Pro+ |
| Offline branch report aggregation | branch-report coverage in `tests/Pos.Core.Tests/BranchReportTests.cs` plus the Uno back-office class | Pro+; not cloud sync and not proof of several branches on one licence |
| Receipt/label printing and drawer | `UnoReceiptPrinterEndpointTests` | Adapter path proven on Tcp9100/preview; physical paper still open |
| Startup, auth, session, open shift, narrow window, navigation | `UnoStartupAndAuthTests`, `UnoNavigationAndMenuTests`, `UnoNarrowWindowTests` | Base behaviour for every plan |

## Tested but **not** yet a package promise

- **Bar/kitchen:** the route and ticket flow still exist in code and in previously sold licences, while the product owner says
  the feature is no longer offered. It was removed from all four subscription catalogues and pricing cards; deleting the route,
  tests or old licences needs a separate compatibility decision.
- **Online orders:** the neutral local adapter is covered, Grab/ShopeeFood production is **not certified**. Never show an
  unconditional ✓ on a pricing card.
- **E-invoicing:** sandbox and reconciliation paths are covered; there is no legal or live certification. Provider-dependent and
  never tax-gated by plan.
- **Printing/labels/devices:** preview and TCP emulator are covered; field hardware needs its own test. Never promise hardware or
  drivers as included.
- **Existing tests are not licence enforcement:** nothing in the app checks subscription rights at route, store or action level
  today, so a green suite proves the feature, not the packaging.

## Missing pricing and experience decisions

Lite at 69.000 ₫ versus Mini at 39.000 ₫ now adds **three** groups (tables, customer profiles, promotions), not just tables.
Standard adds reservations, guest QR self-order, LAN waiter devices, workforce and advanced pricing. Every price is server
configuration; it does not prove market value and needs product-owner approval before publication. Plan buttons deep-link to
`/account?plan=…` and keep the choice through sign-in/email, but the pilot is off by default and creates no order. When enabled,
only a verified account can create a PayOS link and only a valid webhook issues a licence — never a transfer screenshot or a
browser redirect. There is no continuous E2E from real email → real payment → entitlement import → refused in-app action.

No new environment key, POS schema, data path or installed-app migration comes from this audit. Hosting still needs the existing
`Portal.SubscriptionPrices`, the PayOS/SMTP secrets and the pilot gate from
[`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md). On rollback restore the approved portal build and catalogue;
never rewrite previously paid periods or perpetual licence data.
