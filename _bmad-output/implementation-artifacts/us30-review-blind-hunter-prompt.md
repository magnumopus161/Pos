Conduct a review of CONTENT.
Look for what's missing, not only what's wrong.
Find at least ten issues to fix or improve.
Output a Markdown list of findings only — no severity, priority, or ranking.
If the content is empty, stop and say so.
If you have zero findings, re-check and keep thinking; do not stop with an empty list.

CONTENT:
diff --git a/Pos.slnx b/Pos.slnx
index e6ab620..bb25c7b 100644
--- a/Pos.slnx
+++ b/Pos.slnx
@@ -11,6 +11,7 @@
     <Project Path="tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj" />
   </Folder>
   <Folder Name="/tools/">
+    <Project Path="tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj" />
     <Project Path="tools/Pos.ReleaseGate/Pos.ReleaseGate.csproj" />
     <Project Path="tools/Pos.UpgradeProbe/Pos.UpgradeProbe.csproj" />
   </Folder>
diff --git a/_bmad-output/feature-matrix.md b/_bmad-output/feature-matrix.md
index ea0edad..e802866 100644
--- a/_bmad-output/feature-matrix.md
+++ b/_bmad-output/feature-matrix.md
@@ -1,6 +1,6 @@
 # Feature Matrix — Planned vs Implemented

-_Last updated: 2026-09-08_
+_Last updated: 2026-09-09_

 ## Status legend

@@ -21,7 +21,7 @@ _Last updated: 2026-09-08_
 | 4 | P0-GATE conditional | US-19 Production e-invoice | In progress | SePay production-capable adapter, protected credential references, durable issue/status/correction and reconciliation UI are implemented and sandbox-tested; real tenant/provider/legal certification remains required |
 | 5 | P0-GATE | US-20 Installer/update/license + US-21 hardware/support | US-20 In progress / US-21 In progress | US-20 branded MSIX, stable data path, migration backup, signed update/license policy and fail-closed release scripts are implemented and software-tested; production certificate clean-machine upgrade evidence and physical device certification remain pending |
 | 6 | P0-GATE | US-22 release gate | In progress — NO-GO | Fail-closed automated gate is green; clean-candidate rerun and P0, security, rollback, native-DPI, physical-hardware, known-issue and final approvals remain required |
-| Continuous from now | P0-GATE | US-30 Documentation/UAT/configuration | Specified | Every Done/Partial feature has verified test, user, deployment/config and support documentation |
+| Continuous from now | P0-GATE | US-30 Documentation/UAT/configuration | In progress — NO-GO | Thirty manual guides, Vietnamese persona/training guides, canonical configuration coverage and fail-closed documentation drift checks are implemented; independent clean-machine/profile/database dry-run and sign-off remain required |
 | After gates | P1 | US-7–US-11 completion; US-23–US-27 | Done | Loyalty, inventory, reservations, contextual pricing, integrated reconciliation, onboarding and live promotions are implemented with focused evidence |
 | Last | P2 | US-12–US-14, US-28–US-29 | Done | Optional aggregate cloud sync, LAN self-order, delivery queue, mobile waiter and workforce operations do not weaken offline counter sales or security |

@@ -80,7 +80,7 @@ _Last updated: 2026-09-08_
 | Complete live coupon/promotion/loyalty lifecycle | FnB roadmap US-7 and US-27; CAP-27 | `_bmad-output/implementation-artifacts/fnb-us-27-live-loyalty-coupon-promotions.md`; live cart promotion/coupon/loyalty flows; SQLite reservation and reversal ledgers; focused Core/App/WebView tests | Done | Cashier coupon validation and idempotent reserve/release/consume, explained automatic promotion stacking, policy-approved loyalty redemption, immutable refund/void reversals, and PII-safe reporting are verified. Usage limits remain local-device only until synchronization exists. |
 | Mobile waiter over secure LAN | FnB roadmap US-28; CAP-28 | `_bmad-output/implementation-artifacts/fnb-us-28-mobile-waiter-lan.md`; `src/Pos.Core/WaiterOrdering.cs`; `src/Pos.Data/SqliteWaiterStore.cs`; `src/Pos.App/SelfOrderLanHost.cs`; `/self-orders`; `docs/user/MOBILE-WAITER.md`; `tests/Pos.Core.Tests/WaiterOrderingTests.cs`; `tests/Pos.E2E.Tests/WebViewWaiterTests.cs`; `TestResults/us28-lan-final.trx` | Done | Disabled-by-default HTTPS LAN client uses one-time pairing, hashed revocable eight-hour sessions tied to live employee roles, POS-authoritative menu/pricing/options, optimistic unpaid-bill revisions, atomic durable retry deduplication, kitchen baselines, device/actor audit, restart persistence and explicit offline/unknown handling. Focused evidence: 4 Core and 3 real WebView cases, zero failed/skipped. |
 | Attendance, scheduling and workforce reporting | FnB roadmap US-29; CAP-29 | `_bmad-output/implementation-artifacts/fnb-us-29-workforce-attendance.md`; `src/Pos.Core/Workforce.cs`; `src/Pos.Data/SqliteWorkforceStore.cs`; `/workforce`; focused Core/App/WebView tests | Done | Offline attendance is distinct from cashier work sessions; break/restart, overnight scheduling, overlap/swap, reasoned versioned correction, audit, retention, permissioned export and workforce operations reporting are implemented without payroll inference. |
-| Feature test guides, operator training and deployment/configuration documentation | FnB roadmap US-30; CAP-30; `documentation-plan.md` | Roadmap documentation contract created; target `docs/` deliverables not yet backfilled/verified | Specified | **Continuous P0-GATE.** Every feature needs manual UAT beyond E2E, Vietnamese operator/trainer guide, canonical UI/env/installer/config/secret catalog, install/update/rollback/backup/hardware/runbooks and clean-machine dry-run evidence. |
+| Feature test guides, operator training and deployment/configuration documentation | FnB roadmap US-30; CAP-30; `documentation-plan.md` | `_bmad-output/implementation-artifacts/spec-fnb-us-30-documentation-uat-enablement.md`; `docs/testing/features/US-01-*.md`–`US-30-*.md`; six persona/training guides; `docs/deployment/CONFIGURATION.md`; `src/Pos.Core/DocumentationQuality.cs`; `tools/Pos.DocumentationGate`; `scripts/test-documentation.ps1`; release-gate integration; `DocumentationQualityTests.cs` | In progress — NO-GO | **Continuous P0-GATE.** Thirty executable UAT guides, Vietnamese role training, canonical environment/config coverage and deterministic drift evidence are backfilled. A non-author still must dry-run deployment/customer instructions on a clean machine/profile/database and sign go-live evidence; external provider/hardware gates remain independent. |

 ## Implementation artifact summary

diff --git a/docs/README.md b/docs/README.md
index cd8d22f..c73f34a 100644
--- a/docs/README.md
+++ b/docs/README.md
@@ -1,18 +1,52 @@
 # Beans & Bills POS documentation

-**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Product Operations · **Last reviewed:** 2026-09-07
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last reviewed:** 2026-09-09

-## Canonical guides
+Đây là mục lục canonical. Automated pass không thay thế manual UAT, clean-machine rehearsal, provider approval hoặc physical-hardware certification.

-- [Manager guide](user/MANAGER-GUIDE.md)
-- [US-21 manual test](testing/features/US-21-HARDWARE-SUPPORT.md)
-- [Windows installation](deployment/INSTALL-WINDOWS.md)
-- [Configuration catalog](deployment/CONFIGURATION.md)
-- [Update and rollback](deployment/UPDATE-ROLLBACK.md)
-- [Backup and restore](deployment/BACKUP-RESTORE.md)
+## Hướng dẫn theo vai trò
+
+- [Thu ngân](user/CASHIER-GUIDE.md)
+- [Phục vụ](user/SERVICE-GUIDE.md)
+- [Bar/Bếp](user/KITCHEN-GUIDE.md)
+- [Quản lý](user/MANAGER-GUIDE.md)
+- [Chủ cửa hàng](user/OWNER-GUIDE.md)
+- [Đào tạo và bàn giao](user/TRAINING-AND-HANDOVER.md)
+
+## Hướng dẫn tính năng chuyên biệt
+
+- [Đặt bàn, waitlist và tiền cọc](user/RESERVATIONS-WAITLIST-DEPOSITS.md)
+- [Dashboard từ xa](user/REMOTE-DASHBOARD.md)
+- [QR tự gọi món](user/TABLE-QR-SELF-ORDER.md)
+- [Mobile waiter](user/MOBILE-WAITER.md)
+- [Thanh toán và đối soát](user/PAYMENTS-RECONCILIATION.md)
+- [SePay eInvoice](user/SEPAY-EINVOICE.md)
+- [Nhân sự/chấm công](user/WORKFORCE-ATTENDANCE.md)
+
+## Kiểm thử
+
+- [Quy trình manual UAT](testing/README.md)
+- [US-01 đến US-30](testing/features/)
+- [Automated WebView coverage](../tests/Pos.E2E.Tests/COVERAGE.md)
+
+## Triển khai và cấu hình
+
+- [Cài Windows](deployment/INSTALL-WINDOWS.md)
+- [Configuration catalog — nguồn sự thật duy nhất](deployment/CONFIGURATION.md)
+- [Update và rollback](deployment/UPDATE-ROLLBACK.md)
+- [Backup và restore](deployment/BACKUP-RESTORE.md)
 - [Hardware compatibility](deployment/HARDWARE-COMPATIBILITY.md)
 - [Go-live checklist](deployment/GO-LIVE-CHECKLIST.md)
-- [Support runbooks](support/RUNBOOKS.md)
+- [Rollback rehearsal](deployment/ROLLBACK-REHEARSAL.md)
+
+## Support và release
+
+- [Runbooks](support/RUNBOOKS.md)
 - [Diagnostic bundle](support/DIAGNOSTIC-BUNDLE.md)
+- [Release checklist](release/RELEASE-CHECKLIST.md)
+- [Known issues](release/KNOWN-ISSUES.md)
+- [Security review](release/SECURITY-REVIEW.md)
+
+## Documentation gate

-A passing automated test does not certify physical hardware. Certification requires the signed onsite evidence described in the compatibility matrix and go-live checklist.
+Chạy `powershell -File scripts/test-documentation.ps1`. Gate fail khi thiếu guide/section/link, literal environment key chưa được catalog, hoặc có secret assignment đáng ngờ. Evidence nằm tại `artifacts/documentation-gate/` và là điều kiện bắt buộc của release gate. US-30 vẫn **In progress / No-Go** cho tới khi người độc lập dry-run trên máy/profile/database sạch và ký checklist.
diff --git a/docs/deployment/BACKUP-RESTORE.md b/docs/deployment/BACKUP-RESTORE.md
index 5500d03..0d20ae7 100644
--- a/docs/deployment/BACKUP-RESTORE.md
+++ b/docs/deployment/BACKUP-RESTORE.md
@@ -1,7 +1,40 @@
 # Backup and restore

-**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-07
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-09

-Use **Sao lưu dữ liệu** with the required permission. Create backups before updates or device deployment, validate package checksum/readability, protect the destination, and periodically restore into a clean test profile. Never overwrite live data without the confirmation workflow and a safety backup.
+## Backup policy

