# LAN — đã làm và việc tiếp theo

Owner: Development / Product QA. Cập nhật: 2026-10-03.
Phạm vi: Development, schema 1, LAN protocol 2. **Spec chưa hoàn tất; chưa đủ điều kiện triển khai khách hàng.**
Nguồn chi tiết/lịch sử: [WORK-TRACKER.md](WORK-TRACKER.md). Các checkpoint cũ ghi “chưa có” có thể đã được thay thế; dùng trạng thái tổng hợp dưới đây, không cộng số test giữa các lần chạy.

## P0 — Di trú E2E sang trang dùng chung (đang dở, 2026-10-06)

Trạng thái đo được (chạy thật, `POS_RUN_WEBVIEW_E2E=1`, binary LanServer/LanClient phát hành):

- `Category=LanSession` 12/12, `Category=LanMultiClient` 7/7, `Category=LanParity|LanRoleIsolation` 4/4 (đã xong trước đó).
- `Category=LanEnrollment` 6/6 (gồm 2 ca ghép 1 chạm mới).
- `Category=LanQrSettlement` **23/25**; `LanCheckoutPreparation|LanDraftBill|LanPendingSession|LanBillOps` **33/39** (cả hai nhóm trước di trú: 0). Fixture QR nay tạo bill qua trang bán hàng dùng chung rồi **khoá bill bằng lệnh LAN** (`LockBillAsync`) — không đi qua checkout session, vì `PrepareQrAsync` từ chối bill đã có `PaymentSession` (`SqliteOrderStore.LanQr` dòng 60-63).
- **Đã sửa nhóm “hạ tầng test”**: (a) fixture QR + fixture Draft seed có retry Busy/UNIQUE và bỏ qua hàng đã có (đúng mẫu `PairFixture.SeedWithFirstRunRetryAsync`); (b) `WebViewLanTwoDeviceTests` nay `[NonParallelizable]` như các fixture LAN khác (`WebViewLanClientRoleTests`) — trước đó chạy song song với fixture khác gây `SQLite database is locked`, `UNIQUE constraint failed: products.Id`, và cả triệu chứng “combobox `#sales-service-location` không click được” (đã chứng minh: khi chạy riêng, 2 ca lost-reply PASS ⇒ kỳ vọng test đúng, không phải lỗi sản phẩm). Helper `OpenSharedTableChoicesAsync` nay kèm chẩn đoán (rect/display/overlay/body) khi trigger không actionable.
- 6 ca từng lỗi nay đã xử lý hết, **cả 6 đều là kỳ vọng test cũ, không phải lỗi sản phẩm** — mỗi ca đều có bằng chứng:
  1. `unknown_cash_survives_logout...` (2 ca): đã di trú sang checkout dùng chung + bề mặt đối soát mới. `Category=LanPendingSession` **2/2 PASS**.
  2. `draft_and_receipt_recheck...("anonymous")`: tranh chấp seed (đã bổ sung retry).
  3. `..._require_fresh_authorization("permission")`: bút toán `cash_movements` thừa là **bút toán mở ca của nhân viên mới do chính test tạo** (`type=0 OpeningCash amount=0 actor=draft-denied shift=draft-denied-shift key=cash-opening:draft-denied-shift`), chụp `before` trước khi đổi actor. Đã sửa thứ tự chụp → **3/3 PASS** cả ba biến thể từ chối.
  4. `safe_capabilities_no_secrets_and_old_tender_cannot_settle`: đường `/api/v1/payments/checkout` cũ là đường **EDC độc lập**, hợp đồng yêu cầu `CardAmount > 0` **và** `ConfirmedIndependentEdc = true` (`SqliteOrderStore.NormalizeCheckoutCommand`); test gửi tender tiền mặt thuần nên bị trả **400 Invalid** — đúng hợp đồng. Đã sửa test gửi tender EDC hợp lệ (được từ chối bằng **Conflict**) và thêm ca biên tender sai → 400.
  5. `concurrent_same_or_competing_commands_commit_once(True)`: test ghim "lệnh gọi đầu tiên thắng" trong cuộc đua; chỉ ràng buộc ngữ nghĩa (đúng một `Applied`, còn lại `Conflict`/`Replayed`). **2/2 PASS**.
- Kết quả hiện tại: `Category=LanCheckoutPreparation` **12/12**, `Category=LanPendingSession` **2/2**. Việc còn lại để xoá `LanClientSales`: chạy trọn bộ LAN (Draft/Session/MultiClient/TwoDevice/QR/Enrollment/BillOps) và xử lý các ca còn lại nếu có.
- **Bắt buộc khi chạy bộ LAN**: phải đặt **đủ ba** biến `POS_E2E_APP_PATH` (binary **Local**), `POS_E2E_LAN_SERVER_APP_PATH`, `POS_E2E_LAN_CLIENT_APP_PATH`. Thiếu `POS_E2E_APP_PATH` làm `Local_build_ignores_lan_server_and_client_arguments_and_keeps_its_own_database` fail tức thì (23 ms); đã xác minh ngược lại: publish Local rồi đặt biến ⇒ ca này **PASS** (17 s).
- **Điểm chặn còn lại — `Windows_checkout_edc_and_split_commit_once_and_restart_recovers` (3 biến thể)**: test lái toàn bộ UI prototype (`#lan-client-table`, "Gửi đơn", "Khóa", `#lan-checkout-cash`/`-tendered`/`-reference`/`-confirmed`, "Ghi nhận thanh toán EDC/chia tiền", "Kiểm tra thanh toán EDC/chia tiền"). Trang dùng chung có tương đương cho nhánh **Thẻ (EDC độc lập)**: nút "Thẻ" → `#payment-reference` + `#payment-reference-confirmed` → "Xác nhận thanh toán". Nhưng nhánh **chia tiền** của trang dùng chung là **tiền mặt + QR PayOS** (`Checkout.razor`: "Nhập phần tiền mặt, tạo QR cho phần còn lại và chờ PayOS xác minh"), cần provider PayOS thật/synthetic mà harness E2E chưa có. Cần quyết định: (a) chỉ di trú 2 biến thể Thẻ và phủ nhánh chia tiền ở mức API, hay (b) bổ sung provider QR synthetic cho harness để lái được luồng chia tiền trên trang dùng chung.
- Còn phải triage (quan sát từ lần chạy trọn bộ; lần đó chưa ghi được TRX vì một `testhost` cũ giữ file, đã dọn sạch): `Windows_client_splits_bill_through_the_shared_bills_page_and_both_bills_commit_once`, `Windows_second_client_and_server_ui_see_create_lock_and_payment_from_first_client`, `Windows_server_local_sale_while_clients_are_connected_does_not_disturb_clients_or_lose_client_bills`.
  - **Đã xử lý 2/3**: hai ca sau **PASS** khi chạy có đủ ba biến (trước đó fail vì thiếu `POS_E2E_APP_PATH`).
  - `Windows_client_splits_bill_through_the_shared_bills_page_and_both_bills_commit_once`: cart seed gắn bàn id `"split-source"` không tồn tại ⇒ `SqliteOpenBillStore.SyncTable` ném "Không tìm thấy bàn." khi lưu bill. Đã dùng `TableId(1)` của fixture → **PASS** (commit `8aa08ad`).
- Lần chạy trọn bộ chính thức (`WebViewLanTwoDeviceTests` + `WebViewLanClientRoleTests`, đủ ba biến): **100 PASS / 4 FAIL / 104** (52 phút 35 giây). Bốn ca lỗi: `Windows_checkout_edc_and_split_commit_once_and_restart_recovers` ×3 và `Unenrolled_client_starts_at_login_and_creates_no_local_pos_database`.
  - `Unenrolled_client_...` **đã sửa**: fixture này là `Category("LanClient")` nhưng `WebViewApp.StartAsync()` không truyền binary nên chạy nhầm theo `POS_E2E_APP_PATH` (binary **Local** → trang setup), vì vậy không bao giờ thấy marker `[data-login-input='start']`. Nay truyền rõ `POS_E2E_LAN_CLIENT_APP_PATH` + reset enrolment, và khẳng định đúng hành vi hiện tại: client chưa ghép vào **màn ghép máy** (`#lan-pairing-code`), không có marker login, không tạo DB cục bộ → **PASS** (13 s). Tên ca đổi thành `..._starts_at_the_pairing_screen_...` cho khỏi sai nghĩa.
  - Ba ca EDC/chia tiền vẫn chờ quyết định (a)/(b) ở mục trên.
- Sau các sửa trong ngày, dự kiến **103/104** xanh; chỉ còn `Windows_checkout_edc_and_split_commit_once_and_restart_recovers` chờ quyết định.



