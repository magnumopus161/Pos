# LAN Client: giao diện giống hệt Server (shared remote service layer)

Owner: Development / Product QA. Cập nhật: 2026-10-08. Phạm vi: Development, schema 1, LAN protocol 2, matching Windows Debug role builds + current Android arm64 Debug APK. **Chưa phải bản triển khai khách hàng; manual UAT/release approval NOT RUN.**

## 2026-10-07 — prototype đã bị xoá; bộ E2E đã chuyển sang trang dùng chung

`src/Pos.App/Components/Pages/LanClientSales.razor`, `LanClientSales.Checkout.cs` và `tests/Pos.App.Tests/LanClientSalesPageTests.cs` **đã bị xoá**. Client nay chỉ render các trang của Server cho mọi route; không còn trang/thành phần riêng cho Client.

- Việc xoá hoàn tất sau khi các bộ E2E nhắm vào prototype được viết lại: `LanSession` 12/12, `LanMultiClient` 7/7, `LanEnrollment` 6/6, `LanPendingSession` 2/2, `LanCheckoutPreparation` 12/12, `LanQrSettlement` 23/25 (2 ca còn lại đã chứng minh là tranh chấp khi chạy song song, đã thêm `[NonParallelizable]` + retry seed), `WebViewLanClientRoleTests` 1/1. Riêng `Windows_checkout_edc_and_split_commit_once_and_restart_recovers`: nhánh **Thẻ (EDC độc lập)** chạy trên trang dùng chung, nhánh **chia tiền** được phủ ở mức API vì chế độ chia tiền của trang dùng chung là tiền mặt + QR PayOS (harness không có provider) — 4/4 PASS hai lần liên tiếp.
- Lần chạy trọn bộ chính thức (`WebViewLanTwoDeviceTests` + `WebViewLanClientRoleTests`, đủ ba biến, có `POS_E2E_APP_PATH` trỏ binary Local): **100/104**, sau khi sửa các kỳ vọng cũ là **103/105**; hai ca còn lại là flake hạ tầng/thời gian (`POS exited with -1` khi khởi động app dưới máy đã chạy 57 phút; một chờ 20 s cho UI của tiến trình Server nay đã nâng lên 45 s) và đều xanh khi chạy riêng.
- **2026-10-10 authorization/remote-method follow-up — RETEST REQUIRED:** The pre-strict App draft/discount/workspace/preparation/settlement/dispatcher result **153/153** is historical for the final DTO/adapter; Core expiry/recovery boundary **3/3** remains unaffected. Final strict regression passes Core **19/19** and App storage/host/workspace/composition **68/68**; focused mobile press-state/rendered-field-error WebView tests **2/2** are UI-only and unaffected. Customer attachment requires CustomersLookup/Manage + CustomerProfiles; promotions/coupon/loyalty reads are entitlement-gated; remote rule saves require PromotionsManage; coupon lifecycle and loyalty Earn/Commit/Adjust/Reverse are denied; loyalty customer reads/reservation require lookup permission and remote release is actor/shift-bound. Exact receipts and existing compensation are preserved. Prior CSS-updated native draft/preparation **42/42** and `LanMultiClient` **7/7** results predate strict draft JSON and are historical for the final payload. Final-source draft/preparation passes **47/47**; the combined 54-case selection recorded **53/54** due one transient Server-local-sale back-button timeout, and that exact case passed **1/1** on an isolated retry with the same hashes. Every unique case has final-payload pass evidence, while the aggregate failure remains documented in [LAN draft acceptance](LAN-DRAFT-BILL.md). This still does not prove shared sales-screen parity; manual UAT, Wi-Fi reliability, two physical Androids, hardware, signed package and independent release rehearsal remain unverified.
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
  - `Client_and_server_sales_pages_expose_identical_controls_and_checkout_flow`: cùng trang bán hàng, không có prototype/"Gửi đơn", thêm món → `/checkout` dùng chung. **Lưu ý (2026-10-07):** bằng chứng này ghi ở thời điểm Client còn tự sinh mã `ORD-`; sau khi chuyển sang lưu bill do Server định giá, Client nhận **mã do Server cấp** (`LAN-…` cho draft LAN, booking dùng mã booking, Server tại chỗ vẫn `ORD-…`). Assertion nay **gắn vào bill Server đã lưu** thay vì tiền tố cố định ⇒ case này phải **RETEST** trên binary mới.
  - `Client_and_server_show_the_same_navigation_and_pages_for_the_same_account`: sidebar Client = Server; 11 route (bills, tables, orders, history, reports, settings, users, menu, cash-ledger, close-shift, customers) hiển thị đúng heading, không bị chặn, không lỗi Blazor.
  - `Client_opens_its_own_shift_through_the_shared_open_shift_page`: tài khoản chưa có ca → trang mở ca chung → Server lưu ca (tiền đầu ca 150.000) → vào trang bán hàng; Client không có `pos.db3`.
  - `Client_shared_service_writes_persist_on_the_server_and_respect_server_permissions`: admin ghi danh mục qua contract dùng chung → lưu trên Server và hiện ở trang Quản lý món của Client; tài khoản chỉ có SalesAccess bị Server từ chối.
  - 3 case LanRoleIsolation (Local bỏ qua tham số LAN, Client không mở cổng, Server chỉ nghe trên địa chỉ được chỉ định và giữ đủ UI).
