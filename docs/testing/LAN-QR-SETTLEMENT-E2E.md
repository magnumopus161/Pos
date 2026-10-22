# QR settlement / receipt — real-app E2E gate

Owner: Development / Product QA. App Development, schema 1, LAN protocol 2.
Last updated: 2026-10-08. **Status: synthetic provider + shared Client/Server UI workflows have focused Windows automation; real PayOS/EDC provider, WiFi, ≥2 physical devices, payment hardware and manual/signed-release acceptance remain NOT RUN.**

## Historical 2026-10-08 evidence and remaining acceptance

- The pre-Round48 Windows Server/Client preparation + coupon refusal + manual discount + Server-rule repricing + customer/routing bill run passed **17/17** (`../../tests/Pos.E2E.Tests/TestResults/final-prepare-and-bill-e2e.trx`). Wider affected payment categories were **72/73**, with one QR invalid-boundary socket reset; that scenario passed **2/2** alone (`../../tests/Pos.E2E.Tests/TestResults/pricing-and-payment-final.trx`, `../../tests/Pos.E2E.Tests/TestResults/qr-boundary-isolated-reprice.trx`). Round48 later changed the Debug `--e2e-data` startup path, so current-source Server/Client Windows E2E retest is required; the Round49 2/2 result covers Local UI only.
- Current physical Android arm64 APK + real Server, vivo V2134 via USB `adb reverse`: **3 PASS / 1 SKIP** (`../../tests/Pos.E2E.Tests/TestResults/physical-android-final-current.trx`). The skipped ≥2-device case is not multi-device evidence.
- Production PayOS/EDC, printer/drawer, WiFi across physical devices, manual cashier UAT, signed package, independent restore/rollback and release sign-off are not verified. See [current shared-page parity and limits](LAN-SHARED-UI-PARITY.md), [LAN bill acceptance checklist](LAN-DRAFT-BILL.md), and [physical Android guide](LAN-PHYSICAL-ANDROID.md).

## Historical 2026-10-03 execution and direct product correction


[Current same-artifact complete TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-current-artifacts-and-downstream.trx#L204): **31executed /31passed /0failed /0skipped**. Exactly25QR settlement/receipt +cashsafe/lostreplyrestart2 +EDCsafe/split/lostreplyrestart3 +unenrolledClientcontrol1. Matching fresh native roles include both canonical titlebar JS/CSS; per-QR fixture asserts actual stylesheet rules loaded in both WebViews. QR isolated pool cleanup emitted no pending warning; five existing cash/EDC scenarios still left testprofile cleanup pending due test-owned SQLite handles, not customer data. No aggregation of historical partial passes required for this gate.

**Historical direct user correction (2026-10-03):** At that point the separate `LanClientSales` prototype did not meet the requested parity. That prototype was later removed; Client and Server now use the shared sales/checkout pages. Current status and limits are in [LAN-SHARED-UI-PARITY](LAN-SHARED-UI-PARITY.md). Synthetic QR/EDC/split and cross-register bill workflows have focused current Windows coverage; live provider, SecureStorage recovery UAT, WiFi and physical hardware remain unaccepted.

## Latest full confirmation / remaining work

[Full25confirmation TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-settlement-25-confirmation.trx): **25executed /24passed /1failed /0skipped**, happy/lostreply+reports nowPASS. Remainingconcurrentchangedintentcase failed beforeQRoperation atClientKhóabuttonactionability15seconds; bothscreenshots timedout but browserlogs retained. PassiveIPCtrace showsAttachToDocument beforeRenderBatch in this failure, no missingrendererexception: do NOT generalize earlier forcedLoginreloadhypothesis as provenrootcause. Added boundedexplicitenabled30secondwait beforeclick; not forceclick/retry/removals of assertions. Latest **3/3passed** on freshmatchingJS+CSSrolepublish, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-js-css-readiness-and-reports.trx): concurrentchangedintent + happy/lostreply report/restart complete; bothnativepagesassert realcanonicalCSSstylesheet/rules loaded. Fixtureclosebothownpools now produced no pendingcleanup log. This3casefollowup does not replace finalfull25 reexecution on currentartifacts; broadcurrentcash/EDC/control sameartifactrerun also stillneeded.

