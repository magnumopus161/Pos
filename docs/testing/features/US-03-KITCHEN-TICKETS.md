# US-03 — Phiếu chế biến bar/bếp

**Capability:** US-03 — Phiếu chế biến bar/bếp · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: checklist này là UAT chi tiết cho luồng order → phiếu bếp/bar → trạng thái chế biến. Chưa có xác nhận thủ công độc lập; không dùng tài liệu này để suy ra chứng nhận production, thiết bị hoặc máy sạch.

## Có thực sự cần US-03 không?

US-03 **không bắt buộc cho quán rất nhỏ** nếu thu ngân cũng là người pha/chế biến và chỉ cần receipt bán hàng. Tuy nhiên với F&B có tách vai trò thu ngân/bar/bếp, US-03 là cần thiết vì:

- Thu ngân chốt món nhưng bếp/bar cần danh sách chế biến riêng, không nhìn màn thanh toán.
- Món thêm/sửa/hủy sau khi gửi order phải tạo **delta ticket** hoặc **void ticket** để bếp không làm sai món.
- Trạng thái `New → Preparing → Ready → Served` giúp nhân viên biết món nào đang chờ, đang làm, đã xong.
- Reprint/audit giúp xử lý mất giấy, sai printer hoặc tranh chấp order.

Kết luận sản phẩm: giữ US-03 như **module vận hành F&B tùy chọn nhưng quan trọng**. Nếu license/package không bán cho mô hình có bếp/bar, route/action có thể ẩn; nếu bật, phải test đủ các case dưới đây.

## Cách dùng checklist

1. Dùng database/profile UAT riêng, không dùng dữ liệu thật.
2. Chạy theo thứ tự `US03-01` đến `US03-12`. Nếu một case fail, dừng case phụ thuộc và ghi issue.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử luồng phiếu chế biến trên các màn hình:

- `/`: tạo order/cart, thêm/sửa/hủy món, thanh toán hoặc hủy trước thanh toán.
- `/kitchen`: xem ticket theo station, đổi trạng thái, reprint nếu có printer sandbox.
- `/history`: đối chiếu order/ticket/audit sau paid hoặc cancel.

Ngoài phạm vi: máy in production thật, bếp display chuyên dụng chưa được tích hợp, hoặc tuyên bố GA. Nguồn cấu hình môi trường duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Tài khoản thu ngân có `SalesAccess`; tài khoản bếp/bar có `KitchenAccess`; tài khoản thiếu `KitchenAccess` để kiểm permission denial.
- Mở ca nếu app yêu cầu.
- Có menu/station synthetic theo bảng dưới. Nếu app chưa có màn cấu hình station riêng, ghi rõ station mặc định mà app đang dùng.
- Nếu test in/reprint, dùng printer sandbox/loopback/test printer; không in thiết bị production.

## Dữ liệu kiểm thử chuẩn