-US-21 does not change the database or backup format. Support logs and exported diagnostic ZIPs are operational artifacts, not business backup content; retain or delete them under support/privacy policy. After restore verify app/schema compatibility, administrator login, latest order/payment/report, one device probe and a fresh backup. RPO/RTO are not yet contractually defined and must be agreed before GA.
+Use **Sao lưu dữ liệu** with authorized `SettingsManage` access. Create a backup before update, migration, restore, device deployment or high-risk configuration. Scheduled/manual backups include the SQLite snapshot and allowed assets/config; support logs and diagnostic ZIPs are operational evidence, not business backup content.
+
+Store packages on an approved protected destination separate from the workstation. The product does not define contractual retention, RPO or RTO yet; record the shop-approved schedule and retention in the go-live evidence rather than inventing values.
+
+## Create and verify
+
+1. Confirm no payment is `AwaitingPayment`, `PartiallyPaid`, `Pending` or `Unknown` and sufficient destination/free disk exists.
+2. Create the backup and record app/schema version, operator, UTC/local timestamp, path and package checksum.
+3. Use the product verification action; require readable manifest, exact sizes/checksums and SQLite `integrity_check=ok`.
+4. Copy to the protected destination and verify again. A copied file that was not verified is not a usable backup.
+5. Periodically restore the package into a clean test profile and complete the post-restore checks below.
+
+## Restore on same or new machine
+
+1. Stop sales, preserve the current data directory and confirm the package schema is not newer than the app supports.
+2. Launch under the intended Windows account; DPAPI-protected license/update state is account-bound and may require authorized re-provisioning.
+3. Select the verified package. The app creates a safety backup and stages restore for startup.
+4. Restart once. If application fails, the restore coordinator rolls back database/assets to the safety backup; do not delete staged/safety files manually.
+5. Verify administrator login, active/closed shifts, latest paid order/payment, customer masking, cash/report totals, inventory/loyalty ledgers, configured provider states and one safe device preview/probe.
+6. Create and verify a fresh post-restore backup before reopening sales.
+
+## Failure and disaster exercise
+
+For checksum, compatibility, integrity, disk-full, interrupted staging or startup failure: stop, retain original/package/safety backup and redacted diagnostics, and follow [RUNBOOKS.md](../support/RUNBOOKS.md). Never edit SQLite, remove WAL/journal files, blind-downgrade schema, or repeatedly apply the same uncertain restore.
+
+A non-author must rehearse backup/change/restore on a clean profile/database and record elapsed time; observed timing informs future RPO/RTO decisions but is not a guarantee.
+
+## Evidence
+
+| Tester | Date/time | App/schema/commit | Source/destination | Checksum/integrity | Restore profile | Post-check | Evidence |
+|---|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+**Impact review:** documentation/gate changes do not alter backup format or schema. Existing protected data, update/license account binding and provider secrets still require their documented provisioning rules.
diff --git a/docs/deployment/CONFIGURATION.md b/docs/deployment/CONFIGURATION.md
index af83bc6..39ad65a 100644
--- a/docs/deployment/CONFIGURATION.md
+++ b/docs/deployment/CONFIGURATION.md
@@ -45,6 +45,27 @@ This is the canonical source for runtime configuration. Never place production c
 | `POS_RUN_WEBVIEW_E2E` | Environment, test only | Permit real WebView tests | `1` to run | unset | WebView evidence | Test process | No | Test process | `1` | Unset tests are skipped and not passing evidence | Existing |
 | `POS_E2E_SEPAY` | Environment, DEBUG child process only | Deterministic SePay simulation for real WebView tests | `matched`, `missing`, `mismatch`, `duplicate`, `unavailable` | unset | US-25 E2E only | Test process | No | Test process | `matched` | Compiled out of Release; never use as merchant evidence | US-25 |
 | `POS_E2E_CLOUD_PATH` | Environment, test only | Override Pos.Cloud DLL used by US-12 E2E | Existing file path | Debug then Release build fallback | Custom E2E artifact layout | Test process | No | Test process | `C:\build\Pos.Cloud.dll` | Missing file fails the test before launch | US-12 |
+| `POS_E2E_APP_PATH` | Environment, test only | Select the desktop executable driven by WebView E2E | Existing `.exe` path | Standard Debug output | Custom E2E artifact layout | Test process | Restricted path | Test process | `C:\build\Pos.App.exe` | Missing file fails before launch; never points at a production profile | Existing |
+| `POS_WAITER_ENABLED` | Environment | Enable authenticated mobile-waiter endpoints on the LAN host | `1` enables; other/unset disables | unset / disabled | US-28 mobile waiter | Machine | No | Yes | `1` | Disabled endpoint fails closed without weakening QR guest isolation | US-28 |
+| `POS_WAITER_CERT_PATH` | Environment | X.509 server certificate for waiter HTTPS | Readable PFX path with valid certificate/private key | unset | Waiter enabled outside approved loopback debug mode | Machine | Restricted path | Yes | `C:\ProgramData\BeansAndBills\certs\waiter.pfx` | Missing/invalid certificate prevents waiter host startup | US-28 |
+| `POS_WAITER_CERT_PASSWORD` | Environment / OS secret store | Password for waiter PFX | Secret string injected outside repository | unset | Encrypted waiter PFX requires password | Machine | Yes | Yes | `<secret-store-value>` | Missing/wrong value prevents certificate loading; never log or document the value | US-28 |
+| `POS_WAITER_ALLOW_INSECURE_LOOPBACK` | Environment, DEBUG/E2E only | Explicitly permit HTTP waiter traffic only on loopback | `1` enables in eligible build; other/unset disables | unset / disabled | Controlled local automated testing only | Test process | No | Yes | `1` | Remote plaintext remains rejected; never enable for deployment | US-28 |
+| `POS_RELEASE_CHANNEL` | Environment | Initial desktop update channel | `Pilot` or `Stable` | `Stable` | Distribution/update service | Machine | No | Yes | `Stable` | Invalid value falls back to Stable; persisted UI setting applies afterward | US-20 |
+| `POS_UPDATE_MANIFEST_URI` | Environment | Initial signed update-envelope endpoint | Absolute HTTPS URI | empty | Automated update checking | Machine | Restricted endpoint | Yes | `https://updates.example.test/stable.json` | Empty disables checking; HTTP/redirect to HTTP and oversized payload fail closed | US-20 |
+| `POS_UPDATE_PUBLIC_KEY_PEM` | Environment / protected deployment file | Deployed P-256 verifier public key or certificate PEM for update envelopes | P-256 ECDSA public key or X.509 certificate PEM | unset | Signed update checking/download | Machine | Integrity-sensitive public material | Yes | `<deployed-verifier-certificate-pem>` | Missing, malformed, non-P-256, mismatched or invalid signature fails closed | US-20 |
+| `POS_LICENSE_PUBLIC_KEY_PEM` | Environment / protected deployment file | Deployed P-256 verifier public key or certificate PEM for licenses | P-256 ECDSA public key or X.509 certificate PEM | unset | Signed license import/evaluation | Machine | Integrity-sensitive public material | Yes | `<deployed-license-verifier-pem>` | Missing or invalid verifier/license fails closed; trial policy remains protected locally | US-20 |
+| `POS_SIGNING_CERTIFICATE_PATH` | Release-runner environment | Code-signing PFX used to build MSIX | Existing protected PFX path | unset | Signed Windows package build | Release runner | Yes: path to protected material | New process | `D:\release-secrets\code-signing.pfx` | Missing/invalid/wrong publisher or EKU fails package build | US-20 |
+| `POS_SIGNING_CERTIFICATE_PASSWORD` | Release-runner secret store | Unlock code-signing PFX | Secret | unset | Signing PFX requires password | Release runner | Yes | New process | `<secret-store-value>` | Missing/wrong value fails build; never pass as a logged argument | US-20 |
+| `POS_UPDATE_SIGNING_CERTIFICATE_PATH` | Release-runner environment | ECDSA P-256 PFX used to sign update envelope | Existing protected PFX path | unset | Signed update-manifest build | Release runner | Yes: path to protected material | New process | `D:\release-secrets\update-signing.pfx` | Missing/non-P-256/mismatched verifier fails build | US-20 |
+| `POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD` | Release-runner secret store | Unlock update-signing PFX | Secret | unset | Signing PFX requires password | Release runner | Yes | New process | `<secret-store-value>` | Missing/wrong value fails build; never log | US-20 |
+| `POS_UPDATE_PACKAGE_URI` | Release-runner environment | Final HTTPS package URI embedded in signed manifest | Absolute HTTPS URI | unset | Release gate builds update manifest | Release candidate | Restricted endpoint | New process | `https://updates.example.test/pos.msix` | Missing/non-HTTPS prevents signed-manifest evidence | US-20 |
+| `POS_OLD_MSIX_PATH` | Release-runner environment | Trusted prior package for clean upgrade rehearsal | Existing signed MSIX path | unset | Install/upgrade/retention evidence | Release runner | Restricted path | New process | `D:\releases\previous.msix` | Missing/invalid signature keeps evidence Missing/Failed | US-20 |
+| `POS_RUN_E2E` | Environment, test only | Permit native Appium/WinAppDriver E2E | `1` enables | unset / disabled | Native UI test execution | Test process | No | Test process | `1` | Unset is skipped and not passing evidence | Existing |
+| `POS_APPIUM_URL` | Environment, test only | Appium server endpoint | Loopback HTTP URI | `http://127.0.0.1:4723` | Custom Appium endpoint | Test process | No | Test process | `http://127.0.0.1:4723` | Unreachable endpoint fails test setup | Existing |
+| `POS_WAD_URL` | Environment, test only | WinAppDriver endpoint | Loopback HTTP URI | `http://127.0.0.1:4723` | Native Windows automation | Test process | No | Test process | `http://127.0.0.1:4723` | Remote/unreachable endpoint is not release evidence | Existing |
+| `POS_CAPTURE_UI_SCREENSHOTS` | Environment, test only | Enable native screenshot capture | `1` enables | unset / disabled | Approved visual evidence run | Test process | Screenshot may contain test data | Test process | `1` | Use synthetic data and inspect/redact before retention | Existing |
+| `POS_E2E_SCREENSHOT_DIR` | Environment, test only | Native E2E screenshot output | Writable directory | test artifact directory | Custom artifact location | Test process | Restricted path | Test process | `C:\build\screenshots` | Unwritable path fails capture | Existing |
+| `POS_E2E_STEP_DELAY_MS` | Environment, test only | Slow native E2E actions for observation | Nonnegative integer milliseconds | `0` | Debugging native automation | Test process | No | Test process | `250` | Invalid value uses script behavior; do not use delayed run as performance evidence | Existing |

 US-12 deployment: publish `src/Pos.Cloud`, terminate public traffic with trusted HTTPS, restrict file permissions on `POS_CLOUD_DATA_DIR`, inject secrets through the deployment secret mechanism, back up the cloud SQLite file consistently, and monitor `/health` plus stale dashboard state. Do not expose the service over plain remote HTTP. The current SQLite projection is single-instance; multi-node storage requires a separately approved architecture change. POS backup/restore includes its local settings/outbox because both are in `pos.db3`; restoring may replay events, which cloud event IDs handle idempotently.

diff --git a/docs/deployment/GO-LIVE-CHECKLIST.md b/docs/deployment/GO-LIVE-CHECKLIST.md
index 36e9a53..460765a 100644
--- a/docs/deployment/GO-LIVE-CHECKLIST.md
+++ b/docs/deployment/GO-LIVE-CHECKLIST.md
@@ -4,13 +4,21 @@

 Record pass/fail, tester, timestamp and evidence for every applicable item. A person other than the feature author must dry-run this checklist on a clean machine/profile/database before General Availability.

+## Independent clean-machine dry-run
+
+- [ ] Tester is not the author of the feature or documentation change.
+- [ ] Start with a clean Windows profile and clean database; record Windows build, WebView2, app/package identity, schema and commit.
+- [ ] Follow only `docs/README.md` links; record unclear, missing or incorrect steps as issues rather than using author knowledge.
+- [ ] Run `scripts/test-documentation.ps1` and attach `documentation-evidence.json`; automated pass does not sign this section.
+
 ## Preflight

 - [ ] Confirm supported Windows/runtime/WebView prerequisites, signed artifact identity and checksum.
 - [ ] Confirm data/log/backup paths, write permissions, free disk space and approved firewall rules.
 - [ ] Create and validate a backup; confirm no payment is in progress.
 - [ ] Configure seller/tax/VAT, menu/options/combos, users/permissions, shifts and payment methods.
-- [ ] Configure invoice/provider and inventory toggles where applicable; no real secret appears in screenshots.
+- [ ] Configure invoice/provider, cloud/QR/waiter and inventory toggles where applicable using only `CONFIGURATION.md`; no real secret appears in screenshots.
+- [ ] Run applicable US-01–US-30 manual guides and record Pass/Fail/Blocked; skipped applicable scenarios block Go.

 ## Device acceptance

@@ -25,7 +33,7 @@ Record pass/fail, tester, timestamp and evidence for every applicable item. A pe

 - [ ] Run UAT for login/shift, sale/payment, receipt, close shift, refund/void, backup/restore and enabled optional features.
 - [ ] Export a diagnostic bundle; inspect that no token, tax/customer contact, database content or endpoint is present.
-- [ ] Train cashier, manager and support contacts; record sign-off and known limitations.
+- [ ] Train cashier, service, bar/kitchen, manager, owner and support contacts; record competency/sign-off and known limitations.
 - [ ] Confirm support escalation contact, rollback decision owner/time, and recovery media.

-**Decision:** Go / No-go: ____ · Tester: ____ · Approver: ____ · Date/time: ____ · App version: ____ · Evidence: ____
+**Decision:** Go / No-go: ____ · Independent tester: ____ · Approver: ____ · Date/time: ____ · App/schema/commit: ____ · Clean profile/database: ____ · Documentation evidence: ____ · UAT evidence: ____
diff --git a/docs/deployment/HARDWARE-COMPATIBILITY.md b/docs/deployment/HARDWARE-COMPATIBILITY.md
index 3deab8d..02cac30 100644
--- a/docs/deployment/HARDWARE-COMPATIBILITY.md
+++ b/docs/deployment/HARDWARE-COMPATIBILITY.md
@@ -1,6 +1,6 @@
 # Hardware compatibility and onsite acceptance

-**Owner:** Deployment QA · **Schema:** 1
+**Applies to:** current development build · **Owner:** Deployment QA · **Schema:** 1 · **Last verified:** Physical sign-off pending

 ## Claim policy

@@ -50,3 +50,5 @@ Do not replace **Not certified** with **Supported** without attaching the comple
 | Network result | Pending |
 | Technician / date | |
 | Customer approver / date | |
