# Checklist nghiệm thu LAN, loyalty và triển khai còn lại

Áp dụng: commit `fc68be0` (Development/schema 1/protocol 2). Owner: Product QA + Deployment; người nghiệm thu triển khai phải khác tác giả. Đây là kế hoạch nghiệm thu, không phải chứng nhận release.

## Bằng chứng hiện có

- Native Windows LAN draft/preparation trước đây **42/42 PASS** (`lan-loyalty-authorized-medium.trx`) là bằng chứng lịch sử. Payloads tại commit `fc68be0` đã **42/42 PASS, 0 skipped** (`lan-current-commit-draft-preparation.trx`) trên filter `LanDraftBill|LanCheckoutPreparation`, với exact-payload Low→Medium→Low được người dùng cho phép; đây là bằng chứng lịch sử, đã được strict-source 47/47 thay thế như ghi ở dòng 18. Đây không phải bằng chứng Wi-Fi hoặc gói signed đã cài.
- Review bảo mật độc lập: không có phát hiện cần sửa trong phạm vi hold/release, owner/manager, remote allowlists và startup diagnostics; reviewer không chạy test.
- Backup/restore + upgrade safety cô lập: **17/17 PASS**, `remaining-acceptance-backup-upgrade-preflight.trx`; không phải upgrade/rollback MSIX.
- Native Local backup/restore trên fresh Debug publish: **3/3 PASS, 0 skipped**, `remaining-acceptance-native-backup-restore.trx`: roundtrip DB/assets, corrupt/wrong-confirmation denial + retry, fresh-target sale denial tới khi signed reissue. Không phải cài/update/rollback gói signed.

## 1a. Kết quả cập nhật trên Android thật (xem chi tiết trong [LAN-PHYSICAL-ANDROID](LAN-PHYSICAL-ANDROID.md#real-device-findings-and-fixes-2026-10-09))

- **Nguyên nhân discovery thất bại đã được chứng minh bằng số đếm trên thiết bị:** .NET trên Android báo `wlan0` là `NetworkInterfaceType.Unknown` nên discovery có 0 target và không gửi gói nào. Đã sửa `LanDiscovery.IsEligibleInterface` (chỉ chấp nhận tên Android chính xác cho loại Unknown; Tunnel/Ppp/rmnet/tun bị loại; 33/33 + 61/61 test). Đã thêm gửi lại cùng một query tối đa 3 lần trong deadline 3 giây vì UDP broadcast qua Wi-Fi bị mất gói (đo được từ 5/13 đến 12/12 tùy thời điểm trên kết nối 2,4 GHz yếu) — **không** khẳng định discovery đáng tin cậy; nhập endpoint thủ công vẫn là đường dự phòng.
- Lỗi accessibility thật đã sửa: nút chọn Server hiển thị `aria-pressed=""`, nay là `"true"/"false"`.
- Physical mobile UI regression trên APK CSS tiền-strict đã PASS trong suite 2026-10-10: field-error/aria, giữ chạm dock không zoom, manual-endpoint navigation/selected state. E2E không thay thế UAT độc lập; bàn phím OS, safe-area khác 0, thanh cử chỉ, xoay màn hình và TalkBack vẫn chưa xác minh.
- Baseline physical WLAN suite on commit `fc68be0` passed 6 executable cases with one multi-device skip and 0 failures. After the shared font/title CSS change but before strict JSON DTO, the physical suite passed **6 PASS / 1 multi-device NotExecuted / 0 FAIL** in 10m23s (`current-font-title-physical-android-wifi.trx`). Current APK was installed to the dedicated `lane2e` package via `install -r`, no clear/uninstall; ADB reported `device` after the run. Earlier stale-enrollment failures remain historical. Strict-JSON follow-up built and aapt-verified the dedicated lane2e APK ([artifact](../../artifacts/remaining-acceptance/physical-lan-strict-r17/client/com.beansandbills.pos.lane2e-Signed.apk), SHA-256 `E616EBC5FDC2133D3A07C44C074FC73AA32CBCF19B75934FF8C4079DB5CD7F5F`); harness safety contracts passed 11/11 ([TRX](../../tests/Pos.E2E.Tests/TestResults/android-harness-contracts-strict-r17.trx)). The phone went offline before physical E2E startup; after USB-debug approval it appeared briefly, but preflights then alternated unauthorized/closed/offline and WLAN routing could not be verified. No install or device test ran; strict-source Android protocol evidence remains pending. Multi-device, native IME/safe-area, TalkBack and loyalty manual UAT are still open.
- Pre-strict checkpoint 2026-10-10: Core **720/720 PASS** and focused App LAN authority/discovery/UI **170/170 PASS** (historical for the final DTO/adapter); `LanPreparedSettlementTests` 75/75 and inventory-toggle snapshot coverage are unchanged. Pre-strict CSS-updated Windows draft/preparation E2E **42/42 PASS, 0 skipped** (`lan-current-style-payload-draft-preparation.trx`) and its `LanMultiClient` group **7/7** (`lan-current-style-payload-multi-client.trx`) are historical for the final DTO/adapter; they cover independent Clients, racing writes/payments and Server UI. Final strict-source results follow below. The earlier `lan-current-commit-draft-preparation.trx` remains pre-style baseline; physical two-Android concurrency remains open. Final strict draft JSON/member hardening: Core `LanDraftBillTests` is 19/19 and focused App storage/host/workspace/composition is 68/68. On final role hashes, `LanDraftBill|LanCheckoutPreparation` passed 47/47; the 54-case union with `LanMultiClient` was 53/54 due one transient Server local-sale back-button race, then that exact case passed 1/1 in isolation. Every unique case has final-payload pass evidence, with the aggregate failure retained in the log; prior 42/42 and 7/7 results are pre-strict history. After the shared font/title CSS fix, rebuilt WebView `WebViewDesignTests|WebViewMobileNavigationTests` passes **50/50** (`post-font-title-fix-design-and-mobile.trx`); `DesignSystemContract` unit selection **20/20 PASS** (`post-library-update-design-contract.trx`). The audit confirms Manrope/EB Garamond fonts loaded and the setup title at 20px/27px. The earlier broad design run's 16 font/title failures are resolved. The pre-strict CSS APK physical WLAN/mobile suite passed **6/6 executable + 1 multi-device NotExecuted** (`current-font-title-physical-android-wifi.trx`); this remains UI/transport evidence, not strict-source Android protocol acceptance; field errors/held-touch/no-zoom, endpoint, permission and discovery scenarios passed. The earlier 6/1 `fc68be0` result remains historical. Full App run before toggle fix was **863 PASS / 4 skipped / 1 intermittent socket reset**; socket-reset group passed isolated 15/15. Remaining: signed package, physical two-Android concurrency, native keyboard/safe-area behavior, repeated/second-network Wi-Fi reliability and manual loyalty UAT.
- Các mục dưới đây vẫn là kế hoạch/RETEST REQUIRED trừ khi ghi khác.

