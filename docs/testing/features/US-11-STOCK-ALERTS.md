# US-11 — Cảnh báo và chặn hết món

> **2026-09-25 E2E rerun:** InventoryRegression 4/4; FnB ban đầu 26/29; full rerun 28/29 (label restart bootstrap timeout, isolated 1/1), kitchen assertion qua trong rerun; InventoryExtended 3/3 sau khi sửa test chờ redirect Settings. Không coi FnB aggregate là PASS. [TRX và phạm vi](RETEST-E2E-20260925.md); hardware/independent sign-off còn pending.

> **2026-09-25 entitlement/write update — US11 RETEST REQUIRED:** Signed subscription interface gating now affects inventory mutations, stock alert and paid sale/reversal; test Mini/Lite/Standard/Pro, invalid/expired periods, interface bypass, restart and recovery. Compensation operations (release/reverse/consume already-funded reservations) intentionally remain possible to avoid lost customer funds. Core module-write boundary 2/2; Windows MAUI legacy pricing/inventory/loyalty 3/3 (`subscription-writes-legacy-flows.trx`) and signed tiers + QR + coupon 3/3 (`subscription-write-payos-regression.trx`). This is not a comprehensive raw SQLite or current signed-tier E2E. Owner Product QA; dev/schema 1; pilot OFF; no new config/secret/schema, back up before desktop rebuild/restart.


**Capability:** US-11 — Cảnh báo và chặn hết món · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US11-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. US11-01/03/06/07 được chỉ định **automated-only cho hành vi local synthetic** sau khi bổ sung E2E 2026-09-22; trạng thái `PASS (AUTOMATED)` không phải xác nhận manual, máy sạch, phần cứng hay release. Các case manual khác và independent deployment sign-off vẫn theo checklist riêng.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/ và /inventory` cho cảnh báo và chặn hết món. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess / Inventory.Override`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Vị trí card US11-01

Card **Cảnh báo & giá vốn (US-11)** nằm tại sidebar **Kho** → route `/inventory`, phía dưới card **Công thức món (US-9)**. Card chỉ xuất hiện sau khi vào `/settings`, bật **Kho nguyên liệu (US-8)**, **Công thức trừ kho (US-9)** và **Cảnh báo hết món (US-11)**, rồi bấm **Lưu tính năng**. Nếu thiếu US-8 hoặc US-9, dependency normalization sẽ tắt/ẩn US-11.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic riêng cho lượt chạy:

- Nguyên liệu `Bột US11`, đơn vị `g`, tồn tối thiểu `10`.
- Món `Bánh US11`, giá bán nhỏ; công thức dùng `2 g` Bột US11/món.
- Món `Nước lọc US11` không có công thức để kiểm tra trạng thái **Chưa gắn công thức**.
- Tạo `cashier-us11` có `SalesAccess` nhưng không có `Inventory.Override`; dùng tài khoản quản lý có cả `SalesAccess` và `Inventory.Override` (fixture E2E dùng `admin-e2e` với hai quyền này). Không dùng tài khoản sản xuất hoặc ghi lại mật khẩu.
- Bật **Bật kho nguyên liệu (US-8)**, **Bật công thức trừ kho (US-9)**, **Bật cảnh báo hết món (US-11)** và **Chặn nhân viên bán món hết hàng**; ban đầu tắt **Cho quản lý duyệt bán vượt tồn**.
- Dùng phiếu **Kiểm kê** với lý do `UAT-US11 mức <n>` để đặt tồn lần lượt về `20`, `10` và `1`; không tạo dữ liệu bằng cách sửa database.