+
+**Impact review:** the US-30 documentation gate does not change adapter behavior, drivers, firmware, ports, paper/label geometry or certification status. All unnamed physical models remain **Not certified**.
diff --git a/docs/deployment/INSTALL-WINDOWS.md b/docs/deployment/INSTALL-WINDOWS.md
index 1e24bb7..355c78c 100644
--- a/docs/deployment/INSTALL-WINDOWS.md
+++ b/docs/deployment/INSTALL-WINDOWS.md
@@ -16,13 +16,15 @@ The script fails if the PFX is missing, outside its validity window, lacks a cod

 The release gate also requires a separate ECDSA P-256 update-signing PFX through `POS_UPDATE_SIGNING_CERTIFICATE_PATH` and `POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD`, plus the candidate's final HTTPS package URI. `scripts/build-signed-update-manifest.ps1` emits the signed pilot/stable envelope consumed by the app; the update-signing private key must remain separate from the public verifier certificate deployed as `POS_UPDATE_PUBLIC_KEY_PEM`. The gate compares that certificate with the signing PFX before accepting the manifest artifact.

-Before installation, compare the SHA-256 checksum and confirm Windows reports the expected publisher. Install only the approved pilot/stable candidate. Required runtime dependencies and WebView2 must be available.
+Before installation, compare the SHA-256 checksum and confirm Windows reports the expected publisher. Install only the approved pilot/stable candidate. The target is Windows x64 with supported WebView2; use a standard user profile with write access to `%LOCALAPPDATA%\BeansAndBills\POS`, at least twice the existing database size plus 256 MiB free for migration, and approved private-LAN firewall rules only for enabled QR/waiter endpoints. Silent/unattended installation is **not documented as supported**; use interactive MSIX installation.

 ## Data retention

 Production data uses `%LOCALAPPDATA%\BeansAndBills\POS`, independent of package versions. On first packaged launch, legacy MAUI app-data files are copied with SHA-256 verification; source files are not deleted. Upgrade and default MSIX uninstall preserve this directory. Explicit deletion of shop data requires a verified backup and owner approval.

-For a fresh shop, launch the app, create the administrator, configure payment/devices, run a test shift, and create a verified backup. If startup reports a blocked migration, do not retry installation repeatedly: preserve the data directory and logs, restore the latest verified backup or escalate with a redacted diagnostic bundle.
+For a fresh shop, launch the app, create the administrator, configure payment/devices, run a synthetic test shift and paid order, verify receipt/report, then create and validate a backup. Complete [GO-LIVE-CHECKLIST.md](GO-LIVE-CHECKLIST.md). If startup reports a blocked migration, do not retry installation repeatedly: preserve the data directory and logs, restore the latest verified backup or escalate with a redacted diagnostic bundle.
+
+Default MSIX uninstall leaves business data in the stable directory. Deleting shop data is a separate destructive action requiring a verified backup, shop-owner approval, explicit path review and post-delete confirmation. Installer/update has no automatic firewall opening; apply only reviewed private-LAN rules documented in [CONFIGURATION.md](CONFIGURATION.md).

 ## License provisioning

diff --git a/docs/release/RELEASE-CHECKLIST.md b/docs/release/RELEASE-CHECKLIST.md
index e5a8b75..dacde70 100644
--- a/docs/release/RELEASE-CHECKLIST.md
+++ b/docs/release/RELEASE-CHECKLIST.md
@@ -10,7 +10,7 @@ Run from a clean release candidate commit:
 ./scripts/release-gate.ps1
 ```

-This runs Core and App tests, the full WebView category with `POS_RUN_WEBVIEW_E2E=1`, parses failed/skipped counters, runs a transitive vulnerable-package scan, and writes commit-bound TRX/log/JSON evidence under `artifacts/release-gate`. The default invocation intentionally returns NO-GO because manual approvals are absent.
+This runs the documentation gate, Core and App tests, the full WebView category with `POS_RUN_WEBVIEW_E2E=1`, parses failed/skipped counters, runs a transitive vulnerable-package scan, and writes commit-bound evidence under `artifacts/release-gate`. The documentation gate requires all 30 feature guides, mandatory persona/operational files, valid local links, cataloged literal environment keys and no suspicious secret assignment. The default invocation intentionally returns NO-GO because manual approvals are absent.

 Only after attaching signed evidence may the release owner pass the corresponding switches:

@@ -26,6 +26,8 @@ A switch is an assertion about attached evidence, not a way to waive it.
 - [ ] Candidate commit/tag is immutable and build artifacts map to it.
 - [ ] Severity-1/2 issue count is zero for checkout, payment, recovery, backup/restore, permission and migration.
 - [ ] Core, App, full functional/keyboard WebView suite: zero failed and zero skipped.
+- [ ] Documentation gate: 30/30 guides, required files/sections/scenarios, links, environment catalog and secret checks pass.
+- [ ] Independent non-author dry-run of customer/deployment instructions on a clean machine/profile/database is signed.
 - [ ] Migration from supported old database and backup/change/restore pass; evidence attached.
 - [ ] Windows production-like install/launch/resize/DPI/200%-zoom smoke signed.
 - [ ] Dialog keyboard focus/Escape/return and narrow mobile navigation signed.
diff --git a/docs/support/RUNBOOKS.md b/docs/support/RUNBOOKS.md
index c51ea83..6224c2d 100644
--- a/docs/support/RUNBOOKS.md
+++ b/docs/support/RUNBOOKS.md
@@ -1,6 +1,6 @@
 # Support runbooks

-**Owner:** Support · **Schema:** 1
+**Applies to:** current development build · **Owner:** Support · **Schema:** 1 · **Last reviewed:** 2026-09-09

 For every incident, record app version, Windows build, device model/firmware/driver, safe status, timestamp and correlation ID. Never request or attach a database, backup, password, token, customer contact, tax detail or private endpoint through an unsecured channel.

@@ -45,10 +45,16 @@ Stop new sales if state is uncertain. Preserve the data directory, confirm free

 Do not rewrite paid orders or ledger entries. Recount cash, inspect authorized immutable movements and record the approved correction/reason. Escalate unresolved differences to the manager and confirm the close-shift report afterward.

+## Disk full or backup failed
+
+**Impact:** update/backup/migration may be blocked; continuing can risk recoverability. Stop new sales if writes are failing. Check free space and approved backup destination permissions without deleting `%LOCALAPPDATA%\BeansAndBills\POS`, SQLite sidecars, pending restore, or the newest verified backup. Remove only separately identified disposable exports/previews under owner policy, then retry backup once and verify checksum/integrity. If free space cannot meet migration preflight or backup still fails, stop and escalate with app/schema, free-space figure, error and redacted diagnostic. Confirm recovery with a new verified backup before update or destructive work.
+
 ## Diagnostic/log storage

-Support logs are JSONL, redacted before write/export, rotate at 2 MiB and retain seven rotated files. If the support directory grows unexpectedly, preserve one bundle, stop the app, archive the folder securely and investigate before deletion.
+Two bounded log sets exist: hardware probe logs rotate at 256 KiB, retain five files and expire after 14 days; broader support diagnostic logs rotate at 2 MiB and retain seven rotated files. Both are redacted before write/export. If either support directory grows unexpectedly, preserve one bundle, stop the app, archive securely and investigate before deletion.

 ## Escalation minimum

 Include location, app version, Windows build, exact device model/firmware/driver, connection, timestamp, correlation ID, expected/actual result and redacted bundle. Never paste passwords, API keys, full phone numbers, customer email or raw database content into a ticket.
+
+**Impact review:** US-30 adds documentation validation only; it does not change incident severity, runtime recovery, retention or support authorization. External support contacts remain deployment-specific and must be recorded in signed go-live evidence.
diff --git a/docs/testing/features/US-21-HARDWARE-SUPPORT.md b/docs/testing/features/US-21-HARDWARE-SUPPORT.md
index 9ffbb4a..2d3df20 100644
--- a/docs/testing/features/US-21-HARDWARE-SUPPORT.md
+++ b/docs/testing/features/US-21-HARDWARE-SUPPORT.md
@@ -1,37 +1,58 @@
-# US-21 manual feature test — hardware support and diagnostics
+# US-21 — Thiết bị và chẩn đoán hỗ trợ

-**Capability:** US-21 · **App:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment QA · **Last verified:** 2026-09-07
+**Capability:** US-21 — Thiết bị và chẩn đoán hỗ trợ · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

-**Scope:** protected receipt/label/drawer/network tests, correlation logs, retention and redacted export. **Out of scope:** declaring any untested physical model certified or adding new drivers.
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

-## Preconditions and test data
+## Phạm vi

-Use Windows with WebView runtime, a clean test database/profile, administrator and cashier accounts, an open test shift, approved test devices and non-production endpoints. Use only synthetic names and no real token, tax/customer contact or private screenshot.
+Kiểm thử thủ công `/hardware-support và /support` cho thiết bị và chẩn đoán hỗ trợ. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

-## Tests
+## Điều kiện tiên quyết

-1. **Happy path:** as administrator, open **Kiểm tra thiết bị**. Test file-preview receipt and enabled file-preview label; verify marked output, success, duration and unique correlation IDs. For each onsite device, verify physical output/motion against `HARDWARE-COMPATIBILITY.md`.
-2. **Invalid/boundary:** submit empty/invalid host and ports `0`, `65536`, and nonnumeric text. Expect a safe error, no endpoint in result/log and no order/payment change.
-3. **Unavailable/retry:** disconnect each device or use a controlled unavailable endpoint. Expect failure/timeout within five seconds. Restore it and retry once; expect a new correlation ID and successful recovery where hardware supports it.
-4. **Disabled/unsupported:** disable labels and use the unconfigured drawer adapter. Expect `Chưa cấu hình`, never false success.
-5. **Permission denial:** sign in as cashier without `SettingsManage`; the navigation link is absent and direct `/hardware-support` navigation redirects to access denied. No artifact or device call occurs.
-6. **Persistence:** produce results, restart the app, return to the page and verify retained correlation rows.
-7. **Export/privacy:** seed synthetic sentinel values in seller phone, invoice secret and endpoint. Export the ZIP and inspect every entry; none may appear. Verify manifest hashes/lengths, version/schema, masked configuration and relevant correlation IDs.
-8. **Retention:** exceed 256 KiB and five files or age files beyond 14 days in a test profile; run another probe and verify rotation/deletion while current evidence remains.
-9. **Narrow viewport:** at 390 × 844 verify headings, labels, buttons, results and certification warning remain readable without horizontal clipping.
-10. **Downstream effects/cleanup:** verify order/payment/report/cash/stock/loyalty/invoice counts are unchanged. Remove test output, exported ZIP and test profile after evidence is retained safely.
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage / SupportDiagnostics`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

-## Automated mapping
+## Dữ liệu kiểm thử

-- `tests/Pos.Core.Tests/HardwareSupportTests.cs`: success/configuration failure, no financial mutation, timeout/retry/restart, rotation/export redaction, permission boundary.
-- `tests/Pos.App.Tests/AccessibilityAuditTests.cs`: static accessibility and shared controls.
-- `tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs`: real WebView actions, restart state, export and narrow layout.
-- Command/evidence: focused tests listed in the implementation spec; latest TRX is `tests/Pos.E2E.Tests/TestResults/us21-hardware-support.trx` after execution.
+Dùng mã `UAT-US21-A`, khách `Khách thử 21`, số `0900000021`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.

-## Manual/hardware evidence
+## Kịch bản kiểm thử

-Not yet executed on physical hardware. Tester/date/models/results: **Pending**. Until signed evidence is attached, all physical models remain `Not certified`; US-21 cannot be used as a physical-device GA sign-off.
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/hardware-support và /support`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; probe bounded, correlation log xoay vòng và ZIP đã redaction; không đổi order. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage / SupportDiagnostics`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |

-## Operational impact
+## Ảnh hưởng liên quan

-Receipt/label tests create marked preview/device output only. There is no order, payment, report, cash ledger, stock, loyalty, invoice, backup format or database schema mutation. Deployment gains a protected route and local redacted logs. Update/rollback and backup payload compatibility are unchanged.
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **probe bounded, correlation log xoay vòng và ZIP đã redaction; không đổi order**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewHardwareSupportTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
diff --git a/docs/user/MANAGER-GUIDE.md b/docs/user/MANAGER-GUIDE.md
index 14e8fc3..2ca515d 100644
--- a/docs/user/MANAGER-GUIDE.md
+++ b/docs/user/MANAGER-GUIDE.md
@@ -1,15 +1,39 @@
-# Manager guide — device checks
+# Hướng dẫn Quản lý

-**Applies to:** development build after `7337bbc` · **Owner:** Product Operations · **Last reviewed:** 2026-09-07
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập

-Users with `SettingsManage` can open **Kiểm tra thiết bị** from navigation.
+## Khi nào dùng và quyền

-- **In thử hóa đơn / In thử tem:** produces clearly marked test output and never creates a sale.
-- **Thử mở két:** requires an open shift. `Chưa cấu hình` means deployment action is required; it is not success.
-- **Kiểm tra mạng:** enter the approved hostname/IP and port. The value is not saved or included in diagnostics. TCP success proves reachability only.
-- Each result has a correlation ID. Give that ID—not customer data or credentials—to support.
-- **Xuất gói chẩn đoán:** creates a redacted ZIP. Inspect it before transferring and delete the temporary copy when the case closes.
+Dành cho **Quản lý**. Quyền tối thiểu điển hình: `SettingsManage và các quyền phê duyệt`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.