Reviewofpublishedassetalsofoundroot `titlebar.css` missing; hoststylesheet now uses canonicalRCLnamespace too. Extendedfastassetguard+Clientsales/rolecontractgroup **104/104passed**, [TRX](../../tests/Pos.App.Tests/TestResults/lan-qr-titlebar-css-and-client-guards.trx). FreshmatchingJS+CSSrolepublish/rebuild succeeded0warnings/errors and sameexplicitlyauthorized4testEXElabelrepair verified; currentlabelrestore snapshot documented. Newartifactboundary and25case source needreexecution; neither24/25run nor accumulatedindividualPASS erasescurrentfailure.

Cleanupsource nowcloses BOTHdefaultandReadWrite/Create/SharedCache SQLitepools for thissingleisolatedfixture afternativeServerstop. PriorCloseAsync(default)onlydidnotreleaseSharedCacheconnections; pendingdisposaldirs appeared in oldruns. Neverresetglobalpools/deleteproductiondata. [NextproductionQRslice constraints](../../_bmad-output/specs/spec-pos-lan-multidevice/QR-PRODUCTION-NEXT-SLICE.md) remain design-only, failclosedproductioncapabilities unchanged.

## Actual complete-feature run / follow-up

[Full25 QR + nativecash/restart/control TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-and-payment-downstream.trx): **28executed /24passed /4failed /0skipped**. QR **22/25passed**, two cash/restartcasespassed. Failures:

1. UnenrolledClientcontrol picked default development binary rather than freshpublishedClient (POS_E2E_APP_PATH omitted); corrected environment for follow-up.
2. Disablednewcreationcase failed beforeQRfixture atClientlogin with WebViewRenderCompleted `no browser renderer with ID3`; retainedlogs/screenshots identify renderer/document-lifecycle error, notcertimport. Forceddocumentnavigation afterLogin is a source-backed hypothesis, NOT provedcause. Passive lifecycle/allowlistedIPCtype-only trace added; no token/renderpayload logging, no navigationinterception/delay/retry/productauthchange.
3. Happy/lostreplycases reached committedsingleorder/bill/table/receipt+Clientvisibility+orders/history, but final dailyreportmetric notfound while oldhistoryscreen remained. Added positive reportheading readiness30seconds rather than derivingreportstate from oldpage; reportassertions notremoved. Follow-up verifies actualnavigation.

AffectedEDC3cases were accidentally omitted from firstfilter (`Windows_checkout_edc_and_split_commit_once_and_restart_recovers` is actualname, not `Windows_client_checkout`); correctedfollow-up includesall3, plus3failedQR+correctClientcontrol, total7cases. Testcleanup closes only its own SQLitepool afternativeServerstop beforeprofiledelete; priorrunleftisolatedpendingdirectories, no productionprofile/globalpool reset. Sourcebuild0warnings/errors. Follow-up **7/7passed/0skipped**, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-report-recovery-and-edc-followup.trx): correctedpublishedClientcontrol, EDC/chia3cases, disablednewcreation andhappy/lostreplywithallreportmetrics. Rendererfailuredidnotrecur; this is not proof ofhypothesizedrootcausefix. Finalall25confirmationlaunched separately, stillpending. Reviewalsofoundpublishedtitlebar.css onlyunderRCLnamespace; sourcehostlinknowcorrected sameway, fastguardextended, NOTYETrepublished into runningroleartifacts. Currentrun validatesJS/QRbehavior, notnewCSSassetfix.

## Current continuation (supersedes historical startup blocker below)

