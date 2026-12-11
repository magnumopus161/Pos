# User Stories — Hình thức phục vụ và bán tại chỗ không gán bàn

## US-1 — Bán tại chỗ khi quán chưa có bàn

**Là thu ngân,** tôi muốn chọn `Tại chỗ` dù quán chưa thiết lập khu vực hay bàn nào, **để** bán cho khách dùng tại quán mà không phải tạo bàn giả hay ghi nhầm thành mang đi.

### Acceptance criteria

- Ô `Hình thức phục vụ` luôn có `Mang đi` và `Tại chỗ`, kể cả khi chưa có khu vực/bàn nào.
- `Tại chỗ` chọn được khi: không có area, không có table, không bật module `tables`, và tài khoản không có quyền `DiningManage`. Không có quyền `Tables` nào được tạo thêm — quyền bàn hiện tại là `DiningManage`.
- Chọn `Tại chỗ` đặt `SalesChannel.DineIn` và `DiningTable == null`; không mở dialog chọn bàn.
- Có thể thêm món, áp giảm giá, tính VAT và hoàn tất thanh toán bình thường ở chế độ này trên giấy phép Mini (Sales + Backup + Reports).
- Không có bản ghi bàn nào bị tạo, đổi trạng thái, gán `CurrentOrderCode`, tạo reservation, hay ghi audit bàn.
- Chọn lại `Mang đi` vẫn giữ nguyên các dòng hàng.

## US-2 — Giữ nguyên luồng có bàn

**Là thu ngân,** tôi muốn luồng chọn bàn cụ thể vẫn hoạt động như trước, **để** quán có bàn không bị ảnh hưởng bởi thay đổi này.

### Acceptance criteria

- Danh sách bàn vẫn xuất hiện sau `Mang đi` và `Tại chỗ` khi có bàn và có module `tables`.
- Chọn bàn vẫn giữ reservation theo actor + ca + expected revision như hiện tại.
- Đơn `Tại chỗ` không chiếm bàn, không giải phóng bàn, không chuyển bàn, không tạo hàng chờ dọn.
- Bill `Tại chỗ` bị từ chối khi chuyển bàn/gộp/tách bằng outcome + reason code kèm order code trên `LanBillEditResult` (response-only, không ảnh hưởng replay), không tạo bill hay bút toán. Trên giấy phép Mini các route này trả 403 trước khi tới reason — hành vi được chấp nhận và phải ghi rõ trong tài liệu vận hành.
- Trạng thái bàn, reservation và audit bàn giữ nguyên so với trước thay đổi.
- Yêu cầu bàn trên LAN chỉ áp dụng khi request thực sự gắn bàn (`DiningTable`/`TableId` khác null), không áp dụng tràn lan.

## US-3 — Chuyển đổi hình thức không mất giỏ

**Là thu ngân,** tôi muốn đổi qua lại giữa `Mang đi`, `Tại chỗ` và một bàn cụ thể trên giỏ chưa lưu, **để** sửa sai tại quầy mà không nhập lại món.

### Acceptance criteria

- Một lần chuyển đổi gồm hai pha: pha prepare bất đồng bộ ở trang/gateway (release reservation đang giữ hoặc reserve bàn đích, dưới guard actor + ca + expected revision), rồi **một** lời gọi đồng bộ `Cart.ApplyServiceMode` gắn/bỏ snapshot bàn, đổi kênh và tính lại giá đúng một lần. Pha prepare không được tính lại giá; không có hai lượt tính lại và không hai lần xóa giảm giá.
- `Mang đi` ↔ `Tại chỗ` giữ nguyên toàn bộ dòng hàng, số lượng, ghi chú và tùy chọn.
- Rời một bàn đang giữ sang `Mang đi` hoặc `Tại chỗ` phải release reservation trước; nếu release thất bại thì giữ nguyên giỏ và hình thức cũ, hiện lỗi có thể thử lại. Không dùng `DetachDiningTable()` cho đường này vì nó ép `Takeaway`.
- Từ `Tại chỗ` chọn một bàn trống sẽ reserve bàn đó qua đúng luồng hiện có (không có bàn trước đó).
- Rời bàn đó quay về `Tại chỗ`, không phải `Mang đi`.
- Đổi kênh (`Mang đi` ↔ `Tại chỗ`, `Mang đi` ↔ bàn) tính lại giá/phụ thu/giảm giá và hiển thị tổng mới trước checkout; adjustment bị loại bỏ phải được trả về và nêu tên theo source + label.
- Đổi trong cùng kênh (`Tại chỗ` ↔ bàn) không đổi tiền: giữ nguyên giảm giá và giá đã áp, chỉ thêm/bớt snapshot bàn và reservation.
- Nếu giảm giá điểm bị loại bỏ và Server còn giữ điểm, việc release phải tuân theo cùng quy tắc “giữ giỏ, báo lỗi có thể thử lại”, không im lặng.
- Đổi hình thức trên bill đã lưu, cart đang khóa thanh toán, đang chuẩn bị thanh toán, hoặc cart `Delivery` bị từ chối ở tầng domain (không chỉ ở điều hướng trang).