**Cổng 1 ĐÃ XONG (commit `97e4a41`).** `LanSalesBillWorkspace` không còn từ chối cart mang booking: khi bàn **không** có LAN table reservation (đúng trạng thái sau khi xếp bàn từ booking), nó lấy `reservationId` **từ chính booking** và `ExpectedTableRevision` từ danh sách bàn của Server; đường LAN reservation giữ nguyên. **Customer vẫn bị từ chối có chủ đích** (giao thức draft chưa chuyển customer) — nghĩa là booking **có** khách hàng liên kết chưa lưu bill được từ Client cho tới khi mở rộng đó; đã ghi ngay cạnh điều kiện trong code.
Bằng chứng: `LanSalesBillWorkspaceTests` **19/19** (2 ca mới: cart booking lưu thành công với booking id + revision của bàn trên lệnh, cart sau khi hydrate vẫn giữ booking; cart booking **có** customer bị từ chối trước khi POST). Toàn bộ bộ App ảnh hưởng **208/208**.

**Hạn chế môi trường (đã chẩn đoán bằng skill ACL):** `tests/Pos.Core.Tests` **không chạy được trong phiên này** — testhost chết với "Access is denied" trước khi chạy test nào; skill báo `NOT_THIS_CLASS` (thư mục đã cấp toàn quyền cho user hiện tại, có `WRITE_DAC`/`WRITE_OWNER`, không có ACE gói) ⇒ đây là **hạn chế thi hành ở mức máy**, không phải lỗi quyền, và skill không thay đổi gì (`FIXED=0`). `Pos.App.Tests` phủ cùng các đường code này.

**E2E TIỀN CỌC ĐÃ XONG (commit `daf6d39`).** `LanServerHostDepositTests` **3/3** trên host HTTPS thật + client thật: booking có cọc 50.000 được xếp bàn → Client lưu bill mang booking qua `/api/v1/bills/draft` → prepare → `/api/v1/payments/session/deposit` áp dụng **21.600** (chặn theo phần còn lại), receipt replay đúng, bill vẫn khoá, **không** order, **không** thêm bút toán tiền mặt; thiếu quyền `ReservationsDeposits` ⇒ **401** và không ghi gì; intent dị dạng ⇒ 400; version/revision cũ ⇒ **409**; booking không tồn tại ⇒ 400. Chọn lọc rộng các bộ LAN/checkout host: **317/317**.
Hai lỗi của chính tôi đã sửa trong quá trình test (đã ghi trong code): cổng prepare tra sở hữu booking **sai bảng** (LAN table reservation thay vì booking) và đòi actor/ca mà bảng booking **không lưu** — nay chứng minh bằng **order code** mà thao tác xếp bàn đã ghi; và revision bàn phải đọc **sau** khi lưu draft vì việc lưu làm tăng revision.

**Tiếp theo:** E2E native tiền cọc (áp dụng cọc qua checkout dùng chung, replay, thiếu quyền ⇒ 401); sau đó mở tiếp `Adjustments`/giảm giá với Server định giá và customer.
**Cổng 2 ĐÃ XONG (commit `f68530b`).** `SqliteOpenBillStore.LanDraft.cs` nay hiểu `ReservationId` theo **hai** đường: LAN table reservation (như cũ) **hoặc** booking — và chỉ nhận booking khi `Seated`, trỏ đúng bàn này, mang **đúng** order code mà bàn đang giữ, còn cột reservation trên bàn rỗng. Bill **nhận order code của booking** (không sinh mã thứ hai) sau khi kiểm tra chưa bị chiếm (`orders` + `payment_sessions`), và **gắn booking vào cart** (tên khách, điện thoại **che theo đúng luật của sản phẩm**, bàn/khu, **số dư cọc đọc trong cùng transaction** qua helper mới `SqliteReservationStore.DepositBalance`). Việc tiêu thụ LAN reservation nay có guard (đồng thời gỡ một lỗi tiềm ẩn NRE trên đường booking). **Bài học tốn thời gian:** booking lưu id dạng `"N"` còn LAN reservation dùng `"D"` — tra sai dạng nên nhánh im lặng từ chối; nay tra cả hai.
Bằng chứng: `LanDraftBillBookingTests` **2/2** (nhận code, bill mang booking + số dư 50.000 + phone che, bàn giữ code, booking vẫn `Seated`; booking không phải cái đang ngồi bàn đó hoặc bàn giữ code khác ⇒ `Conflict`, không tạo bill). Toàn bộ bộ ảnh hưởng: **190/190**.

**Còn lại:** (1) **Cổng 1 phía Client** — `LanSalesBillWorkspace.SaveAsync`: cho `RequireSupported` nhận booking (và customer đi kèm, đã che) và lấy `reservationId` từ `cart.Reservation.Id` khi không có LAN table reservation; (2) E2E native tiền cọc; (3) mở tiếp `Adjustments` với Server định giá.
#### 2026-10-07 — CHUỖI CỔNG đầy đủ cho bill xếp bàn từ booking (đã tra hết; kế hoạch chính xác)

Một cart "xếp bàn từ booking" trên **máy khách LAN** mang **booking + customer** (do `Reservations.razor:233` gắn cả hai) và bàn ở trạng thái `Occupied` với `CurrentOrderCode = order code của booking`. Đi qua ba cổng, theo thứ tự:

1. **Lưu bill phía Client — `LanSalesBillWorkspace.SaveAsync`**: (a) `RequireSupported(cart)` **từ chối** `cart.Reservation`/`cart.CustomerSnapshot` (ném `NotSupportedException`); (b) id reservation cho lệnh draft lấy từ `client.FindCurrentTableReservationAsync()` — tức **LAN table reservation** — nên bàn xếp từ booking (không có LAN reservation) ⇒ ném "Không có quyền giữ bàn của tài khoản/ca hiện tại." **Không có POST nào được gửi.**
2. **Lưu draft phía Server — `SqliteOpenBillStore.LanDraft.cs` (54-65, 103-111)**: đòi `command.ReservationId` phải là dòng `lan_table_reservations` `State = 0` và `table.CurrentOrderCode` **rỗng** ⇒ trả `Conflict`. Ngoài ra dòng 108 `reservation!.State = 2` sẽ **NRE** nếu không phải đường LAN reservation, và dòng 96 tự sinh order code `LAN-…` **khác** order code mà booking/bàn đang giữ.
3. **Projection + prepare**: **đã mở cho booking** (commit `84211b7`, `45be13b`) và cổng prepare chứng minh sở hữu trên **dòng booking**.

Bản sửa đúng hướng B (không đổi schema), làm theo đúng thứ tự trên:
- **Cổng 1**: cho `RequireSupported` nhận booking (và customer đi kèm — dữ liệu này cần được **che** như projection đang làm), đồng thời lấy `reservationId` từ **`cart.Reservation.Id`** khi cart có booking mà không có LAN table reservation; nếu có LAN reservation thì giữ nguyên đường cũ.
- **Cổng 2**: nhánh booking trong `LanDraft.cs` như đã ghi ở mục trên, **cộng hai điều chỉnh bắt buộc**: (i) guard `if (reservation is not null)` trước khi `State = 2`; (ii) dùng **`booking.OrderCode`** làm order code của bill (không tự sinh `LAN-…`), sau khi kiểm tra code đó chưa bị chiếm (`orders`/`payment_sessions`), để bàn + booking + bill cùng một order code.
- Sau đó: **E2E native** tiền cọc (áp dụng cọc, replay, thiếu quyền ⇒ 401) và mở tiếp `Adjustments`/giảm giá với Server định giá.

1 và 2 phải làm **cùng nhau**: mở cổng 1 mà chưa mở cổng 2 thì bill vẫn bị Server trả `Conflict`; mở cổng 2 mà chưa mở cổng 1 thì Client không bao giờ gửi lệnh.
#### 2026-10-07 — GỠ BỎ quyết định sản phẩm: mắt nối đã có sẵn, chỉ thiếu nhánh trong đường draft

Tra tiếp `Reservations.razor` (dòng 233, `CheckInAsync`) và `SqliteReservationStore` (148-171):

