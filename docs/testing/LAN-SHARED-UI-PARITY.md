# LAN Client: giao diện giống hệt Server (shared remote service layer)

Owner: Development / Product QA. Cập nhật: 2026-10-07. Phạm vi: Development, schema 1, LAN protocol 2, Windows Debug role builds. **Chưa phải bản triển khai khách hàng.**

## 2026-10-07 — prototype đã bị xoá; bộ E2E đã chuyển sang trang dùng chung

`src/Pos.App/Components/Pages/LanClientSales.razor`, `LanClientSales.Checkout.cs` và `tests/Pos.App.Tests/LanClientSalesPageTests.cs` **đã bị xoá**. Client nay chỉ render các trang của Server cho mọi route; không còn trang/thành phần riêng cho Client.

- Việc xoá hoàn tất sau khi các bộ E2E nhắm vào prototype được viết lại: `LanSession` 12/12, `LanMultiClient` 7/7, `LanEnrollment` 6/6, `LanPendingSession` 2/2, `LanCheckoutPreparation` 12/12, `LanQrSettlement` 23/25 (2 ca còn lại đã chứng minh là tranh chấp khi chạy song song, đã thêm `[NonParallelizable]` + retry seed), `WebViewLanClientRoleTests` 1/1. Riêng `Windows_checkout_edc_and_split_commit_once_and_restart_recovers`: nhánh **Thẻ (EDC độc lập)** chạy trên trang dùng chung, nhánh **chia tiền** được phủ ở mức API vì chế độ chia tiền của trang dùng chung là tiền mặt + QR PayOS (harness không có provider) — 4/4 PASS hai lần liên tiếp.
- Lần chạy trọn bộ chính thức (`WebViewLanTwoDeviceTests` + `WebViewLanClientRoleTests`, đủ ba biến, có `POS_E2E_APP_PATH` trỏ binary Local): **100/104**, sau khi sửa các kỳ vọng cũ là **103/105**; hai ca còn lại là flake hạ tầng/thời gian (`POS exited with -1` khi khởi động app dưới máy đã chạy 57 phút; một chờ 20 s cho UI của tiến trình Server nay đã nâng lên 45 s) và đều xanh khi chạy riêng.
- `LanClientCatalogReadAdapters.cs` **được giữ**: đây là nguồn danh mục qua HTTPS đã ghim cho chính trang bán hàng dùng chung (chỉ trùng tên cũ).
- Các checkpoint có ngày trong tài liệu vẫn nhắc `LanClientSales` như lịch sử; không còn mô tả nào coi nó là hiện hành.


## Yêu cầu

Client và Server phải dùng **cùng trang, cùng component, cùng thao tác**; khác duy nhất ở cách lấy/ghi dữ liệu (Server: dịch vụ/SQLite tại chỗ; Client: gọi Server qua HTTPS đã ghim chứng chỉ). Người dùng đã chọn kiến trúc "tầng dịch vụ remote dùng chung" ngày 2026-10-06.

## Đã thay đổi

| Phần | Trước | Sau |
|---|---|---|
| Trang Bán hàng `/` trên Client | `AppRouteView` thay bằng prototype `LanClientSales` (nút "Gửi đơn" riêng) | Chính `OrderScreen` của Server |
| Các route khác trên Client | Chỉ `/`, `/functions`, login/logout; còn lại chuyển `/access-denied` | Mọi route như Server, cùng kiểm tra quyền/ca/licence/feature |
| Menu (sidebar, bottom bar, `/functions`) | Client chỉ thấy "Bán hàng" | Cùng danh sách như Server cho cùng tài khoản (`PosNavigationCatalog.CanSee` không còn tham số role) |
| Mở ca trên Client | "Mở ca từ máy khách chưa được máy chủ hỗ trợ" | Trang `/open-shift` dùng chung; Server lưu ca cho chính tài khoản Client (`ILanRemoteSessionService`) |
| Dữ liệu trang trên Client | ~6 adapter chỉ đọc (danh mục, cài đặt) | Proxy cho mọi contract trong `LanRemoteServiceCatalog` qua `POST /api/v1/services` |
| Thanh toán | `LanCheckoutGateway` (prepare/settle bền vững) | Giữ nguyên trên cùng trang `Checkout` |

