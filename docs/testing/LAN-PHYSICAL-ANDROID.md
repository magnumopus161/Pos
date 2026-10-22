# Physical Android LAN feature E2E

Earlier pre-strict physical run (shared font/title APK; 2026-10-10) passed **6 PASS / 1 multi-device NotExecuted / 0 FAIL** (`current-font-title-physical-android-wifi.trx`, 10m23s) on vivo V2134 Android 12/API 31 arm64 over actual `wlan0`, no adb reverse. The APK with Manrope/20px-title changes (SHA-256 `F0988B743D84CA0C0BAACEA314A9918C9520033884C70E0B21EDD60C886B6CEE`) was installed only to `com.beansandbills.pos.lane2e` via `install -r`, no clear/uninstall. FieldError/aria, held-touch/no-zoom, manual endpoint, permission denial and discovery scenarios passed. The authorized Server apphost was restored to Low after the run; no process remained and ADB reported `device` afterward. Independent operator UAT, TalkBack, native IME/safe-area/rotation, second Android, repeat/second-network Wi-Fi reliability, loyalty manual UAT and signed/hardware deployment gates remain open. Owner: execution agent + hardware/UAT owner; component library bceb11b.

**2026-10-10 strict-source physical Android run:** Built from code commit `755b1e7`. The dedicated lane2e arm64 APK ([artifact](../../artifacts/remaining-acceptance/physical-lan-strict-r17/client/com.beansandbills.pos.lane2e-Signed.apk), SHA-256 `E616EBC5FDC2133D3A07C44C074FC73AA32CBCF19B75934FF8C4079DB5CD7F5F`) passed `aapt` identity/debuggable checks and was installed via harness `adb install -r` to `com.beansandbills.pos.lane2e` only; no clear/uninstall. The selected `WebViewPhysicalAndroidLanTests|WebViewPhysicalAndroidMobileTests|WebViewPhysicalAndroidWifiDiagnosticTests` finished **6 PASS / 1 multi-device NotExecuted / 0 FAIL** in 9m51s on vivo V2134 Android 12/API 31 over actual `wlan0`, no `adb reverse` ([TRX](../../tests/Pos.E2E.Tests/TestResults/current-strict-r17-physical-android-wifi.trx)). The redacted identity and transport attachments confirm the exact APK hash/model and Wi-Fi/no-reverse/`wlan0`. Passing coverage includes pair/login/cash/restart/outage recovery, permission denial, disabled-shop/operator-denial/retry, repeated discovery, manual-endpoint payment, field-error/aria and held-touch/no-zoom diagnostics. The multi-device concurrency case was NotExecuted because only one explicit phone was available; this run does not prove two-device concurrency, loyalty/promotion/inventory scenarios, or independent operator UAT. The exact Server apphost `6BC607DE3E93D3A6CB602635BBE6AC988B9E4F26FFD90A3BD120B38C45CA6191` (DLL `4438390232F1C4C6ADD75848EA848E3AE47174C3B319E145A2F284BA766872B4`) was temporarily Medium under the exact-hash run authorization and restored/verified Low; no matching process remained, ADB reported `device`, and payload hashes were unchanged. The TRX also records six non-failing `Cleanup pending` warnings while a temporary SQLite file was locked during the 2-second cleanup retry. Follow-up found no POS/test-host process; the six warned paths still contained generated app/WebView profile data including `data/pos.db3`. After verifying all six exact GUID directories were inside the isolated `artifacts/e2e-tmp/pos-webview-e2e` root and were not reparse points, we removed only those six; other E2E temp/evidence folders were left untouched. Earlier offline/unauthorized preflight attempts eventually stabilized; they did not install or relabel anything.

## Safety and scope