## US-4 — Mặc định và hiển thị đúng hình thức

**Là thu ngân,** tôi muốn luôn thấy đơn đang phục vụ theo hình thức nào và quán chưa có bàn không bị mặc định sai, **để** không phải sửa lại mỗi đơn.

### Acceptance criteria

- Một điểm vào duy nhất `DefaultForNewCart(bool? hasTables)` áp dụng mặc định cho giỏ mới hoàn toàn; nó chạy sau khi khôi phục giỏ và khi xóa đơn, không chạy bên trong `Cart.Clear()` hay `RestoreOpenBill`.
- Giỏ mới hoàn toàn mặc định `Tại chỗ` chỉ khi đọc danh mục bàn thành công và không có bàn chưa archive nào; mặc định `Mang đi` khi có bàn **hoặc** khi đọc danh mục thất bại (`null`), để lỗi đọc tạm thời không âm thầm tính giá dine-in cho quán có bàn.
- Trang đọc cờ khôi phục (`HasRecoveredDraft`) trước khi gọi `AcknowledgeRecovery()`, hoặc giữ latch “đã áp mặc định cho giỏ này”, để snapshot khôi phục không bao giờ bị áp mặc định.
- Giỏ đang có món, open bill, payment đang chờ hoặc snapshot khôi phục không bị đổi hình thức khi danh mục bàn thay đổi.
- Header bán hàng, ô chọn hình thức, header checkout, danh sách và chi tiết bill đang mở, phiếu bếp, tem ly và nội dung in đều hiển thị `Mang đi`, `Tại chỗ`, `Giao hàng` hoặc tên bàn.
- Không bề mặt nào hiển thị `Mang đi` cho đơn `DineIn` không bàn, cho đơn `Delivery`, và không hiển thị chuỗi rỗng.
- Bill `Delivery` hiển thị `Giao hàng` ở dạng chỉ đọc và không bị chuyển sang hình thức khác bởi ô chọn này.
- Cấu hình giá/phụ thu hiển thị kênh dine-in là `Tại chỗ` (hiện là `Tại bàn`), khớp với từ ngữ tại quầy.

## US-5 — Giá, thuế, in và báo cáo theo hình thức

**Là chủ quán,** tôi muốn khách tại chỗ trả đúng giá tại chỗ và chứng từ ghi đúng hình thức, **để** doanh thu và hoá đơn không sai.

### Acceptance criteria

- Price book và service charge lọc theo `SalesChannel` áp dụng đúng cho `Tại chỗ`.
- Cùng một đơn, `Tại chỗ` không bàn và `Tại chỗ` có bàn cho tổng giống nhau khi cấu hình giống nhau.
- Giảm giá, VAT, phụ thu và tổng tiền tính lại đúng khi đổi kênh; không giữ allocation cũ của kênh trước.
- Receipt và tem ly in `Tại chỗ` và không in số bàn.
- Phiếu bếp mang hình thức đã chọn tại thời điểm tạo phiếu; phiếu cũ không có trường này đọc là `Mang đi`. Thông báo chuyển món của bếp không in `Mang đi` cho đơn tại chỗ.
- Phiếu hủy đơn của giỏ `Tại chỗ` đã xóa vẫn ghi `Tại chỗ`.
- Báo cáo/export có nhóm theo kênh bán gộp đơn `Tại chỗ` không bàn vào kênh dine-in, không sinh nhóm `unknown`.
- Đơn `Mang đi` giữ nguyên cách tính; đơn `Giao hàng` hiện đang bị in/hiển thị nhầm thành `Mang đi` do fallback `?? "Mang đi"` và phải đọc đúng `Giao hàng` sau thay đổi này.

