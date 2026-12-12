# LAN Server/Client interaction regression (multi-device E2E)

Development · schema 1 · LAN protocol 2 · Owner: Development / Product QA · Updated 2026-12-12
**Not accepted for multi-device; never deployed to a customer shop.**

**Latest native evidence (2026-10-10):** the 54-case strict-draft/preparation/multi-client selection recorded **53/54, 0
skipped**; six of the seven `LanMultiClient` scenarios passed. The single failure was an unrelated Server-local-sale
back-button timeout that passed 1/1 when re-run alone on the exact hashes. The aggregate failure is retained.

## What the coverage answers

Interactive two-app tests exist, but the older suites mainly proved the prototype path: create bill, lock, cash, EDC/split,
bill split and the optional QR settlement/receipt. They do **not** prove full Server/Client UI parity, production QR, or a
physical two-device deployment.

The main set holds 30 regularly-run scenarios, plus two pending-session scenarios, one separate soak and one parity gate. Do
not add these counts together as if they were unique cases.

| Group | Scenarios | What it checks | Evidence limits |
|---|---:|---|---|
| `LanMultiClient` | 7 | Two Clients see each other's bills/locks/payments; Server UI sees the data; table hold/release; table contention; bill-edit CAS; payment contention; catalogue/table changes reaching both | Optimistic paths; no packet loss or Wi-Fi roaming |
| `LanSession` | 13 | Wrong/missing/inactive user, no shift; logout and actor switch; wrong PIN; anonymous/forged bearer; user/permission/shift revocation; expired licence; Server down/restart | Some assertions corrected after false assumptions |
| `LanBillOps` | 7 | Quantity/note/options/add/remove/final void/transfer/merge/split; malformed, wrong-type and oversized payloads; lock/release/underpayment/clean permission; exact receipts across restart | Menu/peripheral behaviour not covered |
| `LanRoleIsolation` | 3 | A Local build ignores LAN arguments; a Client opens no listener and no local database; a Server keeps local pages, HTTPS-only and the enrolled pin | Requires the true role artifacts |
| `LanPendingSession` | 2 | Cash commits but the response is withheld; logout then login as the same/different actor; only the original actor reads/acks the receipt | Synthetic evidence only |
| `LanSessionSoak` | 1 | Six logout/login actor switches on the UI with the final actor correct in the audit | Finite soak; the intermittent renderer defect is not declared fixed |
| `LanParity` | 1 | Same product search/configurator/cart/complete/checkout, no Client-only "send order" step | The separate Client prototype is gone; see [`LAN-SHARED-UI-PARITY.md`](LAN-SHARED-UI-PARITY.md) |

Source: `tests/Pos.E2E.Tests/Uno/UnoLanTwoProcessTests.cs` and the LAN fixtures; the `WebViewLanTwoDeviceTests.*` files served
this coverage before the Uno rewrite and are historical.

## Evidence trail and defects found

| Run | Result | What it proved |
|---|---|---|
| smoke | 1/1 | Anonymous vs authenticated access sweep, with `POS_RUN_UNO_E2E=1` |
| bill-ops | 6/7 | A receipt returned `Applied` where the test expected `Replayed`; assertion corrected to require an exact committed receipt |
| multi-session | 15/23 | Real permission/shift/receipt/navigation defects plus one real router defect |
| rerun-2 | 4/10 | Client admission created a local `OrderScreen` with no `IOrderStore`: an admission/render defect |
| current | 29/30 | After the router fix and shared pages; one login-refusal case still red |
| final2 | 29/30, 0 skipped (37 m) | One logout case timed out; both role EXEs stayed at Medium integrity |
| clean/clean2 | 29/30 each | Server-local sale timeouts traced to fixture seeding, fixed with a bounded catalogue re-entry |
| session-generation | 139/139 (unit) | Session generation and identity-race contracts |
| app-full-after-identity | 526/532, 2 failed | Both failures unrelated to the LAN change; documented in the run log |
| open-bill-workspace-identity | 65/65 | Open bill/workspace/cart/checkout identity contracts |
| session soak | 0/1 (6/6 rounds ran) | Test compared `ActorId` with the admin username; assertion fixed |

Process pitfalls that produced false red runs: a locked DLL makes `--no-build` reuse the previous build (always confirm
`Build succeeded`), and a publish directory that inherits a Low integrity label cannot open the data directory.

**No clean 30/30 run exists and multi-device acceptance is not met.** The suite deliberately keeps historical red evidence.

## Open gaps

1. A standalone `LanPinnedClient.LoginAsync` is unsafe when two logins overlap; only the serialized `ConfiguredLanClient`
   gate is safe.
2. Realtime events (`RequestsChanged`, `BillsChanged`) do not exist on a Client; pages need a manual refresh.
3. Shared service calls (`POST /api/v1/services`) have no exact-intent receipt; CAS/idempotency is per store, so a lost
   response needs a reload and reconciliation.
4. Admin actions on a Client affect the **Server** device (backup, hardware check, diagnostics, file paths).

## How to run

```powershell
$base = "$env:LOCALAPPDATA\BeansAndBills\UnoTakeover"
$env:TEMP = "$base\tmp"; $env:TMP = $env:TEMP
$env:POS_RUN_UNO_E2E = "1"
$env:POS_UNO_DLL_PATH = "$base\uno\Pos.Uno.dll"
dotnet vstest "$base\e2e\Pos.E2E.Tests.dll" --TestCaseFilter:"FullyQualifiedName~UnoLanTwoProcessTests"
```

The two-process tests start a real `LanServer` and a real `LanClient` binary with separate databases, enrol the Client through
the pairing approval card (**Cài đặt → Tính năng tùy chọn → Ghép máy Client**), sell, and assert the Server database holds the
paid order. Physical two-machine Wi-Fi, firewall and roaming behaviour stay manual.