- Direct user explicitly authorized Medium integrity on exact4testEXEs with snapshot/restore and then one-process repair-script execution-policy exception. DACL/owner/group unchanged; production crypto/TLS/pin unchanged. [Authorization scope and recovery evidence](LAN-QR-CERTIFICATE-ENVIRONMENT.md). Fresh role republish reintroduces Low labels; only sameauthorizedtargets were repaired again with a fresh snapshot.
- HTTPS ran real requests: first26/66passed, remainingfixture assumed no cashledger although legitimate OpeningCash exists; fixed by capturing exact full ledger baseline. Secondrun **65/66passed**, lastfixture lacked workspaceEvents so optional workspace route wasn't mounted; fixture fixed, final rerun **67/67passed/0skipped**, including titlebar sourceguard: [final HTTPS TRX](../../tests/Pos.App.Tests/TestResults/lan-qr-https-final-contracts.trx). [Second-run TRX](../../tests/Pos.App.Tests/TestResults/lan-qr-https-cash-baseline-fixed.trx).
- NativeServer now passes certificate startup. ActualWebViewbootstrapdiagnostic proves `./titlebar.js` JSimport fails because freshpublishedRCLasset is under `_content/BlazorHybrid.TitleBarKit/titlebar.js`. Vendorcomponent corrected to its real RCLnamespace, no JSexception swallowing; new fast sourceguard passed; fresh actual Server+Client unfunded/funded-withoutcommit smoke **1/1passed**, [native TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-titlebar-publish-smoke.trx). Complete25+downstream running; a singlecase is not feature acceptance. [Diagnostic TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-bootstrap-dom-diagnostic.trx). Failurebrowserlogs/screenshots retained beforeprofilecleanup.
- Expanded [feature E2E source](../../tests/Pos.E2E.Tests/WebViewLanTwoDeviceTests.Qr.cs) now **25 cases**, builds0warnings/errors: original19 plus beforecommitdisconnect/sameintentretry, callerpre-cancellation, liveoriginalbearerclaimdowngrade onbothroutes, actualServerwrongpin, fundedwrongactor/newshift onbothroutes. Counts include preparation/settlement/schema withoutcreatingmissingledgers; exactcashbaseline includes opening1million; Clientpostcommit waits positively loaded/refreshednativeUI; try/finallycleanup capturesfailureevidence first. Concurrentchangedintent also proves secondvalidpreparation structurallyconflicts. No productionprovider/create/operatorUI/SecureStorage completion claim.
- Sharedshellassetfix broadens affectedE2E to nativeServer/Clientbootstrap, cash/EDC/order/restart/downstream/auth; fullunrelatedsuite isn't acceptance substitute. US01/25/33 remain RETEST REQUIRED, not restored byautomation.

**Root-cause checkpoint:** failing synthetic apphost runs Low Integrity RID4096; sameassembly via dotnet runs Medium RID8192 and key persistence/import succeeds. Workspace/native Server EXE have inherited Low mandatory labels. Existing DACL FullControl is insufficient; no product certificate flag change can make Low execution legitimately write protected Medium user key state. [Read-only evidence and authorized environment prerequisite](LAN-QR-CERTIFICATE-ENVIRONMENT.md). Earlier external PowerShell-run and unsigned-image hypotheses are superseded by this concrete MIC evidence; normal PowerShell alone does not remove a Low executable label.

The direct user requirement is mandatory: every newly implemented feature needs complete feature-level E2E in [Pos.E2E.Tests](../../tests/Pos.E2E.Tests/), following existing real Windows MAUI/WebView patterns. Unit/component/API tests do not complete a feature. Skipped, missing-role-binary or startup-blocked tests are NOT RUN/unverified, never PASS.

## Scope and safety

- New optional QR settlement and exact receipt boundary; not a completed QR product workflow.
- Real isolated Server and Client role binaries, actual pinned HTTPS, real SQLite, real WebView startup/login/workspace, Server/Client restart and persistent profile.
- Synthetic locked QR preparation/provider funding is initial fixture state only. **Settlement and receipt recovery must cross the actual Server HTTPS API**, never call the store commit directly from the test.
- No provider credentials, real money, live merchant or customer PII. Synthetic verified funding is not proof of a live provider lifecycle.
- QR creation/query/provider configuration binding/operator QR UI/SecureStorage intent-clear workflow are still unwired and must retain their own incomplete E2E gates. Passing this boundary cannot mark all QR Done.

## Required scenario matrix

| Area | Required assertion | Evidence status |
|---|---|---|
| Happy path | Explicit settlement commits exactly one authoritative order/session/bill Paid/table NeedsCleaning/receipt | Pending |
| Funding versus settlement | Unfunded settlement conflicts; merely funded session has no committed receipt/order | Pending |
| Lost response / restart | Commit occurs before lost reply; restart Server and Client; original intent receipt recovers same order without another commit | Pending |
| Retry / unavailable | Network failure and missing receipt stay unresolved; reconnect same pinned Server; no fresh intent or local success | Pending |
| Concurrency | Same intent is idempotent; competing/changed intent cannot produce a second order/receipt | Pending |
| Authorization | Anonymous/revoked/missing checkout permission denied; closed shift and expired/missing Sales/Tables denied; zero unauthorized effects | Pending |
| Exact ownership | Changed UUID/bill/revision/actor/shift cannot retrieve original committed receipt | Pending |
| Boundary / corrupt storage | Malformed/control-character/oversized input rejected; corrupt settlement result is not success or implicit auto-repair | Pending |
| Downstream effects | Order/history/report totals, bill/table ownership/revision, audit/events, no QR cash movement and no duplicates match Server | Pending |
| Client visibility | Other Client snapshot catches up, restart preserves authoritative results and creates no Client SQLite authority | Pending |
| Disabled state | Normal Debug/no-bootstrap launch does not mount optional settlement; QR operator capability remains unsupported | Pending |
| Cleanup | Retain unknown intents; dispose isolated profiles only after assertions/reconciliation, capture failure artifacts without PII | Pending |