## 1. Thiết bị và Wi-Fi — BLOCKED, retest required

Discovery fix and bounded retries have physical baseline evidence: one suite on commit `fc68be0` returned 6 PASS / 1 multi-device SKIP / 0 FAIL over WLAN; the pre-fix 0/3 (`remaining-physical-android-wifi.trx`) is historical. That baseline APK was built/aapt-verified (SHA-256 `C4F6D83F05B948124A3EFD6521365CF5B23E4BD18BC5753427A6ABDA82DCB430`) and installed only to lane2e. The current-source APK with the shared font/title CSS fix (SHA-256 `F0988B743D84CA0C0BAACEA314A9918C9520033884C70E0B21EDD60C886B6CEE`) is installed to lane2e via `install -r`, no clear/uninstall; the current physical suite passed for typography/touch/navigation; that APK predates the strict draft DTO and is not current Android protocol evidence. A strict-source APK has since been built/aapt-verified, but no installation or physical run occurred after the phone went offline; see [physical Android status](LAN-PHYSICAL-ANDROID.md). Independent manual visual UAT is still open. ADB returned `device` after the current-source 10m23s run; previous intermittent `offline` status remains part of the transport risk. Windows native draft/preparation E2E on prior authorized payloads passed 42/42; apphost labels restored Low. Current-style Windows Debug Server/Client roles have since been rebuilt under `artifacts/remaining-acceptance/windows-current-font-title/`: apphost SHA-256 `1B6253E49197162819D296579EE167FACC206CA3D09668C5CA225B790D265D50`, Server DLL `338D70D2EED9AA4A1A3852170C89D034569ECF21DD3C47A8DD32A30E4D5CDDD2`, Client DLL `627FA5AF2F205C8D952ECB3EC078D9A722BF4FC11B6AC062C3762F956E0AD9A9`; labels Low. The pre-strict Server/Client payloads passed native Windows draft/preparation **42/42** under separate exact-hash authorization; that result is historical. Final strict payload passes **47/47**, while the combined 54-case selection was 53/54 with one transient local-sale back-button timeout that passed 1/1 in isolation (see [LAN draft acceptance](LAN-DRAFT-BILL.md)). Physical, native draft/preparation and native multi-client authorizations were separate and apply only to their respective exact-payload runs. No DACL/firewall/trust changes.

