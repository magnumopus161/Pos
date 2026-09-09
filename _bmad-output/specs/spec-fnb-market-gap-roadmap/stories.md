# User Stories — Roadmap tính năng còn thiếu cho POS cafe/FnB

## Priority summary

| Priority | User stories | Mục tiêu |
|---|---|---|
| P0 — Core FnB | US-1 → US-5 | Vận hành bàn, bill, bếp/tem và báo cáo cơ bản — đã hoàn thành |
| P0-GATE — Commercial blockers | US-15 → US-22, US-30 | Không mất dữ liệu/tiền, sửa sai có kiểm soát, tuân thủ, triển khai production và tài liệu bàn giao |
| P1 — Back-office/growth | US-6 → US-11, US-23 → US-27 | Khách hàng, loyalty, kho, đặt bàn, giá bán, thanh toán tích hợp và onboarding |
| P2 — Scale/differentiation | US-12 → US-14, US-28 → US-29 | Cloud, self-order, delivery, mobile waiter và nhân sự |

> **Quy tắc ưu tiên:** hoàn thành P0-GATE trước khi tuyên bố bán đại trà. Có thể bán paid pilot có hỗ trợ trực tiếp trước đó, nhưng không được quảng cáo HĐĐT production, khôi phục dữ liệu hoặc thiết bị tương thích nếu chưa có bằng chứng nghiệm thu.

---

## US-1 [P0] — Quản lý bàn và khu vực

**Là thu ngân/phục vụ,** tôi muốn xem sơ đồ bàn theo khu vực và trạng thái từng bàn, **để** biết bàn nào trống, đang phục vụ, chờ thanh toán hoặc cần dọn.

### Acceptance criteria

- Quản trị viên tạo/sửa/xóa khu vực và bàn khi có quyền cấu hình.
- Bàn có trạng thái tối thiểu: `Available`, `Occupied`, `AwaitingPayment`, `NeedsCleaning`, `Disabled`.
- Từ màn hình bán hàng có thể chọn bàn hoặc bán mang đi như hiện tại.
- Một unpaid order có thể gắn với một bàn; paid order đóng flow bàn theo cấu hình.
- Không làm chậm hoặc phá flow bán tại quầy/mang đi.
- Trạng thái bàn được lưu bền vững và phục hồi đúng sau restart.

## US-2 [P0] — Chuyển bàn, gộp bàn và tách bill

**Là nhân viên phục vụ,** tôi muốn chuyển bàn, gộp bàn và tách bill, **để** xử lý khách đổi chỗ, đi chung hoặc muốn thanh toán riêng.

### Acceptance criteria

- Có thể chuyển toàn bộ unpaid order từ bàn A sang bàn B trống hoặc bàn đang cho phép gộp.
- Có thể gộp nhiều unpaid orders thành một bill trước thanh toán.
- Có thể tách line item hoặc một phần số lượng sang bill mới.
- Discount, VAT, service data và totals được tính lại chính xác sau tách/gộp.
- Không cho tách/gộp/chuyển order đã `Paid`, `Voided` hoặc đang payment in progress.
- Mọi thao tác lưu audit: actor, time, source table/order, target table/order.

## US-3 [P0] — Gửi phiếu bar/bếp/pha chế

**Là thu ngân/phục vụ,** tôi muốn gửi món xuống bar/bếp sau khi khách gọi, **để** quầy pha chế nhận đúng món và tùy chọn.

### Acceptance criteria

- Line item có trạng thái chế biến: `New`, `Sent`, `InProgress`, `Ready`, `Served`, `Cancelled`.
- Có thể cấu hình station theo nhóm món: bar, bếp, quầy bánh, hoặc mặc định.
- Ticket snapshot chứa mã order/bàn, món, số lượng, tùy chọn món, ghi chú, thời gian và người gửi.
- Thêm/hủy/sửa món sau khi đã gửi tạo ticket bổ sung hoặc ticket hủy, không sửa mất lịch sử ticket cũ.
- Có thể in lại/gửi lại ticket với nhãn `IN LẠI` hoặc retry rõ ràng.
- Lỗi in/gửi ticket không làm mất order và có trạng thái phục hồi.

## US-4 [P0/P1] — In tem nhãn dán ly

**Là nhân viên pha chế,** tôi muốn mỗi ly có tem nhãn thể hiện món và tùy chọn, **để** tránh nhầm ly khi quán đông hoặc bán mang đi.

### Acceptance criteria