## E2E-only activation

All new seams are compiled only under `DEBUG`; Release has no seam. The disposable native Server process must receive both `--e2e-bootstrap` and `--e2e-lan-qr-settlement`. The latter alone never mounts QR APIs. Existing bootstrap provides synthetic staff/open shift. Optional `--e2e-lan-drop-first-qr-settlement-response` delays only the first Applied reply **after commit** for five minutes (or until request cancellation); exact receipt and replay replies remain available. Defaults: disabled, no normal operator QR setting. Process restart is required; see [canonical configuration](../deployment/CONFIGURATION.md).

## Focused execution

Use fresh isolated role publishes, never stale checkout artifacts. Run fast changed tests first, then all feature E2E scenarios:

```powershell
$env:POS_RUN_WEBVIEW_E2E = '1'
$env:POS_E2E_LAN_SERVER_APP_PATH = Join-Path $PWD 'artifacts/qr_settlement_e2e/LanServer/Pos.App.exe'
$env:POS_E2E_LAN_CLIENT_APP_PATH = Join-Path $PWD 'artifacts/qr_settlement_e2e/LanClient/Pos.App.exe'
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'TestCategory=LanQrSettlement' --logger 'trx;LogFileName=lan-qr-settlement-webview.trx'
```

Broaden downstream selection for current cash/EDC lost-response/restart and workspace/auth flows because payment lifecycle/test bootstrap changed. Full unrelated WebView suite is not required by default, but record exact executed groups and deferred risks. Do not restore US-01/25/33 manual PASS from automated evidence.

## Current evidence / limitations