- Only install/update/launch/force-stop `com.beansandbills.pos.lane2e`, a disposable synthetic-profile application. Never clear, uninstall, install over, launch, modify, or extract data from `com.beansandbills.pos` or `com.beansandbills.pos.navuat`.
- APK manifest identity and `application-debuggable` are checked with SDK `aapt` **before** `adb install -r`. A mislabeled APK filename cannot bypass this guard. No clear/uninstall command exists in the harness.
- Initial fixture enrollment uses the existing **Ghép lại với máy chủ khác → Ghép lại** UI if an earlier lane2e enrollment remains. It refuses to bypass unresolved durable intents. Do not manually erase those intents to obtain a green test; reconcile against the earlier synthetic Server first.
- Restart means force-stop and launch of the same installed APK, without reinstall, clear, enrollment reset or intent reset. Login is repeated through the real UI.
- Parent serializes all builds and test launches. Do not run beside other native LAN/WebView suites. No OS, firewall, WiFi, rotation, permission, system-setting or power-policy changes are performed. Any such prerequisite needs parent/operator authorization.
- The Android activity has **no Intent-extras-to-command-line bridge**. `am start -W -n <resolved MAUI component> --es pos.e2e.harness physical-lan --ez pos.e2e.synthetic true` passes metadata, not startup configuration. No Android bootstrap, certificate injection, direct remote login or cookie injection is used.

Implementation: [device harness](../../tests/Pos.E2E.Tests/PhysicalAndroidApp.cs), [real Server fixture](../../tests/Pos.E2E.Tests/PhysicalAndroidLanFixture.cs), [feature scenarios](../../tests/Pos.E2E.Tests/WebViewPhysicalAndroidLanTests.cs). Existing [Windows real-app launcher](../../tests/Pos.E2E.Tests/WebViewApp.cs) owns an isolated Server store and WebView2 profile. The existing private pairing fixture cannot be directly reused: it binds loopback and requires a Windows Client binary. This fixture reuses the launcher, production Server stores and the same real shared-page interaction patterns instead.

## Prerequisite builds — parent only

Run sequentially from the repository root after checking outstanding build/test jobs. Android requires the Android workload, SDK/build-tools and arm64 device support. Do not delete shared intermediate directories while another stream owns them; this repository has known cross-role intermediate-output contention.

```powershell
dotnet publish src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 -c Debug -p:PosDeploymentRole=LanServer -o artifacts/physical-android/server

dotnet publish src/Pos.App/Pos.App.csproj -f net10.0-android -c Debug -p:EnablePosAndroid=true -p:PosDeploymentRole=LanClient -p:ApplicationId=com.beansandbills.pos.lane2e -p:ApplicationTitle="POS LAN E2E" -p:RuntimeIdentifier=android-arm64 -p:EmbedAssembliesIntoApk=true -p:AndroidPackageFormats=apk -o artifacts/physical-android/client

dotnet build tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug
```

Select the actual signed Debug APK produced by the publish. Before execution, confirm `aapt dump badging <APK>` reports exactly `com.beansandbills.pos.lane2e` and `application-debuggable`. Do not choose an existing Local/navuat APK. Other hardware ABIs require their own appropriately built dedicated APK; this arm64 command covers vivo V2134 (Android 12).

## Runner-only environment reference

These variables configure tests only. They introduce no production setting or restart contract; canonical production configuration is deliberately unchanged by this scoped new-file task.

| Variable | Contract/default |
| --- | --- |
| `POS_RUN_WEBVIEW_E2E` | Required `1`; otherwise tests skip, never pass evidence. |
| `POS_E2E_LAN_SERVER_APP_PATH` | Required path to fresh Debug Windows LanServer executable; must include published WebView assets. |
| `POS_E2E_ANDROID_APK_PATH` | Required path to dedicated Debug APK. |
| `POS_E2E_ADB_PATH` | Absolute adb path; defaults to `C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe`. |
| `POS_E2E_AAPT_PATH` | Optional SDK `aapt.exe` path; otherwise discover beneath adb SDK's build-tools. APK validation fails closed if absent. |
| `POS_E2E_ANDROID_SERIALS` | Comma-separated explicitly selected serials; takes precedence over singular serial. All get per-device scenarios; all participate in concurrent scenario when ≥2. Never auto-select all devices. |
| `POS_E2E_ANDROID_SERIAL` | Single-device alternative; default `10HBCA0DT4001KH` (connected vivo V2134 requested by user). |
| `POS_E2E_ANDROID_TRANSPORT` | `wifi` (default) or explicit `usb-reverse`. |
| `POS_E2E_ANDROID_SERVER_ADDRESS` | Required for WiFi: Windows host's real private-LAN IPv4. Rejects loopback/wildcard. Not needed for USB fallback. Never put the real address into committed evidence/docs. |
| `POS_E2E_ANDROID_NATIVE_TAPS` | Optional `1` permits extension scenarios to call `NativeTapAsync(x,y)` with operator-calibrated physical-screen coordinates. Defaults off; baseline scenarios drive the real WebView through CDP. |