## US-6 — LAN, restart và phục hồi giữ đúng hình thức

**Là chủ quán dùng nhiều máy,** tôi muốn hình thức đã chọn được Server xác nhận, thanh toán được trên giấy phép không có bàn, và giữ nguyên qua mất phản hồi/nâng cấp, **để** khách không bị tính giá sai kênh và không bị kẹt bill.

### Acceptance criteria

- `LanSaveDraftBillCommand` mang token hình thức hữu hạn (`takeaway`/`dinein`); Client mới luôn đặt token nhưng chỉ serialize khi khác mặc định. Token thiếu luôn được hiểu là payload cũ ⇒ `takeaway`, vì dạng serialize không phân biệt được “mặc định có chủ ý” với “payload trước nâng cấp”.
- `dinein` + không `TableId` không gửi table revision/reservation; `dinein` + có `TableId` vẫn giữ yêu cầu reservation/revision hiện tại.
- Server từ chối `Invalid` khi token lạ, hoặc `TableId` đi với `takeaway`; không tạo bill, không bút toán. Token thiếu **không** bị từ chối mà được coi là payload cũ ⇒ `takeaway`, nên không có nhánh nào từ chối “payload mới thiếu token”.
- Server giá theo hình thức, snapshot hình thức, và echo token trong kết quả draft/preparation để Client phát hiện lệch.
- Checkout preparation mang hình thức mong đợi; lệch hình thức trả `ChangedIntent` kèm báo giá lại, không phải `Invalid`, và không xung đột kép với kiểm tra `PaymentSnapshotKey`/`ServerPricingMatchesStored`.
- Trên giấy phép Mini (không có `tables`): bill `Tại chỗ` xem được workspace snapshot/events, sửa được số lượng, ghi chú dòng, tùy chọn dòng, thêm dòng, bớt dòng, hủy dòng cuối, khóa/giải phóng thanh toán, trả tiền mặt + in receipt, checkout + receipt. Các route này bỏ yêu cầu `tables` (theo tiền lệ `/bills/quantity` vốn đã không yêu cầu) vì request chỉ mang `BillId`, không mang `TableId`.
- Các route `/tables*`, mark-clean, `/qr/*`, `/bills/plain*` (command yêu cầu `TableId`) và `/bills/{split,merge,transfer}` vẫn yêu cầu `tables`; bill không bàn chỉ tạo qua hợp đồng draft, và trên Mini không tách/gộp/chuyển bàn được (nhận 403 trước khi tới lý do nghiệp vụ).
- `Capabilities().HasTablesModule` hiện hardcode `true`; phải phản ánh đúng giấy phép hoặc được assert, và probe/ô chọn hình thức không được dựa vào giá trị đó.
- Token mới không xuất hiện trong JSON khi ở giá trị mặc định, để receipt đã lưu trước nâng cấp vẫn replay khớp `CommandJson`; có test replay payload cũ.
- Retry sau mất phản hồi, restart và crash recovery đều khôi phục `Tại chỗ`, không rơi về `Mang đi`.
- Giá và tổng trên Client khớp báo giá Server cho cùng món và cùng hình thức.

## US-7 — Không phân loại lại lịch sử

**Là chủ quán và kế toán,** tôi muốn dữ liệu cũ giữ nguyên, **để** báo cáo đã phát hành không bị đổi nghĩa.

### Acceptance criteria

- Đơn đã lưu với `Takeaway` vẫn là mang đi; không có migration phân loại lại.
- Snapshot cũ không có `SalesChannel` vẫn dùng fallback `Takeaway` hiện tại.
- Open bill đang mở giữ hình thức đã capture khi Settings/danh mục bàn thay đổi.
- Báo cáo, lịch sử và tái in của đơn cũ không đổi số liệu.
- Cột `ServiceMode` thêm vào phiếu bếp là additive, có migration `EnsureColumnAsync`, và không đổi format backup của đơn/bill.