| Loại | Giá trị |
|---|---|
| Station bếp | `Bếp UAT-03` |
| Station bar | `Bar UAT-03` |
| Món bếp | `Mì bếp UAT-03`, giá `45.000 ₫`, route tới `Bếp UAT-03` |
| Món bar | `Trà bar UAT-03`, giá `25.000 ₫`, route tới `Bar UAT-03` |
| Option/note | `Ít đá`, `Không hành`, note `UAT US03` |
| Bàn/order | Bàn synthetic hoặc takeaway order `ORD-US03-...` |
| Lý do/audit | `UAT US03` |

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả phải kiểm tra | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US03-01 | Happy path — gửi order tạo ticket đúng station | 1) Vào `/`. 2) Tạo order có `Mì bếp UAT-03` + `Trà bar UAT-03`. 3) Thêm option/note cho từng món. 4) Gửi bếp/bar hoặc lưu order theo luồng app. 5) Vào `/kitchen`. | Có 2 ticket hoặc 2 nhóm station rõ ràng: món bếp ở `Bếp UAT-03`, món bar ở `Bar UAT-03`. Ticket hiển thị order/table/channel, item, quantity, option/note và thời gian gửi. | NOT RUN | ____ |
| US03-02 | Đổi trạng thái chế biến | 1) Trong `/kitchen`, chọn ticket mới. 2) Chuyển `New → Preparing → Ready → Served`. 3) Refresh `/kitchen` hoặc mở lại ticket. | Trạng thái đổi đúng thứ tự, không nhảy ngược nếu không có quyền/luồng cho phép. Thời gian/actor cập nhật. Ticket đã served không còn trong danh sách cần xử lý hoặc được lọc đúng. | NOT RUN | ____ |
| US03-03 | Thêm món sau khi đã gửi bếp/bar | 1) Quay lại order đang mở ở `/`. 2) Thêm 1 `Trà bar UAT-03`. 3) Gửi cập nhật. 4) Mở `/kitchen`. | App tạo delta ticket chỉ cho món mới/số lượng tăng, không in/gửi lại toàn bộ món cũ như món mới. Audit/ticket number thể hiện đây là update/delta. | NOT RUN | ____ |
| US03-04 | Sửa số lượng/option sau khi gửi | 1) Với order đã gửi, tăng/giảm số lượng hoặc đổi note/option của một món. 2) Gửi cập nhật. 3) Xem ticket tại station tương ứng. | Ticket update thể hiện phần thay đổi: quantity delta hoặc note/option mới. Bếp/bar không nhận thông tin mơ hồ khiến làm sai món. Order total ở `/` vẫn khớp. | NOT RUN | ____ |
| US03-05 | Hủy line tạo void ticket | 1) Với order đã gửi, hủy 1 line hoặc giảm quantity về 0. 2) Nhập lý do `UAT US03`. 3) Mở `/kitchen` và `/history` nếu order đã paid/cancel. | Có void/cancel ticket đúng station, đúng món/quantity/lý do. Không xóa ticket gốc. Không tạo void ticket trùng khi bấm lại hoặc refresh. | NOT RUN | ____ |
| US03-06 | Paid order giữ snapshot ticket | 1) Hoàn tất chế biến hoặc để ticket ở trạng thái hiện tại theo policy. 2) Thanh toán order. 3) Mở `/history`/receipt. | Paid order giữ snapshot item/note/station/ticket status tại thời điểm thanh toán. Receipt/payment không làm mất audit bếp/bar. Stock/recipe nếu bật chỉ trừ một lần theo paid order. | NOT RUN | ____ |
| US03-07 | Reprint printer sandbox | 1) Chọn ticket đã gửi. 2) Bấm reprint/in lại nếu UI hỗ trợ. 3) Dùng printer sandbox/loopback. | Reprint tạo audit `reprint` với actor/thời gian, nhưng không tạo ticket chế biến mới và không đổi order total/stock/cash. Nếu printer unavailable, lỗi rõ ràng và có thể retry. | NOT RUN | ____ |
| US03-08 | Invalid/boundary | Thử: A) gửi order không có item; B) item không có station; C) quantity 0/âm; D) note quá dài; E) đổi trạng thái ticket đã served; F) update ticket bằng revision cũ nếu test harness hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ. Không tạo ticket/order/audit một phần; baseline cash/stock/loyalty không đổi. | NOT RUN | ____ |
| US03-09 | Disabled/unavailable | 1) Tắt module kitchen nếu có toggle/package. 2) Mở `/kitchen` và gửi order. 3) Nếu printer sandbox unavailable, thử reprint. | Khi module tắt, route/action ẩn hoặc báo unavailable rõ; bán hàng không bị báo thành công giả về ticket. Printer lỗi không làm mất ticket và không tạo reprint success giả. | NOT RUN | ____ |
| US03-10 | Permission denial | 1) Đăng nhập tài khoản thiếu `KitchenAccess`. 2) Kiểm navigation và direct URL `/kitchen`. 3) Thử đổi trạng thái qua action nếu còn nút do cache. | `/kitchen` bị Access denied hoặc readonly đúng thiết kế. Không đổi trạng thái, không reprint, không tạo audit mutation. Thu ngân có `SalesAccess` vẫn bán hàng theo quyền. | NOT RUN | ____ |
| US03-11 | Restart/offline local | 1) Sau khi có ticket New/Preparing và order paid/cancel, đóng app hoàn toàn. 2) Ngắt mạng nếu không cần provider. 3) Mở lại `/kitchen`, `/history`, order liên quan. | Ticket/order/audit phục hồi từ SQLite local. Offline local vẫn xem/đổi trạng thái ticket nếu app cho phép. Restart không nhân đôi ticket/delta/void/reprint. | RETEST REQUIRED | 2026-09-15: `/kitchen` and sales dispatch controls were restored after accidental deletion. Historical 2026-09-13 PASS is no longer current evidence; rerun the full lifecycle/restart case. |
| US03-12 | Failure/retry/recovery — idempotency | 1) Double-click gửi bếp, đổi trạng thái, void hoặc reprint. 2) Retry sau lỗi an toàn. 3) Refresh giữa lúc submit nếu có thể. | Mỗi hành động chỉ ghi một ticket/audit hợp lệ. Trạng thái cuối nhất quán. Không double cash/order/stock/loyalty/invoice/ticket. | RETEST REQUIRED | 2026-09-15: the restored dispatch implementation changes this flow. Basic UI dispatch passes, but full delta/cancel/reprint/restart idempotency must be rerun before restoring PASS. |