Example setup (replace placeholders locally, not with credentials/customer data):

```powershell
$env:POS_RUN_WEBVIEW_E2E = '1'
$env:POS_E2E_ADB_PATH = 'C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe'
$env:POS_E2E_LAN_SERVER_APP_PATH = (Resolve-Path 'artifacts/physical-android/server/Pos.App.exe').Path
$env:POS_E2E_ANDROID_APK_PATH = '<absolute signed lane2e APK path>'
$env:POS_E2E_ANDROID_SERIALS = '10HBCA0DT4001KH' # Add second/third authorized physical serials for multi-device acceptance.
$env:POS_E2E_ANDROID_TRANSPORT = 'wifi'
$env:POS_E2E_ANDROID_SERVER_ADDRESS = '<host private WiFi/LAN IPv4>'
```

Read-only parent preflight: `adb devices -l`, device Android/model, SDK aapt availability, and reachability of the Windows listener from the intended WLAN. Unlock devices and approve USB debugging manually. No emulator is accepted. No OS/firewall changes are automatic; a blocked listener remains a prerequisite failure, not a pass.

## Exact focused test commands

Parent first runs the fast [APK safety contracts](../../tests/Pos.E2E.Tests/PhysicalAndroidHarnessContractTests.cs), which launch no adb/app/browser and require no device opt-in:

```powershell
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug --no-build --filter 'TestCategory=AndroidHarnessContract' --logger 'trx;LogFileName=android-harness-contracts.trx'
```

Then run the real feature group:

```powershell
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug --no-build --filter 'FullyQualifiedName~WebViewPhysicalAndroidLanTests' --logger 'trx;LogFileName=lan-physical-android.trx'
```

To rerun only actual multi-device concurrency (requires ≥2 explicit serials):

```powershell
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug --no-build --filter 'TestCategory=PhysicalAndroidMultiDevice' --logger 'trx;LogFileName=lan-physical-android-multidevice.trx'
```

No full WebView suite is selected. Opt-in is mandatory. A failure before the real page renders is startup-blocked coverage, not a product pass.

## Real-device findings and fixes (2026-10-09)

**Discovery root cause (proven by device counters, DEBUG + lane2e only, tag `PosLanDiscoveryE2E`):** Android's .NET reports `wlan0` as `NetworkInterfaceType.Unknown`, so `LanDiscovery.GetBroadcastTargets` found **0 targets** (status Unavailable) and never sent a packet. Fix: `LanDiscovery.IsEligibleInterface` accepts Unknown only for Android's exact stable names (`wlan|swlan|wifi|ap|eth|en` + digits); Tunnel/Ppp/mobile `rmnet`/`tun`/`lo`/suffix variants stay rejected (33/33 `LanDiscoveryTests`, 61/61 with Connect-page and design contracts). After the fix the counters showed `targets=1` and the Windows responder socket present on the Server address.

**Delivery is lossy, so the client re-sends:** with exactly one broadcast datagram, searches found the Server in about 6/9 attempts; a Windows exact-IP-bound socket received both unicast and directed broadcast locally, so the responder bind is **not** a demonstrated defect. Discovery now sends the same query (same nonce) three times within the existing 3 s deadline (0, 0.7, 1.5 s; bounded; duplicates collapse by endpoint). Measured afterwards: 12/12 searches in one run, but only about 5/13 in a later run on the same weak 2.4 GHz link (RSSI about -67 dBm) — delivery on this AP is still variable. Manual endpoint entry remains the supported fallback; do not claim reliable zero-touch discovery on weak or client-isolated Wi-Fi.

**Accessibility defect found and fixed:** the candidate button rendered `aria-pressed=""` for true. It now renders `"true"`/`"false"` (contract test updated).

**Test-method fixes:** bare `Input.dispatchTouchEvent(touchStart)` never produced `:active` on the Android WebView; the mobile diagnostic now holds a 2.5 s `Input.synthesizeTapGesture` and then taps normally. The fixture searches repeatedly like an operator (bounded) and its failures now report redacted page state and exception type.