- Có cấu hình máy in tem riêng hoặc dùng profile printer được đánh dấu là label printer.
- Template nhãn chứa mã order, số thứ tự ly, tên món, size/topping/tùy chọn, ghi chú và thời gian.
- Có thể in nhãn theo từng item hoặc theo toàn bộ order.
- Có thể in lại nhãn từng item, không tạo payment/order mới.
- Nhãn không thay thế bill tài chính và không hiển thị như hóa đơn.
- Hỗ trợ tắt feature cho quán không dùng tem.

## US-5 [P0] — Báo cáo món bán chạy và hiệu suất ca

**Là chủ quán,** tôi muốn xem món/tùy chọn bán chạy, giờ cao điểm và hiệu suất theo ca, **để** tối ưu menu và nhân sự.

### Acceptance criteria

- Báo cáo lọc theo ngày, khoảng ngày, ca và nhân viên.
- Hiển thị top món theo số lượng, doanh thu và tỷ trọng doanh thu.
- Hiển thị top tùy chọn món/topping/combo nếu dữ liệu order có option snapshot.
- Hiển thị số order, average order value, payment mix và khuyến mãi đã dùng.
- Dữ liệu lấy từ order/payment đã commit, không lấy giá/tên hiện tại từ catalog để làm sai lịch sử.
- Có thể export CSV; PDF là optional.

## US-6 [P1] — Quản lý khách hàng

**Là thu ngân,** tôi muốn tìm hoặc tạo khách hàng bằng SĐT/tên khi checkout, **để** gắn giao dịch vào lịch sử mua của khách.

### Acceptance criteria

- CRUD khách hàng với tối thiểu: tên, SĐT, email optional, ngày sinh optional, ghi chú optional.
- Tìm nhanh bằng SĐT/tên từ checkout.
- Gắn khách hàng vào unpaid order và snapshot reference khi order paid.
- Xem lịch sử mua, tổng chi tiêu, số đơn và lần mua gần nhất.
- Dữ liệu cá nhân được phân quyền; danh sách/log che bớt SĐT/email khi phù hợp.
- Merge duplicate customer là optional nhưng schema không cản trở về sau.

## US-7 [P1] — Loyalty/tích điểm và hạng thành viên

**Là chủ quán,** tôi muốn khách tích và tiêu điểm sau mỗi lần mua, **để** tăng tần suất quay lại.

### Acceptance criteria

- Cấu hình quy tắc tích điểm theo số tiền hoặc số ly/món.
- Điểm chỉ phát sinh sau order `Paid` và dùng idempotency key để không cộng trùng.
- Có ledger điểm ghi earn/redeem/adjust/reversal với actor/time/order reference.
- Checkout hiển thị điểm khả dụng và cho đổi điểm nếu có quyền/cấu hình.
- Refund/void/reversal xử lý điểm tương ứng, không để điểm âm ngoài cấu hình cho phép.
- Hạng thành viên có thể dựa trên tổng chi tiêu hoặc điểm tích lũy trong kỳ.

## US-8 [P1] — Kho nguyên vật liệu

**Là quản lý cửa hàng,** tôi muốn quản lý tồn kho nguyên liệu, **để** biết còn bao nhiêu cafe, sữa, đường, ly, nắp và topping.

### Acceptance criteria

- CRUD nguyên liệu với đơn vị tính, nhóm, tồn tối thiểu và trạng thái active/inactive.
- Có phiếu nhập, xuất, điều chỉnh và kiểm kê.
- Mọi biến động kho ghi movement ledger, không sửa trực tiếp số tồn mà không có lý do.
- Tồn hiện tại tính được từ movements và/hoặc snapshot kiểm kê.
- Có phân quyền cho thao tác nhập/xuất/điều chỉnh.
- Không phụ thuộc internet để xem và cập nhật kho local.

## US-9 [P1] — Công thức món và tự động trừ kho

**Là chủ quán,** tôi muốn định nghĩa công thức cho món và tùy chọn, **để** mỗi đơn bán tự động trừ nguyên vật liệu chính xác.

### Acceptance criteria

- Mỗi product/option có thể gắn một hoặc nhiều nguyên liệu với định lượng.
- Order paid tạo stock movements idempotent theo snapshot công thức tại thời điểm bán.
- Void/refund tạo movement đảo, không xóa movement gốc.
- Sửa công thức chỉ áp dụng cho order mới, không thay đổi lịch sử.
- Khi nguyên liệu không đủ, hệ thống cảnh báo hoặc chặn bán theo cấu hình.
- Có test cho món có option/topping ảnh hưởng định lượng.

## US-10 [P1] — Nhà cung cấp, nhập hàng và giá vốn

**Là quản lý cửa hàng,** tôi muốn lưu nhà cung cấp và phiếu nhập hàng, **để** theo dõi nguồn mua và tính giá vốn.

### Acceptance criteria