- Khi **xếp bàn cho một booking**, trang Đặt bàn gắn vào cart **chính booking đó**: `Cart.AttachReservation(new(updated.Id, updated.CustomerName, updated.MaskedPhone, table.Id, table.Name, area.Id, area.Name, await BookingService.DepositBalanceAsync(updated.Id)))` — tức `cart.Reservation.Id` **là booking id** mà `DepositBalanceAsync` tra được, kèm số dư cọc thật. Đồng thời bàn được đặt `Occupied` với `CurrentOrderCode = orderCode` của booking.
- Vì vậy **không cần thêm cột `BookingId`** và **không cần quyết định sản phẩm** nào: trong luồng này `LanSaveDraftBillCommand.ReservationId` **chính là booking id**, và **bằng chứng sở hữu** đã có sẵn (`booking.OrderCode` = order code của bàn do chính thao tác xếp bàn ghi).
- Chỗ duy nhất còn thiếu là `SqliteOpenBillStore.LanDraft.cs` (54-65, 103-108): nó **chỉ** hiểu `ReservationId` như một dòng `lan_table_reservations`, nên một cart đã xếp bàn từ booking (bàn `Occupied` + `CurrentOrderCode` trùng, **không** có LAN reservation) bị trả `Conflict`.

**Hình dạng bản sửa (không đổi schema, đúng hướng B):** trong `LanDraft.cs`, nếu `ReservationId` không phải dòng `lan_table_reservations` nhưng tra được **booking** (`reservations`) với `OrderCode` trùng order code mà bàn đang giữ và bàn `Occupied` không có LAN reservation, thì **chấp nhận**: dùng bàn theo đường `Occupied + CurrentOrderCode` và **gắn `ReservationSnapshot` của booking vào cart** trước `OpenBill.Capture` (kèm `DepositBalanceAsync`), để bill mang booking tới checkout. Đường LAN reservation hiện có giữ nguyên. Sau đó `LanCheckoutGateway.ApplyDepositAsync` chạy được thật, và cọc áp dụng đúng số dư.

Tiếp theo: (1) viết nhánh draft này + test store (booking-seated cart lưu bill OK, bill mang booking, số dư khớp; booking của order code khác bị từ chối); (2) E2E native tiền cọc; (3) mở tiếp `Adjustments` với Server định giá.
#### 2026-10-07 — Cần một QUYẾT ĐỊNH SẢN PHẨM: bill phải giữ danh tính booking

Tra tiếp đường tạo bill (`SqliteOpenBillStore.LanDraft.cs` dòng 54-65 và 103-108) cho thấy: khi tạo bill cho bàn đã đặt, hệ thống **tiêu thụ** booking — `reservation.State = 2` và **xoá** `ReservationId/ReservationActorId/ReservationShiftId` trên bàn — đồng thời dựng cart **mới** (dòng 69) nên **cart không mang `ReservationSnapshot`**.

Hệ quả: cả projection mới **lẫn** nhánh prepare mới (đã code + test ở mức đơn vị) **chưa thể tới được trong luồng thật**, và `LanCheckoutGateway.ApplyDepositAsync` sẽ luôn ném "Đơn không có booking" vì `cart.Reservation` luôn null. Nói cách khác: tiền cọc đã xong ở cả 4 tầng nhưng **thiếu mắt nối** giữa booking và bill.

Hai hướng, cần chốt trước khi làm tiếp:
- **(A) Giữ booking sống trên bàn tới khi thanh toán**: bill tạo ra vẫn để bàn giữ reservation (state 0) và gắn `ReservationSnapshot` vào cart; prepare nhận như nhánh mới đã viết; khi thanh toán xong mới tiêu thụ. Ưu: đơn giản, đúng với cách Local mong đợi (`cart.Reservation`), cọc áp dụng được ngay; Nhược: "bàn đã đặt" vẫn hiện là đã đặt trong lúc đang có bill mở (cần rõ nghĩa UI), và phải chỉnh luồng nhả/tiêu thụ.
- **(B) Tiêu thụ ngay như hiện tại nhưng mang booking id vào bill/cart** (ví dụ lưu `ReservationId` trên bill): prepare kiểm tra theo **bill** thay vì theo cột trên bàn; cọc vẫn tra được số dư theo booking. Ưu: không đổi vòng đời reservation; Nhược: cần thêm cột/đường kiểm tra sở hữu chặt hơn (booking đã tiêu thụ phải chứng minh thuộc đúng bill này).

**Đính chính sau khi tra thêm (khuyến nghị đổi sang B):** "bàn có bill thì không còn reservation sống" là **bất biến toàn hệ thống** — có **ba** đường code cùng thực thi nó: `LanDraft.cs` 103-108, `SqliteOpenBillStore.cs` 868-877 (tạo bill thường) và 1126-1133. Vì vậy hướng (A) sẽ phải phá bất biến ở cả ba nơi ⇒ rủi ro cao. **Chọn (B)**: vẫn tiêu thụ reservation như hiện tại, nhưng **bill/cart mang booking**.

Việc (B) cần, theo thứ tự:
1. `SaveDraftBillAsync` (và đường tạo bill thường) **gắn `ReservationSnapshot` vào cart** trước khi `OpenBill.Capture`, thay vì bỏ đi. Projection đã mang được booking (xong, có test) và nhánh prepare đã được **chỉnh cho khớp dữ liệu thật**: giờ nó tra **dòng booking** (`lan_table_reservations`) chứ không tra cột trên bàn (vì cột đã bị xoá), yêu cầu cùng actor + ca, `State ∈ {0, 2}` và `CurrentTableId` đúng bàn.
2. **Ánh xạ booking id**: `DepositBalanceAsync` tra bảng **booking** (`reservations`), còn `LanTableReservationRow` **không có** trường booking id ⇒ hiện không có cách nối từ đặt bàn LAN sang booking mang tiền cọc. Cần thêm `BookingId` vào `lan_table_reservations` (hoặc bảng ánh xạ) và điền lúc đặt bàn; nếu không, cọc luôn tra ra 0 và bị từ chối "Booking không còn tiền cọc khả dụng".
3. Sau đó: E2E native áp dụng cọc + ca thiếu quyền.

Bằng chứng hiện tại sau khi chỉnh cổng: `LanCheckoutPreparationTests` + `LanCheckoutGatewayClientTests` + `LanPreparedDepositTests` + `LanSalesBillWorkspaceTests` + `LanDraftBillTests` = **103/103 PASS**.
### 2026-10-07 — Cổng đã MỞ cho booking (bước 1 của mục "mở projection + Server định giá")

- `LanSalesBillSnapshot` nay mang `ReservationSnapshot`; `FromBill` không còn từ chối giỏ có reservation; `RestoreBill` gắn lại booking **sau khi kiểm tra** (id khác rỗng/đã trim, độ dài, số dư ≥ 0 và ≤ 1 tỷ) nên **khoá snapshot thanh toán giữ nguyên qua vòng round-trip**. Booking chỉ là *danh tính/hiển thị*: Client vẫn không định giá và **không bao giờ gửi số tiền**, nhưng lệnh cọc cần nêu được booking.
- `PrepareCheckoutAsync` phía Server chỉ nhận bàn có reservation khi: giỏ nêu **đúng** booking đó, booking **còn hiệu lực** (`State = 0`), và cả cột reservation trên bàn lẫn dòng `lan_table_reservations` thuộc **đúng actor + ca**; bàn không có booking vẫn từ chối giỏ có booking; booking không có bàn (không có bằng chứng sở hữu) vẫn bị từ chối; các trường hợp khác vẫn `Conflict`. Customer/giảm giá/applied prices/phụ phí/combo/giá ghi đè/nguồn-chi nhánh khác **vẫn bị từ chối như cũ**.
- Bằng chứng: `LanCheckoutGatewayClientTests` + `LanSalesBillWorkspaceTests` + `LanCheckoutPreparationTests` + `LanPreparedDepositTests` = **85/85**. Đường cọc nay chạy qua gateway thật (với fake server): áp dụng và **chặn theo phần còn lại** của phiên (21.600 trên bill 20.000 + VAT 8%), mất phản hồi ⇒ dấu "chưa rõ kết quả" và **gửi lại đúng intent** ⇒ replay receipt, không áp dụng hai lần; giỏ không booking / booking hết cọc / giỏ đổi sau khi prepare đều bị từ chối.
- **Còn lại của bước này:** (a) test store cho nhánh prepare mới — fixture `dineIn` hiện **không** để lại booking trên bàn ở thời điểm prepare, cần fixture dựng đúng trạng thái "bill đã tạo nhưng bàn vẫn giữ booking"; (b) **E2E native** áp dụng cọc qua checkout dùng chung (kèm ca thiếu quyền `ReservationsDeposits` ⇒ 401); (c) mở tiếp cho `CustomerSnapshot`, `Adjustments` (giảm giá), `AppliedServiceCharges`, combo, giá ghi đè — mỗi thứ cần Server định giá/adjudicate tương ứng.
## 2026-10-07 — CHẶN LỚN phát hiện khi test tiền cọc: projection bill từ chối booking/giảm giá/khách hàng