**Baseline results (commit `fc68be0`, before the shared typography fix; superseded for exercised UI cases by the current-source run below):**
- Baseline suite `committed-physical-android-wifi-suite.trx`: **6 PASS / 1 SKIP / 0 FAIL**. `Pair_login_cash_restart_and_server_outage_recovery`, `Permission_denial_cannot_write_orders_or_cash`, `Discovery_selection_disabled_shop_operator_denial_and_retry`, `Manual_endpoint_pairs_and_pays_over_real_WLAN_without_claiming_discovery`, `Discovery_delivery_over_real_WLAN_is_measured_across_repeated_searches`, and `Manual_endpoint_WLAN_diagnostic_checks_field_errors_and_held_touch_without_zoom` all passed in one run. `Multiple_physical_clients_commit_independently_and_server_UI_observes_each_once` was skipped because only one physical Android was available.
- Discovery measurement evidence: **12/12** searches found the expected Server (`responderListeningOnServerAddress=True;attempts=12;anyCandidate=12;expectedServerCandidate=12`). This is one strong real-device run, not a guarantee across weak/client-isolated Wi-Fi.
- The baseline mobile diagnostic confirmed login FieldErrors (12 px/400, labels 12 px/500, correct aria, field-local), held dock touch with `:active` and no zoom/scale/viewport change, route/current-tab after tap, and no overflow. Native IME occlusion, nonzero safe-area, gesture-bar and rotation were not verified.
- Manual-endpoint pairing + one cash order/no Client DB has passed in earlier runs and this run. Manual endpoint remains fallback if broadcasts are suppressed.
- During the baseline run only the dedicated lane2e APK was updated with `adb install -r`; no `pm clear` was performed. Server apphost label was restored/verified Low, no DACL/firewall/trust changes. Device remained `device` after suite.

**Current-source follow-up after the shared Manrope/title CSS change (2026-10-10):**
- `WebViewPhysicalAndroidLanTests|WebViewPhysicalAndroidMobileTests|WebViewPhysicalAndroidWifiDiagnosticTests` passed **6 / 1 multi-device NotExecuted / 0 FAIL** in 10m23s (`current-font-title-physical-android-wifi.trx`). Passing cases: pair/login/cash/restart/outage recovery; permission denial; manual-endpoint pair/payment; field-error/aria and held-touch/no-zoom diagnostics; discovery selection/retry; repeated discovery delivery. The only NotExecuted case requires a second physical Android.
- Current lane2e APK SHA-256 `F0988B743D84CA0C0BAACEA314A9918C9520033884C70E0B21EDD60C886B6CEE` installed with `adb install -r` to `com.beansandbills.pos.lane2e` only; no clear/uninstall. Server apphost `1B6253E49197162819D296579EE167FACC206CA3D09668C5CA225B790D265D50` and DLL `338D70D2EED9AA4A1A3852170C89D034569ECF21DD3C47A8DD32A30E4D5CDDD2` were hash-checked; exact Server apphost was temporarily Medium under the user's authorization and restored/verified Low in `finally`. No process remained; ADB reported `device` afterward. No DACL/firewall/trust changes.
- These are automated physical E2E cases, not independent operator acceptance. TalkBack, native IME occlusion, nonzero safe-area, gesture-bar/rotation, two-device concurrency, second-network Wi-Fi reliability and loyalty manual UAT remain open.

## Earlier WLAN follow-up (2026-10-09, before the discovery fixes)

- APK identity verified with aapt: exact `com.beansandbills.pos.lane2e`, debuggable, arm64; harness safety contracts **8/8 PASS** (`remaining-physical-harness-contracts.trx`). Only the dedicated APK was installed/updated; no clear/uninstall/business package access.
- Discovery-based single-client selection **0/3 PASS, 3 failed, 0 skipped** ([TRX](../../tests/Pos.E2E.Tests/TestResults/remaining-physical-android-wifi.trx)): timeout waiting for discovered Server; pairing, cash/recovery and permission assertions not reached. Private host text in failure logs was redacted without changing counters/outcomes, and future discovery timeout diagnostics omit the endpoint.
- Separate [manual-endpoint diagnostic](../../tests/Pos.E2E.Tests/WebViewPhysicalAndroidWifiDiagnosticTests.cs) **1/1 PASS** ([TRX](../../tests/Pos.E2E.Tests/TestResults/remaining-physical-wifi-manual-endpoint-diagnostic.trx)): existing endpoint UI → one-tap request → Server approval → login → one cash order/ledger → no Client database. Uses `wifi`, verifies Android route `wlan0` and no reverse tunnel. No broadcast-discovery pass or full original scenario pass is inferred.
- Exact final Server apphost/DLL hashes were checked before each launch. User explicitly authorized this physical test session's temporary Low→Medium→Low; Server label restored/verified Low, no DACL/firewall/trust changes. Host's existing rule allows exact executable TCP/UDP; lack of discovery is under investigation, not proven network isolation or product root cause.
- New diagnostic changes tests only, no production configuration/schema/package identity behavior. Manual WiFi/recovery, multi-client concurrency, keyboard/safe-area and signed deployment remain open.