-Retry a failed/timeout test once after checking power, media, cable and approved network settings. Do not repeat payments, repeatedly print uncertain jobs, change firewall rules, or force a drawer. Escalate after the controlled retry using `docs/support/RUNBOOKS.md`.
+## Quy trình chuẩn

-A software success or file preview does not certify hardware. Physical devices remain `Not certified` until the deployment checklist is signed.
+Quản lý menu/người dùng/ca/khuyến mãi/kho/đặt bàn; phê duyệt override/correction; xem report; chạy backup và diagnostic.
+
+1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
+2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
+3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
+4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
+5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.
+
+## Không được làm
+
+Không chia sẻ secret, không ép restore khi payment unresolved, không xem preview/loopback là chứng nhận thiết bị. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.
+
+## Lỗi thường gặp và xử lý an toàn
+
+- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
+- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
+- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
+- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
+- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.
+
+## Bài thực hành và tiêu chí đạt
+
+**Bài tập:** Cấu hình một flow, từ chối thao tác thiếu lý do, đối soát report/cash/audit và xuất diagnostic đã redaction.
+
+Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).
+
+## Offline, provider và thiết bị
+
+Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).
diff --git a/scripts/run-release-gate.ps1 b/scripts/run-release-gate.ps1
index eb44fad..5c49b11 100644
--- a/scripts/run-release-gate.ps1
+++ b/scripts/run-release-gate.ps1
@@ -92,6 +92,19 @@ if (-not $SkipAutomatedExecution) {
         Total = 0; Passed = 0; Failed = 0; Skipped = 0; VulnerabilityCount = 0; ApprovedBy = $null
     })

+    $documentationOutput = Join-Path $OutputDirectory "documentation-gate"
+    $documentation = Invoke-LoggedDotnet "documentation-gate" @("run", "--project", "tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj", "-c", "Release", "--no-build", "--", $root, $documentationOutput)
+    $documentationArtifact = Join-Path $documentationOutput "documentation-evidence.json"
+    $documentationPayload = if (Test-Path $documentationArtifact) { Get-Content -Raw $documentationArtifact | ConvertFrom-Json } else { $null }
+    $documentationTotal = if ($null -ne $documentationPayload) { [int]$documentationPayload.FeatureGuideCount } else { 0 }
+    $documentationPassed = $documentation.ExitCode -eq 0 -and $documentationTotal -eq 30 -and $documentationPayload.Status -eq "Passed"
+    $items.Add([ordered]@{
+        Name = "documentation-gate"; Kind = "AutomatedTests"; Status = $(if ($documentationPassed) { "Passed" } else { "Failed" })
+        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $documentationArtifact; Details = "required guides, structure, links, environment catalog and secret checks"
+        Total = 30; Passed = $(if ($documentationPassed) { 30 } else { 0 }); Failed = $(if ($documentationPassed) { 0 } else { 1 }); Skipped = 0
+        VulnerabilityCount = 0; ApprovedBy = $null
+    })
+
     $packageOutput = Join-Path $OutputDirectory "windows-package"
     $packageLog = Join-Path $OutputDirectory "signed-windows-package.log"
     $packagePassed = $false
diff --git a/src/Pos.Core/ReleaseQuality.cs b/src/Pos.Core/ReleaseQuality.cs
index 5db2e8e..63225a0 100644
--- a/src/Pos.Core/ReleaseQuality.cs
+++ b/src/Pos.Core/ReleaseQuality.cs
@@ -57,6 +57,8 @@ public static class ReleaseGateEvaluator
         "migration-restore-tests",
         "webview-tests",
         "keyboard-page-quality",
+        "documentation-gate",
+        "documentation-dry-run",
         "dependency-audit",
         "security-review",
         "rollback-rehearsal",
diff --git a/tests/Pos.Core.Tests/ReleaseQualityTests.cs b/tests/Pos.Core.Tests/ReleaseQualityTests.cs
index 5272221..cbf1085 100644
--- a/tests/Pos.Core.Tests/ReleaseQualityTests.cs
+++ b/tests/Pos.Core.Tests/ReleaseQualityTests.cs
@@ -61,6 +61,17 @@ public sealed class ReleaseQualityTests
         Assert.Contains(decision.Blockers, blocker => blocker.Contains("dependency-audit") && blocker.Contains("2 vulnerability"));
     }