`LanSalesBillSnapshot.FromBill` (`src/Pos.Core/LanSalesBillSnapshot.cs`) trả **null** khi giỏ có **bất kỳ** thứ sau: `Reservation`, `CustomerSnapshot`, `Adjustments`, `AppliedPrices`, `AppliedServiceCharges`, `Source != Counter`, `BranchId != "*"`, combo, `OverrideUnitPrice`/`ScheduledUnitPrice`/`PriceOverride`/`InventoryOverride`, hoặc line có `PreparationStatus != New`.

Hệ quả — đây là **cổng chặn nằm TRƯỚC** mọi tính năng đã/cần làm:
- LAN Client **không mở được phiên thanh toán** cho bill có booking ⇒ **tiền cọc không thể tới được** qua UI dù cả 3 tầng (store/route/gateway) đã xong.
- Cùng cổng đó chặn luôn: **giỏ có giảm giá** (`Adjustments`), bill có **khách hàng**, **phụ phí dịch vụ**, **combo**, **giá ghi đè**, bill từ nguồn/chi nhánh khác.
- Vì vậy "Server tính lại giá khi Client lưu bill" chính là **điều kiện tiên quyết** của nhóm hạng mục này: projection phải mang được các trường đó (kèm **danh tính booking** để Client dựng lệnh cọc) và **Server phải là bên định giá/adjudicate**, chứ không phải Client.

Trạng thái code khi phát hiện: `LanCheckoutGatewayClientTests` có ca `Deposit_is_unreachable_until_the_bill_projection_carries_the_booking` ghi nhận đúng hành vi hiện tại (mở phiên bị từ chối, không có lệnh cọc nào được gửi, không có intent nào bị bỏ lại) — **39/39 PASS**. Fake server trong test đã có sẵn đường cọc (ledger + mode + receipt) để lượt sau dùng ngay khi mở cổng.

**Thứ tự đề xuất (đã đổi so với trước):** (1) mở projection + Server định giá/adjudicate cho các trường trên, mang cả booking id; (2) E2E tiền cọc (đã sẵn 3 tầng); (3) giỏ có giảm giá; (4) QR/chia tiền (kèm provider synthetic); (5) EDC tích hợp; (6) in/xuất hoá đơn; (7) cart crash-recovery + realtime.
## 2026-10-07 — QR ĐỘNG + CHIA TIỀN: kiểm kê + thiết kế (đã tra code, chưa viết)

**Máy móc phía Server ĐÃ CÓ, chỉ thiếu đường LAN cho việc TẠO QR:**
- `LanQrPaymentCreation(ILanQrPaymentStore, IOrderStore, IPaymentProvider).CreateAsync(LanCreateQrPaymentCommand command, actorId, actorName, shiftId)` — có sẵn, và **từ chối mọi provider có `Key != "PayOS"`** ⇒ provider synthetic cho harness **phải tự khai `Key => "PayOS"`** (đúng cách các test hiện có làm: `FakeQrProvider`, `CreationProvider`, `QueryProvider`).
- Lệnh tạo QR **không mang số tiền**: `LanCreateQrPaymentCommand(Guid CommandId, string BillId, int ExpectedBillRevision)` — tiền do Server lấy từ bill/phiên đã prepare ⇒ khớp nguyên tắc "Server là thẩm quyền".
- Kết quả: `LanQrRecoveryResult(LanQrRecoveryOutcome { Recorded, Unknown, Conflict, Missing }, PaymentSession? Session)`; **session mang QR đang chờ kèm payload** để trang hiển thị.
- Host hiện có `POST /api/v1/payments/qr/recover`, `/qr/settle`, `/qr/settle/receipt` — **thiếu `/qr/create`**.

**Việc còn lại, theo thứ tự:**
1. **Route `POST /api/v1/payments/qr/create`**: authorize `SalesCheckout` (+ tables khi bill có bàn) như các route checkout khác; gọi `LanQrPaymentCreation`; map `Recorded`⇒200 (session), `Conflict`⇒409, `Missing`⇒404, `Unknown`⇒**503 (chưa rõ, không bao giờ coi là thành công)**; phân loại trong `LanRouteContractTests`. Cần thêm tham số constructor `ILanPreparedDepositStore`-kiểu cho `LanQrPaymentCreation` (dựng từ `LocalPaymentProviderRegistry.ResolveQr(settings)` trong composition).
2. **Harness**: provider synthetic `Key = "PayOS"` bật bằng cờ E2E cho **cả** role Local/LanServer khi chạy test (để E2E lái được tiền mặt + QR trên trang dùng chung).
3. **Client**: `LanPinnedClient.CreateQrPaymentAsync` (+ receipt), intent bền vững (idempotent theo `CommandId`), `LanCheckoutGateway.CreateQrAsync(cart, orderCode, amount)`: dựng lệnh từ phiên đã prepare, POST, trả `CheckoutSessionUpdate` với `TransientQrPayload`; `CheckProviderAsync` ⇒ route recover; `CommitAsync` với tender `Qr` ⇒ settle QR (`LanSettlePreparedCheckoutCommand`/QR settle).
4. **Chia tiền**: chế độ "Kết hợp" của trang dùng chung là **tiền mặt + QR PayOS** (`#cash-allocation`, `#split-tendered`); cần bật `PaymentMethod.Combined` + `SplitCashQrEnabled` trong settings của Server + nhánh settle tương ứng; E2E: tiền mặt một phần + QR phần còn lại, Server là thẩm quyền, replay idempotent.
5. Sau đó: **EDC tích hợp** (`CreateEdcAsync` + nhánh `CommitAsync` đang chặn ở dòng 451) → **in/xuất hoá đơn** (cần lệnh in phía Server) → **cart crash-recovery + realtime**.

**Ghi chú kỹ thuật đã kiểm chứng:** provider synthetic hoạt động được vì `LanQrPaymentCreation` chỉ kiểm `Key`; nếu provider thật không khả dụng thì `ResolveQr` trả null ⇒ phải fail closed (503/Unsupported) chứ không tạo QR giả.
## 2026-10-07 — GIẢM GIÁ & "Server tính lại giá": kiểm kê cổng + thiết kế (đã tra code)

Cùng một họ cổng với booking, nhưng **chạm tiền**, nên thứ tự và kỷ luật quan trọng hơn.

**Bốn cổng hiện chặn giỏ có giảm giá (đúng thứ tự đi qua):**
1. **`LanSalesBillSnapshot.FromBill`** trả `null` khi `Adjustments`/`AppliedPrices`/`AppliedServiceCharges`/`CustomerSnapshot` khác rỗng (cùng chỗ đã mở cho booking).
2. **`LanSalesBillWorkspace.RequireSupported`** (Client) từ chối đúng danh sách đó ⇒ không bao giờ POST.
3. **`LanSaveDraftBillCommand`** chưa chuyển được ý định giảm giá (nay đã có trường `Discounts`).
4. **`SqliteOpenBillStore.LanDraft.cs`** dựng cart **chỉ từ lines** ("base prices + assigned options + VAT only") ⇒ không áp dụng giảm giá; và prepare/settle chỉ nhận bill mà projection mô tả được.

**Nguyên tắc bất di bất dịch:** Client chỉ gửi **ý định**; **Server tự tính tiền**. Vì vậy KHÔNG bao giờ nhận `Amount`/`Label`/`Allocations` từ Client — chỉ nhận `Kind` + `Value` + `Reason`, rồi để Server gọi `DiscountCalculator` (đã có: `ManualPercentage`, `ManualFixed`, …) với **actor đã authorize** (quyền `DiscountApply`) và chính sách của Server.

**Hợp đồng đã land (commit `daf6d39`+):** `LanDraftDiscountKind { ManualPercentage, ManualFixed }`, `LanDraftDiscount(Kind, Value, Reason)`, trường `Discounts` trên `LanSaveDraftBillCommand`, và validation biên (≤ 2 ý định; phần trăm 0–100, 2 chữ số thập phân; số tiền cố định > 0 và tròn đồng; `Reason` 3–200 ký tự, đã trim, không ký tự điều khiển). Enum cố ý **chỉ** khai báo hai loại đã hiện thực — coupon/promotion sẽ thêm sau kèm luật riêng.