- CRUD nhà cung cấp với tên, SĐT/email optional, địa chỉ optional, ghi chú.
- Phiếu nhập hàng chọn supplier, ngày nhập, nguyên liệu, số lượng, đơn giá và tổng tiền.
- Phiếu nhập làm tăng tồn kho bằng movement ledger.
- Có quyết định tính giá vốn: moving average hoặc FIFO; implementation phải nhất quán.
- Báo cáo giá vốn/lãi gộp chỉ hiển thị khi dữ liệu recipe và cost đủ tin cậy.
- Không cho xóa supplier đã có phiếu nhập nếu làm mất lịch sử; dùng inactive thay thế.

## US-11 [P1] — Cảnh báo tồn kho và hết món

**Là thu ngân,** tôi muốn biết món nào sắp hết hoặc không đủ nguyên liệu, **để** tránh nhận order không thể pha chế.

### Acceptance criteria

- Nguyên liệu có ngưỡng tồn tối thiểu và cảnh báo low stock.
- Product availability tính từ công thức và tồn hiện tại.
- Menu bán hàng hiển thị trạng thái `Sắp hết` hoặc `Hết món` khi áp dụng.
- Cấu hình cho phép cảnh báo mềm hoặc chặn bán cứng.
- Override bán khi hết nguyên liệu yêu cầu permission và audit.
- Cảnh báo không làm chậm đáng kể màn hình bán hàng.

## US-12 [P2] — Dashboard quản lý từ xa/cloud sync

**Là chủ quán,** tôi muốn xem doanh thu và cảnh báo từ xa, **để** quản lý cửa hàng khi không có mặt tại quầy.

### Acceptance criteria

- POS local vẫn bán được khi cloud mất kết nối.
- Có cơ chế sync eventual consistency bằng domain events/outbox.
- Dashboard hiển thị doanh thu hôm nay, ca đang mở, số đơn, top món và cảnh báo tồn kho.
- Sync không upload secret hoặc dữ liệu nhạy cảm không cần thiết.
- Có xử lý retry/backoff và hiển thị trạng thái đồng bộ.
- Conflict strategy được định nghĩa trước khi cho sửa dữ liệu từ cloud.

## US-13 [P2] — QR self-order tại bàn

**Là khách hàng,** tôi muốn quét QR tại bàn để tự gọi món, **để** gọi thêm nhanh mà không chờ nhân viên.

### Acceptance criteria

- QR gắn với bàn hoặc session hợp lệ, có expiry hoặc rotate policy.
- Khách xem menu public, chọn món/tùy chọn và gửi order request.
- Giá/discount/tax do server/POS tính, không tin dữ liệu giá từ client.
- Order self-order vào hàng chờ xác nhận hoặc gửi bar theo cấu hình.
- Nhân viên thấy nguồn order là QR và bàn tương ứng.
- Không yêu cầu cloud nếu triển khai LAN mode; cloud mode là optional.

## US-14 [P2] — Kênh delivery/online order

**Là quản lý cửa hàng,** tôi muốn đơn từ kênh online/delivery đi vào cùng hệ thống POS, **để** gom vận hành và báo cáo.

### Acceptance criteria

- Order có source/channel: counter, table, QR, delivery, manual.
- Có mapping món và tùy chọn từ kênh ngoài sang catalog nội bộ.
- Đơn online có trạng thái nhận, chế biến, hoàn tất/hủy.
- Payment online không bị trộn với payment tại quầy; báo cáo tách được theo channel.
- Lỗi mapping hoặc món hết hàng đưa vào hàng chờ xử lý, không tự tạo order sai.
- Adapter cụ thể cho Grab/ShopeeFood/etc. không nằm trong scope đầu tiên nếu chưa có API/hợp đồng.

---

## US-15 [P0-GATE] — Sao lưu, khôi phục và xuất dữ liệu

**Là chủ cửa hàng,** tôi muốn sao lưu và khôi phục toàn bộ dữ liệu POS, **để** không mất hoạt động kinh doanh khi máy hỏng, cài lại Windows hoặc chuyển máy.

### Acceptance criteria

- Tạo được backup nhất quán gồm database, cấu hình và tài sản cần thiết mà không tạo file nửa chừng.
- Hỗ trợ backup thủ công và tự động theo lịch; hiển thị lần backup thành công gần nhất và lỗi có thể xử lý.
- Restore yêu cầu quyền quản trị, xác nhận rõ sẽ thay dữ liệu hiện tại và tự tạo safety backup trước khi thay thế.
- Kiểm tra version, checksum và khả năng đọc trước restore; file hỏng hoặc không tương thích không được làm hỏng dữ liệu đang dùng.
- Sau restore, các order/payment/ca/bàn/ticket/kho/khách hàng giữ đúng quan hệ và app khởi động lại an toàn.
- Có export dữ liệu kinh doanh ở định dạng phổ biến để khách hàng không bị khóa dữ liệu.
- Có E2E cho backup → thay đổi dữ liệu → restore và test migration từ ít nhất một database phiên bản cũ.