- [x] Current-source physical run lasted 10m23s and completed with ADB `device` afterward. The earlier baseline run later returned `offline`; continue monitoring USB/WLAN stability.
- [x] Chỉ dùng package test riêng `com.beansandbills.pos.lane2e`; một lần `pm clear` đã được người dùng cho phép và đã chỉ định riêng package này. Không chạm app kinh doanh.
- [x] Baseline APK for `fc68be0` verified by aapt and installed via `install -r` to `com.beansandbills.pos.lane2e` only; arm64-v8a, SHA-256 `C4F6D83F05B948124A3EFD6521365CF5B23E4BD18BC5753427A6ABDA82DCB430`. No clear/uninstall.
- [x] Current-source lane2e APK built/aapt-verified with Manrope/20px-title changes; `com.beansandbills.pos.lane2e`, debuggable arm64-v8a, SHA-256 `F0988B743D84CA0C0BAACEA314A9918C9520033884C70E0B21EDD60C886B6CEE`. Installed via `install -r` to the dedicated package; no clear/uninstall or other package touched.
- [x] Current test run verified Android route over `wlan0`, Server responder listener on its LAN address, and WLAN transport; no reverse tunnel. Do not change firewall/trust store/integrity labels beyond exact authorized payloads.
- [x] Current suite used `POS_E2E_ANDROID_TRANSPORT=wifi`; no `adb reverse`.
- [x] Final-source `LanMultiClient` scenarios: six passed in the 54-case selection; the sole Server-local-sale back-button timeout passed 1/1 on an isolated retry with the same hashes. All seven unique scenarios have pass evidence; the first aggregate run remains 53/54 (see `lan-strict-json-final-54-current.trx`).
- [ ] Physical Android concurrency still needs two explicit Android devices; the physical suite's multi-client case remains NotExecuted until the second phone is connected.
- [x] Current-source `WebViewPhysicalAndroidLanTests|WebViewPhysicalAndroidMobileTests|WebViewPhysicalAndroidWifiDiagnosticTests`: **6 PASS / 1 multi-device NotExecuted / 0 FAIL**, 10m23s (`current-font-title-physical-android-wifi.trx`). The multi-client case still needs a second Android.

Các khóa môi trường/harness hiện có: xem [cấu hình](../deployment/CONFIGURATION.md) và [hướng dẫn Android LAN](LAN-PHYSICAL-ANDROID.md). Không có khóa cấu hình khách hàng mới.

Historical physical mobile UI checks (four runs on the `fc68be0` baseline) are superseded for the automated cases by the current-source run: manual-endpoint WLAN diagnostic (FieldError/aria and held-touch/no-zoom), pairing/payment route, permission denial, discovery selection/retry, and repeated discovery delivery all passed. Current APK was installed via `install -r` only; no data clear. This is automated physical evidence, not independent operator UAT. Native IME occlusion, nonzero safe-area, gesture bar, rotation, TalkBack, second-network reliability, and loyalty manual UAT remain open.

## 2. Loyalty — RETEST REQUIRED, cần thao tác/xác nhận UAT

Dùng profile và khách hàng tổng hợp, policy đã lưu, module phù hợp, ca mở, account owner/manager và account thiếu quyền. Ghi build identity và kết quả từng bước:

| Ca | Kết quả cần xác nhận | Trạng thái |
|---|---|---|
| Lưu draft loyalty | Một Reserve gắn bill, actor/shift/time do Server tạo; không ghi ledger từ Client | RETEST REQUIRED |
| Discount invalid sau loyalty intent | Không bill/receipt/hold/audit thành công mồ côi | RETEST REQUIRED |
| Clear workspace của bill đã lưu | Hold vẫn tồn tại; mở lại bill và prepare/checkout hợp lệ | RETEST REQUIRED |
| Open bill còn adjustment Loyalty | Release bị chặn; không mất hold dùng để thanh toán | RETEST REQUIRED |
| Voided bill / supported removal đã persist | Owner recover sau đổi ca, retry không Release trùng | RETEST REQUIRED |
| Manager recovery | PromotionsManage + ca mở + lý do; audit actor/ca/lý do; thiếu quyền/ca/lý do bị từ chối | RETEST REQUIRED |
| Sai owner/order code hoặc vượt policy | Fail closed, không tác động balance/ledger | RETEST REQUIRED |
| Payment Pending/Unknown | Không release, không thu lại; bảo toàn intent và reconcile original receipt | RETEST REQUIRED |
| Restart/mất mạng/lost reply | Retry đúng intent, settlement/redeem/earn đúng một lần; history/report khớp | RETEST REQUIRED |