+    [Fact]
+    public void Documentation_automation_cannot_replace_unsigned_independent_dry_run()
+    {
+        var evidence = CompleteEvidence().Where(item => item.Name != "documentation-dry-run").ToList();
+
+        var decision = ReleaseGateEvaluator.Evaluate(Candidate(evidence));
+
+        Assert.False(decision.IsGo);
+        Assert.Contains(decision.Blockers, blocker => blocker.Contains("documentation-dry-run") && blocker.Contains("missing"));
+    }
+
     [Fact]
     public void Dirty_candidate_and_open_critical_issues_are_no_go()
     {
@@ -96,9 +107,9 @@ public sealed class ReleaseQualityTests
         {
             var kind = name switch
             {
-                "core-tests" or "app-tests" or "migration-restore-tests" or "webview-tests" or "keyboard-page-quality" => ReleaseEvidenceKind.AutomatedTests,
+                "core-tests" or "app-tests" or "migration-restore-tests" or "webview-tests" or "keyboard-page-quality" or "documentation-gate" => ReleaseEvidenceKind.AutomatedTests,
                 "dependency-audit" => ReleaseEvidenceKind.SecurityScan,
-                "security-review" or "rollback-rehearsal" or "native-windows-dpi" or "physical-hardware" or "known-issues-triage" or "release-approval" => ReleaseEvidenceKind.ManualApproval,
+                "documentation-dry-run" or "security-review" or "rollback-rehearsal" or "native-windows-dpi" or "physical-hardware" or "known-issues-triage" or "release-approval" => ReleaseEvidenceKind.ManualApproval,
                 "p0-prerequisites" => ReleaseEvidenceKind.Prerequisite,
                 _ => ReleaseEvidenceKind.Build
             };
diff --git a/tests/Pos.E2E.Tests/COVERAGE.md b/tests/Pos.E2E.Tests/COVERAGE.md
index eefc462..e5f6ccc 100644
--- a/tests/Pos.E2E.Tests/COVERAGE.md
+++ b/tests/Pos.E2E.Tests/COVERAGE.md
@@ -4,6 +4,10 @@

 Latest complete real-app gate: `artifacts/release-gate/us22-automated-final4/test-results/webview-tests.trx` — **273 passed / 0 failed / 0 skipped** in 28m51s. Its selected keyboard/page-quality subset is **87 passed / 0 failed / 0 skipped**. This supersedes older failing full-suite counts below; explicit feature gaps and required manual release evidence remain open.

+### US-30 documentation gate
+
+US-30 changes no route, shared UI, product behavior, persistence or E2E bootstrap, so no new WebView case applies and the prior 273-case real-app result is not rerun or re-labeled as new evidence. `DocumentationQualityTests` executes pass/fail fixtures for complete docs, missing sections, broken links, undocumented code/script environment keys and suspicious secret assignments. `scripts/test-documentation.ps1` validates the repository's 30/30 manual guides and emits `documentation-evidence.json`; `ReleaseQualityTests` proves that automated documentation evidence cannot replace the required signed non-author clean-machine dry-run. Applicable feature guides map back to the existing named real WebView groups below.
+
 ### Route/action inventory (2026-09-06 repair audit)

 | Page/route | Primary executed coverage | Remaining explicit gap |

diff --git a/_bmad-output/implementation-artifacts/spec-fnb-us-30-documentation-uat-enablement.md b/_bmad-output/implementation-artifacts/spec-fnb-us-30-documentation-uat-enablement.md
new file mode 100644
index 0000000..4107790
--- /dev/null
+++ b/_bmad-output/implementation-artifacts/spec-fnb-us-30-documentation-uat-enablement.md
@@ -0,0 +1,87 @@
+---
+title: 'US-30 Documentation, UAT, Training, and Deployment Enablement'
+type: 'chore'
+created: '2026-09-09'
+status: 'in-review'
+baseline_commit: 'cc71593c4239cd99401be4bada65deee6d83a29c'
+review_loop_iteration: 0
+context:
+  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md'
+  - 'AGENTS.md'
+---
+
+<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">
+
+## Intent
+
+**Problem:** Most capabilities lack versioned manual UAT, complete Vietnamese role guides, training material, and enforceable configuration/deployment documentation. Documentation drift currently does not fail the release gate.
+
+**Approach:** Backfill an executable guide for US-1–US-30, complete persona and operational docs, and add a deterministic gate for required files, structure, links, and environment variables. Automated validation never substitutes for clean-machine, provider, or hardware sign-off.
+
+## Boundaries & Constraints
+
+**Always:** Use Vietnamese and exact UI labels for operator/training procedures. Each guide covers metadata, scope, prerequisites, synthetic data, happy/invalid/denied/disabled paths, restart/offline/recovery, persisted/report effects, cleanup, automated mapping, manual evidence, and limitations. Keep `docs/deployment/CONFIGURATION.md` the sole configuration source and catalog every literal environment key with default, sensitivity, scope, restart, validation, and safe example. Redact PII, secrets, private endpoints, and machine paths.
+
+**Ask First:** Changing product behavior, permissions/defaults, non-documentation release requirements, or recording external sign-off as passed.
+
+**Never:** Invent screenshots, evidence, certification, clean-machine results, credentials, RPO/RTO, silent-install support, or GA readiness; duplicate configuration truth; mark US-30 Done without independent dry-run evidence.
+
+## I/O & Edge-Case Matrix
+
+| Scenario | Input / State | Expected Output / Behavior | Error Handling |
+|----------|---------------|----------------------------|----------------|
+| Complete docs | Guides/catalog are current | Gate emits auditable pass evidence | Release retains artifact |
+| Undocumented key | Literal environment key absent from catalog | Gate identifies key/source | Release fails closed |
+| Incomplete guide | Missing metadata, section, file, or link | Gate identifies file defect | Release fails closed |
+| External evidence pending | Sign-off remains blank | US-30 stays In progress/No-Go | Never infer a pass |
+
+</frozen-after-approval>
+
+## Code Map
+
+- `_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md:1`; `stories.md:400` -- required tree, template, and acceptance contract.
+- `_bmad-output/feature-matrix.md:32`; `tests/Pos.E2E.Tests/COVERAGE.md:1` -- capability inventory and truthful automated/manual evidence.
+- `docs/README.md:1`; `docs/deployment/CONFIGURATION.md:1`; `docs/{user,deployment,support,release}/` -- incomplete index, sole config catalog, and reusable guides.
+- `src/Pos.App/MauiProgram.cs:208`; `SelfOrderLanHost.cs:19`; `src/Pos.Data/LocalDistributionService.cs:50`; `src/Pos.Cloud/Program.cs:15` -- environment-key discovery boundaries.
+- `scripts/run-release-gate.ps1:1`; `src/Pos.Core/ReleaseQuality.cs:40`; `.github/workflows/release-gate.yml:1` -- fail-closed evidence integration.
+
+## Tasks & Acceptance
+
+**Execution:**
+- [x] `docs/testing/features/US-01-*.md` through `US-30-*.md` -- backfill executable per-capability UAT using the mandated template and truthful evidence/blank sign-off fields.
+- [x] `docs/user/*.md` -- complete cashier, service, kitchen, manager, owner, and training/handover guides; preserve and cross-link existing specialized guides.
+- [x] `docs/deployment/*.md`, `docs/support/*.md`, `docs/release/*.md`, `docs/README.md` -- complete canonical install/config/update/backup/hardware/go-live/runbook/release navigation and explicit No-impact/known-limit statements.
+- [x] `scripts/test-documentation.ps1` and automated tests -- validate inventory, metadata/sections, local links, unsafe placeholders/secrets, and literal environment-key coverage with focused failing fixtures.
+- [x] `scripts/run-release-gate.ps1`, `src/Pos.Core/ReleaseQuality.cs`, workflow/template -- require and retain documentation-gate evidence before Go.
+- [x] `_bmad-output/feature-matrix.md`, US-30 guide -- record produced artifacts and automated evidence while retaining In progress until independent clean-machine dry-run/sign-off.
+
+**Acceptance Criteria:**
+- Given any US-1–US-30, when QA opens its guide, then required scenarios, effects, cleanup, mappings, and unsigned evidence fields exist.
+- Given each persona, when training occurs, then Vietnamese workflows, practice, competency, escalation, and handover records exist.
+- Given a key is undocumented or a mandatory file/link disappears, when validation runs, then it fails actionably and blocks release.
+- Given automation passes without independent dry-run or applicable external approval, when status is reported, then US-30 remains In progress and No-Go.
+
+## Spec Change Log
+
+## Design Notes
+
+Use common headings plus capability-specific scenario tables. Guides link to, never copy, runtime values from `CONFIGURATION.md`.
+
+## Verification
+
+**Commands:**
+- `powershell -File scripts/test-documentation.ps1` -- all 30 guides, persona/deployment/support files, links, metadata, and environment keys pass.
+- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj -c Release --no-restore` -- documentation gate fixtures and release evaluator regressions pass.
+- `dotnet build Pos.slnx -c Release --no-restore` -- documentation/release integration builds cleanly.
+- `powershell -File scripts/run-release-gate.ps1 -Evidence docs/release/release-evidence.template.json` -- documentation evidence is present; overall decision remains No-Go while signed external evidence is missing.
+
+**Manual checks (if no CLI):**
+- A non-author deployment/support person must dry-run the guides on a clean Windows profile/database and sign `docs/deployment/GO-LIVE-CHECKLIST.md`; until then US-30 is not Done.
+
+**Implementation verification (2026-09-09):**
+- Documentation gate: 30/30 guides and 31 code/script environment keys passed; evidence emitted at `artifacts/documentation-gate/us30-final/documentation-evidence.json`.
+- Focused matrix/release tests: 12 passed, 0 failed, 0 skipped (`DocumentationQualityTests|ReleaseQualityTests`).
+- Release solution build: 0 warnings, 0 errors.
+- Full Core run: 340 passed, 1 unrelated existing `SelfOrderTests.Public_submission_uses_current_pos_price_options_promotions_and_tax_and_is_idempotent` failure (expected 90,000, actual 110,000); product behavior was not changed under this documentation-only approval.
+- No new WebView test applies because no route, UI, runtime behavior, persistence, or E2E bootstrap changed; the existing 273-case result is retained only as historical mapping, not rerun evidence.
+- Independent clean-machine documentation dry-run remains unsigned; release evaluation therefore remains No-Go.

diff --git a/docs/testing/README.md b/docs/testing/README.md
new file mode 100644
index 0000000..489cd5a
--- /dev/null
+++ b/docs/testing/README.md
@@ -0,0 +1,20 @@
+# Manual feature testing
+
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa dry-run độc lập
+
+Thư mục [`features`](features/) chứa đúng một hướng dẫn UAT cho mỗi US-01 đến US-30. Mỗi guide dùng dữ liệu synthetic và kiểm tra happy path, invalid/boundary, disabled/unavailable, permission denial, restart/offline, failure/retry/recovery, persisted/report effects và cleanup.
+
+## Cách chạy
+
+1. Ghi app version, schema, commit, OS/profile và baseline dữ liệu.
+2. Chọn guide theo US; kiểm tra precondition và nguồn cấu hình canonical.
+3. Chạy automated filter được map với `POS_RUN_WEBVIEW_E2E=1` nếu là WebView; skipped là chưa chạy.
+4. Một người không phải tác giả chạy toàn bộ manual scenarios trên profile/database sạch.
+5. Điền bảng evidence, đính kèm artifact đã redaction và tạo issue cho mọi fail/blocker.
+6. Không chuyển Done/Go nếu chữ ký, provider/hardware hoặc clean-machine evidence còn trống.
+
+## Kiểm soát drift
+
+Chạy `powershell -File scripts/test-documentation.ps1`. Gate yêu cầu đủ 30 guide, metadata/sections/scenarios, local links hợp lệ, catalog đủ literal environment keys và không có assignment secret đáng ngờ. Kết quả được lưu dưới `artifacts/documentation-gate/` và release gate thu thập thành evidence bắt buộc.
+
+Automated coverage lịch sử và lệnh chạy nằm tại [`tests/Pos.E2E.Tests/COVERAGE.md`](../../tests/Pos.E2E.Tests/COVERAGE.md). Manual UAT không thay thế unit/component/E2E; automated tests không thay thế manual UAT, training hoặc external certification.

diff --git a/docs/testing/features/US-01-DINING-TABLES.md b/docs/testing/features/US-01-DINING-TABLES.md
new file mode 100644
index 0000000..9f65575
--- /dev/null
+++ b/docs/testing/features/US-01-DINING-TABLES.md
@@ -0,0 +1,58 @@
+# US-01 — Bàn và khu vực
+
+**Capability:** US-01 — Bàn và khu vực · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/settings và /` cho bàn và khu vực. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage / SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US01-A`, khách `Khách thử 01`, số `0900000001`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/settings và /`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; lưu khu vực, bàn, trạng thái và snapshot bàn trên đơn. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage / SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu khu vực, bàn, trạng thái và snapshot bàn trên đơn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-02-BILL-OPERATIONS.md b/docs/testing/features/US-02-BILL-OPERATIONS.md
new file mode 100644
index 0000000..9680882
--- /dev/null
+++ b/docs/testing/features/US-02-BILL-OPERATIONS.md
@@ -0,0 +1,58 @@
+# US-02 — Chuyển bàn, gộp và tách bill
+
+**Capability:** US-02 — Chuyển bàn, gộp và tách bill · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/open-bills` cho chuyển bàn, gộp và tách bill. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US02-A`, khách `Khách thử 02`, số `0900000002`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/open-bills`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; lưu revision, bill nguồn/đích và audit; không sửa bill đã khóa thanh toán. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu revision, bill nguồn/đích và audit; không sửa bill đã khóa thanh toán**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-03-KITCHEN-TICKETS.md b/docs/testing/features/US-03-KITCHEN-TICKETS.md
new file mode 100644
index 0000000..6e3d61c
--- /dev/null
+++ b/docs/testing/features/US-03-KITCHEN-TICKETS.md
@@ -0,0 +1,58 @@
+# US-03 — Phiếu chế biến bar/bếp
+
+**Capability:** US-03 — Phiếu chế biến bar/bếp · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/kitchen` cho phiếu chế biến bar/bếp. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `KitchenAccess / SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US03-A`, khách `Khách thử 03`, số `0900000003`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/kitchen`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; tạo delta/cancel ticket bất biến và trạng thái chế biến. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `KitchenAccess / SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **tạo delta/cancel ticket bất biến và trạng thái chế biến**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-04-CUP-LABELS.md b/docs/testing/features/US-04-CUP-LABELS.md
new file mode 100644
index 0000000..59a19cb
--- /dev/null
+++ b/docs/testing/features/US-04-CUP-LABELS.md
@@ -0,0 +1,58 @@
+# US-04 — In tem ly
+
+**Capability:** US-04 — In tem ly · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/ và /settings` cho in tem ly. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SalesAccess / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US04-A`, khách `Khách thử 04`, số `0900000004`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/ và /settings`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; tạo preview/TSPL được đánh dấu, không đổi tài chính. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SalesAccess / SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **tạo preview/TSPL được đánh dấu, không đổi tài chính**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-05-PERFORMANCE-REPORTS.md b/docs/testing/features/US-05-PERFORMANCE-REPORTS.md
new file mode 100644
index 0000000..4db8a7b
--- /dev/null
+++ b/docs/testing/features/US-05-PERFORMANCE-REPORTS.md
@@ -0,0 +1,58 @@
+# US-05 — Báo cáo món, option và ca
+
+**Capability:** US-05 — Báo cáo món, option và ca · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/reports` cho báo cáo món, option và ca. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `ReportsAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US05-A`, khách `Khách thử 05`, số `0900000005`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/reports`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; chỉ tổng hợp order Paid và xuất CSV khớp bộ lọc. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `ReportsAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **chỉ tổng hợp order Paid và xuất CSV khớp bộ lọc**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewReportTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-06-CUSTOMERS.md b/docs/testing/features/US-06-CUSTOMERS.md
new file mode 100644
index 0000000..6740604
--- /dev/null
+++ b/docs/testing/features/US-06-CUSTOMERS.md
@@ -0,0 +1,58 @@
+# US-06 — Khách hàng
+
+**Capability:** US-06 — Khách hàng · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/settings và /` cho khách hàng. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `CustomersLookup / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US06-A`, khách `Khách thử 06`, số `0900000006`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/settings và /`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; lưu hồ sơ, snapshot đã che PII và lịch sử mua. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `CustomersLookup / SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu hồ sơ, snapshot đã che PII và lịch sử mua**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-07-LOYALTY.md b/docs/testing/features/US-07-LOYALTY.md
new file mode 100644
index 0000000..962fec9
--- /dev/null
+++ b/docs/testing/features/US-07-LOYALTY.md
@@ -0,0 +1,58 @@
+# US-07 — Loyalty và hạng thành viên
+
+**Capability:** US-07 — Loyalty và hạng thành viên · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/ và /settings` cho loyalty và hạng thành viên. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `LoyaltyRedeem / PromotionsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US07-A`, khách `Khách thử 07`, số `0900000007`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/ và /settings`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; ghi ledger earn/redeem/reversal idempotent sau Paid. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `LoyaltyRedeem / PromotionsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **ghi ledger earn/redeem/reversal idempotent sau Paid**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-08-INVENTORY.md b/docs/testing/features/US-08-INVENTORY.md
new file mode 100644
index 0000000..5ab3914
--- /dev/null
+++ b/docs/testing/features/US-08-INVENTORY.md
@@ -0,0 +1,58 @@
+# US-08 — Kho nguyên liệu
+
+**Capability:** US-08 — Kho nguyên liệu · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/inventory` cho kho nguyên liệu. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US08-A`, khách `Khách thử 08`, số `0900000008`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/inventory`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; ghi phiếu movement bất biến; tồn hiện tại bằng toàn bộ ledger. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **ghi phiếu movement bất biến; tồn hiện tại bằng toàn bộ ledger**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-09-RECIPES.md b/docs/testing/features/US-09-RECIPES.md
new file mode 100644
index 0000000..e35d10e
--- /dev/null
+++ b/docs/testing/features/US-09-RECIPES.md
@@ -0,0 +1,58 @@
+# US-09 — Công thức và tự động trừ kho
+
+**Capability:** US-09 — Công thức và tự động trừ kho · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/inventory và /` cho công thức và tự động trừ kho. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage / SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US09-A`, khách `Khách thử 09`, số `0900000009`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/inventory và /`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; Paid ghi snapshot công thức/giá vốn và movement theo từng line. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage / SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **Paid ghi snapshot công thức/giá vốn và movement theo từng line**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-10-PURCHASING-COSTING.md b/docs/testing/features/US-10-PURCHASING-COSTING.md
new file mode 100644
index 0000000..8cc5cea
--- /dev/null
+++ b/docs/testing/features/US-10-PURCHASING-COSTING.md
@@ -0,0 +1,58 @@
+# US-10 — Nhà cung cấp, nhập hàng và giá vốn
+
+**Capability:** US-10 — Nhà cung cấp, nhập hàng và giá vốn · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/inventory` cho nhà cung cấp, nhập hàng và giá vốn. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US10-A`, khách `Khách thử 10`, số `0900000010`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/inventory`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; phiếu nhập tăng kho, cập nhật bình quân liên hoàn và giữ NCC lịch sử. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **phiếu nhập tăng kho, cập nhật bình quân liên hoàn và giữ NCC lịch sử**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-11-STOCK-ALERTS.md b/docs/testing/features/US-11-STOCK-ALERTS.md
new file mode 100644
index 0000000..447e42d
--- /dev/null
+++ b/docs/testing/features/US-11-STOCK-ALERTS.md
@@ -0,0 +1,58 @@
+# US-11 — Cảnh báo và chặn hết món
+
+**Capability:** US-11 — Cảnh báo và chặn hết món · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/ và /inventory` cho cảnh báo và chặn hết món. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SalesAccess / Inventory.Override`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US11-A`, khách `Khách thử 11`, số `0900000011`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/ và /inventory`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; hiện Sắp hết/Hết món; override có actor, lý do và audit. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SalesAccess / Inventory.Override`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **hiện Sắp hết/Hết món; override có actor, lý do và audit**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-12-CLOUD-DASHBOARD.md b/docs/testing/features/US-12-CLOUD-DASHBOARD.md
new file mode 100644
index 0000000..7a921c9
--- /dev/null
+++ b/docs/testing/features/US-12-CLOUD-DASHBOARD.md
@@ -0,0 +1,58 @@
+# US-12 — Dashboard từ xa và cloud sync
+
+**Capability:** US-12 — Dashboard từ xa và cloud sync · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/settings và Pos.Cloud` cho dashboard từ xa và cloud sync. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `CloudSyncManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US12-A`, khách `Khách thử 12`, số `0900000012`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/settings và Pos.Cloud`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; outbox retry idempotent chỉ gửi aggregate allowlist, không PII. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `CloudSyncManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **outbox retry idempotent chỉ gửi aggregate allowlist, không PII**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCloudSyncTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-13-TABLE-QR-SELF-ORDER.md b/docs/testing/features/US-13-TABLE-QR-SELF-ORDER.md
new file mode 100644
index 0000000..0146294
--- /dev/null
+++ b/docs/testing/features/US-13-TABLE-QR-SELF-ORDER.md
@@ -0,0 +1,58 @@
+# US-13 — QR tự gọi món tại bàn
+
+**Capability:** US-13 — QR tự gọi món tại bàn · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/self-orders` cho qr tự gọi món tại bàn. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage / khách có token`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US13-A`, khách `Khách thử 13`, số `0900000013`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/self-orders`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; token hash hết hạn; POS định giá và deduplicate request. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage / khách có token`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **token hash hết hạn; POS định giá và deduplicate request**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewSelfOrderTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-14-ONLINE-ORDERS.md b/docs/testing/features/US-14-ONLINE-ORDERS.md
new file mode 100644
index 0000000..9a43a1f
--- /dev/null
+++ b/docs/testing/features/US-14-ONLINE-ORDERS.md
@@ -0,0 +1,58 @@
+# US-14 — Đơn giao hàng/online
+
+**Capability:** US-14 — Đơn giao hàng/online · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/online-orders` cho đơn giao hàng/online. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US14-A`, khách `Khách thử 14`, số `0900000014`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/online-orders`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; mapping và lifecycle theo kênh; tách thanh toán ngoài hệ thống. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **mapping và lifecycle theo kênh; tách thanh toán ngoài hệ thống**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewOnlineOrderTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-15-BACKUP-RESTORE.md b/docs/testing/features/US-15-BACKUP-RESTORE.md
new file mode 100644
index 0000000..b967aa7
--- /dev/null
+++ b/docs/testing/features/US-15-BACKUP-RESTORE.md
@@ -0,0 +1,58 @@
+# US-15 — Sao lưu, phục hồi và xuất dữ liệu
+
+**Capability:** US-15 — Sao lưu, phục hồi và xuất dữ liệu · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/data-protection` cho sao lưu, phục hồi và xuất dữ liệu. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US15-A`, khách `Khách thử 15`, số `0900000015`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/data-protection`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; backup có checksum/integrity; restore có safety backup và rollback. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **backup có checksum/integrity; restore có safety backup và rollback**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-16-FINANCIAL-CORRECTIONS.md b/docs/testing/features/US-16-FINANCIAL-CORRECTIONS.md
new file mode 100644
index 0000000..df87383
--- /dev/null
+++ b/docs/testing/features/US-16-FINANCIAL-CORRECTIONS.md
@@ -0,0 +1,58 @@
+# US-16 — Hủy, void và hoàn tiền
+
+**Capability:** US-16 — Hủy, void và hoàn tiền · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/financial-corrections` cho hủy, void và hoàn tiền. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `FinancialCorrectionsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US16-A`, khách `Khách thử 16`, số `0900000016`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/financial-corrections`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; correction bất biến đảo cash/stock/loyalty/coupon đúng một lần. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `FinancialCorrectionsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **correction bất biến đảo cash/stock/loyalty/coupon đúng một lần**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-17-CASH-LEDGER.md b/docs/testing/features/US-17-CASH-LEDGER.md
new file mode 100644
index 0000000..65d57f6
--- /dev/null
+++ b/docs/testing/features/US-17-CASH-LEDGER.md
@@ -0,0 +1,58 @@
+# US-17 — Sổ quỹ và thu/chi
+
+**Capability:** US-17 — Sổ quỹ và thu/chi · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/cash-ledger` cho sổ quỹ và thu/chi. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `CashManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US17-A`, khách `Khách thử 17`, số `0900000017`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/cash-ledger`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; movement theo ca bất biến và expected cash đối soát được. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `CashManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **movement theo ca bất biến và expected cash đối soát được**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-18-CRASH-RECOVERY.md b/docs/testing/features/US-18-CRASH-RECOVERY.md
new file mode 100644
index 0000000..b00bbff
--- /dev/null
+++ b/docs/testing/features/US-18-CRASH-RECOVERY.md
@@ -0,0 +1,58 @@
+# US-18 — Khôi phục crash và idempotency
+
+**Capability:** US-18 — Khôi phục crash và idempotency · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `banner recovery và checkout` cho khôi phục crash và idempotency. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US18-A`, khách `Khách thử 18`, số `0900000018`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `banner recovery và checkout`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; khôi phục draft; pending provider thành Unknown; không ghi Paid hai lần. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **khôi phục draft; pending provider thành Unknown; không ghi Paid hai lần**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewPaymentTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-19-EINVOICE.md b/docs/testing/features/US-19-EINVOICE.md
new file mode 100644
index 0000000..ae66ec1
--- /dev/null
+++ b/docs/testing/features/US-19-EINVOICE.md
@@ -0,0 +1,58 @@
+# US-19 — Hóa đơn điện tử production
+
+**Capability:** US-19 — Hóa đơn điện tử production · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/einvoices và /settings` cho hóa đơn điện tử production. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `Invoices.Issue / Invoices.Manage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US19-A`, khách `Khách thử 19`, số `0900000019`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/einvoices và /settings`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; sandbox không phải hóa đơn pháp lý; production cần tenant chứng nhận. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `Invoices.Issue / Invoices.Manage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **sandbox không phải hóa đơn pháp lý; production cần tenant chứng nhận**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewEInvoiceTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-20-DISTRIBUTION-LICENSE.md b/docs/testing/features/US-20-DISTRIBUTION-LICENSE.md
new file mode 100644
index 0000000..08e58e9
--- /dev/null
+++ b/docs/testing/features/US-20-DISTRIBUTION-LICENSE.md
@@ -0,0 +1,58 @@
+# US-20 — Installer, update, rollback và license
+
+**Capability:** US-20 — Installer, update, rollback và license · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/support` cho installer, update, rollback và license. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SupportDiagnostics / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US20-A`, khách `Khách thử 20`, số `0900000020`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/support`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; MSIX ký số, stable data, manifest/license ký; update bị chặn khi payment unresolved. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SupportDiagnostics / SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **MSIX ký số, stable data, manifest/license ký; update bị chặn khi payment unresolved**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewDistributionTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-22-RELEASE-GATE.md b/docs/testing/features/US-22-RELEASE-GATE.md
new file mode 100644
index 0000000..b74417c
--- /dev/null
+++ b/docs/testing/features/US-22-RELEASE-GATE.md
@@ -0,0 +1,58 @@
+# US-22 — Cổng chất lượng và bảo mật phát hành
+
+**Capability:** US-22 — Cổng chất lượng và bảo mật phát hành · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `scripts/run-release-gate.ps1` cho cổng chất lượng và bảo mật phát hành. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `Release operator`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US22-A`, khách `Khách thử 22`, số `0900000022`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `scripts/run-release-gate.ps1`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; No-Go khi thiếu/skip/stale/unsigned hoặc worktree bẩn. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `Release operator`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **No-Go khi thiếu/skip/stale/unsigned hoặc worktree bẩn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewQualityTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-23-RESERVATIONS.md b/docs/testing/features/US-23-RESERVATIONS.md
new file mode 100644
index 0000000..7d89f02
--- /dev/null
+++ b/docs/testing/features/US-23-RESERVATIONS.md
@@ -0,0 +1,58 @@
+# US-23 — Đặt bàn, waitlist và tiền cọc
+
+**Capability:** US-23 — Đặt bàn, waitlist và tiền cọc · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/reservations` cho đặt bàn, waitlist và tiền cọc. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `Reservations.View/Manage/Deposits`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US23-A`, khách `Khách thử 23`, số `0900000023`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/reservations`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; lưu lifecycle/audit và liability cọc; áp dụng atomically, không tính doanh thu trước. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `Reservations.View/Manage/Deposits`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu lifecycle/audit và liability cọc; áp dụng atomically, không tính doanh thu trước**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewReservationTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-24-CONTEXTUAL-PRICING.md b/docs/testing/features/US-24-CONTEXTUAL-PRICING.md
new file mode 100644
index 0000000..26b81f7
--- /dev/null
+++ b/docs/testing/features/US-24-CONTEXTUAL-PRICING.md
@@ -0,0 +1,58 @@
+# US-24 — Price book và service charge
+
+**Capability:** US-24 — Price book và service charge · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/pricing` cho price book và service charge. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `PricingManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US24-A`, khách `Khách thử 24`, số `0900000024`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/pricing`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; publish version; đơn Paid giữ snapshot giá/phí và override reason. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `PricingManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **publish version; đơn Paid giữ snapshot giá/phí và override reason**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewPricingTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-25-PAYMENT-RECONCILIATION.md b/docs/testing/features/US-25-PAYMENT-RECONCILIATION.md
new file mode 100644
index 0000000..1e3327f
--- /dev/null
+++ b/docs/testing/features/US-25-PAYMENT-RECONCILIATION.md
@@ -0,0 +1,58 @@
+# US-25 — Thanh toán tích hợp và đối soát
+
+**Capability:** US-25 — Thanh toán tích hợp và đối soát · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/payment-reconciliation` cho thanh toán tích hợp và đối soát. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `Payments.Reconciliation.View/Resolve`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US25-A`, khách `Khách thử 25`, số `0900000025`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/payment-reconciliation`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; xác minh amount/reference, Unknown an toàn, settlement idempotent. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `Payments.Reconciliation.View/Resolve`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **xác minh amount/reference, Unknown an toàn, settlement idempotent**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewPaymentReconciliationTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-26-DATA-ONBOARDING.md b/docs/testing/features/US-26-DATA-ONBOARDING.md
new file mode 100644
index 0000000..ad07a31
--- /dev/null
+++ b/docs/testing/features/US-26-DATA-ONBOARDING.md
@@ -0,0 +1,58 @@
+# US-26 — Import dữ liệu và onboarding
+
+**Capability:** US-26 — Import dữ liệu và onboarding · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/data-onboarding` cho import dữ liệu và onboarding. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US26-A`, khách `Khách thử 26`, số `0900000026`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/data-onboarding`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; preview fingerprint; commit batch atomic và rollback phụ thuộc an toàn. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **preview fingerprint; commit batch atomic và rollback phụ thuộc an toàn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewDataOnboardingTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-27-LIVE-PROMOTIONS.md b/docs/testing/features/US-27-LIVE-PROMOTIONS.md
new file mode 100644
index 0000000..3a3d980
--- /dev/null
+++ b/docs/testing/features/US-27-LIVE-PROMOTIONS.md
@@ -0,0 +1,58 @@
+# US-27 — Khuyến mãi, coupon và loyalty live
+
+**Capability:** US-27 — Khuyến mãi, coupon và loyalty live · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/promotions và /` cho khuyến mãi, coupon và loyalty live. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `PromotionsManage / SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US27-A`, khách `Khách thử 27`, số `0900000027`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/promotions và /`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; giải thích stacking; reserve/consume/release và reversal đúng một lần. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `PromotionsManage / SalesAccess`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **giải thích stacking; reserve/consume/release và reversal đúng một lần**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewPromotionTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-28-MOBILE-WAITER.md b/docs/testing/features/US-28-MOBILE-WAITER.md
new file mode 100644
index 0000000..b1f379a
--- /dev/null
+++ b/docs/testing/features/US-28-MOBILE-WAITER.md
@@ -0,0 +1,58 @@
+# US-28 — Mobile waiter qua LAN
+
+**Capability:** US-28 — Mobile waiter qua LAN · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/self-orders và waiter client` cho mobile waiter qua lan. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `WaiterAccess / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US28-A`, khách `Khách thử 28`, số `0900000028`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/self-orders và waiter client`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; pairing một lần, session hash/revoke, revision và dedup bill. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `WaiterAccess / SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **pairing một lần, session hash/revoke, revision và dedup bill**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewWaiterTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-29-WORKFORCE.md b/docs/testing/features/US-29-WORKFORCE.md
new file mode 100644
index 0000000..b10aa4b
--- /dev/null
+++ b/docs/testing/features/US-29-WORKFORCE.md
@@ -0,0 +1,58 @@
+# US-29 — Chấm công, lịch làm và báo cáo nhân sự
+
+**Capability:** US-29 — Chấm công, lịch làm và báo cáo nhân sự · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `/workforce` cho chấm công, lịch làm và báo cáo nhân sự. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `Workforce permissions`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US29-A`, khách `Khách thử 29`, số `0900000029`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `/workforce`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; attendance tách work session; correction/schedule/export có audit. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `Workforce permissions`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **attendance tách work session; correction/schedule/export có audit**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewWorkforceTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/testing/features/US-30-DOCUMENTATION.md b/docs/testing/features/US-30-DOCUMENTATION.md
new file mode 100644
index 0000000..a8bcbce
--- /dev/null
+++ b/docs/testing/features/US-30-DOCUMENTATION.md
@@ -0,0 +1,58 @@
+# US-30 — Tài liệu, UAT, đào tạo và triển khai
+
+**Capability:** US-30 — Tài liệu, UAT, đào tạo và triển khai · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh
+
+> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
+
+## Phạm vi
+
+Kiểm thử thủ công `docs/ và release gate` cho tài liệu, uat, đào tạo và triển khai. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).
+
+## Điều kiện tiên quyết
+
+- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
+- Hai tài khoản synthetic: một có quyền `QA / Deployment / Support`, một không có quyền; mở ca nếu màn hình yêu cầu.
+- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
+- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.
+
+## Dữ liệu kiểm thử
+
+Dùng mã `UAT-US30-A`, khách `Khách thử 30`, số `0900000030`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.
+
+## Kịch bản kiểm thử
+
+| Loại | Các bước | Kết quả bắt buộc |
+|---|---|---|
+| Happy path | Đăng nhập đúng quyền, mở `docs/ và release gate`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; documentation gate kiểm tra 30 guide, link và config drift; sign-off vẫn thủ công. Sau refresh, dữ liệu và tổng liên quan khớp. |
+| Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. |
+| Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. |
+| Permission denial | Dùng tài khoản thiếu `QA / Deployment / Support`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. |
+| Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. |
+| Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. |
+
+## Ảnh hưởng liên quan
+
+Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **documentation gate kiểm tra 30 guide, link và config drift; sign-off vẫn thủ công**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.
+
+## Dọn dẹp
+
+Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.
+
+## Automated test mapping
+
+- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~DocumentationQualityTests` với `POS_RUN_WEBVIEW_E2E=1`.
+- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
+- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
+- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.
+
+## Bằng chứng thủ công
+
+| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
+|---|---|---|---|---|---|---|
+| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
+
+Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____
+
+## Giới hạn đã biết
+
+Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

diff --git a/docs/user/CASHIER-GUIDE.md b/docs/user/CASHIER-GUIDE.md
new file mode 100644
index 0000000..5710008
--- /dev/null
+++ b/docs/user/CASHIER-GUIDE.md
@@ -0,0 +1,39 @@
+# Hướng dẫn Thu ngân
+
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập
+
+## Khi nào dùng và quyền
+
+Dành cho **Thu ngân**. Quyền tối thiểu điển hình: `SalesAccess / SalesCheckout`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.
+
+## Quy trình chuẩn
+
+Đăng nhập, mở ca, chọn món/khách/bàn, áp dụng ưu đãi được phép, thanh toán, in lại có đánh dấu và đóng ca.
+
+1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
+2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
+3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
+4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
+5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.
+
+## Không được làm
+
+Không thu lại khi QR/provider là Pending hoặc Unknown; không void/refund hay override khi thiếu quyền. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.
+
+## Lỗi thường gặp và xử lý an toàn
+
+- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
+- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
+- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
+- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
+- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.
+
+## Bài thực hành và tiêu chí đạt
+
+**Bài tập:** Hoàn tất một đơn tiền mặt và một đơn QR sandbox; xử lý validation và recovery mà số tiền, receipt và báo cáo khớp.
+
+Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).
+
+## Offline, provider và thiết bị
+
+Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).

diff --git a/docs/user/KITCHEN-GUIDE.md b/docs/user/KITCHEN-GUIDE.md
new file mode 100644
index 0000000..50a0d49
--- /dev/null
+++ b/docs/user/KITCHEN-GUIDE.md
@@ -0,0 +1,39 @@
+# Hướng dẫn Bar/Bếp
+
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập
+
+## Khi nào dùng và quyền
+
+Dành cho **Bar/Bếp**. Quyền tối thiểu điển hình: `KitchenAccess`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.
+
+## Quy trình chuẩn
+
+Nhận phiếu theo trạm, đọc option/note, chuyển Sent → In progress → Ready → Served và nhận biết IN LẠI/hủy món.
+
+1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
+2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
+3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
+4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
+5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.
+
+## Không được làm
+
+Không xóa lịch sử, không chế biến lại chỉ vì thấy phiếu reprint, không tự sửa giá hoặc bill. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.
+
+## Lỗi thường gặp và xử lý an toàn
+
+- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
+- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
+- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
+- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
+- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.
+
+## Bài thực hành và tiêu chí đạt
+
+**Bài tập:** Xử lý ticket thường, ticket hủy và reprint; trạng thái vẫn đúng sau restart.
+
+Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).
+
+## Offline, provider và thiết bị
+
+Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).

diff --git a/docs/user/OWNER-GUIDE.md b/docs/user/OWNER-GUIDE.md
new file mode 100644
index 0000000..28cd0ea
--- /dev/null
+++ b/docs/user/OWNER-GUIDE.md
@@ -0,0 +1,39 @@
+# Hướng dẫn Chủ cửa hàng
+
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập
+
+## Khi nào dùng và quyền
+
+Dành cho **Chủ cửa hàng**. Quyền tối thiểu điển hình: `ReportsAccess / SettingsManage theo phân quyền tối thiểu`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.
+
+## Quy trình chuẩn
+
+Xem doanh thu, giá vốn, ca, kênh, khách/loyalty và dashboard aggregate; duyệt chính sách và go-live.
+
+1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
+2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
+3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
+4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
+5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.
+
+## Không được làm
+
+Không dùng sandbox invoice/payment làm bằng chứng production; không cấp quyền rộng để tiện thao tác. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.
+
+## Lỗi thường gặp và xử lý an toàn
+
+- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
+- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
+- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
+- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
+- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.
+
+## Bài thực hành và tiêu chí đạt
+
+**Bài tập:** Đọc một ngày doanh thu, giải thích chênh lệch/correction, kiểm tra backup và quyết định Go/No-Go có căn cứ.
+
+Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).
+
+## Offline, provider và thiết bị
+
+Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).

diff --git a/docs/user/SERVICE-GUIDE.md b/docs/user/SERVICE-GUIDE.md
new file mode 100644
index 0000000..7788e87
--- /dev/null
+++ b/docs/user/SERVICE-GUIDE.md
@@ -0,0 +1,39 @@
+# Hướng dẫn Nhân viên phục vụ
+
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập
+
+## Khi nào dùng và quyền
+
+Dành cho **Nhân viên phục vụ**. Quyền tối thiểu điển hình: `SalesAccess / WaiterAccess`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.
+
+## Quy trình chuẩn
+
+Mở bill theo bàn, ghi option/note, gửi bếp, theo dõi Ready/Served, chuyển bàn hoặc dùng mobile waiter đã pair.
+
+1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
+2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
+3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
+4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
+5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.
+
+## Không được làm
+
+Không sửa bill đang thanh toán, không dùng token khách thay cho đăng nhập nhân viên, không bỏ qua revision conflict. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.
+
+## Lỗi thường gặp và xử lý an toàn
+
+- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
+- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
+- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
+- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
+- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.
+
+## Bài thực hành và tiêu chí đạt
+
+**Bài tập:** Tạo bill bàn, gửi bếp, xử lý một conflict và bàn giao đúng trạng thái không nhân đôi món.
+
+Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).
+
+## Offline, provider và thiết bị
+
+Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).

diff --git a/docs/user/TRAINING-AND-HANDOVER.md b/docs/user/TRAINING-AND-HANDOVER.md
new file mode 100644
index 0000000..dc979a9
--- /dev/null
+++ b/docs/user/TRAINING-AND-HANDOVER.md
@@ -0,0 +1,41 @@
+# Đào tạo và bàn giao cửa hàng
+
+**Applies to:** current development build · **Schema:** 1 · **Owner:** Training lead · **Last verified:** Chưa dry-run độc lập
+
+## Chuẩn bị
+
+Dùng máy/profile/database synthetic; xác nhận version/schema, quyền, toggle, backup và thiết bị/provider test. Giảng viên không dùng credential hoặc PII production. Chọn đúng guide: [Thu ngân](CASHIER-GUIDE.md), [Phục vụ](SERVICE-GUIDE.md), [Bar/Bếp](KITCHEN-GUIDE.md), [Quản lý](MANAGER-GUIDE.md), [Chủ cửa hàng](OWNER-GUIDE.md).
+
+## Demo script theo vai trò
+
+1. **Thu ngân:** login/mở ca → tạo đơn → khách/bàn/ưu đãi → cash và QR sandbox → receipt → Pending/Unknown → đóng ca.
+2. **Phục vụ:** mở bill bàn → option/note → gửi bếp → sửa với revision → chuyển/gộp/tách → mobile waiter revoke.
+3. **Bar/Bếp:** nhận delta/cancel → In progress/Ready/Served → phân biệt reprint → restart.
+4. **Quản lý:** menu/quyền/khuyến mãi/kho/đặt bàn → correction có lý do → report/cash/audit → backup/diagnostic.
+5. **Chủ cửa hàng:** đọc revenue/margin/channel/workforce → kiểm tra known issues và evidence → quyết định Go/No-Go.
+
+Mỗi demo phải có happy path, validation, permission denial, unavailable, restart/offline và recovery; xác minh persisted/report effects, không chỉ click.
+
+## Bài thực hành và tiêu chí năng lực
+
+Mỗi học viên tự chạy bài trong guide vai trò. **Đạt** khi hoàn tất không trợ giúp, giải thích badge/rủi ro, không nhân đôi payment/order, dùng đúng escalation và bảo vệ PII/secret. **Chưa đạt** phải học lại scenario lỗi trước khi dùng production.
+
+## Bàn giao vận hành
+
+- [ ] Tài khoản/quyền tối thiểu được xác nhận; không dùng chung mật khẩu.
+- [ ] Mỗi vai trò hoàn tất bài thực hành và recovery.
+- [ ] Backup/restore, update/rollback, payment Unknown, hardware failure và support bundle được diễn tập.
+- [ ] Known limitations, support contact, stop condition và rollback decision owner được nhắc lại.
+- [ ] Tài liệu offline có version phù hợp và link tới [go-live checklist](../deployment/GO-LIVE-CHECKLIST.md).
+
+| Vai trò | Học viên | Kết quả | Ngày | App/schema | Giảng viên | Chữ ký |
+|---|---|---|---|---|---|---|
+| Thu ngân | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
+| Phục vụ | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
+| Bar/Bếp | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
+| Quản lý | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
+| Chủ cửa hàng | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
+
+## Escalation
+
+Dừng khi payment/invoice chưa xác định, integrity/migration/restore lỗi, mất dữ liệu, secret/PII lộ, hoặc thiết bị có nguy cơ an toàn. Giữ nguyên evidence đã redaction, không tự sửa database, và theo [support runbooks](../support/RUNBOOKS.md).

diff --git a/scripts/test-documentation.ps1 b/scripts/test-documentation.ps1
new file mode 100644
index 0000000..d088928
--- /dev/null
+++ b/scripts/test-documentation.ps1
@@ -0,0 +1,12 @@
+param(
+    [string]$RepositoryRoot = "",
+    [string]$OutputDirectory = ""
+)
+
+$ErrorActionPreference = "Stop"
+$root = if ($RepositoryRoot) { [IO.Path]::GetFullPath($RepositoryRoot) } else { Split-Path -Parent $PSScriptRoot }
+if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root "artifacts\documentation-gate" }
+elseif (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
+
+& dotnet run --project (Join-Path $root "tools\Pos.DocumentationGate\Pos.DocumentationGate.csproj") -c Release -- $root $OutputDirectory
+exit $LASTEXITCODE

diff --git a/src/Pos.Core/DocumentationQuality.cs b/src/Pos.Core/DocumentationQuality.cs
new file mode 100644
index 0000000..063784d
--- /dev/null
+++ b/src/Pos.Core/DocumentationQuality.cs
@@ -0,0 +1,154 @@
+using System.Text.RegularExpressions;
+
+namespace Pos.Core;
+
+public sealed record DocumentationGateResult(bool Passed, IReadOnlyList<string> Errors, int FeatureGuideCount, int EnvironmentKeyCount);
+
+public static partial class DocumentationGateEvaluator
+{
+    public static readonly IReadOnlyList<string> RequiredDocuments =
+    [
+        "docs/README.md",
+        "docs/user/CASHIER-GUIDE.md",
+        "docs/user/SERVICE-GUIDE.md",
+        "docs/user/KITCHEN-GUIDE.md",
+        "docs/user/MANAGER-GUIDE.md",
+        "docs/user/OWNER-GUIDE.md",
+        "docs/user/TRAINING-AND-HANDOVER.md",
+        "docs/testing/README.md",
+        "docs/deployment/INSTALL-WINDOWS.md",
+        "docs/deployment/CONFIGURATION.md",
+        "docs/deployment/UPDATE-ROLLBACK.md",
+        "docs/deployment/BACKUP-RESTORE.md",
+        "docs/deployment/HARDWARE-COMPATIBILITY.md",
+        "docs/deployment/GO-LIVE-CHECKLIST.md",
+        "docs/support/RUNBOOKS.md",
+        "docs/support/DIAGNOSTIC-BUNDLE.md",
+        "docs/release/RELEASE-CHECKLIST.md",
+        "docs/release/KNOWN-ISSUES.md"
+    ];
+
+    private static readonly string[] RequiredGuideSections =
+    [
+        "## Phạm vi", "## Điều kiện tiên quyết", "## Dữ liệu kiểm thử", "## Kịch bản kiểm thử",
+        "## Ảnh hưởng liên quan", "## Dọn dẹp", "## Automated test mapping",
+        "## Bằng chứng thủ công", "## Giới hạn đã biết"
+    ];
+
+    public static DocumentationGateResult Evaluate(string repositoryRoot)
+    {
+        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
+        var root = Path.GetFullPath(repositoryRoot);
+        var errors = new List<string>();
+
+        foreach (var relativePath in RequiredDocuments)
+            if (!File.Exists(Resolve(root, relativePath)))
+                errors.Add($"Required document is missing: {relativePath}");
+
+        var featureDirectory = Resolve(root, "docs/testing/features");
+        var guides = Directory.Exists(featureDirectory)
+            ? Directory.GetFiles(featureDirectory, "US-*.md", SearchOption.TopDirectoryOnly)
+            : [];
+
+        for (var number = 1; number <= 30; number++)
+        {
+            var prefix = $"US-{number:00}-";
+            var matches = guides.Where(path => Path.GetFileName(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
+            if (matches.Length != 1)
+            {
+                errors.Add($"Expected exactly one feature guide with prefix {prefix}; found {matches.Length}.");
+                continue;
+            }
+
+            ValidateFeatureGuide(root, matches[0], errors);
+        }
+
+        ValidateLinks(root, errors);
+        var environmentKeyCount = ValidateEnvironmentCatalog(root, errors);
+        ValidateSecretExamples(root, errors);
+        return new DocumentationGateResult(errors.Count == 0, errors, guides.Length, environmentKeyCount);
+    }
+
+    private static void ValidateFeatureGuide(string root, string path, List<string> errors)
+    {
+        var relative = Relative(root, path);
+        var text = File.ReadAllText(path);
+        foreach (var field in new[] { "**Capability:**", "**Applies to:**", "**Schema:**", "**Owner:**", "**Last verified:**" })
+            if (!text.Contains(field, StringComparison.Ordinal))
+                errors.Add($"{relative}: missing metadata field {field}");
+        foreach (var heading in RequiredGuideSections)
+            if (!text.Contains(heading, StringComparison.Ordinal))
+                errors.Add($"{relative}: missing section '{heading}'.");
+        foreach (var scenario in new[] { "Happy path", "Invalid/boundary", "Disabled/unavailable", "Permission denial", "Restart/offline", "Failure/retry/recovery" })
+            if (!text.Contains(scenario, StringComparison.OrdinalIgnoreCase))
+                errors.Add($"{relative}: missing scenario '{scenario}'.");
+    }
+
+    private static void ValidateLinks(string root, List<string> errors)
+    {
+        var docsRoot = Resolve(root, "docs");
+        if (!Directory.Exists(docsRoot)) return;
+        foreach (var path in Directory.GetFiles(docsRoot, "*.md", SearchOption.AllDirectories))
+        {
+            var text = File.ReadAllText(path);
+            foreach (Match match in MarkdownLinkRegex().Matches(text))
+            {
+                var target = match.Groups[1].Value.Trim();
+                if (target.Length == 0 || target.StartsWith('#') || Uri.TryCreate(target, UriKind.Absolute, out _)) continue;
+                var cleanTarget = Uri.UnescapeDataString(target.Split('#')[0].Replace('/', Path.DirectorySeparatorChar));
+                var destination = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, cleanTarget));
+                if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase) || (!File.Exists(destination) && !Directory.Exists(destination)))
+                    errors.Add($"{Relative(root, path)}: broken local link '{target}'.");
+            }
+        }
+    }
+
+    private static int ValidateEnvironmentCatalog(string root, List<string> errors)
+    {
+        var catalogPath = Resolve(root, "docs/deployment/CONFIGURATION.md");
+        if (!File.Exists(catalogPath)) return 0;
+        var catalog = File.ReadAllText(catalogPath);
+        var keys = new HashSet<string>(StringComparer.Ordinal);
+        foreach (var sourceRoot in new[] { "src", "tests" })
+        {
+            var directory = Resolve(root, sourceRoot);
+            if (!Directory.Exists(directory)) continue;
+            foreach (var path in Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories))
+                foreach (Match match in EnvironmentKeyRegex().Matches(File.ReadAllText(path)))
+                    keys.Add(match.Groups[1].Value);
+        }
+        var scriptsDirectory = Resolve(root, "scripts");
+        if (Directory.Exists(scriptsDirectory))
+            foreach (var path in Directory.GetFiles(scriptsDirectory, "*.ps1", SearchOption.AllDirectories))
+                foreach (Match match in PowerShellEnvironmentKeyRegex().Matches(File.ReadAllText(path)))
+                    keys.Add(match.Groups[1].Value);
+        foreach (var key in keys)
+            if (!catalog.Contains($"`{key}`", StringComparison.Ordinal))
+                errors.Add($"Environment key '{key}' is used in code but absent from docs/deployment/CONFIGURATION.md.");
+        return keys.Count;
+    }
+
+    private static void ValidateSecretExamples(string root, List<string> errors)
+    {
+        var docsRoot = Resolve(root, "docs");
+        if (!Directory.Exists(docsRoot)) return;
+        foreach (var path in Directory.GetFiles(docsRoot, "*.md", SearchOption.AllDirectories))
+            if (UnsafeSecretRegex().IsMatch(File.ReadAllText(path)))
+                errors.Add($"{Relative(root, path)}: contains a suspicious literal secret assignment.");
+    }
+
+    private static string Resolve(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
+    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
+
+    [GeneratedRegex(@"\[[^\]]+\]\(([^)]+)\)")]
+    private static partial Regex MarkdownLinkRegex();
+
+    [GeneratedRegex("Environment\\.GetEnvironmentVariable\\(\\s*\"([A-Z][A-Z0-9_]+)\"")]
+    private static partial Regex EnvironmentKeyRegex();
+
+    [GeneratedRegex(@"\$env:(POS_[A-Z0-9_]+)", RegexOptions.IgnoreCase)]
+    private static partial Regex PowerShellEnvironmentKeyRegex();
+
+    [GeneratedRegex(@"(?im)^\s*(POS_[A-Z0-9_]*(?:TOKEN|SECRET|PASSWORD)[A-Z0-9_]*)\s*=\s*(?!<|\$|%|unset\b|empty\b|____)[^\s`]{8,}\s*$")]
+    private static partial Regex UnsafeSecretRegex();
+}