## US-16 [P0-GATE] — Hủy món, hủy đơn, void và hoàn tiền

**Là quản lý,** tôi muốn sửa sai giao dịch bằng hủy hoặc hoàn tiền có kiểm soát, **để** sổ tiền, kho, loyalty và hóa đơn vẫn chính xác.

### Acceptance criteria

- Phân biệt rõ: hủy món/bill chưa thanh toán, void giao dịch sai và refund toàn bộ hoặc một phần giao dịch đã thanh toán.
- Không sửa hoặc xóa financial snapshot gốc; mọi thay đổi tạo adjustment/reversal record liên kết order/payment ban đầu.
- Bắt buộc lý do; thao tác nhạy cảm yêu cầu permission hoặc manager approval và audit actor/time/work session.
- Hỗ trợ chọn line/số lượng/số tiền và phương thức hoàn; không cho hoàn vượt số tiền hoặc số lượng còn có thể hoàn.
- Reversal cập nhật đúng doanh thu, tender/két tiền, stock movements, loyalty, coupon/promotion và trạng thái bàn/bếp nếu liên quan.
- Giao dịch có HĐĐT phải đi theo flow điều chỉnh/thay thế/hủy hợp pháp, không chỉ đổi status nội bộ.
- Báo cáo, kết ca, lịch sử và receipt hiển thị riêng gross sale, adjustment và net sale; thao tác retry phải idempotent.

## US-17 [P0-GATE] — Sổ quỹ và thu/chi ngoài bán hàng

**Là thu ngân/quản lý,** tôi muốn ghi nhận tiền vào/ra két ngoài giao dịch bán hàng, **để** số tiền hệ thống khớp tiền thực tế khi kết ca.

### Acceptance criteria

- Ghi nhận opening cash, paid-in, paid-out, refund cash, cash sale, change và closing count trong immutable cash ledger.
- Paid-in/paid-out yêu cầu loại, số tiền, lý do, actor và work session; ngưỡng nhạy cảm có thể yêu cầu manager approval.
- Không cho sửa/xóa movement đã commit; sửa sai bằng reversal có tham chiếu.
- Kết ca tính `expected cash` từ toàn bộ cash movements và giải thích được từng thành phần chênh lệch.
- Có lịch sử, bộ lọc, CSV và permission riêng cho xem/tạo/reverse sổ quỹ.
- Hoạt động hoàn toàn offline và phục hồi đúng sau restart.

## US-18 [P0-GATE] — Crash recovery và tính idempotent đầu-cuối

**Là thu ngân,** tôi muốn app phục hồi an toàn sau mất điện hoặc bị tắt đột ngột, **để** không mất giỏ hàng, ca hoặc tạo trùng thanh toán.

### Acceptance criteria

- Ca đang mở, open bill/cart đã lưu, bàn, kitchen state và payment session chưa hoàn tất được phục hồi sau restart.
- Xác định rõ cart mang đi nào được autosave, thời điểm lưu và chính sách hết hạn/dọn draft.
- Commit order, payment, stock, loyalty, coupon, receipt/invoice request dùng idempotency key và transaction/outbox phù hợp.
- Restart tại từng failure point quan trọng không tạo order, payment, stock movement hoặc điểm thưởng trùng.
- Payment trạng thái `Unknown` không được tự coi là thất bại hoặc cho trả lại lần hai; có flow kiểm tra/giải quyết.
- App hiển thị recovery banner và hành động tiếp tục/hủy an toàn thay vì âm thầm bỏ dữ liệu.
- Có fault-injection tests cho crash trước/trong/sau commit và focused WebView E2E cho restart recovery.

## US-19 [P0-GATE, conditional compliance] — Hóa đơn điện tử production

**Là chủ cửa hàng thuộc diện sử dụng HĐĐT từ máy tính tiền,** tôi muốn POS kết nối nhà cung cấp thật, **để** phát hành và xử lý hóa đơn đúng quy định thay vì chỉ tạo bill hoặc sandbox record.

### Acceptance criteria