**Tiến độ 2026-10-07 (bước 1 + 2 đã xong):**
- **Bước 1 — Server re-price:** `LanDraft.cs` áp từng ý định giảm giá **trong cùng transaction** bằng `DiscountCalculator` (actor + quyền thật đọc từ `SqliteUserStore` của chính Server; tài khoản thiếu/không hoạt động ⇒ `Invalid`), rồi `cart.ApplyAdjustment`. Test `LanDraftBillDiscountTests` **4/4**: 10% trên subtotal 40.000 ⇒ Server tính 4.000 ⇒ tổng **38.880** (VAT 8%); 5.000 cố định ⇒ 37.800; 100.000 (vượt bill) ⇒ từ chối; thiếu `DiscountApply` hoặc actor lạ ⇒ từ chối, không ghi bill; biên của ý định (0%, 100,5%, reason ngắn/trim/ký tự điều khiển, số lẻ đồng, >2 ý định) đều không tới storage.
- **Bước 2 — Projection mang giảm giá:** `LanSalesBillSnapshot` mang `Adjustments`; `FromBill` không còn từ chối; `RestoreBill` kiểm tra biên (enum hợp lệ, số tiền dương có biên, text có biên, phân bổ ≤32 và hợp lệ) rồi `ApplyAdjustment` **nguyên trạng** ⇒ **khoá snapshot thanh toán giữ nguyên qua round-trip** (đã kiểm chứng) ⇒ prepare/settle chấp nhận bill có giảm giá. Bộ workspace 18/18; chọn lọc rộng LAN/checkout/host **308/309** (1 ca là flake tranh cổng đã biết của fixture one-tap, chạy riêng 2/2).
- Một kỳ vọng cũ đã **đổi có chủ đích**: ca "unsupported cart context" trước liệt kê `discount` là hình dạng phải fail-closed; nay giảm giá được Server tính nên ca đó bỏ khỏi danh sách và trỏ sang coverage mới.

**Bước 3 + 4 ĐÃ XONG (commit `29f7962`):** `LanSalesBillWorkspace` nhận giảm giá thủ công và **chuyển thành ý định** (kind/value/reason) — **không bao giờ gửi số tiền**; nguồn chưa biểu diễn được (coupon/promotion/loyalty) bị **từ chối rõ ràng** thay vì âm thầm bỏ; `Matches()` so cả ý định; sau khi lưu, giỏ **nhận số tiền của Server**.
Bằng chứng: workspace **20/20** (giỏ hiển thị số tiền tạm sai lệch (1 đồng) nhưng lệnh gửi 10% và **JSON không có amount**; giỏ kết thúc bằng **4.000 do Server tính**; coupon-source bị từ chối trước khi POST). `LanServerHostDiscountTests` **2/2** trên host HTTPS thật: Server định giá ý định 10% (38.880), adjustment lưu tách *ý định* khỏi *số tiền*, **bill có giảm giá prepare được**, và actor thiếu quyền ⇒ **400 + không tạo bill**. Chọn lọc rộng LAN/checkout/host **312/313** (1 ca flake tranh cổng đã biết, chạy riêng 2/2).

**Affordance hoá ra ĐÃ CÓ SẴN (commit `e133e93`):** trang bán hàng dùng chung vốn có dialog "Giảm giá & khuyến mãi" (`data-target='discounts-promotions'`, `#discount-percent`/`#discount-amount`/`#discount-reason`, nút "Áp dụng" ở footer) và **Client render chính trang đó** ⇒ không cần UI mới; thứ còn thiếu chỉ là bằng chứng tiền. **E2E native đã xanh (14 s)**: 2 ly cà phê (2×30.000), mở dialog dùng chung, nhập 10% + lý do, áp dụng, lưu bill qua trang open-bills, rồi khẳng định **Server đã lưu**: một adjustment thủ công với `RequestedValue = 10` (ý định đã đi) và `Amount = 6.000` (tiền Server tính), tổng **58.320**; mở lại trang bán hàng thấy đúng **6.000** của Server ⇒ hiển thị của Client khớp thẩm quyền của Server.
⇒ **Hạng mục giảm giá + "Server tính lại giá" hoàn tất** (store 4/4, projection/workspace 20/20, host 2/2, native E2E 1/1). Còn lại chỉ là coupon/promotion khi có luật + provider.

**Còn lại của giảm giá:** affordance trên trang bán hàng dùng chung (nút/ô nhập giảm giá sinh ra đúng các ý định này); sau đó coupon/promotion khi có luật + provider.

**Còn lại của giảm giá:** cổng Client (`RequireSupported`/`Matches` + transport ý định) rồi host/E2E. Sau đó: customer, coupon/promotion.

**Việc còn lại, theo thứ tự (mỗi bước phải làm cùng nhau mới thấy được):**
1. **Server re-price trong `LanDraft.cs`**: sau khi dựng cart từ lines, áp từng ý định bằng `DiscountCalculator` (actor/ca đã authorize; thiếu quyền `DiscountApply` ⇒ `Invalid`), rồi mới `OpenBill.Capture` — tổng trả về là **giá do Server tính**.
2. **Projection mang `Adjustments`** (`LanSalesBillSnapshot` + `RestoreBill`) đủ trường để tái tạo **đúng** `PaymentSnapshotKey`: `Source, Kind, Label, RequestedValue, Amount, Reason, ActorId, ApproverId, RuleId, RuleVersion, CouponCodeMasked, Allocations[LineId, Amount]`; kiểm tra biên như đã làm cho booking.
3. **Client `RequireSupported`/`Matches`** cho phép adjustments, và transport ý định giảm giá trong lệnh draft.
4. **Test**: store (`LanDraftBillDiscountTests`: phần trăm/số tiền cố định được tính đúng bởi Server; vượt biên ⇒ Invalid; thiếu quyền ⇒ Invalid; giỏ có giảm giá lưu + prepare được; key round-trip khớp) và host/E2E (`/api/v1/bills/draft` với ý định giảm giá, Server là bên định giá, client không gửi số tiền nào).
5. Sau đó mới tới **customer** (cùng họ) và **coupon/promotion** (cần luật + provider).## 2026-10-07 — Kiểm kê khoảng trống `LanCheckoutGateway` (đã tra code; thiết kế để thi hành)

`LanCheckoutGateway` hiện trả `Unsupported` cho: `ApplyDepositAsync` (dòng 146), `CreateQrAsync` (150), `CreateEdcAsync` (153), `CheckProviderAsync` (156); `CommitAsync` từ chối tender `Qr`/`Split` (390) và EDC tích hợp (451); `CompleteAsync` không có lệnh in từ Server. Prepare cũng từ chối giỏ có `adjustments` (giảm giá).

**1. Tiền cọc (làm trước — không cần provider, ngữ nghĩa đã có ở Local):**
- Local (`LocalCheckoutGateway.ApplyDepositInternalAsync`): yêu cầu quyền `PosPermission.ReservationsDeposits`; từ chối nếu session đã có line `PaymentMethod.DepositCredit`; yêu cầu `cart.Reservation`; `available = IReservationService.DepositBalanceAsync(reservationId)`; `amount = min(available, session.Remaining)` phải > 0; `session.AddSucceededDeposit(reservationId, amount, now)`; lưu session.
- Phía Server đã có sẵn: `SqliteReservationStore.DepositBalanceAsync` (dòng 191), `PaymentSession.AddSucceededDeposit` (`Payment.cs` 416-418), `SqliteReservationStore.ApplyDeposits` (khấu trừ liability khi đơn thanh toán, dòng 246), quyền `ReservationsDeposits` (`Authentication.cs` 389) và guard trong `AuthorizedStores` 695.
- Cần thêm: DTO `LanApplyDepositCommand(CommandId, BillId, ExpectedBillRevision, SessionId, ExpectedSessionVersion, ReservationId)` + kết quả mang **session đã cập nhật**; store `SqliteOrderStore.ApplyPreparedDepositAsync` theo đúng khuôn `LanPreparedSettlement.cs`: receipt bền vững trong `lan_cash_payment_commands` với prefix riêng `prepared-deposit.v1:`, chặn tái dùng CommandId chéo loại, CAS bill (revision + `PaymentInProgress`) và CAS session (`SessionId`, `Version==ExpectedSessionVersion`, chưa có line cọc, `CashierId/WorkSessionId` khớp actor/ca), rồi cộng line cọc và trả về session mới.
- Route `POST /api/v1/payments/session/deposit`: dùng `AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true)` **và** kiểm tra thêm `ReservationsDeposits` trên actor trước khi gọi store; thêm vào hợp đồng route inventory (`LanRouteContractTests`).
- Client: intent bền vững như settle (`ConfiguredLanClient.CheckoutSession.cs`), map mất phản hồi thành `CheckoutOperationException { OutcomeUnknown = true }`, trả `CheckoutSessionUpdate`.
- Test: unit store (áp dụng đúng/sai quyền/đã có cọc/không còn cọc/CAS sai/tái dùng), host route (200/400/401/403/409 + không rò rỉ), E2E native (client áp dụng cọc trên checkout dùng chung; Server là authority; replay idempotent; từ chối khi thiếu quyền).