## Required end-to-end evidence

- Real-app Windows WebView: quán 0 khu vực/0 bàn, giỏ mới mặc định `Tại chỗ`, thêm món → giảm giá → checkout → biên nhận ghi `Tại chỗ`, không có số bàn.
- Cùng kịch bản với module `tables` tắt và tài khoản không có `DiningManage`: `Tại chỗ` vẫn chọn và thanh toán được.
- Đối chứng tiền: cùng đơn ở `Tại chỗ` không bàn và `Tại chỗ` có bàn cho cùng tổng; đơn có price book/service charge riêng theo kênh cho tổng khác nhau đúng cấu hình.
- Chuyển đổi `Mang đi` ↔ `Tại chỗ` ↔ bàn → `Tại chỗ` với giỏ đã có món: giữ dòng, tính lại đúng một lần, nêu tên adjustment bị bỏ, reservation bàn được release đúng, và `Tại chỗ` ↔ bàn không làm mất giảm giá.
- Release thất bại (bàn đổi revision/thiết bị khác) và release điểm thất bại: giữ giỏ và hình thức cũ, hiện lỗi, không ghi gì.
- Bill đã lưu/đang thanh toán: đổi hình thức bị từ chối ở domain; open bill giữ hình thức cũ sau khi danh mục bàn đổi.
- Mặc định khi đọc danh mục bàn thất bại: quán có bàn vẫn giữ `Mang đi` (không bị đoán `Tại chỗ`), và snapshot khôi phục không bị áp mặc định dù cờ khôi phục bị acknowledge sau đó.
- Từ chối ở domain: bill đã lưu, cart khóa thanh toán, đang chuẩn bị thanh toán, và cart `Delivery`.
- LanBillEditResult có reason code + order code cho bill `Tại chỗ` khi shop có `tables`, để lỗi gộp/tách/chuyển bàn là lý do nghiệp vụ rõ ràng thay vì conflict chung.
- Bill `Delivery` hiển thị `Giao hàng` và không bị chuyển hình thức.
- Nhãn hiển thị trên sales header, checkout, danh sách + chi tiết bill đang mở, phiếu bếp, tem ly, receipt/reprint ở desktop và viewport hẹp, gồm đơn `Giao hàng` đọc đúng `Giao hàng` và cấu hình giá hiển thị `Tại chỗ`.
- Core/Data: `Tại chỗ` không tạo/đổi bất kỳ bản ghi bàn, reservation hay audit bàn nào; phiếu bếp lưu `ServiceMode` và phiếu legacy đọc `Mang đi`; phiếu hủy của giỏ `Tại chỗ` đã xóa vẫn đúng hình thức.
- LAN focused trên giấy phép Mini: draft `dinein` không bàn, workspace snapshot/events, sửa bill (quantity/note/options/add-line/remove-line/void-final-line), lock + release-payment, trả tiền mặt + receipt, checkout + receipt đều chạy; `/tables*`, `/qr/*`, `/bills/{split,merge,transfer}` và `/bills/plain*` vẫn bị chặn (403) khi thiếu `tables`; transport probe có case Mini và probe không dựa vào `Capabilities().HasTablesModule` đang hardcode `true`.
- LAN reprint/history/report không dùng làm bằng chứng Mini vì LAN không có các route đó.
- LAN negative: token lạ, `TableId` + `takeaway` ⇒ `Invalid`; preparation lệch hình thức ⇒ `ChangedIntent` + báo giá lại, không thu tiền lần hai.
- Upgrade: replay một `CommandJson` lưu trước nâng cấp vẫn `Replayed`, không `Invalid`/`Conflict`.
- Restart và crash recovery: khôi phục đúng `Tại chỗ`; không rơi về `Mang đi`.
- Báo cáo/export theo kênh: đơn `Tại chỗ` không bàn vào nhóm dine-in, không có nhóm `unknown`; đơn cũ `Takeaway` không đổi.
- Skipped hoặc startup-blocked E2E không phải bằng chứng PASS; Android, hai thiết bị thật, máy in thật và UAT thủ công vẫn là hạng mục nghiệm thu riêng.