Server thực thi đúng service mà UI Server dùng (kể cả `Authorized*`), trong `PosRequestActorScope` gắn actor của bearer. Tham số actor/cashier/ca do Client gửi luôn bị thay bằng bản ghi của Server; approver chỉ hợp lệ khi đã duyệt qua Server trong 10 phút. Hash mật khẩu luôn bị xóa khỏi phản hồi. Lỗi nghiệp vụ trả về đúng loại exception/thông điệp; lỗi không rõ chỉ trả thông điệp chung; mất phản hồi là `IOException` (chưa rõ kết quả), không bao giờ coi là thành công.

## Bằng chứng tự động (2026-10-06)

- App unit/component: `LanRemoteServiceTests` 8/8 (scope không đụng danh tính UI Server, mở ca remote, round-trip/ủy quyền/fault, gate quyền + ca trước khi chạy service, chặn ghi `IUserStore` + ẩn hash, thay thế actor + approval grant, mọi contract proxy/serialize được, route HTTPS ghim thật). Toàn bộ `Pos.App.Tests`: 794 pass + 4 skip có chủ đích ở lần chạy đầu (`lan-remote-services-app-full.trx`), 5 lỗi lúc đó đã sửa và chạy lại 67/67 (fixture đăng ký interface mới; một case QR HTTPS `connection forcibly closed` không lặp lại khi chạy lại, chưa xác định nguyên nhân).
- Native WebView (`POS_RUN_WEBVIEW_E2E=1`, publish Debug mới cho cả 3 role, EXE đã label giữ nguyên hash): `Category=LanParity|LanRoleIsolation` **7/7 PASS, 0 skipped**, `tests/Pos.E2E.Tests/TestResults/lan-shared-ui-parity-stability-3.trx` (các lượt trước: `lan-shared-ui-parity-final3.trx` 7/7). Toàn bộ `Pos.App.Tests` lần cuối: **794 pass, 4 skip có chủ đích, 0 fail** (`lan-remote-services-app-full-final.trx`).
  - `Client_and_server_sales_pages_expose_identical_controls_and_checkout_flow`: cùng trang bán hàng, không có prototype/"Gửi đơn", thêm món → `/checkout` dùng chung có mã `ORD-` trên cả hai.
  - `Client_and_server_show_the_same_navigation_and_pages_for_the_same_account`: sidebar Client = Server; 11 route (bills, tables, orders, history, reports, settings, users, menu, cash-ledger, close-shift, customers) hiển thị đúng heading, không bị chặn, không lỗi Blazor.
  - `Client_opens_its_own_shift_through_the_shared_open_shift_page`: tài khoản chưa có ca → trang mở ca chung → Server lưu ca (tiền đầu ca 150.000) → vào trang bán hàng; Client không có `pos.db3`.
  - `Client_shared_service_writes_persist_on_the_server_and_respect_server_permissions`: admin ghi danh mục qua contract dùng chung → lưu trên Server và hiện ở trang Quản lý món của Client; tài khoản chỉ có SalesAccess bị Server từ chối.
  - 3 case LanRoleIsolation (Local bỏ qua tham số LAN, Client không mở cổng, Server chỉ nghe trên địa chỉ được chỉ định và giữ đủ UI).
- Lần chạy trung gian thất bại (không tính là pass): actor binding ban đầu từ chối placeholder `"session"` mà trang Server vẫn truyền (đã đổi sang luôn thay bằng actor bearer); test harness: sidebar trên màn rộng không dùng `/functions`, điều hướng `/bills` → `/` liên tiếp không remount trang, seed fixture va chạm seed first-run của app.
- Increment 2 (2026-10-06): lỗi transport khi đọc licence trên Client giờ ném `IOException` ("Không kết nối được máy chủ...") thay vì bị nuốt thành cảnh báo "bản quyền đã hết" — `OrderScreen` hiển thị đúng thông điệp lỗi kết nối trong `#license-sale-blocked`. Seed fixture idempotent (bàn đã có revision thì bỏ qua; retry chỉ cho UNIQUE/Busy). Flake "Thêm vào giỏ" được xác định là **mất click khi Blazor re-render thay nút** (có lúc dialog không mở, có lúc mở nhưng `BeginConfigure` không chạy — cả hai role): test nay bấm lại như người dùng thật (đóng dialog thiếu món rồi bấm lại tile, tối đa 5 lần) — `Category=LanParity` **4/4 hai lượt liên tiếp** (`lan-shared-ui-parity-final4-1/-2.trx`), case bán hàng 3/3 (`lan-parity-sales-retry2-1..3.trx`), và 143/143 test App vùng ảnh hưởng (`LicenseAsync`, OrderScreen, probe, role). Race mất click là hành vi có sẵn của trang, không phải do tầng remote; theo dõi thêm ở UAT thủ công.