## Ảnh hưởng liên quan cần đối chiếu

- **Kitchen/bar:** ticket number, station, item, option/note, quantity, status, reprint/void audit đúng.
- **Sales/history/receipt:** order total và paid/cancel state khớp; ticket changes không làm sai tiền.
- **Stock/recipes:** chỉ paid order mới trừ kho một lần nếu module recipe/inventory bật.
- **Reports/audit:** không nhân đôi revenue, ticket count hoặc reprint count sau retry/restart.
- **Hardware:** printer sandbox failure không báo success giả; không dùng thiết bị production trong UAT.

## Dọn dẹp

Không xóa ticket/order/audit bất biến. Ghi lại mã order/ticket synthetic để người sau nhận biết. Phục hồi toggle/printer test, xóa export tạm sau khi giữ evidence đã redaction, xác minh database integrity và đóng ca test.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter đề xuất `FullyQualifiedName~WebViewFnbRoadmapTests` hoặc nhóm `/kitchen` với `POS_RUN_WEBVIEW_E2E=1`.
- Project: `tests/Pos.Core.Tests` nếu có domain tests cho ticket delta/void/status/idempotency.
- Chạy focused tests impacted area trước; skipped WebView E2E là **chưa chạy**, không tính là PASS.

## Impact notice — 2026-09-15

- `/kitchen`, its sidebar entry and sales `Gửi bar/bếp` dispatch were restored after a regression was found during US-34 surface testing. Focused basic dispatch `Sales_order_can_be_sent_to_kitchen_from_the_order_screen` passed **1/1**, and all four kitchen quality surfaces passed, but a broader station-routing fixture exposed that current synthetic products require explicit station/category setup. It is not accepted as full US-03 evidence.
- Therefore US03-01..12 require manual or focused full-lifecycle retest as applicable; historical PASS for US03-11/12 was downgraded above per anti-regression policy.

## Automated evidence — 2026-09-13 requested WebView run

- Focused F&B WebView coverage for kitchen/bar ticket operations completed **9/9 passed** for the requested US-02/US-03/US-04 area. Relevant coverage includes sending kitchen tickets, station/category routing, snapshot preservation, kitchen board progress/reprint/cancellation, and not resending old quantities.
- This is automated evidence only; manual UAT rows remain unchanged unless an independent tester signs off.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production printer, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
