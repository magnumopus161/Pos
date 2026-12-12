# Uno desktop E2E status — 2026-12-12

Owner: Product QA · Scope: `src/Pos.Uno` (Uno Skia desktop) only · Evidence: `%LOCALAPPDATA%\BeansAndBills\UnoTakeover\results\`

**Result: 151 passed / 0 failed / 0 skipped** of 151 `[Category("Uno")]` E2E cases, run against the real app with
`POS_RUN_UNO_E2E=1` and an isolated SQLite profile per test (evidence: `uno-final7.trx` for the full suite and
`print-retest3.trx` for the receipt-printing group, which reports 7 passed).

The suite is xUnit and lives in `tests/Pos.E2E.Tests/Uno/`. It has to be started from a copied harness directory
(`%LOCALAPPDATA%\BeansAndBills\UnoTakeover` with `uno/`, `e2e/`, `results/` and `TEMP`/`TMP` pointed at its `tmp/`)
because the workspace blocks the test host; the role binaries are supplied through `POS_UNO_DLL_PATH`.

This is automation only. It does not replace manual UAT, hardware verification, LAN two-device runs, provider/live
payment checks, signed packaging or a clean-machine deployment rehearsal.

## What changed in this pass (product defects fixed)

| Defect | Symptom | Fix |
| --- | --- | --- |
| Sales catalogue blocked for sales-only roles | Cashier saw an empty menu and `Attempted to perform an unauthorized operation.` | `AuthorizedProductStore.AllAsync`/`AuthorizedComboStore.AllAsync` allow `SalesAccess` reads; writes still need `CatalogManage` |
| Price-book publish was unreachable | `Phát hành` always stayed `Draft` | The audit reason is required by the store but was never validated in the UI; added field-local `BookReasonError`/`ChargeReasonError` and a required label |
| Close-shift stuck after a failed backup | Shift closed but the operator stayed on the closed shift | Navigation to `/open-shift` now always runs; backup failure is a warning only |
| Restore showed a raw archive error | `Central Directory corrupt.` in a Vietnamese app | `SafeError` maps archive/IO failures to a Vietnamese message; only own validation text passes through |
| Settings tab snapped back | Tapping a section during load reset to tab 0 | The page remembers the operator's chosen section |
| Order list had no item summary | Cashier could not see what an order contained without opening it | Order cards render `ItemsSummary` (product names + quantity) |
| Table transfer release expectation | Source table must return to `Available`; only paid tables go to `NeedsCleaning` | Test corrected, behaviour verified |
| Card tender chip did nothing | Tapping `Thẻ` kept the cash panel, so no card sale was possible | The chip had no accessible name, its `Tag` could be null after template recycling, and the payment session's asynchronous start overwrote the operator's choice with cash; the click now resolves the tender from the item data context, the chip carries `AutomationProperties.Name`, and `SelectMethodAsync` remembers the operator's choice across initialization |
| Read-only roles crashed the sales screen | An auditor or reports-only role with `SalesAccess` but no `SalesCheckout` saw `Attempted to perform an unauthorized operation.` | `AuthorizedOrderStore.NextCodeAsync` (reserving a draft code) now accepts `SalesAccess`; settlement still needs `SalesCheckout` |
| Workforce entry hidden from supervisors | Anyone with attendance-view, edit or scheduling rights but no personal clock-in permission could not open `Nhân sự` | Navigation destinations support any-of permissions; the workforce entry accepts clock/view/manage/schedule/export |
| VAT mode change unreachable by automation | The confirmation panel never appeared for the test | The dropdown selection is now verified through the control's own selection state; the flow requires `Xác nhận đổi cách tính` and persists across restart |

## Closed defect

`Checkout_ManualCardPayment_RequiresReferenceAndConfirmationCheckbox` passes: selecting `Thẻ` now reveals `Mã duyệt /
tham chiếu` and the confirmation checkbox, and the sale completes. Physical EDC/terminal behaviour is still manual.

## LAN Server client-pairing surface (new)

`Cài đặt → Tính năng tùy chọn → Ghép máy Client` (LAN Server build only) shows the endpoint to give the Client, the
`Cho phép ghép thiết bị mới` switch, and the pending device with `Cho phép ghép` / `Từ chối`. The pending request is
polled every two seconds while the page is open; nothing is approved automatically.

## New automated coverage in this pass

- `UnoRoleMatrixTests` — six permission bundles (sales-only, catalogue/pricing, finance, floor operations, people &
  settings, read-only auditor) assert the visible navigation and the absence of forbidden back-office entries.
- `UnoNarrowWindowTests` — 1024x640 window: cart, tender switching (cash ⇄ card), VAT settings and the customer
  directory stay operable, then the window is restored.
- `Settings_ChangeVatRateAndMode_ShowsConfirmationAndPersistsAcrossRestart` — rate + pricing-mode change, mandatory
  confirmation, and restart persistence.
- `UnoLayoutScrollTests` — six routes at 1280x800 and 1024x640: exactly one vertical scroll column, no horizontal
  scrollbar, and only the LAN entry that belongs to the current role.
- `UnoLanAndSelfOrderTests.Local_machine_does_not_offer_the_client_join` and
  `ConnectServer_RendersLanDiscoveryAndConnectionForm` — the Client-only join is absent on a Local build and still
  renders on a LanClient build reached from the login screen.
- Static contracts: `UnoLayoutScrollContractTests` (page scrollers must disable horizontal scrolling, no unbounded
  nested scroller, both LAN pages keep one scroller) and `UnoLanNavigationRoleTests` (role rule + explanation page).
- Property tests with CsCheck (`ReceiptLayoutPropertyTests`): arbitrary item names/prices never exceed the paper
  width, CP1258 output stays re-encodable, accent stripping stays ASCII, and an incapable code page falls back.

## Manual actions required from the operator (software, no device)

1. **VAT pricing-mode change** — automated end to end (change, mandatory confirmation, restart). A human still should
   confirm the *visual* wording of the confirmation panel and the sales-screen label on a signed build.
1b. **Receipt on real paper** — in `Cài đặt → Máy in & HĐĐT` choose adapter `WindowsRaw`, queue `POS-80C`, 80 mm,
   code page 1258, press `Lưu máy in & HĐĐT`, then `In thử bill` and one cash sale: check Vietnamese diacritics, no
   clipped columns, paper cut, and that the drawer opens if it is wired to the printer. **Open issue (2026-12-12):**
   on the development machine every job reaches the printer — spooler event 307 with Win32 0x0 for 493- and 852-byte
   jobs, plus a 4,683-byte write straight to the USB device interface that bypasses the driver — yet the paper comes
   out blank, so the remaining suspect is the printer head, its power supply or the paper rather than the software.
   Physical acceptance of this step is **NOT RUN**.
2. **Card / EDC payment** — after the defect above is fixed: select `Thẻ`, enter a reference, tick the confirmation,
   complete a sale, verify the paid order method and the reconciliation view.
3. **Data restore with a real package** — create a backup, change data, validate a genuine `.bbbackup`, confirm the
   device-identity prompt, then restart and verify the restored data. (Corrupt-file rejection is automated.)
4. **Role matrix on the real profile** — sign in as each built-in role and confirm navigation and denied actions
   match the store's policy (automated for cashier/supervisor/kitchen/finance/ops; no other roles covered).
5. **LAN two-device run — now automated.** `UnoLanTwoProcessTests` launches the real `LanServer` build and the real
   `LanClient` build as two OS processes with separate databases: the Client enrols through one-tap pairing, the Server
   operator approves it in `Cài đặt → Tính năng tùy chọn → Ghép máy Client`, the Client signs in against the Server,
   sells, and the Server database is asserted to hold the paid order. A second case proves an unenrolled Client cannot
   reach operational routes. Physical two-machine testing over a real LAN (firewall, Wi-Fi roaming, switch behaviour)
   is still worth one manual pass.
6. **Android device pass** — the 1024x640 desktop window is automated, but no Android emulator or device is available
   in this environment, so the Android build (on-screen keyboard over dialogs, back gesture, small-screen navigation)
   remains manual on hardware.

## Hardware / external services required

| Capability | Needs | Status |
| --- | --- | --- |
| Receipt printing | ESC/POS printer `POS-80C` (USB print class, queue `POS-80C` on `USB001`, driver `Generic / Text Only`) | `WindowsRaw` adapter implemented and **verified on this machine**: a real sale spools to `POS-80C` and the print job is recorded `Printed`. `Tcp9100` is asserted byte-for-byte against a socket (`ESC @`, header, VAT line, order code, `GS` cut), `FilePreview` writes a real ESC/POS artefact, and an offline printer or missing queue keeps the sale. Remaining: physical paper/code-page/cut check |
| Cash drawer | Drawer wired to the printer's RJ11 port | Enabled: `ESC p 0 25 250` is sent through the configured printer transport on a cash sale when *Auto-open drawer* is on (`CashSale_WithAutoOpenDrawer_PulsesTheDrawerOverThePrinterTransport`), a card sale never pulses it (`CardSale_DoesNotPulseTheCashDrawer`), and the open is permission-gated (`CashDrawerOpen`) and audited. A physical drawer kick is **manual** |
| Cup labels | TSPL label printer (network/TCP or vendor share) | Preview path automated; physical label render/size **manual** |
| Integrated EDC | Card terminal reachable from the POS (LAN/Serial integration mode) | **Manual + provider**: needs a terminal and its test credentials |
| PayOS QR | Live merchant credentials (client id, API key, checksum key) and a real bank transfer | **Manual + provider**: sandbox/synthetic paths only in automation |
| E-invoice | Xinvoice/Casso account, tax template and serial | **Manual + provider**; Debug builds only issue drafts |
| Online orders (Grab/ShopeeFood) | Partner API access and mapping contract | **Not certified**; the app only has the neutral local adapter |
| Barcode/scale hardware | Device + driver | **Not implemented** in this scope |

## Deferred automation

- Physical two-machine LAN run over a real network (the two-process workflow itself is automated by
  `UnoLanTwoProcessTests`; firewall, Wi-Fi roaming and switch behaviour are not covered).
- Live PayOS/EDC/e-invoice flows (need provider accounts; never store real credentials in the repo).
- Signed MSIX install/update/rollback and uninstall data-retention rehearsal.
- Screen-reader (NVDA/TalkBack) and OS text-scaling review.