- **Tiến độ 2026-10-07 (nửa phía Server đã xong):** đã có `LanApplyDepositCommand`/`LanApplyDepositResult` + `LanPreparedDepositValidation`, và `SqliteOrderStore.ApplyPreparedDepositAsync`/`FindPreparedDepositAsync` với receipt bền vững prefix `prepared-deposit.v1:`, CAS bill+session, chặn tái dùng chéo loại, `Find` chỉ đọc. Test `LanPreparedDepositTests` **3/3**: cọc 50.000 bị chặn ở 43.200 (= 2×20.000 + VAT 8%), replay đúng, changed intent/actor khác/stale/malformed/hết cọc đều bị từ chối, **không có bút toán tiền mặt và không tạo order**. Hai dữ kiện phát hiện khi test: (a) đặt bàn LAN (`lan_table_reservations`) **khác** booking mang tiền cọc ⇒ lệnh phải nêu rõ booking id; (b) cọc phủ hết phần còn lại làm session thành `Paid` nhưng bill vẫn `PaymentInProgress` và chưa có order — đúng bản chất liability, nên UI phải hiểu "Paid" ở đây là "đã đủ tiền", không phải "đã bán". Còn lại: route `POST /api/v1/payments/session/deposit` (+ phân loại trong `LanRouteContractTests`), intent phía Client trong `ConfiguredLanClient`, và E2E native.
**2. QR động + chia tiền (cần provider):** `CreateQrAsync` cần route tạo QR cho session đã prepare (server gọi provider, lưu `AddPendingProvider`), `CheckProviderAsync` cần route tra trạng thái; `CommitAsync` với tender `Qr`/`Split` cần settle QR trên Server. Phụ thuộc: harness E2E phải có provider QR synthetic (đã ghi ở mục EDC/split).

**3. EDC tích hợp:** `CreateEdcAsync` cần route gửi yêu cầu sang EDC của Server; `CommitAsync` chặn EDC tích hợp ở dòng 451 — cần mở khi Server có `IntegratedEdcAvailable`.

**4. In / xuất hoá đơn:** `CompleteAsync` của gateway trả thông báo "Server chưa có lệnh in" — cần lệnh in/xuất hoá đơn phía Server (máy in gắn Server) trước khi Client có thể yêu cầu.

**5. Giỏ có giảm giá:** prepare từ chối cart có `adjustments`; cần cho phép và để Server tính lại giá (trùng hạng mục "Server tính lại giá khi Client lưu bill").
## 2026-10-07 — ĐÃ XOÁ prototype `LanClientSales` (hoàn tất hạng mục di trú E2E)

- Đã xoá: `src/Pos.App/Components/Pages/LanClientSales.razor`, `LanClientSales.Checkout.cs`, `tests/Pos.App.Tests/LanClientSalesPageTests.cs`. Việc xoá chỉ thực hiện sau khi các bộ E2E nhắm prototype được viết lại sang trang dùng chung.
- Bằng chứng sau khi xoá: app build đủ ba role Windows không còn tham chiếu DI/route; `Pos.App.Tests` **726/731** (4 skip; 1 fail là flake tranh cổng đã biết của `LanServerHostOneTapPairingTests`, chạy riêng 2/2 PASS); E2E trọng tâm sau xoá **16/16** (LanEnrollment, LanParity, LanRoleIsolation, LanPendingSession, WebViewLanClientRoleTests).
- Số liệu các bộ: `LanSession` 12/12, `LanMultiClient` 7/7, `LanEnrollment` 6/6, `LanPendingSession` 2/2, `LanCheckoutPreparation` 12/12, `LanQrSettlement` 23/25 (2 ca còn lại là tranh chấp khi chạy song song — đã `[NonParallelizable]` + retry seed), `Windows_checkout_edc_and_split...` 4/4 hai lần (nhánh Thẻ trên trang dùng chung; nhánh chia tiền ở mức API vì trang dùng chung chia tiền = tiền mặt + QR PayOS, harness không có provider). Lần chạy trọn bộ chính thức: **100/104** rồi **103/105**; các ca còn lại là flake hạ tầng/thời gian, đều PASS khi chạy riêng (một chờ 20 s cho UI Server đã nâng lên 45 s).
- Giữ `LanClientCatalogReadAdapters.cs` (nguồn danh mục qua HTTPS ghim cho trang bán hàng dùng chung; chỉ trùng tên cũ).
- **Tiếp theo (hạng mục lớn còn lại):** khoảng trống `LanCheckoutGateway` (tiền cọc, QR, EDC tích hợp, chia tiền, in/xuất hoá đơn, giỏ có giảm giá) và phần Server tính lại giá khi Client lưu bill + cart crash-recovery + sự kiện realtime trên Client.
## P0 — Ghép máy 1 chạm (đã triển khai và đo trên máy thật, 2026-10-06)

Chủ sản phẩm chốt: bỏ thao tác đọc–nhập mã 6 số. Giữ nguyên tính chất “máy chủ phải đồng ý” (không TOFU, theo [ADR-001](ADR-001-AUTHORITY-AND-CONTRACT.md)).

- Lý do kỹ thuật: mã 6 số hiện **là mật khẩu của SRP-6a** (`LanPairingServer.Issue` sinh OTP → verifier). Nếu truyền mật khẩu đó qua chính kênh đang thiết lập thì kẻ chèn giữa trong cùng Wi-Fi có thể ghim chính nó ⇒ tương đương TOFU (đúng thứ ADR-001 cấm). Vì vậy phần “con người xác nhận” phải giữ, chỉ đổi hình thức từ nhập mã sang 1 chạm.
- Thiết kế cuối (sau chỉnh trực tiếp của chủ sản phẩm: **không phải vào Cài đặt để mở gì cả**):
  1. Máy khách tìm máy chủ qua discovery (đã có) rồi `POST /api/v1/pairing/request` (chỉ tên thiết bị) → nhận `requestId` và chờ.
  2. Máy chủ **tự hiện hộp thoại** ở bất kỳ màn hình nào đang mở (đặt ở `Routes.razor`, không nằm trong layout): “Cho phép thiết bị kết nối? — Thiết bị <tên> xin kết nối” + **Cho phép** / **Từ chối**. Không cần mở cửa sổ, không cần vào Cài đặt.
  3. Máy khách hỏi lại `POST /api/v1/pairing/request/status`; khi được cho phép, máy chủ trả `hint` + secret dùng một lần (OTP sinh nội bộ, **không hiển thị, không nhập**).
  4. Máy khách hoàn tất chứng minh SRP như luồng hiện tại rồi lưu enrolment (endpoint + pin); lần mở app sau không ghép lại.
- Công tắc cấp quán (Cài đặt → Ghép máy Client → “Cho phép ghép thiết bị mới”, mặc định BẬT): tắt thì không nhận request và hộp thoại không hiện nữa.
- Chống lạm dụng: mỗi lúc chỉ một request sống (request mới thay request treo), giãn cách 3 giây, tối đa 6 request/phút, request hết hạn sau 2 phút, dùng một lần; phát mã 6 số sẽ xoá prompt đang chờ. Rủi ro còn lại (kẻ trong LAN đúng lúc được Cho phép) đã ghi ở ADR-001 kèm đề xuất SAS trước GA.
- Test bắt buộc: unit cho state machine (bật/tắt, hết hạn, từ chối, dùng lại, chống spam, tên thiết bị) + E2E native Server/Client (xin ghép → hộp thoại tự hiện → Cho phép → vào `/login`; công tắc TẮT → bị từ chối) + kiểm tra trên thiết bị Android thật.
- Trạng thái **2026-10-06: ĐÃ TRIỂN KHAI và đã đo trên máy thật** — `LanPairingTests` 41/41, `LanServerHostOneTapPairingTests` (host HTTPS ghim thật) 2/2, `Category=LanEnrollment` 6/6, và trên vivo V2134: bấm “Ghép máy 1 chạm” → máy chủ (đang ở `/open-shift`) tự hiện hộp thoại “Thiết bị V2134 xin kết nối” → Cho phép → điện thoại “Đã ghim máy chủ” và vào `/login`, **không nhập mã ở đâu**. Còn thiếu: audit ai cho phép thiết bị nào (hiện chỉ có tên thiết bị trên hộp thoại), và so sánh SAS.

## P0 — Direct user correction: shared UI/workflow, remote adapters only

