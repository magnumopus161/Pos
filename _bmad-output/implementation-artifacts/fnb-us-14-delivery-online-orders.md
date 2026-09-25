# US-14 — Kênh delivery/online order

Status: **Done**

## Phạm vi đã hoàn tất

- `OrderSource` snapshot hỗ trợ `Counter`, `Table`, `Qr`, `Delivery`, `Manual`; order SQLite cũ đọc mặc định là `Counter`.
- Bill được tạo từ QR giữ nguồn `Qr` qua open-bill, cart recovery và checkout; đơn delivery giữ `ChannelCode` và `ExternalOrderId` bất biến.
- `SqliteOnlineOrderStore` lưu mapping món/tùy chọn theo kênh, payload nhận, cart snapshot do POS tính, trạng thái, version optimistic và audit chuyển trạng thái.
- Import dùng cặp `(ChannelCode, ExternalOrderId)` làm idempotency boundary. Gửi lại cùng payload trả bản ghi cũ; cùng ID nhưng payload khác bị từ chối.
- Giá món, option, contextual pricing, service charge và VAT đều do POS hiện tại tính. Giá do đối tác gửi không được tin cậy.
- Mapping thiếu/sai, món hoặc option ngừng bán, recipe hết tồn và payment provider lệch tổng VND đều vào `NeedsAttention`; không tạo paid order sai.
- Vận hành tại `/online-orders`: mapping catalog, nhận đơn adapter trung lập, xử lý lại ngoại lệ, gửi bar/bếp, hoàn tất hoặc hủy có lý do.
- Lifecycle: `NeedsAttention` / `Received` → `Preparing` → `Completed`, hoặc `Cancelled`; transition quản trị yêu cầu `OnlineOrdersManage` và version chống ghi đè.
- Đơn chỉ được hoàn tất trực tiếp khi payment provider đã xác minh, đúng tổng VND và có provider/reference. Payment được lưu bằng `ExternalOnline`, không trộn vào cash/QR/card tại quầy.
- Báo cáo doanh thu và CSV tách nguồn cùng mã kênh delivery; UI cũng tách phương thức “Thanh toán online”.
- Permission migration `20260909-add-online-orders-permission` chỉ cấp claim mới cho vai trò quản trị đủ điều kiện trước migration.

## Ranh giới adapter

Không giả lập hoặc tuyên bố tích hợp Grab, ShopeeFood hay đối tác cụ thể khi chưa có API chính thức, credential, hợp đồng và certification. `OnlineOrderSubmission` là contract trung lập cho middleware/adapter đã được phê duyệt sau này. Adapter phải cung cấp stable external order ID, payment reference và mapping key; POS vẫn là nguồn đúng cho catalog, tồn kho, giá và thuế.

Nút **Nhận đơn** hiện tại là biểu mẫu mô phỏng contract/trợ giúp nhập thủ công khi kiểm thử, không phải quy trình production mong muốn. Trong production, connector được chứng nhận phải tự nhận đơn bằng API/polling/webhook phù hợp của đối tác rồi gọi cùng contract; nhân viên chỉ xử lý ngoại lệ `NeedsAttention`, chế biến, hoàn tất hoặc hủy. Nếu chưa có connector được chứng nhận, cửa hàng vẫn phải vận hành đơn trên ứng dụng/thiết bị của provider hoặc nhập thủ công như một fallback và không được quảng bá là tích hợp tự động.

## Bằng chứng kiểm thử

- Core toàn bộ: **323/323 passed**; riêng `OnlineOrderTests`: **5/5 passed** và nhóm US-14/QR/report/auth liên quan đã qua đầy đủ.
- App toàn bộ: **80/80 passed**.
- `WebViewOnlineOrderTests`: mapping exception → reprocess → kitchen → completion → report channel passed trên WebView thật (`us14-online-orders-final3.trx`).
- `/online-orders` responsive + axe ở 1440/1024/390/320 và cashier direct-route denial nằm trong run **6/6 passed** (`us14-online-quality-permission-final.trx`).
- Navigation desktop/mobile: **5/5 passed** (`us14-navigation-final2.trx`).
- Downstream payment/FnB/report/history/self-order run: **43/46 passed initially**; both report variants and open-bill restart passed on immediate rerun, while loyalty restart exposed a test race. `AddToCart` now waits for the cart render (and therefore synchronous recovery persistence) before restart; loyalty recovery then passed (`us14-loyalty-recovery-final.trx`).
- Debug App/E2E builds: **0 warnings, 0 errors**.
- Full WebView regression: lần chạy nguyên khối vượt timeout 30 phút của harness, nên cùng tập class được chia nhỏ và chạy hết không skip: **314/314 passed** — `us14-full-webview-a.trx` (84), `us14-full-webview-b.trx` (73), `us14-full-webview-c1.trx` (124), `us14-full-webview-c2.trx` (33).

## Vận hành và follow-up

- Mapping phải được chuẩn bị và kiểm tra trước khi bật adapter thật.
- Theo dõi `NeedsAttention`; không bypass mapping, stock hoặc payment mismatch.
- Đơn COD/chưa thanh toán không được đánh dấu hoàn tất bằng workflow provider-paid; phải đi qua một payment workflow được thiết kế/certify riêng trước khi hỗ trợ production.
- Full WebView suite đã chạy hoàn chỉnh theo bốn partition vì một invocation nguyên khối dài hơn giới hạn 30 phút; vẫn khuyến nghị chạy release gate chính thức trước release candidate.
