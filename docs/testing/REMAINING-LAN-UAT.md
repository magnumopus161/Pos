# Remaining LAN, loyalty, Android and deployment acceptance

**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **LAN protocol:** 2 · **Owner:** Product QA +
Deployment · **Last verified:** 2026-12-12

This is a residual acceptance plan, not evidence. A deployment case must be signed by a person other than the feature author.
Every item below stays `RETEST REQUIRED` or `NOT RUN` unless a dated, attributed observation is recorded on the item itself.

## Accepted evidence (historical, from the WebView generation)

| Area | Last recorded result | Status today |
|---|---|---|
| Native Windows LAN draft/preparation | 42/42 at the old payloads | Historical; superseded by the current two-process suite |
| Independent security review (hold/release, owner/manager, remote allowlists, startup diagnostics) | No findings in scope | Historical; reviewer did not run the current build |
| Backup/restore and upgrade-safety isolation | 17/17 | Historical; not an MSIX upgrade or rollback rehearsal |
| Native Local backup/restore on a fresh Debug publish | 3/3 | Historical |
| Windows LAN group (15 categories, incl. `LanSessionSoak`) | 114 tests, effective 114/114 after isolated re-runs | Historical |
| Provider modes on the shared checkout (`LanQrUi`) | 4/4 | Historical |

Current automated source of truth is [`UNO-E2E-STATUS.md`](UNO-E2E-STATUS.md) plus the LAN guides; the WebView `*.trx`
files above are listed only to explain older PASS claims.

## 1. Physical devices and Wi-Fi — PARTIAL PASS, retest required

The Android discovery defect is understood and fixed: .NET on Android reports `wlan0` as
`NetworkInterfaceType.Unknown`, so the interface filter hid the LAN address; the listener now binds correctly. A resolved
accessibility defect turned `aria-pressed=""` on the server-selection button into `"true"/"false"`.

Checklist:

- [x] Use only the dedicated test package (`com.beansandbills.pos.lane2e`); never touch the shop package.
- [x] Baseline and current-source APKs verified with `aapt` and installed with `install -r` into the test package only
      (arm64-v8a).
- [x] A strict-source physical run verified the Android route over `wlan0`, the Server responder on its LAN address and the
      WLAN transport, with no reverse tunnel.
- [x] The final suite used `POS_E2E_ANDROID_TRANSPORT=wifi`; no `adb reverse`.
- [ ] **Two physical Android devices** are still needed for the concurrency cases; with one phone the multi-client case
      stays NotExecuted.
- [ ] Firewall and AP-isolation behaviour on the customer's own Wi-Fi is unverified: discovery must fail closed and visibly.

Physical UI checks superseded by automation: manual-endpoint WLAN diagnostic, field-error/aria, held bottom-bar touch
without zoom, and narrow-viewport navigation. What remains manual is listed in §3.

## 2. Loyalty and LAN holds — RETEST REQUIRED

Use a synthetic profile and customer, the saved policy, an open shift, an owner/manager account and an account without the
rights. Record build identity and each step's result.

| Case | Expected | Status |
|---|---|---|
| Save a draft loyalty redemption | One Reserve attached to the bill, created by the Server with actor/shift/time; no ledger write from the Client | RETEST REQUIRED |
| Discount becomes invalid after a loyalty intent | No orphan bill, receipt, hold or success audit row | RETEST REQUIRED |
| Clear the workspace of a saved bill | The hold survives; reopening the bill and preparing/checkout still work | RETEST REQUIRED |
| Open a bill that still has a loyalty adjustment | Release is blocked; the hold needed for payment is not lost | RETEST REQUIRED |
| Voided bill / supported removal already persisted | Owner recovers after a shift change; a retry does not release twice | RETEST REQUIRED |
| Manager recovery | Needs `PromotionsManage`, an open shift and a reason; audit captures actor/shift/reason; missing rights/shift/reason are refused | RETEST REQUIRED |
| Wrong owner/order code or above policy | Fails closed with no effect on balance or ledger | RETEST REQUIRED |
| Payment Pending/Unknown | No release and no re-collection; the intent is preserved and reconciled against the original receipt | RETEST REQUIRED |
| Restart / network loss / lost reply | Retry resolves the same intent; settlement, redeem and earn happen exactly once; history and reports agree | RETEST REQUIRED |

Full procedures: [LAN draft bills](LAN-DRAFT-BILL.md#cross-register-server-priced-bill-retest) and
[US-07 loyalty](features/US-07-LOYALTY.md). Clean up synthetic fixtures only through the product's own flows.

## 3. Android UI on a real device — RETEST REQUIRED

- [ ] Touch and hold on the bottom navigation does not zoom; the route and selected state are correct.
- [ ] The soft keyboard never covers a field error or a primary action; focus and scrolling stay usable.
- [ ] Bottom safe area, rotation, narrow viewport and OS text scaling behave.
- [ ] Field errors are compact, sit directly under their control, and are consistent across invalid/disabled/empty/populated
      states with no renderer error.

Windows viewport resizing is **not** a substitute for Android touch, keyboard and safe-area acceptance. See
[mobile and narrow navigation](MOBILE-NAVIGATION-E2E.md).

## 4. Signed Windows upgrade rehearsal — WAITING ON PACKAGES AND ACCESS

The user has a clean machine/VM and an independent acceptor, but no valid old/new package pair exists yet and access has
not been provided.

- [ ] Produce an immutable signed candidate from a full release commit with recorded artifact hashes; never attribute a
      dirty-tree build to a commit.
- [ ] Old and new packages differ; both signatures are `Valid`, the publisher is `CN=Beans and Bills`, machine-context
      trust holds, and package identity/version are correct. Never pass certificate passwords on a command line.
- [ ] Use a dedicated clean machine/profile: no existing BeansAndBills POS install and no POS data; snapshot the VM first.
      Do not use `-AllowDestructiveReset` on a machine with real data.
- [ ] Run the read-only preflight on the candidate checkout, replacing the placeholders with real paths:

```powershell
./scripts/test-windows-upgrade.ps1 `
  -OldPackage '<trusted-previous.msix>' `
  -NewPackage '<trusted-candidate.msix>' `
  -CandidateCommit '<full-candidate-commit>' `
  -PreflightOnly
```

- [ ] Only after confirming the action scope on the clean VM, run the rehearsal without `-PreflightOnly` (install OLD,
      seed a synthetic database, upgrade to NEW, verify data).
- [ ] Run the rollback acceptance separately: stop and reconcile payments, coupon/loyalty holds and every pending LAN
      intent on the original endpoint/pin; back up the whole database and preserve the Client secure storage.
- [ ] Never run two Servers for one shop. After rollback verify login/licence/shift, pricing, single settlement,
      history/report/audit and stock; keep the new data for comparison.
- [ ] Have the second person record the signed checklist, candidate hash, timestamp, sanitized evidence and known issues
      per the [release checklist](../release/RELEASE-CHECKLIST.md).

See [Windows install](../deployment/INSTALL-WINDOWS.md) and [update/rollback](../deployment/UPDATE-ROLLBACK.md). No schema,
backup format, installer configuration, secret or uninstall-retention change is expected here.

## Closing rules

Never promote a manual case to `PASS` without an attributed human observation. Update results case by case; a failed,
skipped or startup-blocked run is not acceptance, and a historical pass never survives an impacting change.