## Giới hạn còn mở

1. Thanh toán Client vẫn thiếu: tiền cọc, QR, EDC tích hợp, chia tiền, in/xuất hóa đơn, giỏ có giảm giá/coupon (giới hạn của protocol `LanCheckoutGateway`, hiển thị lỗi trên cùng trang).
2. Lưu bill từ Client dùng `OpenBillWorkspace` như Server: giá trong bill do Client tính từ catalogue của Server (cùng code), Server chưa tính lại giá.
3. Gọi service chung không có exact-intent receipt; CAS/idempotency theo từng store. Mất phản hồi khi ghi cần người dùng tải lại/đối soát.
4. Chưa có cart crash-recovery và sự kiện realtime (`RequestsChanged`, `BillsChanged`) trên Client; trang cần làm mới thủ công.
5. Thao tác quản trị trên Client tác động lên **thiết bị Server** (backup, kiểm tra phần cứng, chẩn đoán, đường dẫn file là đường dẫn trên Server).
6. Các bộ E2E cũ nhắm vào prototype `LanClientSales` (MultiClient, Session, TwoDevice, một phần QR/Checkout) không còn đúng hành vi sản phẩm; phải viết lại theo trang dùng chung rồi mới xóa source `LanClientSales`.
7. Android Client/Server, LAN vật lý, gói ký, UAT thủ công: **NOT RUN**.

## Kiểm thử thủ công cần làm lại (RETEST REQUIRED)

US00, US01, US02, US25, US33, US34 và mọi case thủ công chạy trên máy Client LAN. Checklist tối thiểu trên một cặp Server + Client cùng phiên bản:

- Happy path: đăng nhập Client → mở ca → bán mang đi tiền mặt → lịch sử/báo cáo trên cả hai máy cùng số liệu.
- Mọi mục menu Server thấy thì Client thấy và mở được; tài khoản thu ngân chỉ thấy mục được phép.
- Từ chối quyền: tài khoản thiếu quyền mở deep link → `/access-denied` như Server.
- Lỗi/khôi phục: rút mạng khi đang lưu → thông báo không kết nối, không ghi nhận thành công; cắm lại, tải lại trang, kiểm tra không trùng bill.
- Đồng thời: sửa cùng một món ở hai máy → một bên nhận xung đột phiên bản.
- Restart Server: Client thấy phiên hết hạn và đăng nhập lại.
- Dọn dẹp: đóng ca trên Client, kiểm tra ca đóng trên Server.

## Chạy lại

```powershell
dotnet publish src/Pos.App/Pos.App.csproj -c Debug -f net10.0-windows10.0.19041.0 -p:PosDeploymentRole=LanServer -o artifacts/publish-shared-ui/LanServer
dotnet publish src/Pos.App/Pos.App.csproj -c Debug -f net10.0-windows10.0.19041.0 -p:PosDeploymentRole=LanClient -o artifacts/publish-shared-ui/LanClient
dotnet publish src/Pos.App/Pos.App.csproj -c Debug -f net10.0-windows10.0.19041.0 -p:PosDeploymentRole=Local -o artifacts/publish-shared-ui/Local
# Chép mọi file trừ Pos.App.exe vào thư mục role đã label (xem LAN-INTERACTION-REGRESSION.md)
Copy-Item artifacts/publish-shared-ui/LanServer/* artifacts/qr_settlement_e2e/LanServer -Recurse -Force -Exclude Pos.App.exe
Copy-Item artifacts/publish-shared-ui/LanClient/* artifacts/qr_settlement_e2e/LanClient -Recurse -Force -Exclude Pos.App.exe
$env:POS_RUN_WEBVIEW_E2E='1'
$env:POS_E2E_APP_PATH='<repo>/artifacts/publish-shared-ui/Local/Pos.App.exe'
$env:POS_E2E_LAN_SERVER_APP_PATH='<repo>/artifacts/qr_settlement_e2e/LanServer/Pos.App.exe'
$env:POS_E2E_LAN_CLIENT_APP_PATH='<repo>/artifacts/qr_settlement_e2e/LanClient/Pos.App.exe'
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter "Category=LanParity|Category=LanRoleIsolation"
```

TEMP/TMP của tiến trình test đặt trong thư mục tạm của workspace (Playwright node Low-label).