Trước khi chạy, ghi baseline tồn Bột US11, số movement, số đơn đã thanh toán và cấu hình bốn toggle trên.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước cụ thể | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US11-01 | Happy path — Đủ hàng | Mở `/inventory, /settings, /`; tạo/chuẩn bị nguyên liệu UAT-11 tồn thấp, món UAT-11 có recipe tiêu hao; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; stock movement đúng một lần; món hết hàng bị disable hoặc cảnh báo đúng theo setting; report tồn kho khớp. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Designated automated-only for local stock behavior 2026-09-22; `tests/Pos.E2E.Tests/TestResults/us11-expanded-final.trx` 6/6: count 20→paid sale 18 with exact paid cash order, actor and one `-2 g` sale movement; count 10 low badge; count 1 hard block; Core 48/48 including checkout race. Historical manual 2026-09-12 is superseded, not re-affirmed. Independent clean-profile release rehearsal remains separate. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-02 | Ngưỡng sắp hết | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-03 | Hết món theo công thức | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | Designated automated-only for local unavailable behavior 2026-09-22; `us11-expanded-final.trx` 6/6: hard-block disabled tile, soft-block at add, warning toggle off/on with unchanged stock/ledger and recovered badge; M3 Inventory Core 17/17 covers inactive ingredient atomic rejection. Historical manual 2026-09-12 is superseded. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-04 | Invalid/boundary — Ngưỡng và công thức | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/inventory, /settings, /`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-05 | Món không theo dõi kho | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-06 | Permission/approval — Thu ngân không tự duyệt bán vượt tồn | Giữ tồn `1`, bật **Cho quản lý duyệt bán vượt tồn**; đăng nhập `cashier-us11`, mở món và thử thêm khi thiếu tồn: để trống credential, nhập sai credential, rồi nhập credential hợp lệ của tài khoản quản lý có `Inventory.Override`. | Card vẫn mở để thu ngân khởi tạo yêu cầu. Thiếu/sai credential bị chặn bằng lỗi chung và không thêm giỏ/movement. Credential hợp lệ chỉ duyệt đúng thao tác và số lượng hiện tại; mật khẩu bị xóa khỏi form, không lưu vào order/audit. | RETEST REQUIRED | Designated automated-only for delegated local approval 2026-09-22; `us11-expanded-final.trx` 6/6: missing reason/credentials and wrong password blocked; valid manager credential grants one line, increase disabled, persisted order/audit include requester and approver but no password, restart preserves ledger. Historical manual approval is superseded, not re-affirmed. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-07 | Override có quyền | Giữ tồn `1`, hai toggle trên đều bật; đăng nhập tài khoản quản lý có `Inventory.Override`; thêm một Bánh US11, nhập lý do bán vượt tồn và hoàn tất thanh toán bằng phương thức test/local. Lặp lại bằng cashier + manager credential. | Cart đánh dấu **Đã duyệt vượt tồn**; thanh toán tạo đúng một movement **Bán -2**, tồn thành `-1`. Audit lưu requester, approver, action, reason, order và số lượng được duyệt; tăng số lượng trên dòng đã duyệt bị khóa và phải tạo lần duyệt mới. | RETEST REQUIRED | Designated automated-only for local override lifecycle 2026-09-22; `us11-expanded-final.trx` 6/6 includes direct privileged-admin approval **and** cashier + manager credential, disabled quantity increase, exact `-2 g` movement, final `-1 g`, requester/approver and order audit, payment idempotency and offline restart. Historical manual 2026-09-12 is superseded, not re-affirmed. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-08 | Failure/retry/recovery — Không trừ kho hai lần | Ghi số movement và tồn sau US11-07; mở lại đơn vừa thanh toán/lịch sử, refresh route và thử thao tác hoàn tất lại nếu UI còn cho phép. Thử trường hợp tồn bị thay đổi giữa thêm giỏ/mở bill và checkout. | Đơn đã thanh toán không thể hoàn tất lần hai; tồn vẫn `-1`; movement **Bán** và audit approval của order chỉ có một. Nếu thiếu tồn mới phát sinh, checkout phải từ chối dòng chưa có approval phù hợp mà không tạo paid order/stock movement; cần duyệt lại. | RETEST REQUIRED | 2026-09-22: `next-wave-m4-checkout-stock-webview.trx` passed 1/1 for idempotency/restart; `next-wave-m4-checkout-core-final.trx` passed 48/48 including SQLite/in-memory shortage-at-checkout rejection and approved idempotent sale. Independent race rehearsal recommended. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-09 | Disabled/unavailable — Tắt cảnh báo | Tắt **Bật cảnh báo hết món (US-11)**, giữ tồn thiếu; refresh màn hình bán hàng. Sau đó bật lại cảnh báo. | Badge **Sắp hết/Hết món** bị ẩn khi cảnh báo tắt. Việc tắt hiển thị không tự đổi tồn, công thức hay ledger; bật lại thì badge đúng trạng thái xuất hiện. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK after label/description change. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-10 | Hard-block badge tắt | Với tồn thiếu và tài khoản `cashier-us11`, tắt **Chặn nhân viên bán món hết hàng**; tắt **Cho quản lý duyệt bán vượt tồn**; thử thêm Bánh US11 vào giỏ nhưng không thanh toán. | Card món không bị vô hiệu hóa từ badge hard-block nên có thể mở dialog cấu hình; tuy nhiên khi US-8+US-9 bật và tồn thực tế không đủ, **Thêm vào giỏ** vẫn chặn với lỗi thiếu tồn. Badge cảnh báo vẫn hiển thị nếu **Bật cảnh báo hết món (US-11)** bật. Món có cấu hình/size/topping thiếu tồn hiển thị badge mềm **Kiểm tra khi chọn** thay vì **Hết món** trên card. Final checkout/RecordSale vẫn là chốt an toàn chống race. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK after settings label and configurable-product badge UX change. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US11-11 | Restart/offline — Lưu trạng thái | Ghi tồn, số movement, approval audit và trạng thái cảnh báo; đóng hẳn ứng dụng, mở lại khi không có mạng, đăng nhập và kiểm tra `/inventory` cùng `/`. | Công thức, tồn, movement và requester/approver audit local còn nguyên; trạng thái món được tính lại đúng; không tự tạo movement/order/audit khi restart. | RETEST REQUIRED | 2026-09-22: `next-wave-m4-stock-webview-final2-20260922.trx` passed 1/1 through native offline restart. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/inventory, /settings, /`.
- **Dữ liệu synthetic tối thiểu:** nguyên liệu UAT-11 tồn thấp, món UAT-11 có recipe tiêu hao. Ghi mã record/order/bill để đối chiếu lại sau restart.
- **Happy path:** cấu hình ngưỡng thấp/hết, bán tới dưới ngưỡng, kiểm badge/cảnh báo, thử bán khi hết hàng/chặn món. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử field bắt buộc trống, mã/tên/SĐT trùng, giá trị âm hoặc không đúng VND nguyên/số nguyên, ngày/giờ đảo ngược nếu có, record archived/disabled. Kỳ vọng lỗi rõ và không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle thì tắt rồi xác nhận UI fail closed; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và kiểm route permission thay thế.
- **Permission denial:** đăng nhập tài khoản thiếu quyền, kiểm link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không mutation.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng profile/database, ngắt mạng nếu flow không cần provider.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket trùng.
- **Đối chiếu downstream:** stock movement đúng một lần; món hết hàng bị disable hoặc cảnh báo đúng theo setting; report tồn kho khớp. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