- Có ít nhất một adapter provider production được cấu hình bằng secret storage, không hard-code credential hoặc ghi secret vào log/backup thường.
- Mapping đầy đủ seller, buyer optional, item, quantity, unit price, discount, VAT, payment time, template/serial và mã tra cứu theo contract provider.
- Issue/status/retry sử dụng idempotency/reference bền vững; timeout tạo trạng thái `Unknown` và tra cứu lại trước khi phát hành lần nữa.
- Hỗ trợ gửi link/QR/email/SMS khi provider cho phép và lưu delivery status đã che PII.
- Hỗ trợ nghiệp vụ hóa đơn sai sót gắn với US-16: điều chỉnh, thay thế hoặc hủy theo provider/quy định áp dụng.
- Có reconciliation giữa paid orders và invoice records, hàng chờ lỗi, cảnh báo và thao tác xử lý có permission/audit.
- Provider sandbox/contract tests và nghiệm thu production riêng; UI không được gọi sandbox là hóa đơn hợp pháp.

## US-20 [P0-GATE] — Installer, nâng cấp, rollback và license

**Là chủ cửa hàng,** tôi muốn cài đặt và nâng cấp POS an toàn, **để** sử dụng sản phẩm mà không cần môi trường phát triển và không mất dữ liệu.

### Acceptance criteria

- Đổi application identity/publisher/icon/version khỏi giá trị template; tạo installer Windows có chữ ký số và hướng dẫn yêu cầu WebView/runtime.
- Cài mới, nâng cấp tại chỗ và gỡ cài đặt không xóa database ngoài ý muốn.
- Trước migration khi update phải kiểm tra dung lượng và tạo backup; migration lỗi rollback hoặc chặn mở app với hướng dẫn recovery.
- Có kênh stable/pilot, hiển thị release notes, cho hoãn update trong giới hạn an toàn và không update giữa payment đang xử lý.
- License/trial hỗ trợ offline grace period; lỗi server license không được khóa quầy ngay khi đang bán.
- Version/schema/build được hiển thị trong màn hình hỗ trợ và ghi trong diagnostic bundle.
- CI tạo artifact tái lập được và smoke-test install → launch → upgrade → retain data.

## US-21 [P0-GATE] — Kiểm tra thiết bị và gói chẩn đoán hỗ trợ

**Là người triển khai/hỗ trợ,** tôi muốn kiểm tra máy in, két tiền, máy in tem và xuất chẩn đoán, **để** xác nhận cấu hình trước khi quán vận hành.

### Acceptance criteria

- Có test action cho receipt printer, label printer, cash drawer và network endpoint với kết quả dễ hiểu, timeout và retry hữu hạn.
- Công bố hardware compatibility matrix theo model/driver/connection đã được kiểm tra; không tuyên bố hỗ trợ thiết bị chưa nghiệm thu.
- Print/drawer jobs có trạng thái, lỗi an toàn và retry không tạo lại order/payment.
- Có diagnostic bundle gồm version, cấu hình đã che secret, migration state và log có correlation ID; không xuất password/token/PII đầy đủ.
- Log có rotation/retention để không lấp đầy ổ đĩa.
- Có checklist nghiệm thu thiết bị vật lý cho từng điểm triển khai.

## US-22 [P0-GATE] — Quality, security và release acceptance gate

**Là product owner,** tôi muốn mỗi bản phát hành phải vượt qua một release gate có bằng chứng, **để** không giao cho khách bản có lỗi nghiêm trọng đã biết.

### Acceptance criteria

- Không còn lỗi severity-1/2 ở checkout, payment, recovery, backup/restore, permission boundary hoặc migration.
- Khắc phục và regression-test dialog keyboard focus, narrow/mobile navigation, native resize/DPI và lỗi Blazor không ổn định hiện đã biết.
- Chạy targeted tests theo AGENTS.md; trước release chạy full functional/keyboard suite, migration/restore tests và lưu TRX/log/artifacts.
- Thực hiện manual smoke trên Windows production-like và thiết bị thật; WebView E2E không thay cho hardware certification.
- Security review bao gồm secret storage, log redaction, PII export/backup access, least privilege và dependency scan.
- Có release checklist, rollback rehearsal, known-issues list và tiêu chí go/no-go được ký duyệt.
- Không coi test bị skip là pass; WebView evidence phải chạy với `POS_RUN_WEBVIEW_E2E=1`.

## US-23 [P1] — Đặt bàn, danh sách chờ và tiền cọc

**Là lễ tân/quản lý,** tôi muốn đặt bàn trước và quản lý khách chờ, **để** sắp bàn đúng giờ và giảm no-show.

### Acceptance criteria