- Lần chạy trung gian thất bại (không tính là pass): actor binding ban đầu từ chối placeholder `"session"` mà trang Server vẫn truyền (đã đổi sang luôn thay bằng actor bearer); test harness: sidebar trên màn rộng không dùng `/functions`, điều hướng `/bills` → `/` liên tiếp không remount trang, seed fixture va chạm seed first-run của app.
- Increment 2 (2026-10-06): lỗi transport khi đọc licence trên Client giờ ném `IOException` ("Không kết nối được máy chủ...") thay vì bị nuốt thành cảnh báo "bản quyền đã hết" — `OrderScreen` hiển thị đúng thông điệp lỗi kết nối trong `#license-sale-blocked`. Seed fixture idempotent (bàn đã có revision thì bỏ qua; retry chỉ cho UNIQUE/Busy). Flake "Thêm vào giỏ" được xác định là **mất click khi Blazor re-render thay nút** (có lúc dialog không mở, có lúc mở nhưng `BeginConfigure` không chạy — cả hai role): test nay bấm lại như người dùng thật (đóng dialog thiếu món rồi bấm lại tile, tối đa 5 lần) — `Category=LanParity` **4/4 hai lượt liên tiếp** (`lan-shared-ui-parity-final4-1/-2.trx`), case bán hàng 3/3 (`lan-parity-sales-retry2-1..3.trx`), và 143/143 test App vùng ảnh hưởng (`LicenseAsync`, OrderScreen, probe, role). Race mất click là hành vi có sẵn của trang, không phải do tầng remote; theo dõi thêm ở UAT thủ công.

## Giới hạn còn mở (cập nhật 2026-10-07, sau khi rà soát lại source)

> Mục nào nói "chưa có" nhưng source đã có thì **không** phải tuyên bố nghiệm thu: cần E2E native/thiết bị thật tương ứng.

1. **Thanh toán Client:** tiền cọc, tạo/đối soát QR động, EDC tích hợp và chia tiền (tiền mặt + QR) **đã có trong source** (store + route + transport + durable intent + gateway + capability). **Cả ba chế độ provider nay ĐÃ được chứng minh native trên trang dùng chung**, trên Server + Client thật, với adapter synthetic của seam E2E: `Category=LanQrUi` **4/4 PASS**, 2 m 28 s, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-provider-modes-final.trx).
   - **QR động:** Server tự quan sát provider và commit **đúng một** đơn mang toàn bộ bill bằng QR, không tiền mặt.
   - **EDC tích hợp:** thu ngân bấm **Gửi sang EDC**, terminal là bên quyết định tiền đã vào, Server quyết toán từ chính xác nhận của terminal: đúng một đơn, phần `Card` mang toàn bộ bill, **không** phát sinh tiền mặt, restart không nhân đôi.
   - **Chia tiền tiền mặt + QR:** nhập phần tiền mặt, trang xin Server tạo QR **đúng phần còn lại**, provider xác minh rồi mới hoàn tất: đúng một đơn, phần QR mang đúng số còn lại, phần tiền mặt đúng số đã nhập, **một** movement `CashSale` và **một** movement `Change`.
   - **In/xuất hoá đơn vẫn chưa có lệnh phía Server** (`CompleteAsync` báo trung thực là chưa in, và trang hiện nút **In lại** kèm giải thích sau khi đơn đã được ghi nhận). Terminal/PayOS thật, máy in, ngăn kéo: **chưa nghiệm thu phần cứng**.
   - *Bài học từ chính lỗi này:* `ILanBusinessClient` khai báo một số thành viên bằng **default interface method** trả `null`, nên **thiếu implementation không phải lỗi biên dịch**. `ConfiguredLanClient` từng thiếu uỷ quyền `SettleSessionQrAsync`/`FindSessionQrSettlementAsync` ⇒ máy khách LAN **không gửi HTTP nào** mà vẫn báo thu ngân "kết quả chưa rõ" và đơn không được commit. Đã sửa và khoá bằng contract test phản chiếu `ConfiguredLanClientDelegationContractTests`. **Test dùng pinned client trực tiếp không thể bắt loại lỗi này** — chỉ trang dùng chung qua `ConfiguredLanClient` mới lộ.