diff --git a/tests/Pos.Core.Tests/DocumentationQualityTests.cs b/tests/Pos.Core.Tests/DocumentationQualityTests.cs
new file mode 100644
index 0000000..082eab8
--- /dev/null
+++ b/tests/Pos.Core.Tests/DocumentationQualityTests.cs
@@ -0,0 +1,96 @@
+using Pos.Core;
+
+namespace Pos.Core.Tests;
+
+public sealed class DocumentationQualityTests : IDisposable
+{
+    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-doc-gate-" + Guid.NewGuid().ToString("N"));
+
+    [Fact]
+    public void Complete_contract_passes_and_discovers_environment_keys()
+    {
+        ArrangeCompleteRepository();
+
+        var result = DocumentationGateEvaluator.Evaluate(_root);
+
+        Assert.True(result.Passed, string.Join(Environment.NewLine, result.Errors));
+        Assert.Equal(30, result.FeatureGuideCount);
+        Assert.Equal(2, result.EnvironmentKeyCount);
+    }
+
+    [Fact]
+    public void Missing_guide_section_broken_link_and_undocumented_key_fail_actionably()
+    {
+        ArrangeCompleteRepository();
+        var guide = Path.Combine(_root, "docs", "testing", "features", "US-05-CAPABILITY.md");
+        File.WriteAllText(guide, File.ReadAllText(guide).Replace("## Dọn dẹp", "## Cleanup", StringComparison.Ordinal));
+        File.AppendAllText(Path.Combine(_root, "docs", "README.md"), "\n[broken](missing.md)\n");
+        File.WriteAllText(Path.Combine(_root, "src", "New.cs"), "Environment.GetEnvironmentVariable(\"POS_NEW_SECRET\");");
+
+        var result = DocumentationGateEvaluator.Evaluate(_root);
+
+        Assert.False(result.Passed);
+        Assert.Contains(result.Errors, error => error.Contains("US-05") && error.Contains("Dọn dẹp"));
+        Assert.Contains(result.Errors, error => error.Contains("broken local link") && error.Contains("missing.md"));
+        Assert.Contains(result.Errors, error => error.Contains("POS_NEW_SECRET") && error.Contains("absent"));
+    }
+
+    [Fact]
+    public void Suspicious_literal_secret_assignment_fails()
+    {
+        ArrangeCompleteRepository();
+        File.AppendAllText(Path.Combine(_root, "docs", "README.md"), "\nPOS_PROVIDER_TOKEN=actual-secret-value\n");
+
+        var result = DocumentationGateEvaluator.Evaluate(_root);
+
+        Assert.Contains(result.Errors, error => error.Contains("suspicious literal secret"));
+    }
+
+    private void ArrangeCompleteRepository()
+    {
+        foreach (var document in DocumentationGateEvaluator.RequiredDocuments)
+            Write(document, "# Document\n");
+        Write("docs/deployment/CONFIGURATION.md", "# Configuration\n\n| Key | Value |\n|---|---|\n| `POS_TEST_KEY` | test only |\n| `POS_SCRIPT_KEY` | test only |\n");
+        Write("src/Config.cs", "Environment.GetEnvironmentVariable(\"POS_TEST_KEY\");");
+        Write("scripts/test.ps1", "$value = $env:POS_SCRIPT_KEY\n");
+        for (var number = 1; number <= 30; number++)
+            Write($"docs/testing/features/US-{number:00}-CAPABILITY.md", Guide(number));
+    }
+
+    private static string Guide(int number) => $"""
+        # US-{number:00}
+
+        **Capability:** Capability {number} · **Applies to:** current build · **Schema:** 1 · **Owner:** QA · **Last verified:** Not independently verified
+
+        ## Phạm vi
+        Scope.
+        ## Điều kiện tiên quyết
+        Preconditions.
+        ## Dữ liệu kiểm thử
+        Synthetic data.
+        ## Kịch bản kiểm thử
+        Happy path; Invalid/boundary; Disabled/unavailable; Permission denial; Restart/offline; Failure/retry/recovery.
+        ## Ảnh hưởng liên quan
+        Effects.
+        ## Dọn dẹp
+        Cleanup.
+        ## Automated test mapping
+        Mapping.
+        ## Bằng chứng thủ công
+        Tester: ____
+        ## Giới hạn đã biết
+        None recorded.
+        """;
+
+    private void Write(string relativePath, string content)
+    {
+        var path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
+        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
+        File.WriteAllText(path, content);
+    }
+
+    public void Dispose()
+    {
+        if (Directory.Exists(_root)) Directory.Delete(_root, true);
+    }
+}

