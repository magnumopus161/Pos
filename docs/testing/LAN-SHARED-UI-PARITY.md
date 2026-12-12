# LAN Client: identical UI to the Server (shared remote service layer)

Owner: Development / Product QA · Updated 2026-12-12 · Scope: Development, schema 1, LAN protocol 2, matching Windows role
builds · **Not accepted for a customer deployment.**

## Requirement

A Client and a Server must use **the same page, the same components and the same actions**; the only difference is how data
is read and written (Server: local services and SQLite; Client: pinned HTTPS calls to the Server). A separate Client-only
sales prototype is not acceptable, and the original `LanClientSales` prototype has been deleted together with its page tests.

## What changed

| Area | Before | Now |
|---|---|---|
| Sales page `/` on a Client | Prototype with its own "send order" button | The Server's own `OrderScreen` |
| Other routes on a Client | Only `/`, `/functions`, login/logout; everything else redirected to access denied | Every Server route, with the same permission/shift/licence/feature checks |
| Navigation (sidebar, bottom bar, `/functions`) | Client saw only "Bán hàng" | Same list for the same account |
| Opening a shift on a Client | "Opening a shift from the client is not supported" | Shared `/open-shift` page; the Server stores the shift for the Client account |
| Page data on a Client | About six read-only adapters | A proxy for every contract in `LanRemoteServiceCatalog` over `POST /api/v1/services` |
| Payment | `LanCheckoutGateway` (durable prepare/settle) | Unchanged, on the same `Checkout` page |

The Server executes exactly the services its own UI uses (including the `Authorized*` wrappers) inside `PosRequestActorScope`
with the bearer actor. Any actor/cashier/shift value the Client sends is replaced by the Server's own identity.

## Automated evidence (latest)

- App unit/component: `LanRemoteServiceTests` 8/8 — scope isolation, remote shift open, round-trip/denial/fault, permission and
  shift gating before the service runs.
- Native two-process (`POS_RUN_UNO_E2E=1`, fresh Debug publishes for all roles): `Category=LanParity|LanRoleIsolation` **7/7
  passed, 0 skipped** —
  - the Client and Server sales pages expose identical controls and the same checkout flow (no prototype, no "send order");
  - both roles show the same navigation and the same 11 routes for the same account (bills, tables, orders, history, reports,
    settings, users, menu, cash ledger, …);
  - the Client opens its **own** shift through the shared open-shift page and the Server stores it;
  - a shared-service write from the Client persists on the Server and respects Server permissions;
  - three role-isolation cases (Local ignores LAN arguments, Client opens no port, Server only listens on the configured address).
- Intermediate red runs are kept as history: an early actor binding rejected the `"session"` placeholder, and a licence read on
  the Client used to swallow a transport error instead of reporting `IOException` ("Không kết nối được máy chủ…").

## Open limits

1. **Client payment paths.** Deposits, dynamic QR, integrated EDC and cash+QR split exist in source (store, route, transport and
   durable intent) but are not accepted:
   - dynamic QR: the Server observes the provider and commits exactly one QR-paid order for the whole bill;
   - integrated EDC: the cashier presses **Gửi sang EDC**, the terminal decides whether money arrived, and the Server settles
     from the terminal's confirmation;
   - cash+QR split: the cash part is entered, the Server creates a QR for exactly the remainder, and only a verified result
     completes the sale.
   - **Receipt printing still has no Server-side command**: `CompleteAsync` honestly reports that nothing was printed and the
     page offers **In lại** with an explanation.
   - Lesson from that defect: `ILanBusinessClient` declares members as default interface methods returning `null`, so a missing
     implementation does not fail to compile — check the implementations explicitly.
2. **Client bill saving is Server-priced.** The Client registers `LanSalesBillWorkspace`, so draft/hydrate commands are priced
   and validated on the Server; a manual discount approved by the Server is also payable from a Client.
3. Shared service calls have **no exact-intent receipt**; CAS/idempotency is per store, so a lost response needs a reload and
   reconciliation.
4. There is no cart crash recovery and no realtime event stream on a Client; pages need a manual refresh.
5. Admin actions on a Client affect the **Server** device (backup, hardware check, diagnostics, file paths).

## Acceptance rule

Nothing here is a customer release: a signed package, a physical two-machine run over real Wi-Fi, and independent operator UAT
remain open gates. See [`LAN-INTERACTION-REGRESSION.md`](LAN-INTERACTION-REGRESSION.md),
[`LAN-PHYSICAL-ANDROID.md`](LAN-PHYSICAL-ANDROID.md) and [`REMAINING-LAN-UAT.md`](REMAINING-LAN-UAT.md).