Hướng dẫn đầy đủ: [LAN draft](LAN-DRAFT-BILL.md#cross-register-server-priced-bill-retest), [US-07](features/US-07-LOYALTY.md). Sau test chỉ cleanup synthetic fixtures bằng workflow được hỗ trợ, sau khi đối soát toàn bộ intent/hold.

## 3. UI trên Android thật — RETEST REQUIRED

- [ ] Chạm/giữ bottom navigation không phóng to; route/selected state đúng.
- [ ] Bàn phím mềm không che field-error/action, focus và scroll vẫn dùng được.
- [ ] Safe-area ở cạnh dưới, xoay màn hình, viewport hẹp và text scaling.
- [ ] FieldError compact, nằm ngay dưới control, invalid/disabled/empty/populated thống nhất; không renderer error.

Không dùng Windows viewport emulation thay cho Android touch/keyboard/safe-area acceptance. Xem [mobile navigation](ANDROID-MOBILE-NAVIGATION.md).

## 4. Rehearsal signed Windows — CHỜ GÓI VÀ KẾT NỐI

Người dùng đã xác nhận có máy/VM sạch và người nghiệm thu; cách truy cập chưa được cung cấp. Hiện chưa có cặp gói release old/new hợp lệ. MSIX UAT cũ tìm thấy có trạng thái chữ ký `UnknownError`, không được dùng để nghiệm thu bản hiện tại hoặc tự thêm trust.

- [ ] Chuẩn bị signed candidate immutable từ full commit `fc68be0` (hoặc commit release kế tiếp), kèm artifact hashes; không gán build dirty-tree cho commit khác. Commit code hiện tại đã qua review và được tạo theo yêu cầu; chưa push hay phát hành candidate.
- [ ] Hai gói old/new không trùng hash; signature `Valid`, publisher đúng `CN=Beans and Bills`, machine-context trust hợp lệ, package identity/version đúng. Không truyền password/private key trong chat/log.
- [ ] Máy/profile sạch riêng: không BeansAndBills.POS đang cài và không dữ liệu POS có sẵn; snapshot VM trước khi bắt đầu. Không dùng `-AllowDestructiveReset` hoặc máy vận hành.
- [ ] Chạy preflight chỉ đọc trên checkout candidate (các placeholder dưới đây phải thay bằng đường dẫn thật):

```powershell
./scripts/test-windows-upgrade.ps1 `
  -OldPackage '<trusted-previous.msix>' `
  -NewPackage '<trusted-candidate.msix>' `
  -CandidateCommit '<full-candidate-commit>' `
  -PreflightOnly
```

- [ ] Chỉ sau khi xác nhận phạm vi thao tác trên VM sạch mới chạy rehearsal không `-PreflightOnly`. Script thực hiện install OLD, seed synthetic DB, upgrade NEW, kiểm dữ liệu/assets/backup/readiness, uninstall NEW và retention. Nó không phải script downgrade/rollback; không chạy toàn bộ release gate trên máy phát triển.
- [ ] Nghiệm thu rollback riêng: stop/reconcile payments, coupon/loyalty holds và mọi pending LAN intent trên original endpoint/pin; backup toàn DB và bảo toàn Client SecureStorage; kiểm backup; giữ matching binary/library/assets. Không downgrade khi intent/hold chưa đối soát.
- [ ] Không bật hai Server cùng shop. Sau rollback kiểm login/license/shift, pricing, thanh toán đúng một lần, history/report/audit và stock; giữ dữ liệu mới cho đối soát, không chép DB cũ đè lên giao dịch mới.
- [ ] Người thứ hai lưu checklist đã ký/xác nhận, candidate hash, timestamp, sanitized evidence và known issues theo [release checklist](../release/RELEASE-CHECKLIST.md).

Xem [cài Windows](../deployment/INSTALL-WINDOWS.md), [update/rollback](../deployment/UPDATE-ROLLBACK.md). Không thay đổi schema, backup-format, installer/config/secret hay uninstall-retention trong checklist này.

## Điều kiện đóng

Không chuyển manual PASS nếu thiếu quan sát người nghiệm thu. Chỉ cập nhật kết quả theo từng ca có bằng chứng; failed/skipped/startup-blocked vẫn chưa nghiệm thu. Không coi 42 native hoặc 17 Core là chứng nhận thiết bị thật, ký gói, restore/downgrade cài đặt hay GA. Code đã commit `fc68be0`; chưa push.