- Tạo/sửa/hủy booking với thời gian, số khách, tên/SĐT, ghi chú, nguồn và bàn/khu vực optional.
- Cảnh báo trùng bàn/khung giờ nhưng cho override có permission và lý do.
- Trạng thái gồm booked, confirmed, arrived, seated, completed, cancelled và no-show; check-in có thể mở bill/gán bàn.
- Tiền cọc ghi thành payment/liability record, được trừ vào bill hoặc hoàn/forfeit có audit; không cộng nhầm vào doanh thu bán hàng.
- Có timeline ngày, danh sách chờ và tìm nhanh bằng tên/SĐT đã che phù hợp.
- Booking và cọc phục hồi đúng sau restart.

## US-24 [P1] — Bảng giá, phụ thu và giá theo kênh/khung giờ

**Là chủ quán,** tôi muốn cấu hình giá theo ngữ cảnh, **để** hỗ trợ dine-in, takeaway, delivery và happy hour mà không sửa giá thủ công.

### Acceptance criteria

- Có price book theo kênh/chi nhánh tương lai và khoảng hiệu lực; lưu snapshot rule/price vào order.
- Hỗ trợ service charge/phụ thu với phạm vi, tỷ lệ hoặc số tiền, VAT treatment và thứ tự tính rõ ràng.
- Happy hour/scheduled price xử lý timezone, qua đêm và boundary chính xác.
- Khi nhiều rule trùng nhau phải có priority/conflict rule xác định trước và preview trước khi publish.
- Thay đổi rule không sửa paid order lịch sử; override giá yêu cầu permission, reason và audit.
- Receipt, HĐĐT và báo cáo tách được base price, surcharge, discount và tax.

## US-25 [P1] — Thanh toán tích hợp và đối soát provider

**Là thu ngân/kế toán,** tôi muốn QR/ví/thẻ được xác nhận và đối soát tự động, **để** không dựa hoàn toàn vào nhập mã thủ công.

### Acceptance criteria

- Ít nhất một payment adapter production hỗ trợ create/status/callback hoặc polling bằng credential lưu an toàn.
- Chữ ký callback/webhook được xác minh; amount/order/reference mismatch không được đánh dấu paid.
- Pending/unknown/expired/cancelled/succeeded có state machine, timeout và recovery rõ ràng.
- Duplicate callback, retry hoặc restart không tạo thanh toán trùng.
- Có reconciliation theo ngày/provider: matched, missing, amount mismatch, duplicate và manual resolution có audit.
- Manual QR/cash vẫn hoạt động offline theo cấu hình khi provider down; UI phân biệt thanh toán xác minh và xác nhận thủ công.

## US-26 [P1] — Nhập dữ liệu và onboarding cửa hàng

**Là người triển khai,** tôi muốn nhập menu/khách hàng/tồn đầu kỳ và chạy checklist cấu hình, **để** đưa cửa hàng vào sử dụng nhanh và ít sai sót.

### Acceptance criteria

- Import CSV có template/version, preview, validation từng dòng và báo cáo lỗi mà không commit một phần ngoài ý muốn.
- Hỗ trợ tối thiểu category, product, option, customer, ingredient, opening stock và supplier theo module bật.
- Duplicate policy là explicit: reject, skip hoặc update bằng stable key; dry-run không thay dữ liệu.
- Onboarding kiểm tra seller/VAT, payment, printer, backup destination, user/permission và dữ liệu mẫu trước go-live.
- Có thể rollback import bằng batch reference khi chưa phát sinh giao dịch phụ thuộc.
- Nội dung hướng dẫn bằng tiếng Việt và không yêu cầu sửa trực tiếp SQLite.

## US-27 [P1] — Hoàn thiện loyalty, coupon và promotion tại live checkout

**Là thu ngân/chủ quán,** tôi muốn coupon, promotion và điểm thưởng hoạt động trọn vòng đời tại checkout, **để** chương trình giữ chân khách không chỉ dừng ở nền tảng dữ liệu.

### Acceptance criteria

- Cashier nhập/quét coupon, xem lý do hợp lệ/không hợp lệ và reserve/release/consume idempotent theo payment lifecycle.
- Automatic promotion thực sự áp dụng vào live cart theo priority/stacking rule và cho giải thích discount source.
- Redeem điểm kiểm tra balance/reservation/concurrency; manager approval khi vượt policy.
- US-16 refund/void đảo điểm, coupon và promotion allocation tương ứng bằng ledger, không sửa entry gốc.
- Báo cáo đo redemption, promotion cost, repeat rate và liability điểm mà không lộ PII không cần thiết.
- Có non-skipped focused WebView E2E cho coupon, promotion, earn/redeem và reversal.

## US-28 [P2] — Mobile waiter trong LAN

**Là nhân viên phục vụ,** tôi muốn gọi món và cập nhật bàn bằng điện thoại/tablet trong mạng nội bộ, **để** không phải quay lại máy POS.

### Acceptance criteria

