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

## Lượt cuối trên `e1f2ea7` và điều kiện máy

`e1f2ea7` sửa 3 lỗi state có test đỏ-trước (sidebar/bar/launcher mỗi nơi tự tải: 3 lần đọc thay vì 1; active route chờ IO settings; link trả phí còn hiện sau khi licence bị vô hiệu). Component/state/catalog/router **40/40 PASS**.

Lượt E2E mobile đầy đủ cùng bản publish: `nav-final-full.trx`, **30/34 PASS, 4 lỗi, 0 skipped**, 17m53s. CPU lấy mẫu mỗi 10s trong lúc chạy: **trung bình 94,7%, tối đa 100%** (90 mẫu, `artifacts/nav-final-cpu.txt`); lúc rảnh trước đó 36%, có `dotnet watch` và một `dotnet test` E2E khác của luồng khác chạy cùng lúc. Cả bốn lỗi cùng kiểu: URL đúng nhưng heading còn "Chức năng" (every-tile, Promotions-isolated, Pages-outside-tabs) hoặc case toggle/restart.

Đo riêng `/promotions` từ phiên mới, lấy mẫu mỗi giây: **lần đạt** URL đúng ở giây 1, heading đúng ở giây 2 (`nav-promotions-probe.trx`); **lần lỗi** (`nav-promotions-fresh`, và lần này) cùng binary/route. Cùng đầu vào cho hai kết quả nên đây là kết quả **không ổn định**, phù hợp độ trễ render dưới tải, nhưng nguyên nhân gốc chưa được chứng minh (chưa có lượt chạy trên máy rảnh). Các số thời gian cũ (6–30s) nhiễm tải này và không phải benchmark sản phẩm.

Không tăng timeout, không retry toàn case. **Chưa nghiệm thu.** Bước tiếp: chạy lại đúng nhóm này trên máy rảnh (không `dotnet watch`/E2E khác song song) và so sánh; nếu vẫn lỗi trên máy rảnh thì đó là lỗi sản phẩm cần điều tra admission/render, không phải tải.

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