Client phải **y hệt Server về trang/components, thao tác và luồng Order/cart/checkout**; khác duy nhất tầng query/write qua pinned remoteAPI thay vì SQLitelocal. Current riêngLanClientSales + client-onlyGửiđơn là prototype không đúng ý; không sửa bằng renamebutton, không thêm bước lưu/gửi/khóa thủ công nếu Server không có bước tương ứng. Ưu tiên commonOrderScreen/Checkout + role-specific services; Server luôn authority cho giá/tổng/quyền/CAS/receipt, Client không có SQLite nghiệp vụ. Không mở lại localroutes bằng đăng ký SQLite để giảparity. Thiếu remotecontract thì implement/refactor boundary cùngE2E, không âm thầm bỏtínhnăng hoặc dùng giáClient làm proof.

- [x] Audit allsharedOrder/Checkout dependencies: session, catalog/options/combo/settings, cart/reservations/bills, pricing/customer/promotion, payment/hardware service boundary. Documentation evidence: `artifacts/documentation-review/lan-shared-source-audit.md`; concrete AuthSession coupling in Order/Checkout is removed, while role-specific data/workflow adapters remain open.
- [x] **2026-10-06 shared remote service layer (user-chosen architecture):** every route/page/component is now the same on Server and Client; Client pages use pinned-HTTPS proxies of the same service contracts (`POST /api/v1/services`, `LanRemoteServiceCatalog`), the Server runs its own services for the bearer actor (`PosRequestActorScope`). `LanClientSales` substitution, Client route allowlist and Client navigation filter removed; Client opens its shift through the shared `/open-shift` page. Native `LanParity|LanRoleIsolation` **7/7 PASS** (`lan-shared-ui-parity-final3.trx`). Open: checkout capability gaps of `LanCheckoutGateway` (deposit/QR/integrated EDC/split/print/adjusted carts), Client cart crash-recovery and live events, migration/deletion of the legacy `LanClientSales` E2E suites, Server re-pricing of Client-saved bills. See [LAN-SHARED-UI-PARITY.md](../../../docs/testing/LAN-SHARED-UI-PARITY.md).
- [ ] Migrate sharedpages/components and role-specific authoritative adapters, removeClient-onlyworkflow/substitution afterparityverified. **Progress 2026-10-03:** (1) every `Pages/*.razor` now injects role-neutral `IPosSession` (no concrete `AuthSession`); App suite 336/340, 4 unresolved failures (MenuManagement validation plus 3 `LanApiTransportProbeTests`, including a private-note disclosure assertion); no same-source baseline proves these pre-existing or harmless; (2) `OrderScreen` reads licence through `ILicenseStatusSource`; (3) new authenticated `GET /api/v1/catalog` (`LanSalesCatalogSnapshot`: products, categories, option groups/assignments, combos, VAT, feature toggles, loyalty policy; SalesAccess + live shift/licence per request, redacted, route inventory updated) with Client read adapters (`IProductStore`, `ICategoryStore`, `IOptionGroupStore`, `IProductOptionAssignmentStore`, `IComboStore`, operational `ISettingsStore`) that reject every mutation and fail closed on transport errors; real pinned-HTTPS + adapter tests 2/2. **Still blocking the route switch:** OrderScreen/Checkout need server-authoritative `NextCodeAsync`/prepare/quote/lock/payment completion, draft-cart + takeaway bill create, customer/promotion/loyalty/kitchen/cup-label contracts and a remote `OpenBillWorkspace`; `LanClientSales` is still substituted for `/` until then. Real-app Server+Client parity E2E is NOT RUN for this increment.
- [ ] **2026-10-03 draft tranche done, shared UI NOT:** authoritative new-bill draft command/receipt + secure intent store + native Server/Client boundary scenarios (18/18, see [LAN-DRAFT-BILL.md](../../../docs/testing/LAN-DRAFT-BILL.md)); full App 389/389. Next: wire shared OrderScreen/`OpenBills` to role-neutral draft/hydrate workflow, checkout prepare/pay, customers/promotions/pricing/inventory policy, remaining pages.
- [ ] CompleteServer/ClientparityE2E: sameactions/visiblebusinessstates, noextraGửiđơnstep, samehappy/invalid/disabled/permission/shift/licence/persist/restart/unknown/retry/concurrency/downstream.
- [ ] Update spec/manual/operator/support/deploy acceptance; manualUS01/25/33 remainRETESTREQUIRED.