diff --git a/tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj b/tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj
new file mode 100644
index 0000000..61d73f9
--- /dev/null
+++ b/tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj
@@ -0,0 +1,11 @@
+<Project Sdk="Microsoft.NET.Sdk">
+  <PropertyGroup>
+    <OutputType>Exe</OutputType>
+    <TargetFramework>net10.0</TargetFramework>
+    <ImplicitUsings>enable</ImplicitUsings>
+    <Nullable>enable</Nullable>
+  </PropertyGroup>
+  <ItemGroup>
+    <ProjectReference Include="..\..\src\Pos.Core\Pos.Core.csproj" />
+  </ItemGroup>
+</Project>

diff --git a/tools/Pos.DocumentationGate/Program.cs b/tools/Pos.DocumentationGate/Program.cs
new file mode 100644
index 0000000..c762a3d
--- /dev/null
+++ b/tools/Pos.DocumentationGate/Program.cs
@@ -0,0 +1,56 @@
+using System.Text.Json;
+using Pos.Core;
+
+if (args.Length is < 1 or > 2)
+{
+    Console.Error.WriteLine("Usage: Pos.DocumentationGate <repository-root> [output-directory]");
+    return 64;
+}
+
+try
+{
+    var root = Path.GetFullPath(args[0]);
+    var output = Path.GetFullPath(args.Length == 2 ? args[1] : Path.Combine(root, "artifacts", "documentation-gate"));
+    var result = DocumentationGateEvaluator.Evaluate(root);
+    Directory.CreateDirectory(output);
+    var payload = new
+    {
+        Status = result.Passed ? "Passed" : "Failed",
+        RecordedAt = DateTimeOffset.UtcNow,
+        Commit = TryReadCommit(root),
+        result.FeatureGuideCount,
+        result.EnvironmentKeyCount,
+        result.Errors
+    };
+    await File.WriteAllTextAsync(Path.Combine(output, "documentation-evidence.json"),
+        JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
+    await File.WriteAllLinesAsync(Path.Combine(output, "documentation-evidence.md"),
+    [
+        "# Documentation gate evidence", "", $"- **Status:** {payload.Status}",
+        $"- **Commit:** `{payload.Commit}`", $"- **Feature guides:** {result.FeatureGuideCount}",
+        $"- **Environment keys:** {result.EnvironmentKeyCount}", "", "## Findings", "",
+        .. result.Errors.Count == 0 ? ["None."] : result.Errors.Select(error => $"- {error}")
+    ]);
+    Console.WriteLine($"Documentation gate: {payload.Status} ({result.FeatureGuideCount} guides, {result.EnvironmentKeyCount} environment keys)");
+    foreach (var error in result.Errors) Console.WriteLine($"- {error}");
+    return result.Passed ? 0 : 2;
+}
+catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
+{
+    Console.Error.WriteLine($"Documentation gate could not run: {exception.Message}");
+    return 65;
+}
+
+static string TryReadCommit(string root)
+{
+    try
+    {
+        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", "rev-parse HEAD")
+        {
+            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
+        });
+        process?.WaitForExit(5000);
+        return process?.ExitCode == 0 ? process.StandardOutput.ReadToEnd().Trim() : "UNKNOWN";
+    }
+    catch { return "UNKNOWN"; }
+}


Do not invoke any skill. Return only the review result.