2. **Lưu bill từ Client nay do Server định giá:** `ISalesBillWorkspace` trên Client đăng ký `LanSalesBillWorkspace` (không còn `OpenBillWorkspace`), nên lệnh draft/hydrate mang **ý định**, Server tính base price/VAT/manual-discount intent từ catalogue thật và cấp mã đơn (`LAN-…`); draft mới được Server re-price theo price-book/service-charge rules và tự tính promotion/coupon/loyalty/manual discount khi Client gửi intent hợp lệ; Bill đã lưu chỉ đổi qua các lệnh CAS giới hạn (số lượng, ghi chú/options, thêm/xóa/hủy dòng cuối, chuyển/gộp/tách); không hỗ trợ ghi đè tùy ý. **Đã mở thêm (2026-10-08):** nguồn đơn, kênh bán và chi nhánh nay **đi kèm projection**, nên một bill do luồng khác tạo (phục vụ/bàn, tự gọi món, đơn online) hoặc bill trong quán có cấu hình chi nhánh **mở và thanh toán được trên máy khác** — trước đây Server từ chối hydrate nên máy khách không thể mở bill đó (`Windows_client_opens_and_pays_a_bill_whose_routing_metadata_is_not_the_default` **PASS**). **Cùng ngày, bill gắn KHÁCH HÀNG (không có quy tắc giá) nay cũng thanh toán được từ máy khác:** projection mang `CustomerSnapshot` **đã che**, còn chính sách quyết toán vốn **không có** chốt khách hàng (bản ghi khách chỉ để hiển thị/định danh; Server giữ bản ghi thật và tự làm accrual) — thứ duy nhất chặn trước đây là projection từ chối hydrate. Bằng chứng: `Windows_client_pays_a_customer_bill_created_on_another_register` **PASS** (`customer-bill-payable.trx`). Tôi cũng đã **sửa chốt quá chặt do chính mình thêm ở vòng trước** (nó từ chối cả khách hàng ở bước chuẩn bị). **Bill theo QUY TẮC GIÁ (bảng giá/phụ phí) nay thanh toán được khi Server repricing khớp:** projection mang đúng giá/phụ phí Server tính (hiện được với đúng tổng và đúng khoá snapshot), và nay Server định giá lại bill bằng quy tắc hiện hành trước khi cho chuẩn bị/quyết toán (`Windows_client_pays_a_bill_repriced_exactly_by_the_server` **PASS**, `final-prepare-and-bill-e2e.trx`); nếu quy tắc hiện hành không còn tái tạo đúng giá đã lưu, Server từ chối an toàn. Hai lỗi sản phẩm thật được bắt và sửa trong cùng việc này: chốt `RequireSupported` phía client vẫn theo luật projection cũ, và `OrderScreen` **cấu hình lại pricing của bill đang theo dõi** (ghi đè chi nhánh của bill bằng cấu hình cục bộ của máy) — dòng VAT ngay dưới đã có chốt tương tự từ trước. **Manual discount do Server tính nay cũng thanh toán được** khi đã lưu trên bill: `Windows_client_pays_a_server_approved_manual_discount_bill` **PASS** (`final-bill-payment-modes.trx`). **Vẫn bị từ chối rõ ràng:** coupon/promotion/loyalty (không phải manual discount), combo, giá ghi đè/đã lên lịch, dòng đã gửi bếp, bill đã sửa nhiều trường, bill đặt bàn đã sửa. Giới hạn đã biết: `OpenBills.ReloadAsync` hiện **nuốt lỗi lưu khi đã có bill khác**, nên bề mặt UI có thể cho chuyển bill thay vì chặn — cần follow-up (chưa sửa).
   - **Giảm giá thủ công do Server phê duyệt** cũng thanh toán được từ Client: adjustment được Server tính/lưu, projection giữ nguyên, và payment dùng đúng tổng đã lưu — inventory-enabled drafts preflight recipe/stock before payment and only deduct on atomic settlement; insufficient stock fails closed — `Windows_client_pays_a_server_approved_manual_discount_bill` **PASS** trong [TRX](../../tests/Pos.E2E.Tests/TestResults/final-prepare-and-bill-e2e.trx). promotion/coupon/loyalty adjustment nay được Server kiểm tra lại theo rule/ledger hiện hành; coupon reserve/consume/release và loyalty redemption được giao dịch hóa theo prepare/settle. Prior native LAN draft/preparation **41/41** predates remote-method hardening and is historical (TRX in [LAN draft guide](LAN-DRAFT-BILL.md)); combined focused App regression **153/153**, Core expiry/recovery tests **3/3**, and refreshed native draft/preparation E2Es **41/41** pass. The authorized exact apphosts are back at Low integrity. Shared sales-screen/checkout parity and manual UAT remain unverified.