- Badge chỉ phản ánh tồn hiện tại, tồn tối thiểu và công thức; không được tự thay đổi tồn. Trên món có cấu hình/size/topping, card dùng badge mềm **Kiểm tra khi chọn** khi công thức mặc định hết hàng để tránh hiểu nhầm là toàn bộ cấu hình bị disable.
- Tồn chỉ giảm khi đơn được thanh toán thành công, không giảm lúc xem món hoặc thêm vào giỏ.
- Khi `HardBlockOutOfStock` bật, màn bán hàng phải kiểm tra tồn ngay lúc **Thêm vào giỏ** theo cấu hình món đã chọn, đặc biệt là công thức theo biến thể/size; final checkout vẫn là chốt chặn cuối để tránh race/retry.
- Một order chỉ tạo movement bán hàng một lần; movement override phải truy được order và actor.
- Món không có công thức là **Chưa gắn công thức**, không được tự coi là hết món.
- Evidence tối thiểu: ảnh ba trạng thái **Đủ hàng/Sắp hết/Hết món**, ảnh món bị chặn, mã order override và movement đã lọc theo Bột US11.

## Dọn dẹp

- Hủy mọi giỏ chưa thanh toán; không xóa hoặc sửa movement bất biến của đơn đã thanh toán.
- Khôi phục **Bật kho nguyên liệu (US-8)**, **Bật cảnh báo hết món (US-11)**, **Chặn nhân viên bán món hết hàng** và **Cho quản lý duyệt bán vượt tồn** về baseline đã ghi.
- Khôi phục quyền hai tài khoản test; lưu trữ món/nguyên liệu synthetic nếu cần loại khỏi vận hành.
- Kiểm tra order, cash và ledger: chỉ US11-07 được phép tạo một order thanh toán và một movement bán hàng.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Current authoritative expanded US-11 evidence: `tests/Pos.E2E.Tests/TestResults/us11-expanded-final.trx` passed **6/6**, 0 failed/skipped with `POS_RUN_WEBVIEW_E2E=1` against the real Windows MAUI WebView. Covers US11-01/03/06/07 local synthetic lifecycle, including paid sale, thresholds, hard/soft block, warning toggle/recovery, blank/wrong/valid credential, direct manager approval, amount-bound cart, persisted requester/approver audit and offline restart. The earlier `us11-expanded-initial.trx` and `us11-expanded-retry.trx` failed during test development and are superseded, not passing evidence.
- Focused evidence 2026-09-22 after one-time manager approval and checkout guard: `Stock_override_requires_permission_is_idempotent_and_persists_offline_restart` **1/1 passed** in `tests/Pos.E2E.Tests/TestResults/next-wave-m4-checkout-stock-webview.trx` with `POS_RUN_WEBVIEW_E2E=1`; covers cashier request, wrong/valid credential, reason, requester/approver audit, idempotent movement and offline restart for US11-06/07/08/11. Core `tests/Pos.Core.Tests/TestResults/next-wave-m4-checkout-core-final.trx` passed **48/48**, including checkout-time stock race protection in both stores.
- Historical evidence before this UX change: Pos.App `OrderScreenConfiguratorTests` **7/7 passed**; Core `InventoryTests` **11/11 passed**.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- US11-01/03/06/07 are explicitly automated-only for these local synthetic flows; keep physical/independent clean-profile installation and final release approval manual under US20/22/30. A future change to the mapped code invalidates these results under the normal retest policy.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.