**Currenttransportboundaryevidence:** [same-artifact31/31PASS0failed0skipped](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-current-artifacts-and-downstream.trx#L204) =25QR+cash2+EDC3+Clientcontrol1; HTTPS67/67, fastClient/asset104/104 separately. Currentprototypebehaviorproof ONLY, not userUIparity/fullLANDone. ProductionmerchantQRnextslice design deferred whilethisP0isaddressed; remainsfailclosed.

## Current authorized continuation — 2026-10-03

User yêu cầu hoàn tất và trực tiếp cho phép sửa riêng4EXEtest Low->Medium + ngoại lệ chạy script trong1process; lưu nhãn gốc/hash/restore, không đổi DACL/owner/group/folder/machinepolicy/TLS/pin. Chứng chỉ/HTTPS đã chạy thật: **67/67passed**, gồm QR contracts/restart/capability/diagnostic/titlebar sourceguard. Nativepublish tiếp tục lộ lỗi path titlebarJS; đã sửa import theo RCLassetnamespace, publish/restart matchingroles; actualServer+Client QRnofalsecommit smoke **1/1passed**. SourceE2E nay **25cases** compile0warnings/errors (6boundary/recoverycases thêm), full25 + affectedcash/auth/restart đang chạy, chưa đủ featureacceptance. FullproductionQRprovider/create/operatorUI/SecureStorage vẫn OPEN; US01/25/33 RETEST REQUIRED. [Evidence đang cập nhật](../../../docs/testing/LAN-QR-SETTLEMENT-E2E.md); [scope environment/rollback](../../../docs/testing/LAN-QR-CERTIFICATE-ENVIRONMENT.md).

## Mandatory E2E acceptance — direct user requirement (2026-10-03)

Mỗi tính năng mới phải có đầy đủ scenario E2E trong `tests/Pos.E2E.Tests`, chạy opt-in trên app thật và lưu evidence. Unit/component/API integration không đủ để hoàn tất. QR settlement/receipt đang bổ sung E2E; bootstrap DEBUG-only, không bật production/operator QR. [Scenario matrix và evidence](../../../docs/testing/LAN-QR-SETTLEMENT-E2E.md). Skipped/startup-blocked là chưa xác minh, không PASS/Done.

## 1. Đã triển khai ở mức development

| Phần | Đã làm | Giới hạn / bằng chứng |
|---|---|---|
| Server/Client | Vai trò bất biến lúc build; SQLite chỉ trên Server; Client không khởi tạo local authority | Windows role builds và focused pinned-HTTPS WebView đã chạy; không chứng minh Android/physical LAN/signed deployment |
| Bảo mật/session | HTTPS certificate pinning, staff login, actor theo request, permission/shift/licence guards, fail-closed route admission | Client không được mở các local workflow routes chưa có adapter; session không phải device pairing |
| Đồng bộ workspace | Atomic full snapshot, epoch/cursor, catch-up events dạng refetch hint; same-transaction writer journal và inventory guard | Push/multi-client visibility acceptance còn thiếu; không bật pruning |
| Bàn/đơn | Reservation ownership, plain create, payment lock/release, cleanup API; exact-intent receipts | Cleanup API không đồng nghĩa đã có Client operator action; không full policy parity |
| Sửa bill | Quantity, note, options, thêm/xóa line, final-line void; typed durable recovery, revision/fingerprint CAS | Restricted unsafe-line/pricing/payment guards; không full local cart parity |
| Transfer/merge/split | Restricted server transaction + receipts + Client recovery/editor | Split lifecycle Core 59/59; focused Windows split safe/lost-response restart 2/2 (`lan-split-lost-response5.trx`); độc lập/manual chưa nghiệm thu |
| Cash | Atomic order/session/bill/table/ledger/receipt; durable Client intent/recovery | Có historical Windows cash/restart evidence; tender pipeline đổi sau đó nên cash/restart cần rerun trên build hiện tại, không coi PASS cũ là hiện hành |
| Independent EDC/chia tiền | Server allocation, staff-confirmed Card, cash/change chỉ cho cash portion; durable checkout intent, editor, receipt-only recovery | Windows checkout safe/lost-response restart 3/3 (`lan-checkout-webview-final2.trx`); reference giả, **không xác minh terminal/provider thực tế** |
| QR server nền tảng | Transactional preparation/receipt, stable query reference; verified observation, session-version CAS; query-only recovery; atomic verified settlement; creation chỉ cho newly Prepared | Helpers/store đã test, **chưa đăng ký production QR lifecycle/API/UI**; Funded session không tự là paid order |
| QR Client nền tảng | Bounded endpoint/pin-bound codec, SecureStorage adapter; không overwrite pending/corrupt/wrong-server; clear đúng CommandId | In-memory storage tests không chứng minh device encryption; chưa có QR creation/recovery operator UI |
| QR startup safety | Đăng ký intent store chỉ để kiểm tra recovery; surviving/invalid/wrong-server/read-fault state khóa giao dịch cạnh tranh, giữ storage | App regression 110/110 (`lan-qr-startup-guard.trx`); dedicated interaction 3/3 (`lan-qr-startup-interaction.trx`) |
| QR settlement/receipt prototype | Optional `POST /api/v1/payments/qr/settle` + `/receipt`, exact actor/shift/command, committed-order-only DTO; pinned/configured adapters; provider signature/config faults giữ Unknown | Core QR/cash/tender/workspace/PayOS 132/132; non-HTTPS App 124/124. HTTPS QR recovery/settlement/host+guards67/67 currentPASS; nativeQR25case source compiled, fullrun22/25PASS then3failedQRfollowup3/3PASS, finalfull25confirmationrunning. No production DI/UI/clear/capability |
| QR recovery wire prototype | Optional `POST /api/v1/payments/qr/recover`, SalesCheckout/live shift/Sales+Tables guard; response chỉ outcome/order code/total/session status; pinned/configured recovery transport + inventory | Không production DI/UI/clear; Core 36/36, non-HTTPS App 116/116. dedicated29recoveryHTTPS +12settlementHTTPScases nằm trong currentgroup67/67PASS sau authorizedtestEXErepair; không live provider acceptance |

Chi tiết QR: [LAN-QR-PAYMENT.md](../../../docs/testing/LAN-QR-PAYMENT.md), [LAN-QR-INTENT-CODEC.md](../../../docs/testing/LAN-QR-INTENT-CODEC.md).
Commits checkpoint QR: `8458796` preparation; `ebca3fd` codec; `663789a` redacted response contract. Nhiều runtime changes/dependencies còn working tree; commit không chứng minh acceptance hay toàn bộ LAN đã commit.

## 2. Việc tiếp theo — thứ tự cố định

### P1 — hoàn tất QR/payment lifecycle trước

- [x] Test riêng recovery route qua pinned HTTPS (current67/67group, không suy ra fullQRDone): anonymous/revoked/missing permission, closed shift, licence/module denial, malformed/bounded body, actor/shift/exact-intent isolation.
- [x] Test mapping 404/409/503 (HTTPScurrent67/67, unknown/conflict assertions native; full25confirmationrunning): missing/unknown không cho xóa intent hoặc tạo QR mới; conflict yêu cầu đối soát rõ ràng.
- [x] Cập nhật executable API inventory cho optional QR route, phân loại recovery riêng (không create/settle, không phantom /receipt). Included in App 116/116 (`lan-qr-recovery-nonhttps-app.trx`); không chứng minh HTTPS route đã đạt.
- [x] Nối ILanBusinessClient/LanPinnedClient/ConfiguredLanClient QR recovery transport; normalize network/timeout/JSON faults và giữ original CommandId. 2026-10-03: Core 36/36, non-HTTPS App 116/116; không clear intent hoặc activate QR. HTTPS acceptance vẫn mở.
- [ ] Nối production Server QR dependencies/create/recover/verified settlement contracts; authorization mỗi request; không expose provider credentials/metadata. 2026-10-03: explicit optional settle/receipt contract + transport implemented; production wiring vẫn mở. Phải resolve provider theo fresh Server settings, tách disabled-new-create khỏi existing recovery, và bind merchant/config identity trước activation.
- [ ] QR editor + restart recovery UI: save trước POST, không cạnh tranh cash/EDC/release/edit, support-block corrupt/mismatch, chỉ clear khi authoritative outcome đủ mạnh.
- [ ] QR không confirm bằng staff attestation; không lấy notification làm settlement proof. Đối soát cancellation racing verified payment, provider unavailable, disabled/unconfigured settings.
- [ ] Focused Server+Client QR WebView: lost provider reply, lost server reply, restart hai phía, same-reference query, đúng một paid order/session/receipt/ledger/audit/table effect.
- [x] Rebuild/rerun cash + cash lost-response restart trên tender pipeline hiện tại:2/2PASS, EDC/chia3/3PASS + currentClientcontrol1/1PASS qua followup; broaden auth/shell/payment regressions khi tích hợp productionruntime sau này. [Run22QR+cash24/28](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-and-payment-downstream.trx), [followup7/7](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-report-recovery-and-edc-followup.trx), không cộng countersđể gọi fullrunPASS.
- [ ] Bổ sung deposits/refunds/cancellation/receipt/peripheral routing hoặc ghi rõ unsupported; không gọi toàn bộ payment parity Done khi các flow này chưa có.

### P2 — sales policy parity

- [ ] Pricing/discount/promotion/loyalty/customer context, prepared-line policies và các trường hợp transfer/merge/split đang bị restricted.
- [ ] Server tính giá/total, CAS, actor/shift receipts, event/audit atomic; UI không dùng local defaults làm authority.

### P3 — remote operational workflows

- [ ] Tables/cleanup UI, kitchen, orders/history/reports.
- [ ] Catalogue/customer/inventory, reservations/online/self-order.
- [ ] Workforce/open-close shift/admin/settings; tách server configuration khỏi client preferences.
- [ ] Mỗi route: server adapter + permission/module checks + durable command recovery khi cần + focused interaction evidence rồi mới admission. Không mở local routes để lách missing adapters.

### P4 — synchronization acceptance

- [ ] Multi-client visibility, concurrent writers, disconnect/reconnect, atomic snapshot/catch-up, push requirement.
- [ ] Mọi writer mới journal cùng transaction; mở rộng inventory guard; no pruning trước accepted resync.

### P5 — Android và physical LAN

- [ ] Android Server feasibility: HTTPS host, background/suspension, battery/lifetime, private-network binding.
- [ ] Android Client recovery/device SecureStorage; Windows + Android physical LAN, network loss và restart.

### P6 — deployment/support

- [ ] Signed immutable-role installer/update/rollback; clean-profile rehearsal, permissions/data paths/firewall scope.
- [ ] Certificate provisioning/pin ceremony/rotation/recovery; backup/restore/handover compatibility.
- [ ] Giữ pending intents khi update/rollback; tuyệt đối không dùng xóa profile làm cách xử lý unknown payment.
- [ ] Exactly-one-server là supervised operational policy, không distributed split-brain guarantee/automatic failover.

### P7 — nghiệm thu độc lập

- [ ] Independent code/security review; author self-review không thay thế.
- [ ] Người khác dry-run deployment/training/customer instructions trên clean machine/profile/database.
- [ ] Manual UAT, terminal/printer/drawer/hardware, report/audit reconciliation.
- [ ] Chỉ retire US-28 khi tương đương chức năng và có quyết định migration/retirement rõ ràng; US-13 là flow riêng.

## 3. Evidence và handoff rules

- Automated PASS chỉ áp dụng selection/build đã ghi; timeout, skipped E2E, no-matching-tests không là PASS.
- QR dedicated route, live provider, Android/physical LAN, signed/hardware/manual và independent review: **NOT RUN / OPEN**.
- US-01/02/25/33 và các case impacted khác giữ **RETEST REQUIRED** theo từng guide; không khôi phục manual PASS từ automated tests.
- Mỗi slice: code → targeted tests → review → docs/tracker → commit nếu dependency đủ → task tiếp. Không đánh dấu Done ở mức spec bằng prototype.
- Config/secret/installer mới phải ghi CONFIGURATION.md; QR hiện giữ credentials trên Server, không thêm customer env/secret input từ các increment gần nhất.
- QR SQLite preparation/settlement tables additive, thuộc server backup; Client SecureStorage không nằm trong server backup. Không downgrade/erase khi payment chưa đối soát.

**Task ngay tiếp theo (2026-10-03, settlement follow-up):** sửa/đối chiếu môi trường testhost parent-monitor + PFX import rồi rerun toàn bộ 41 recovery/settlement HTTPS cases và host/probe; latest attempted settlement case fail trước route (`lan-qr-settlement-https-attempt.trx`, 0/1). Synthetic import trực tiếp trong PowerShell thành công nhưng .NET testhost vẫn Access denied; không sửa certificate policy/Windows permissions để mask. Safe optional settlement/receipt + transport và provider-fault normalization đã test Core 132/132, non-HTTPS App 124/124. Tiếp theo production per-operation provider/settings/merchant binding rồi QR create/display/recovery UI. Không bật QR operator capability trước hoàn tất recovery/settlement safety. Chi tiết evidence/manual checklist: [LAN-QR-PAYMENT.md](../../../docs/testing/LAN-QR-PAYMENT.md).