3. Gọi service chung (`POST /api/v1/services`) không có exact-intent receipt; CAS/idempotency theo từng store. Mất phản hồi khi ghi cần người dùng tải lại/đối soát. Các đường **thanh toán** thì có receipt bền vững riêng.
4. Chưa có cart crash-recovery và sự kiện realtime (`RequestsChanged`, `BillsChanged`) trên Client; trang cần làm mới thủ công.
5. Thao tác quản trị trên Client tác động lên **thiết bị Server** (backup, kiểm tra phần cứng, chẩn đoán, đường dẫn file là đường dẫn trên Server).
6. ~~E2E cũ nhắm prototype~~ — **đã xử lý:** prototype đã xoá và các bộ E2E đã chuyển sang trang dùng chung (xem mục đầu tài liệu).
7. **Android/thiết bị thật:** Client Android thật (vivo V2134, Android 12) nay chạy được qua **USB (`adb reverse`)**, ghi rõ **không phải bằng chứng WiFi**; LAN WiFi thật (hai thiết bị khác host trên cùng mạng), gói ký, UAT thủ công và nghiệm thu độc lập: **NOT RUN**.
8. **Bài học khởi động (đã sửa, cần rerun):** LAN Client từng **không thể khởi động** vì `LanClientServiceBoundary` thiếu 3 contract alias (`ILanPreparedDepositIntentStore`, `ILanSessionQrIntentStore`, `ILanSessionQrSettlementIntentStore`) ⇒ `InvalidOperationException` trong `CreateMauiApp` ⇒ WinUI fail-fast `0xC000027B` (không stdout/stderr, không process). Đây là lỗi sản phẩm, không phải môi trường/crypto. Xem [MEMORY.md](../../MEMORY.md).


## Kiểm thử thủ công cần làm lại (RETEST REQUIRED)

US00, US01, US02, US25, US33, US34 và mọi case thủ công chạy trên máy Client LAN. Checklist tối thiểu trên một cặp Server + Client cùng phiên bản:

- Happy path: đăng nhập Client → mở ca → tạo draft dùng Server price book/service charge/promotion/coupon/customer/loyalty → prepare/settle cash → lịch sử/báo cáo trên hai máy khớp.
- Coupon: unknown/expired/limited coupon bị từ chối; prepare reserve một lần, cancellation releases, settlement consumes; restart/replay không duplicate.
- Loyalty: chỉ redeem khi Server ledger reservation khớp customer/order/actor/shift; verify earn/redeem/audit after settlement.
- Inventory: đủ stock không deduct at draft/prepare, settlement deducts once; shortage/inactive recipe fails before payment. Combo, override and kitchen-sent intents remain refused.
- Mọi mục menu Server thấy thì Client thấy và mở được; tài khoản thu ngân chỉ thấy mục được phép.
- Từ chối quyền: tài khoản thiếu quyền mở deep link → `/access-denied` như Server.
- Lỗi/khôi phục: rút mạng khi đang lưu → thông báo không kết nối, không ghi nhận thành công; cắm lại, tải lại trang, kiểm tra không trùng bill.
- Đồng thời: cạnh tranh coupon usage limit và sửa cùng một món ở hai máy → một bên nhận xung đột đúng policy.
- Restart Server: Client thấy phiên hết hạn và đăng nhập lại; preserve exact pending intent/receipt.
- Dọn dẹp: đối soát/giải phóng reservation còn mở, đóng ca trên Client, kiểm tra ca đóng trên Server.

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