## Historical result on the connected device (2026-10-08, USB transport)

`FullyQualifiedName~WebViewPhysicalAndroidLanTests`, `POS_RUN_WEBVIEW_E2E=1`,
`POS_E2E_ANDROID_TRANSPORT=usb-reverse`, APK `com.beansandbills.pos.lane2e` (debuggable, arm64-v8a, install `-r`),
rebuilt from the final source after the Server-priced bill and manual-discount settlement gates, including the coupon/promotion fail-closed preparation guard: **3 passed, 1 skipped, 0 failed**,
[TRX](../../tests/Pos.E2E.Tests/TestResults/physical-android-final-current.trx). This supersedes earlier 3/1/0 runs from pre-projection source; counts remain unchanged.

- **PASS** `Pair_login_cash_restart_and_server_outage_recovery_device1`: real one-tap request → operator approval in the
  Windows UI → wrong password stays on login with zero orders → valid login → exact cash sale committed Server-side →
  force-stop/relaunch keeps the enrolment and does not duplicate the sale → with the Server process stopped the device
  **fails closed** (bills/authorization cannot refresh, so it lands on the access-denied page or the sales load error)
  and commits no offline order and no local database → Server restart keeps the existing pin → a second cash sale
  succeeds with a distinct order code and both remain one authoritative record.
- **PASS** `Discovery_selection_disabled_shop_operator_denial_and_retry_device1`: shop switch off refuses the request
  with an explicit alert and the Server shows no prompt; switch on produces an identifiable request; operator denial
  enrols nothing and leaves the device unauthenticated; retry after the bounded debounce is approved and logs in.
- **PASS** `Permission_denial_cannot_write_orders_or_cash_device1`: a synthetic account with an empty permission role
  logs in but every operational route is denied; zero orders, zero cash-sale movements, no local database.
- **SKIP** `Multiple_physical_clients_commit_independently_and_server_UI_observes_each_once`: only one physical serial
  is connected, and the case refuses to run with fewer than two. This is a skip, never a pass.

Four harness defects were found and fixed while producing this result (all test-side; no product invariant was
violated): the "no local database" check counted Chromium's own
`app_webview/Default/declarative_performance_observer.db` as a POS database (the client in fact had no `pos.db3`); the
managed role/user save passed the literal username `admin-e2e` where an authorization **user id** is required; the
soft keyboard left open by a previous step kept the WebView resizing so the repair trigger never satisfied
Playwright's stability check; and SQLite `Busy`/`Locked` contention with the live Server process during synthetic
seeding needed a bounded retry. Two Vietnamese literals in the device scenario file were also double-encoded and were
repaired (see the encoding trap in `MEMORY.md`).

Still **NOT RUN** and not implied by the above: real WiFi discovery and pairing between two physical machines, a second
physical device for the concurrency case, hardware PayOS/EDC/printer, TalkBack, signed packages, low-memory/process
death, and independent manual UAT.

## Transport evidence

WiFi mode binds the owned Server to the supplied actual host address. No reverse rule is created; any matching existing reverse rule fails acceptance. Android `ip route get <Server>` must identify a `wlan*`/`wifi*` interface. Artifacts retain the interface name but redact addresses. USB is used for adb control/CDP forwarding only in this mode; the app's HTTPS connection is over WLAN. Confirm the intended SSID/network with the hardware owner; the route check is not an SSID or radio-quality audit.

Fallback is explicit:

```powershell
$env:POS_E2E_ANDROID_TRANSPORT = 'usb-reverse'
```

The fixture binds loopback and creates/removes only its own per-device random-port reverse rule. Every artifact states **USB transport via adb reverse; NOT physical WiFi proof**. A USB green run cannot satisfy WiFi acceptance. CDP always forwards only the lane2e PID's `webview_devtools_remote_<pid>` socket with Playwright `NoDefaults=true`; it does not attach to production/navuat pages or launch a substitute browser.

## Automated acceptance matrix

| Scenario | Required checks |
| --- | --- |
| Every selected physical device: happy path/persistence/recovery | Real one-tap request → operator approval in Windows UI → wrong password remains on login/no orders → valid login → zero cash tender disabled → exact cash paid → Server order/payment session/bill/one cash movement/immutable settlement receipt/audit history → no Client SQLite → real force-stop/relogin retains enrollment and counts → owned Server stopped produces real unavailable sales UI/no offline order/local DB → Server+Client restart retain pin → another cash sale succeeds without duplicating first. |
| Every selected device: invalid/disabled/refused/retry | Invalid public/non-HTTPS endpoint marks field invalid/no prompt; Server pairing switch off refuses/no prompt; switch on produces identifiable request/busy disabled; operator denial cannot enroll/login; bounded retry followed by approval succeeds, no orders. |
| Every selected device: permission denial | Active synthetic account with empty custom permission role/open shift; login then sales route is denied; zero orders and zero cash-sale movements; no SQLite. |
| ≥2 physical devices: concurrency/downstream/persistence | Every selected device paired individually, independent actors/open shifts; overlapping real shared-page cash checkouts; distinct order codes and one authoritative receipt/movement each; Windows history UI shows each order; all devices force-stop/relogin; counts unchanged/no Client DB. Single-device run explicitly skips this case. |

No Blazor `NetworkIdle` waits. Waits target DOM/URL/actionability or bounded native readiness. Every successful flow checks hidden Blazor error UI and accumulated renderer exceptions. Debounce delay in retry mirrors the Server's documented minimum interval, not a rendering wait.

## Evidence, privacy and cleanup

TRX attachments include masked WebView screenshots, APK SHA-256, model/Android version, redacted device identity, transport/interface label, browser event types and PID-scoped warning/error logcat metadata. Console/exception/logcat **message bodies are discarded entirely**, not trusted to a token regex. Inputs/textareas/pairing identity/OTP are masked. No raw HTML, HTTP headers/bodies, credentials, SecureStorage, remote customer data, APK endpoint/pin dumps, whole-device screencaps or Playwright traces/HAR are exported. All business data is synthetic. Review even masked artifacts before sharing; do not capture another app/native notification surface.

Evidence folders are under the runner's `physical-android-artifacts` and existing WebView artifact roots. Keep failed and successful evidence with TRX. Retain the dedicated installation and enrollment for inspection; fixture disposal stops only lane2e and the owned Windows process, removes only owned forward/reverse rules, and never deletes installed-package data. Optional native taps require physical screenshot calibration by the operator; CSS rectangles/status-bar offsets are not guessed. Whole-device capture is intentionally excluded because it cannot safely redact notifications/other apps.

If cleanup reports device offline, parent verifies/removes only the owned debug forwards/reverse port and force-stops only lane2e after reconnection. Never use broad `adb forward --remove-all`, `adb reverse --remove-all`, kill-server, bulk force-stop or package-manager cleanup.

## Hardware/manual follow-up and limitations

Automated-only baseline is not a complete release sign-off for every feature. Hardware owner must additionally verify true WLAN disconnect/reconnect, poor RF/roaming, device sleep/wake, low memory/process death, soft keyboard, native touch calibration, TalkBack, camera/permission denial, printer/terminal hardware and training/UAT. These are **NOT RUN**, not inferred from Server-process outage or CDP clicks. Unknown committed-payment/lost-reply recovery, table contention, revocation/pin change, inventory/report breadth and QR/EDC hardware need their own scoped feature scenarios using this reusable fixture plus existing focused LAN suites; this baseline does not falsely claim them. Deployment/backup/schema impact: no production change. Operator guide impact: no production UI change. Canonical configuration impact: no production variable added. Production package/data retention: untouched. Manual independent dry-run required before GA.
