# Nghiệm thu E2E điều hướng di động

- Phiên bản: Development, schema 1; UI commits `6793c5a`, test suite `92d8f1f`.
- Owner: nhóm phát triển POS. Trạng thái: **chưa nghiệm thu**.
- Phạm vi: Windows MAUI/WebView2 thật với viewport 320–1440px; không thay thế Android, bàn phím mềm, safe-area thật hoặc UAT độc lập.

## Lỗi khởi động đã xác định

Lượt chạy đầu và test đối chứng `WebViewNavigationTests.Page_navigation_preserves_shell_and_document` đều không vượt qua bootstrap. Log đối chứng có `NotifyUnhandledException` và `Failed to fetch dynamically imported module: https://0.0.0.1/_content/BlazorHybrid.TitleBarKit/titlebar.js`, stack tại `HybridTitleBar.OnAfterRenderAsync`.

Output Debug có `wwwroot/titlebar.js`, còn `_content/BlazorHybrid.TitleBarKit` chỉ có bản nén `.gz`/`.br`. Build manifest đặt `CopyToOutputDirectory=Never`, `CopyToPublishDirectory=PreserveNewest` cho JS/CSS gốc của RCL. Cần kiểm tra publish và chạy smoke trước khi chạy cả nhóm. Không tăng timeout, không bỏ titlebar, không đổi import về development root để che lỗi.

**Đính chính:** chưa có bằng chứng process của luồng khác gây lỗi. Test đối chứng thất bại không tự chứng minh lỗi môi trường; log module và kiểm tra asset mới là bằng chứng cụ thể. Lượt chạy thất bại không được ghi là NOT RUN hoặc PASS.

## Bộ test cần chạy

Đặt `POS_RUN_WEBVIEW_E2E=1`; chạy smoke shell trước, rồi `FullyQualifiedName~WebViewMobileNavigationTests`, các case mobile cập nhật trong `WebViewNavigationTests`, case entitlement cập nhật trong `WebViewDistributionTests` và downstream cart/checkout/auth có liên quan. Giữ TRX, log và screenshot lỗi; ghi chính xác passed/failed/skipped.

Các case bao gồm breakpoint 768px, lưới 2/3 cột, tab ưu tiên theo quyền, link launcher, active tab, resize/history replace/dispose, cart/checkout/dialog, cashier/URL denial, feature toggle, forced colors/reduced motion/keyboard, restart. Không chạy full suite mặc định.

## Bằng chứng 2026-10-04

- Debug publish chứa JS/CSS gốc trong `_content`; startup đã vượt qua bootstrap.
- Smoke publish: **1/2 PASS**, case wide-launcher đạt; desktop navigation thất bại sau bootstrap (URL đổi nhưng heading vẫn là trang cũ).
- Nhóm mobile đầy đủ: **22/29 PASS, 7 lỗi, 0 skipped**, 9m12s; `tests/Pos.E2E.Tests/TestResults/nav-published-full.trx`. Model 320–1440px, grid 2/3 cột, resize giữ input, rapid tabs, cart/checkout và restart có case đạt. Không suy rộng thành nghiệm thu.
- Lỗi còn lại: cashier active tab; dialog Escape (configurator cố ý non-dismissable); every-tile bị detach; reduced-motion theme `.01ms` khác assert `0s`; watcher-disposal route đổi về home; settings URL đổi nhưng heading còn launcher; tab active snapshot chưa render. Cần phân biệt lỗi assert với lỗi UI, không tăng timeout để che lỗi.
- Preflight asset: **3/3 PASS**, `nav-asset-preflight.trx`; không phải feature E2E.
- Rerun sửa assert từ runner cây chính: **0/3**, lỗi CDP `EPERM mkdtemp` tại thư mục temp sibling trước assert. Không đổi ACL/label.
- Rerun cùng sửa assert bằng runner worktree đã chạy được nhóm 29 case: **2/3 PASS**, `nav-assertion-corrections-worktree.trx`. Dialog Hủy và reduced-motion đạt; active tab vẫn không cập nhật sau 5s dù URL đã đổi. Không phải chỉ là snapshot timing. Readiness cashier đã đổi từ `/orders` (không có quyền) sang `/bills` (được phép và cần snapshot licence), cần rerun flow cashier.

## Active tab: cơ chế ghi đè đã cô lập