- Thiết bị được ghép nối, xác thực theo user/role và có thể revoke; không mở POS API vô danh trong LAN.
- Xem bàn/menu/availability, tạo/sửa unpaid order và gửi bếp với optimistic concurrency.
- Giá, discount, tax và permission được kiểm tra phía POS/server, không tin client.
- Mất Wi-Fi hiển thị trạng thái rõ và không tạo trùng khi retry; quầy local vẫn hoạt động độc lập.
- Audit ghi thiết bị và actor; timeout session và transport encryption được định nghĩa.
- Thiết kế dùng chung contract với QR self-order nhưng không làm yếu authorization nhân viên.

## US-29 [P2] — Chấm công, lịch làm và hiệu suất nhân sự

**Là quản lý,** tôi muốn theo dõi ca làm và chấm công cơ bản, **để** bố trí nhân sự và đối chiếu hiệu suất vận hành.

### Acceptance criteria

- Clock-in/out, break và sửa công có permission/reason/audit; không đồng nhất work session thu ngân với attendance nếu nghiệp vụ khác nhau.
- Lịch làm hỗ trợ ca qua đêm, đổi ca và cảnh báo trùng.
- Báo cáo giờ làm, đi muộn, doanh thu/order theo giờ làm; không tự suy diễn lương nếu chưa cấu hình chính sách.
- Dữ liệu nhân sự được phân quyền và có retention/export phù hợp.
- Hoạt động offline tại cửa hàng và có chiến lược conflict trước khi sync đa chi nhánh.

## US-30 [P0-GATE] — Bộ tài liệu test, sử dụng, triển khai và cấu hình

**Là nhân viên QA/triển khai/hỗ trợ,** tôi muốn có tài liệu versioned cho từng tính năng và mọi cấu hình hệ thống, **để** có thể nghiệm thu, cài đặt và hướng dẫn khách sử dụng nhất quán mà không phụ thuộc kiến thức truyền miệng.

### Acceptance criteria

- Mỗi US/capability có **manual feature test guide** ngoài automated E2E: preconditions, seed/setup, role/permission, happy path, validation, disabled/unavailable, persistence/restart, failure/recovery, expected persisted/report effects và cleanup.
- Mỗi tính năng customer-facing có **operator guide tiếng Việt**: mục đích, ai được dùng, các bước thao tác, trạng thái màn hình, lỗi thường gặp, cách khắc phục và giới hạn đã biết; dùng screenshot đã bỏ dữ liệu nhạy cảm khi hữu ích.
- Có **trainer/deployment script** theo vai trò thu ngân, phục vụ, bar/bếp, quản lý và chủ quán; gồm demo flow, bài thực hành, tiêu chí người dùng làm được và biên bản bàn giao.
- Có một **configuration reference duy nhất** liệt kê mọi nguồn cấu hình: UI setting, environment variable, command-line/installer property, config file, secret store và provider portal; mỗi key có type/default/required/sensitive/scope/restart-required/example/validation/deprecation.
- Environment variable được đọc trong code phải xuất hiện trong reference; CI có automated check để phát hiện key dùng trong code nhưng chưa được tài liệu hóa. Secret thật không được commit vào ví dụ/log/screenshot.
- Có hướng dẫn riêng cho fresh install, silent/unattended install nếu hỗ trợ, prerequisites, data path/ACL/firewall, activation/license, upgrade, downgrade/rollback, backup trước update và uninstall-data-retention.
- Có runbook backup/restore, payment/invoice `Pending/Unknown`, printer/drawer failure, database/migration failure, mất mạng/mất điện và thu thập diagnostic bundle; mỗi runbook nêu rõ stop condition và escalation path.
- Tài liệu ghi `applies to app version/schema version`, owner, last verified date và link tới test evidence; thay đổi hành vi/config/installer/update mà không cập nhật tài liệu tương ứng làm CI/release gate thất bại.
- Trước GA phải backfill tài liệu cho toàn bộ feature đã Done/Partial, không chỉ feature mới; nhân viên triển khai khác tác giả phải dry-run hướng dẫn trên máy sạch và ghi kết quả.

### Required documentation set