- Pre-E2E settlement/store/transport regressions: Core 132/132 and non-HTTPS App 124/124, [QR development gate](LAN-QR-PAYMENT.md).
- E2E-only activation/fault guard unit tests: 6/6, `lan-qr-e2e-bootstrap-app.trx`. Follow-up diagnostic helper + existing seam guards: **15/15**, [final TRX](../../tests/Pos.App.Tests/TestResults/lan-qr-e2e-diagnostic-guards-final.trx). Tests cover disabled/incomplete bootstrap, absolute disposable path requirement, nested exception redaction, nonthrowing write failure, no mutation of original exception, DEBUG-only registration without handling the crash, and rejecting spoofed `Exception.StackTrace` text. Actual frames are now obtained without source filenames; message/Data/provider payloads are never serialized.
- Fresh immutable Debug Server and Client publishes succeeded. [19 scenario source](../../tests/Pos.E2E.Tests/WebViewLanTwoDeviceTests.Qr.cs) builds with zero warnings/errors. Full opt-in run: **0 passed / 19 failed / 0 skipped**, all fail at native Server startup before QR assertions; [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-settlement-webview.trx). This remains INCOMPLETE, not a QR scenario PASS.
- Downstream existing cash control: 0/1, same native Server crash; [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-startup-cash-control.trx). Independent unenrolled Client startup/no-local-SQLite control: **1/1**, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-startup-client-control.trx). Other cash/EDC/restart downstream coverage remains unverified, not subsumed by Client control.
- Event Viewer identifies native `Microsoft.UI.Xaml.dll` crash `0xc000027b`. New DEBUG+bootstrap-only redacted stack capture confirms the actual exception is PFX import `CryptographicException 0x80090010` in `LanServerHost.LoadOrCreateCertificateAsync`, before route startup. It records only runtime/type/HResult/stack, no exception messages, credentials or provider payload; normal crash behavior is not swallowed. Runner retains this evidence as an attachment before disposing its test profile.
- Diagnostic-only output runtime pinning to installed 10.0.8 did not fix native Server startup (runtime identity verified10.0.8). Independent .NET10 synthetic import succeeds synchronously in some runs, fails with the same error after an async continuation; explicit UserKeySet does not help. Therefore a .NET patch regression is NOT established. No OS ACL or impersonation changes were made.
- Temporary EphemeralKeySet experiment passed import but HTTPS then failed with TLS unexpected EOF; it was **reverted**. Its grouped host/guard run was12 passed/45 failed ([TRX](../../tests/Pos.App.Tests/TestResults/lan-qr-https-memory-key.trx)), not HTTPS acceptance. Persisted PFX/DPAPI protection/certificate validation/pin remain unchanged.
- Independent read-only review found [.NET10 Windows loader](https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/X509Certificates/X509CertificateLoader.Windows.cs) changes both provider selection and persistence for EphemeralKeySet, so its success does not identify an ACL cause. Diagnostic-only preserved-provider import with normal Exportable/random key name failed0x80090010 both synchronously and after await, for RSA.Create (RSABCrypt) and explicit RSACng. DefaultKeySet/UserKeySet/PersistKeySet also failed. No loader limit/provider/algorithm change was adopted in product code.
- External desktop run was not performed; user subsequently asked the agent to self-run/diagnose. No external TRX exists. Role binaries have not changed; runner was rebuilt for one unsupported DLL-launch diagnostic, then that change was reverted and the supported EXE runner rebuilt successfully.
- New deterministic synthetic differential: same assembly/runtime10.0.11, samex64 crypto native DLL paths/versions, nonrestricted/non-AppContainer/non-elevated/non-UIAccess token and process DACL; unsigned apphostEXE fails persisted CNG key creation and both legacy/new PFX import0x80090010, while direct `dotnet assembly.dll` succeeds before AND after await. PowerShell Framework import also succeeds. This rules out the earlier async-only hypothesis; it correlates with process image/launch identity, NOT established signature causation. DOTNET_ROOT_X64 was the sole differing selected environment hash and setting it explicitly did not reproduce the failure in the successful launch.
- Read-only ACL checks show SYSTEM/currentuser full executable/ancestor access; no defect established. Defender ControlledFolderAccess reportsdisabled; no matching recent blocking events found. CodeIntegrity log is enabled but no matching events were returned. No permissions/AV/OS mitigation settings changed.
- Actual process shadow-stack policies differed (apphost0x105 versus dotnet0x100). A disposable synthetic-only CetCompat=false rebuild changed the actual policy to0x100 but **still failed CNG/import0x80090010**; CET is not a sufficient explanation. Default CetCompat=true was restored on the diagnostic. No POS project/property or machine-wide protection was changed. [Policy bit definitions](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-process_mitigation_user_shadow_stack_policy).
- Attempting the real Windows MAUI app through framework-dependent DLL launch failed native0xc000027b before retained startup-stack evidence; [diagnostic TRX0/1](../../tests/Pos.E2E.Tests/TestResults/lan-qr-dotnet-host-smoke.trx). MAUI DLL launch is not accepted/fallback deployment and its temporary runner support was reverted. NativeEXE E2E remains0/19; no TLS/profile/identity weakening adopted.
- Latest broad `git diff --check` fails on whitespace/line-ending changes throughout shared MEMORY.md (concurrently edited elsewhere); do not claim clean global diff or normalize unrelated history. E2E runner build completed0warnings/errors after reverting unsupported diagnostic.
- Earlier in-process HTTPS testhost still fails parent monitoring and PFX import before route startup. Output-only runtimeconfig/workspace Temp conditions are documented in the QR gate; they are not product settings. Real-app E2E must independently establish execution evidence, not inherit unit/host counts.
- Live PayOS, full Client QR UI/recovery, Android suspension, physical LAN, hardware, signed deployment, independent operator UAT and deployment rehearsal remain NOT RUN/open.

## Deployment / support impact

No customer config/secret/installer/schema/backup-format change. Existing QR ledgers remain in Server backup; Client SecureStorage is separate and must be retained. Test flags never activate production QR. Preserve original actor/shift/command/profile through unresolved results; do not collect again, mint another QR, impersonate another cashier, delete storage or repair ledger rows automatically. Operator/trainer guidance remains [payment reconciliation](../user/PAYMENTS-RECONCILIATION.md); support procedure remains [runbooks](../support/RUNBOOKS.md).