Probe tạm trong worktree (không đưa vào sản phẩm) ghi nhận URI injected component và URI của shared NavState đều là `/`, snapshot đã loaded, nhưng anchor không có `aria-current`. Phép đối chứng cùng app publish, tắt riêng `up.status.config.navSelectors` ở runtime, làm case tab navigation từ đỏ thành **1/1 PASS**, `nav-unpoly-status-disabled-diagnostic.trx`.

[Unpoly 3.14.3 status source](https://github.com/unpoly/unpoly/blob/v3.14.3/src/unpoly/status.js) mặc định chọn cả `nav` và `[up-nav]`; `updateNav` ghi/xóa `aria-current` dựa trên **Unpoly layer location**, không phải `NavigationManager`. [Tài liệu up-nav](https://unpoly.com/up-nav) mô tả cơ chế này. Fix sản phẩm chỉ đặt `up-nav="false"` trên bottom navbar để loại khỏi compiler status; giữ nguyên compiler component và router Blazor. Component/state/catalog sau fix **31/31 PASS**, `nav-unpoly-exclusion-components.trx`. Fix thật trên bản publish đạt **5/5 native E2E, 0 skipped**, `nav-unpoly-exclusion-native.trx`: tab active, cashier+denied URL, settings heading, watcher disposal và desktop shell navigation. Không có override JS hoặc probe trong bản verify. Đối chứng runtime không được tính là nghiệm thu sản phẩm. Chưa chứng minh riêng cơ chế các lỗi heading/watcher cũ; case đã đạt trên lượt fix, cần nhóm đầy đủ xác nhận.

## Lượt đầy đủ trên fix `a941a3a`

`nav-fixed-full.trx`: **26/31 PASS, 5 lỗi, 0 skipped**, 16m36s, cùng bản publish không có probe/override. Bao gồm 29 case mobile + hai case mobile shell cũ. Test every-tile đã mạnh hơn: đúng URL và heading cho từng route, không nhận access-denied/wrong-page là thành công.

Năm lỗi còn lại: every-tile giữ heading Chức năng tại Báo cáo chi nhánh; watcher-disposal chuyển về home; settings vẫn heading Chức năng; hai case shell 390/320px giữ heading cũ. Những case chuyển trang đã đạt trong nhóm 5 trước đó nhưng thất bại khi chạy đầy đủ; chưa có nguyên nhân được chứng minh. Không tăng timeout hay retry toàn case để xóa bằng chứng. Feature vẫn **INCOMPLETE**.

## Trạng thái bổ sung

`nav-toggle-logout-license.trx`: **3/3 PASS, 0 skipped**, 2m03s, cùng bản publish: tắt quản lý bàn loại tab rồi backfill đúng thứ tự và giữ sau restart; logout từ account launcher xóa navigation; signed subscription tiers đồng nhất launcher/sidebar và URL denial. Không thay thế năm lỗi còn lại của lượt đầy đủ.

## Callback viewport đến muộn

Test deterministic mới: launcher còn mounted khi URI đã chuyển `/bills`; `OnWide` cũ điều hướng về `/` sai (**1/1 FAIL**, `nav-late-wide-red.trx`). Đây là trạng thái router giữ trang cũ trong admission, không phải bằng chứng mọi listener đều bị leak. Fix kiểm tra current path bên trong dispatcher callback trước khi navigate; component/state/catalog/router **37/37 PASS**, `nav-late-wide-green.trx`. Native verification trên publish không có probe: **3/3 PASS, 0 skipped**, `nav-late-wide-native.trx` (leave launcher, widen/history replace, direct wide launch). Full-group acceptance vẫn chưa đạt.

Probe admission riêng (không đưa vào sản phẩm) cho thấy case Reservations đã admit/render, screenshot cuối có trang Reservations trong khi assert heading timeout. Cần đo/render-readiness trước khi kết luận bridge mất event hoặc tăng timeout; bằng chứng này không đổi failed thành pass.

## Đo readiness, không nghiệm thu bằng tăng timeout

Sau guard viewport, recheck bốn case còn lỗi trước đó: **3/4 PASS, 1 lỗi**, `nav-heading-recheck.trx`; every-tile vẫn giữ heading launcher ở lúc assert. Diagnostic riêng (không merge test timeout) đo từ bắt đầu click tới đúng URL+heading với heading budget 15s: root 6405ms, Reservations 13555ms, History 7471ms, CashLedger 6715ms, EInvoices 8827ms, DailyReports 12080ms, BranchReports 9474ms, Promotions 29942ms (bao gồm click/actionability). Cuối cùng every-tile vẫn **FAILED** sau 2m59s, `nav-route-readiness-timing.trx`. Các số này bao gồm automation, không phải benchmark sản phẩm; cũng không chứng minh nguyên nhân storage/CPU/renderer. Không merge tăng timeout để biến bằng chứng này thành acceptance. Cần phân tích admission/load/DOM-ready latency và fix có regression test trước khi chạy lại toàn nhóm.

2026-10-04 targeted Promotions rerun: route-stage browser diagnostics measured admission at **22 ms**, but the later diagnostic MutationObserver reported the heading **23.5 s** after the `/promotions` history update. That timestamp is observer delivery, not proof of the exact insertion instant: an earlier synchronous compiler observer can delay subsequent callbacks and painting. That disproves the earlier working theory that this particular delay was authorization/licence/settings admission. The promotion/coupon form dialogs (including their calendars/selectors) are now mounted only on first use; no assertion timeout was raised. Fresh-session tile plus feature-toggle and promotion/checkout affected group then passed **9/9, 0 skipped** (`promotion-nav-checkout-e2e-final.trx`). This narrows the rendering issue and verifies the focused flows, but no controlled before/after benchmark proves the dialog subtrees were the sole cause. The full mobile suite, Android touch/safe-area/keyboard checks and independent UAT remain incomplete.

### Expanded clean-build verification (no diagnostic probes)

`nav-promotions-clean-native-final.trx`: **36/39 PASS, 3 FAILED, 0 skipped**, 7m17s, selecting all `WebViewMobileNavigationTests`, `WebViewMobileNavigationStateTests` and `WebViewPromotionTests`. The isolated fresh-session Promotions tile passed. Failures: every-tile heading remained `Chức năng` while expecting `Bảng giá & phụ thu`; live coupon editor field did not become ready within 15s (teardown later showed the full editor); paid coupon/loyalty refund setup timed out returning to Sales after payment. These failures are unresolved: the earlier 9/9 focused result is not broad acceptance. No timeout increase or test retry was applied.

Cleaned component/identity/checkout/design/accessibility regression suite: **124/124 PASS**, `nav-promotions-final-contracts2.trx`, including a gated initialization test proving the checkout Back button cannot release before opening and same-actor permission revocation notifying navigation. Android Local Debug APK publish succeeded (`android-local-navfix-publish.utf8.log`), with two duplicate SQLite native-library packaging warnings; it predates the final permission-fingerprint addition. `adb devices -l` listed no connected device. APK compilation is not Android interactive or physical/manual UAT evidence. No new configuration, secret, schema, installer identity or backup-format changes; rebuild/restart required. US27/US34 and downstream auth/checkout manual cases remain RETEST REQUIRED.

## POS compiler bridge: overlapping subtree scans

The POS host uses Unpoly compilers, not the library's standalone MutationObserver driver. Its old observer called `up.hello` for every added element in a batch, including a parent and all descendants. Date-picker Select compilers also inject option subtrees, amplifying repeated scans. The host now compiles only live topmost added roots, ignores additions already detached, and retains disconnected-node teardown and connected-move behavior. No library component, navigation permission, renderer bootstrap, or test deadline was changed.

Deterministic actual-host-script regression: **3 failures/2 passes before, 5/5 after**, `compiler-bridge-red.log` / `compiler-bridge-green.log`. Native real-WebView regression against the old published app failed with **501 scans instead of 1** (`compiler-bridge-native-red.trx`). Prior failing every-tile, live coupon setup, paid coupon/loyalty refund setup and fresh-session Promotions then passed **4/4**, unchanged deadlines, `compiler-bridge-focused-native.trx`. These establish redundant scanning and its correction, not a universal latency benchmark or proof that no other cause exists.

Reproduction command for script/lifecycle cases:

```powershell
node --test tests/Pos.E2E.Tests/pos-compiler-bridge.test.cjs
```

Expanded clean native/downstream selection (`WebViewMobileNavigationTests`, `WebViewMobileNavigationStateTests`, `WebViewPromotionTests`, `WebViewPricingTests`) passed **47/48, 1 FAILED, 0 skipped**, 6m38s, `compiler-bridge-expanded-native.trx`. The new real-WebView root-scan contract passed (1 scan); all three earlier failing flows and all eight Pricing tests passed. The remaining failure is different: `Cart_survives_tab_changes_and_checkout_has_no_bottom_bar` reached Checkout but no server order code, with explicit gateway error `Bill đã thay đổi hoặc bị khóa thanh toán. Hãy tải lại.` This is NOT a heading/renderer timeout. It remains unresolved; focused 4/4 does not override the expanded failure. Retained readable failure log: [compiler-bridge-expanded-native.utf8.log](../../artifacts/compiler-bridge-expanded-native.utf8.log).

**Root cause and fix of that failure (2026-10-04):** `/bills` reloads by calling `SaveCurrentAsync` on the singleton cart and is not cancelled when the cashier switches back to Sales; Checkout's own `SaveCurrentAsync` then wrote the same revision-0 draft concurrently, and the SQLite optimistic-concurrency check rejected the loser with that conflict message. `OpenBillWorkspace` now serializes saves (as `LanSalesBillWorkspace` already did) so the later caller re-reads the committed bill. Red-first unit test `OpenBillWorkspaceConcurrencyTests`: 2 writes before the fix; after the fix the draft is written once and a failed save releases the gate. Related App group **182/182 PASS** (`bill-save-gate.trx`). Fresh publish, same expanded native selection: **48/48 PASS, 0 skipped**, 5m15s, `bill-gate-expanded-native.trx`. One clean pass is not a statistical flake-rate claim; the deterministic unit test is the causal evidence. No timeout/retry change. Broader nonselected editor/compiler interactions, payment flows, reports and hardware should be retested if preparing release; this scoped group is not a full WebView-suite acceptance. Android runtime checks predate this shared host change and need retest; independent manual US27/US34/navigation/checkout cases remain RETEST REQUIRED. Configuration, secrets, schema, installation identity, backup and rollback formats: **No impact**. Existing operator workflows are unchanged; rebuild/restart is required to deploy the corrected host asset. Support should retain original failed evidence, not enlarge deadlines or retry payment.

## Android verification follow-up

A subsequent isolated API35 emulator run verified actual bottom-tab touch, Functions→Promotions navigation and a native soft-keyboard input, with screenshots and DOM assertions. It also reproduced duplicate WebView bootstrap errors during document transitions and encountered an initial System UI ANR. **Partial automated evidence, not manual UAT or physical safe-area acceptance.** See [Android mobile navigation evidence](ANDROID-MOBILE-NAVIGATION.md) for exact scope, isolation, cleanup and remaining checks.

## Lượt cuối trên `e1f2ea7` và điều kiện máy

`e1f2ea7` sửa 3 lỗi state có test đỏ-trước (sidebar/bar/launcher mỗi nơi tự tải: 3 lần đọc thay vì 1; active route chờ IO settings; link trả phí còn hiện sau khi licence bị vô hiệu). Component/state/catalog/router **40/40 PASS**.

Lượt E2E mobile đầy đủ cùng bản publish: `nav-final-full.trx`, **30/34 PASS, 4 lỗi, 0 skipped**, 17m53s. CPU lấy mẫu mỗi 10s trong lúc chạy: **trung bình 94,7%, tối đa 100%** (90 mẫu, `artifacts/nav-final-cpu.txt`); lúc rảnh trước đó 36%, có `dotnet watch` và một `dotnet test` E2E khác của luồng khác chạy cùng lúc. Cả bốn lỗi cùng kiểu: URL đúng nhưng heading còn "Chức năng" (every-tile, Promotions-isolated, Pages-outside-tabs) hoặc case toggle/restart.

Đo riêng `/promotions` từ phiên mới, lấy mẫu mỗi giây: **lần đạt** URL đúng ở giây 1, heading đúng ở giây 2 (`nav-promotions-probe.trx`); **lần lỗi** (`nav-promotions-fresh`, và lần này) cùng binary/route. Cùng đầu vào cho hai kết quả nên đây là kết quả **không ổn định**, phù hợp độ trễ render dưới tải, nhưng nguyên nhân gốc chưa được chứng minh (chưa có lượt chạy trên máy rảnh). Các số thời gian cũ (6–30s) nhiễm tải này và không phải benchmark sản phẩm.

Không tăng timeout, không retry toàn case. **Chưa nghiệm thu.** Bước tiếp: chạy lại đúng nhóm này trên máy rảnh (không `dotnet watch`/E2E khác song song) và so sánh; nếu vẫn lỗi trên máy rảnh thì đó là lỗi sản phẩm cần điều tra admission/render, không phải tải.

## Chuỗi lượt chạy, quy kết và một regression đã bị bắt

Cùng một nhóm 34 case, mỗi lượt một bản publish riêng, CPU lấy mẫu mỗi 10 giây:

| Lượt | Mã | Kết quả | Thời gian | CPU (TB/max) |
|---|---|---|---|---|
| `nav-final-full` | `e1f2ea7` | 30/34 | 17m53s | 94,7% / 100% |
| `nav-idle-full` | `e1f2ea7` | 32/34 | 6m19s | 70% / 100% |
| `nav-final2` | `79c33dc` | 31/34 (+1 lỗi mới ở rapid-tab) | 14m20s | 54% / 100% |
| `nav-final3` | `d7a7f9f` | 30/34, **2 lỗi do regression của tôi** | 7m18s | 58,6% / 100% |
| `nav-final4` | `a5ffcba` | **33/34** | 7m36s | 42,7% / 88% |

Lượt `nav-final4` là bản đã revert regression; case khó nhất (mở lần lượt **mọi** ô chức năng, kiểm URL **và** heading từng route) đã đạt. Lỗi duy nhất còn lại là `Promotions_tile_opens_promotions_from_a_fresh_session`. Ảnh chụp bằng chứng lấy ngay sau khi assert hỏng (`webview-artifacts/20261004-090400-.../result.png`) cho thấy trang **Khuyến mãi đã render đầy đủ** (tiêu đề, hai thẻ promotion/coupon). Vậy trang đích hiện ra chỉ muộn hơn cửa sổ 15 giây — đây là **race về thời điểm**, không phải điều hướng sai trang. Cùng route này từng đạt ở giây thứ 2 trong một lượt đo riêng (`nav-promotions-probe.trx`).

`d7a7f9f` từng bỏ tải lại entitlement khi danh tính không đổi. Nhóm E2E thật bắt được: `Disabling_a_priority_feature_backfills_its_tab_and_survives_restart` và `A_disabled_module_leaves_sidebar_bar_and_launcher_together_and_its_url_is_denied` cùng báo một mục đã tắt vẫn còn (`But was: '1'`). Nguyên nhân: lưu feature toggle không đổi actor/ca, nên không còn tín hiệu nào làm mới menu. Đã revert trong `a5ffcba` và thay bằng test `A_saved_feature_toggle_hides_the_disabled_module_without_waiting_for_a_navigation`. Đây là lý do không được "tối ưu" đường tải lại mà không có test cho feature toggle.

**Quy kết phần còn lại:** mọi lỗi còn lại đều cùng một dạng — URL đã đúng nhưng trang trước vẫn trên màn hình trong lúc `AppRouteView` kiểm quyền. Dạng lỗi này **không do tính năng mobile**: case điều hướng **sidebar desktop có sẵn** `WebViewNavigationTests.Page_navigation_preserves_shell_and_document` đã hỏng y hệt ngay ở lượt smoke đầu tiên trên bản publish (`Lịch sử giao dịch` mong đợi, `Đơn hàng` thực tế), trước mọi thay đổi điều hướng di động. Số lượt lỗi giảm khi máy rảnh (4 → 2) nhưng không về 0, nên **tải máy là yếu tố khuếch đại, chưa phải nguyên nhân gốc được chứng minh**. Cần một phép đo riêng cho độ trễ chuyển route (admission so với renderer) và không được gộp vào nghiệm thu tính năng này.

Đã sửa và có test đỏ-trước trong chuỗi này: mỗi shell tự tải (3 → 1 lượt đọc), điều hướng đọc lại licence/settings vô ích (2 → 1), callback viewport muộn cướp route, watcher rò khi dispose, và `aria-current` bị Unpoly ghi đè. Hợp đồng bề mặt mới: `MobileNavigationSurfaceTests` (a11y, landmark, nhãn, icon trang trí, scroll region, lưới 2/3 cột, không `position: fixed`, không shadow, reduced-motion, forced-colors).

## Checklist UAT — owner Product QA/Operations

Dùng profile test, không có dữ liệu/credential thật; ghi app version, role, viewport và bằng chứng đã che PII. US34-01/02 và navigation US00/01/02/33 **RETEST REQUIRED**:

1. 320/359px: hai cột; 360/390/600/767px: ba cột; 768/1024/1440px: sidebar, không bottom bar. Không tràn ngang; tile vuông, icon/nhãn không cắt; target ít nhất 44px.
2. Bấm từng tab/tile bằng pointer và keyboard: URL, heading, active tab khớp; focus thấy rõ; reduced motion/forced colors. Thử back/forward, resize liên tục và rapid switching, không reload shell.
3. Admin/cashier/tài khoản ít hoặc không có quyền: chỉ hiện mục hợp lệ; nhóm rỗng ẩn, empty state rõ; URL bị cấm vẫn denied. LAN Client chỉ sales + launcher; không instantiate local business DB.
4. Tắt/bật feature ưu tiên, đổi licence/quyền, restart: tab bị loại được backfill đúng priority; launcher/sidebar đồng nhất; không flash paid module trước load. Khôi phục trạng thái được phép rồi kiểm tra lại.
5. Cart còn nguyên khi đổi tab; checkout không bar; dialog đứng trên bar; logout ở launcher về login và không còn nav/tile của actor cũ. Không lặp giao dịch để thử recovery.
6. Android thật: bàn phím mềm không che input/bar, safe-area đúng, rotation/resize/restart. Lỗi URL/heading/active lệch nhau phải giữ profile/log và escalate; không xóa app data hoặc sửa SQLite.
7. Update/downgrade bộ app cùng phiên bản, restart, xác minh lại nav và pending intent; không migration/backup-format/config mới. Cleanup chỉ profile test do QA tạo; không xóa dữ liệu đang Unknown.

Không khôi phục manual PASS cho tới khi người kiểm thử xác nhận; automated-only evidence không thay independent UAT, hardware/signed installer/rehearsal.

## Handoff

US-34 và navigation của US-00/01/02/33 vẫn **RETEST REQUIRED**. Không thay schema, backup format, secret, cấu hình khách hàng hoặc installer. Cần cập nhật bản app và khởi động lại để nhận UI. Không thay đổi ACL/integrity label hay tắt kiểm tra bảo mật để chạy test.

## Shared typography and font-token correction (2026-10-10)

The earlier broad design run exposed two real shared-style mismatches: Tailwind's runtime `--font-sans` default left Manrope font faces unloaded, and page titles jumped between 18px and 24px at the `sm` breakpoint (including Checkout and Setup). The runtime font tokens now live in the brand root, and page titles use one 20px/27px display scale at every width. No schema, configuration, installer, backup, or permission impact; rebuilding and restarting the app is required.

After the correction, `WebViewDesignTests` + `WebViewMobileNavigationTests` passed **50/50** (`post-font-title-fix-design-and-mobile.trx`); focused design contracts passed **20/20** (`font-title-design-contract-current.trx`). Added explicit `.ui-page-title`/font assertions at 639/640/1440px; **3/3 PASS** on the default Tailwind 3 preview host (`title-font-breakpoint-v3.trx`) and **3/3 PASS** on the v4 rollback host (`title-font-breakpoint-v4.trx`). The captured audits verified Manrope and EB Garamond loaded, title 20px/27px, body family Manrope. This is Windows WebView automation, not Android hardware/manual UAT. The pre-strict CSS APK physical Android suite passed **6 executable cases / 1 multi-device NotExecuted / 0 FAIL** (`current-font-title-physical-android-wifi.trx`), including FieldError/aria, held-touch/no-zoom, route and selected-state checks. The strict-source lane2e suite subsequently passed **6 executable cases / 1 multi-device NotExecuted / 0 FAIL** over real WLAN (`wlan0`, no `adb reverse`); see [physical Android status](LAN-PHYSICAL-ANDROID.md) and [TRX](../../tests/Pos.E2E.Tests/TestResults/current-strict-r17-physical-android-wifi.trx). This is automated physical evidence, not independent manual UAT; TalkBack, native IME/safe-area/rotation, a second device and loyalty operator UAT remain open.