- `docs/README.md` — mục lục theo persona và phiên bản.
- `docs/user/` — hướng dẫn thao tác cho thu ngân/phục vụ/bếp/quản lý.
- `docs/testing/features/` — manual UAT checklist riêng từng capability/US.
- `docs/deployment/INSTALL-WINDOWS.md` — cài mới, prerequisite, quyền và data path.
- `docs/deployment/CONFIGURATION.md` — catalog UI/env/config/secret/provider settings.
- `docs/deployment/UPDATE-ROLLBACK.md` — kênh update, backup, migrate, rollback.
- `docs/deployment/BACKUP-RESTORE.md` — backup/verify/restore/disaster recovery.
- `docs/deployment/HARDWARE-COMPATIBILITY.md` — printer/label/drawer/network đã nghiệm thu.
- `docs/deployment/GO-LIVE-CHECKLIST.md` — onboarding, UAT, đào tạo và sign-off.
- `docs/support/RUNBOOKS.md` — xử lý sự cố và escalation.
- `docs/release/RELEASE-CHECKLIST.md` — evidence, known issues và go/no-go.

---

## Parallelization plan

### Wave 0 — P0-GATE để bán thương mại

| Track | Stories | Dependency / sequencing |
|---|---|---|
| R1 — Data safety | US-15 | Làm đầu tiên; là safety net cho migration và update |
| R2 — Financial correction | US-16 → US-17 | Chốt adjustment/cash-ledger contract trước UI và báo cáo |
| R3 — Resilience | US-18 | Có thể song song US-15 nhưng phải dùng chung transaction/idempotency strategy |
| R4 — Compliance | US-19 | Sau adjustment contract của US-16; có thể phát triển adapter song song |
| R5 — Distribution | US-20 | Sau US-15 và migration strategy; smoke upgrade cần database cũ |
| R6 — Deployment support | US-21 | Song song US-20; nghiệm thu hardware trước go-live |
| R7 — Release gate | US-22 | Xuyên suốt, nhưng chỉ đóng sau R1–R6 và full release validation |
| R8 — Documentation enablement | US-30 | Xuyên suốt mọi US; backfill feature đã có trước GA |

**Thứ tự khuyến nghị:** `US-15 → US-16/US-18 → US-17 → US-19/US-20/US-21 → US-22`; bắt đầu `US-30` ngay và cập nhật song song từng story. Nếu phân khúc pilot chưa thuộc diện HĐĐT bắt buộc, US-19 có thể chạy song song nhưng phải ghi rõ giới hạn hợp đồng; không được bỏ US-15/16/18.

### Wave 1 — P0 core FnB (đã hoàn thành)

| Track | Stories | Owner có thể làm riêng | Dependency |
|---|---|---:|---|
| A | US-1 | Có | Không |
| B | US-2 | Có sau khi US-1 model chốt | US-1 |
| C | US-3 | Có | Printer/ticket snapshot contract |
| D | US-4 | Có cùng US-3 nếu thống nhất printer abstraction | Item option snapshot |
| E | US-5 | Có | Existing order/payment data |

**Song song an toàn:** `US-1`, `US-3`, `US-5` có thể bắt đầu cùng lúc. `US-4` nên bắt đầu sau khi US-3 chốt printer/profile. `US-2` bắt đầu sau khi US-1 chốt schema bàn/order.

### Wave 2 — P1 back-office/growth

| Track | Stories | Owner có thể làm riêng | Dependency |
|---|---|---:|---|
| F | US-6 | Có | Không; đã hoàn thành |
| G | US-7 + US-27 | Có sau US-6 | US-6 + US-16 + discounts/order paid event |
| H | US-8 | Có | Không |
| I | US-9 | Có sau US-8 | US-8 + option model + US-16 reversal |
| J | US-10 | Có sau hoặc cùng US-8 | US-8 movement ledger |
| K | US-11 | Có sau US-9 | US-8 + US-9 |
| O | US-23 | Có sau US-17 | Tables/customer + deposit/cash ledger |
| P | US-24 | Có sau khi financial adjustment ổn | Pricing/tax/discount snapshots |
| Q | US-25 | Có | Existing payment attempts + US-18 recovery |
| R | US-26 | Có sau US-15 | Import rollback dùng backup/batch contract |

**Song song an toàn sau P0-GATE:** hoàn thiện `US-8/9/10/11` song song với `US-23`, `US-25` và `US-26`; làm `US-27` sau khi US-16 reversal đã ổn để không tạo thêm loyalty debt.

### Wave 3 — P2

| Track | Stories | Dependency |
|---|---|---|
| L | US-12 | Domain events/outbox, security, backup/recovery |
| M | US-13 | US-1 + US-3; optional US-12 |
| N | US-14 | Channel/source model, menu mapping, optional US-12 |
| S | US-28 | Authenticated LAN API + stable open-bill concurrency |
| T | US-29 | Stable user/work-session model; optional US-12 |

**Khuyến nghị:** chưa làm Wave 3 trước khi P0-GATE hoàn tất. Cloud/self-order/delivery/mobile waiter mở thêm attack surface và nhân complexity của order lifecycle; không dùng chúng để trì hoãn backup/refund/recovery.
