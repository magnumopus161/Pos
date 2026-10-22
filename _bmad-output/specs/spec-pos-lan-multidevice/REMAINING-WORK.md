# LAN — đã làm và việc tiếp theo

**Đã sửa trong cùng ngày — lỗi QR động (trước đó ghi là "còn MỞ"):**

- **Nguyên nhân gốc:** `ILanBusinessClient` khai báo `SettleSessionQrAsync` (và một số anh em) bằng **default interface
  method** trả `null` — thiếu implementation **không** phải lỗi biên dịch. `ConfiguredLanClient` uỷ quyền cho mọi anh
  em của cặp session-QR (create, hai receipt, status refresh) **nhưng thiếu `SettleSessionQrAsync` và
  `FindSessionQrSettlementAsync`**, nên trên máy khách LAN lời gọi trả `null` **tức thì, không hề gửi HTTP**; gateway
  hiểu là "chưa rõ kết quả", báo thu ngân *"Kết quả thanh toán chưa rõ … KHÔNG thu tiền lại"* trong khi đơn **không hề
  được commit**. Test dùng pinned client trực tiếp không thể bắt được vì `LanPinnedClient` **có** hiện thực các thành
  viên đó — chỉ trang thanh toán dùng chung qua `ConfiguredLanClient` mới lộ.
- **Sửa:** thêm hai uỷ quyền cạnh các anh em trong `ConfiguredLanClient.CheckoutSession.cs`, kèm contract test phản
  chiếu `ConfiguredLanClientDelegationContractTests` duyệt **mọi** thành viên non-abstract của `ILanBusinessClient` và
  fail nếu `ConfiguredLanClient` không tự khai báo, để lỗi này không tái diễn.
- **Bằng chứng:** `Category=LanQrUi` **2/2 PASS** (`qrui-final.trx`) — QR động tạo trên trang dùng chung, Server tự
  quan sát provider và commit **đúng một** đơn mang toàn bộ bill bằng QR, không tiền mặt. Nhóm App trọng tâm sau sửa
  **281/282** (lỗi duy nhất vẫn là flake cổng đã biết, 2/2 khi chạy riêng).

## 2026-10-08 — Trạng thái kiểm chứng hiện tại (đọc mục này trước)

**Đã chạy và xanh trên source hiện tại:**

- `Pos.Core.Tests` **718/718** sau khi sửa nhãn `testhost.exe` (Low→Medium, có snapshot/khôi phục) — trước đó suite
  **abort trước khi chạy** vì `Win32Exception (5)`.
- `Pos.App.Tests` nhóm LAN trọng tâm: **343/344**, lỗi duy nhất là flake cổng đã biết
  (`LanServerHostOneTapPairingTests`, **2/2 khi chạy riêng**). Contract UI ghép máy/route **50/50**, typography
  design-system + pairing **28/28**.
- `Category=LanEnrollment` native Server+Client: **4/4 PASS** (`onetap-enrollment-4.trx`).
- `Category=LanCheckoutPreparation`: **12/12 PASS** sau khi sửa kỳ vọng sai (xem dưới).
- `Category=LanQrUi` (cả ba chế độ provider trên trang dùng chung): **4/4 PASS**, 2 m 28 s
  (`lan-provider-modes-final.trx`). Hai test **mới** trong vòng này khoá lại phần đã bị bỏ trống:
  `Windows_client_charges_the_integrated_terminal_and_the_server_commits_one_order` (EDC tích hợp) và
  `Windows_client_splits_cash_and_qr_on_the_shared_checkout_and_commits_one_order` (chia tiền tiền mặt + QR, khẳng
  định đúng một movement `CashSale` và một `Change`).
- `Category=LanSessionSoak` (trước đây **chưa từng chạy**): **1/1 PASS**, 30 s — 6 vòng logout/đổi tài khoản trên
  Client thật, renderer không lỗi (`lan-soak.trx`). Nay **mọi** category LAN đều đã chạy ít nhất một lần.
- Nhóm LAN Windows rộng trước lần cuối mở gate policy (15 category, trừ soak): **114 test — 111 PASS trong lượt chạy dài,
  3 test đỏ chạy riêng 8/8 PASS** ⇒ flake do tải (`lan-broad-windows-6.trx`, `broad6-failures-isolated.trx`).
- Sau repricing/discount, targeted E2E **73 test — 72 PASS / 1 socket reset** ở QR invalid-boundary route; case lỗi chạy riêng
  **2/2 PASS** (`pricing-and-payment-final.trx`, `qr-boundary-isolated-reprice.trx`). Sau khi thêm prepare-time refusal
  cho coupon/promotion/loyalty, fresh matched Server/Client rerun **17/17 PASS**, gồm prep group, coupon refusal, manual
  discount, current-rule repricing, customer and routing (`final-prepare-and-bill-e2e.trx`).
- `Pos.App.Tests` full suite trước guard cuối: **819 passed / 1 failed / 4 skipped**; lỗi duy nhất là loopback-port race
  `LanServerHostOneTapPairingTests`, **2/2 PASS** riêng (`ultimate-app.trx`, `final-onetap-isolated.trx`). Sau guard cuối,
  impacted prepare/settlement suites **113/113 PASS** (`discount-source-prepare-gate.trx`). `Pos.Core.Tests` current:
  **718/718 PASS** (`ultimate-core.trx`).
- Local pricing/checkout/payment/cart/sales E2E sau khi sửa `OrderScreen`: **26/26 PASS**
  (`local-pricing-checkout-after-orderScreen.trx`).
- **Android thật vivo V2134 (Android 12), APK arm64 dựng lại từ post-guard source, USB `adb reverse`: 3 PASS / 1 SKIP /
  0 FAIL** (`physical-android-final-current.trx`). SKIP là case ≥2 thiết bị — **không phải** bằng chứng multi-device;
  USB **không phải** bằng chứng WiFi.

**Hai nguyên nhân gây đỏ hàng loạt trong lần chạy rộng đầu tiên (69/110) — cả hai đều là test, đã sửa:**

1. **Bất biến capabilities bị hiểu sai trong test.** Response 200 của `session/prepare` mang **operations LIVE**
   (`CanAdvanceCash` theo settings, `CanAdvanceCard = CardEnabled`, `CanCreateQr` cần adapter, `CanComplete = true`);
   chỉ **receipt lưu trữ** mới giữ projection cấu hình với mọi `Can* = false`. Sửa ở cả `Pos.App.Tests`
   (2 test) và `Pos.E2E.Tests` (`AssertPreparedAsync`) ⇒ `LanCheckoutPreparation` 12/12.
2. **Thiếu reset seam cho intent draft/QR.** `draft-intent.v1` và `qr-intent.v1` không có cờ reset, mà
   SecureStorage của MAUI là **theo user Windows**, nên một scenario lưu draft/QR để lại intent trỏ máy chủ cũ và
   **mọi** scenario mở checkout sau đó bị chặn đúng theo thiết kế (`Yêu cầu thuộc máy chủ/chứng chỉ khác`). Đã thêm
   `--e2e-reset-lan-draft-intent` và `--e2e-reset-lan-qr-intent` (DEBUG-only) và dùng ở mọi điểm khởi động client LAN.

**Còn MỞ (không được coi là đã nghiệm thu):**

- Không còn lỗi sản phẩm đã biết trong nhóm LAN, và **mọi** category LAN E2E nay đã chạy ít nhất một lần (kể cả soak).
  Các mục dưới đây là **khoảng trống chức năng hoặc chưa kiểm chứng**, không phải đã đạt.
- **Đã mở thêm (2026-10-08):** **nguồn đơn / kênh bán / chi nhánh** nay đi kèm projection, nên bill do luồng khác tạo
  (phục vụ/bàn, tự gọi món, đơn online) hoặc bill trong quán cấu hình chi nhánh **mở và thanh toán được trên máy
  khác** — trước đây Server từ chối hydrate nên máy khách không mở nổi. Bằng chứng:
  `Windows_client_opens_and_pays_a_bill_whose_routing_metadata_is_not_the_default` **PASS** (`routed-bill-final5.trx`).
  Hai lỗi sản phẩm thật bị bắt và sửa trong cùng việc: chốt `RequireSupported` phía client theo luật projection cũ, và
  `OrderScreen` cấu hình lại pricing của **bill đang theo dõi** (ghi đè chi nhánh của bill). Local flows đã chạy lại
  **26/26 PASS** (`local-pricing-checkout-after-orderScreen.trx`).
- **Cùng ngày, bill gắn KHÁCH HÀNG (không có quy tắc giá) nay thanh toán được từ máy khác:** projection mang
  `CustomerSnapshot` đã che, và chính sách quyết toán **vốn không có** chốt khách hàng (bản ghi khách chỉ để hiển
  thị/định danh; Server giữ bản ghi thật và tự accrual) — thứ duy nhất chặn trước đây là projection từ chối hydrate.
  Bằng chứng: `Windows_client_pays_a_customer_bill_created_on_another_register` **PASS** (`customer-bill-payable.trx`).
  Đồng thời **sửa chốt quá chặt do chính tôi thêm ở vòng trước** (nó từ chối cả khách hàng ở bước chuẩn bị).
- **Bill theo QUY TẮC GIÁ (bảng giá/phụ phí) nay thanh toán được khi Server tự chứng minh tiền:** prepare và settle
  chạy `PricingEngine` với **quy tắc Server hiện hành trong cùng transaction**; chỉ chấp nhận nếu `AppliedPrices`,
  `AppliedServiceCharges`, `ScheduledUnitPrice` và `Total` khớp tuyệt đối với bill đã lưu (bỏ qua riêng `EvaluatedAt`).
  Quy tắc đổi giữa lúc tạo bill và lúc mở/settle ⇒ fail closed, không tạo session/order. Bằng chứng unit:
  `Server_reprices_a_rule_priced_bill_and_settles_only_the_exact_current_money` +
  `Server_refuses_to_settle_when_current_price_rules_no_longer_reproduce_the_stored_bill` **2/2 PASS**
  (`server-reprice-tests-2.trx`); native E2E `Windows_client_pays_a_bill_repriced_exactly_by_the_server`
  **PASS** cùng customer/routing cases **3/3 PASS** (`rule-reprice-shared-ui.trx`).
- **Còn bị từ chối có chủ đích / chưa hoàn tất:** manual discount nguồn `Manual` do Server tính và lưu **nay thanh toán được** (`Windows_client_pays_a_server_approved_manual_discount_bill` PASS); chỉ coupon/promotion/loyalty adjustments (policy khác engine) còn bị từ chối; combo và line price/inventory override; dòng đã gửi bếp; inventory hard-block. Mỗi nguồn chưa được hỗ trợ cần audit/permission/side-effect tests trước khi mở.
- **In/xuất hoá đơn:** Server chưa có lệnh in; trang báo trung thực là chưa in và hiện nút **In lại**.
- **WiFi thật giữa hai máy**, thiết bị thứ hai (case ≥2 máy bị SKIP), PayOS/EDC/máy in/ngăn kéo thật, TalkBack, gói
  ký, chết tiến trình do thiếu bộ nhớ, và UAT độc lập: **chưa chạy**.
- Manual US-00/01/02/25/33/34 và các guide LAN: **RETEST REQUIRED**.

## 2026-10-07 (tối) — Ghép máy CHỈ còn 1 chạm; đã xoá hẳn đường mã 6 số/QR

Người dùng bác bỏ dứt khoát cách ghép bằng mã: *"không dùng cách này … chỉ cần máy client tìm máy chủ, rồi máy chủ
hiển thị dialog cho phép connect"*. Vì vậy đường đó **bị xoá khỏi sản phẩm**, không chỉ ẩn:

- `LanServerPairingCard` (Cài đặt) chỉ còn công tắc **Cho phép ghép thiết bị mới** + trạng thái chờ; không còn
  nút tạo mã, ô mã, QR, nút huỷ mã.
- `ConnectServer` chỉ còn: **Tìm máy chủ trong mạng** → danh sách máy chủ tìm thấy → ô **Máy chủ đã chọn**
  (dự phòng khi mạng chặn tự tìm / dùng USB `adb reverse`) → **Xin kết nối máy chủ**. Không còn ô mã, không
  quét QR, không camera.
- Xoá `LanServerHost.IssuePairing()`, `LanPairingTransport.PairOtpAsync`/`PairQrAsync`, và hai route
  `GET /api/v1/pairing/hint` + `POST /api/v1/pairing/qr`. Chỉ còn `begin`, `prove`, `request`, `request/status`.
- Bí mật dùng-một-lần vẫn do Server sinh bên trong `ApproveJoin`, giao **đúng một lần** cho đúng request id,
  không hiển thị, không nhập, không ghi log. `Pos.Core` giữ `Issue`/`ConsumeQr` làm primitive SRP mà chính
  `ApproveJoin` dùng; không surface nào chạm tới.

**Bằng chứng đã chạy:** `Category=LanEnrollment` native Server+Client thật **4/4 PASS** (`onetap-enrollment-4.trx`).
Ba lần chạy đỏ trước đó **bắt được 3 lỗi thật, đã sửa và có test chống tái phát**:

1. `Switch` của thư viện **không có tham số `Disabled`**, nên `Disabled="_busy"` bị đẩy qua
   `AdditionalAttributes` và render thành attribute literal `disabled="_busy"` ⇒ **công tắc ghép máy bị vô hiệu
   vĩnh viễn** với người vận hành. Nay có contract test
   `Pairing_switch_never_passes_a_disabled_attribute_the_library_cannot_bind`.
2. Tìm máy chủ xong **xoá mất địa chỉ người dùng vừa nhập/chọn**; nay chỉ điền khi ô đang trống.
3. Nút 1 chạm bị khoá theo giá trị ô nhập, nhưng `Input` của thư viện bind `@bind-Value` vào **`change`**, nên
   nút "chết" cho tới khi người dùng bấm ra chỗ khác; nay nút luôn bấm được và lỗi hiện **ngay dưới ô nhập**.

Ghi chú vận hành: ghép lại **đúng là bị chặn** khi còn lệnh tiền chưa được Server xác nhận, và SecureStorage của
MAUI là **theo user Windows**, nên kịch bản E2E enrollment phải khởi động với
`--e2e-reset-lan-enrollment --e2e-reset-lan-cash-intent --e2e-reset-lan-checkout-intent --e2e-reset-lan-bill-edit-intent`.
Rủi ro bảo mật còn lại (không còn bí mật do người nhập ⇒ tin chứng chỉ ở lần chạm đầu, MITM chủ động cùng L2 chưa
bị loại trừ) đã ghi trung thực trong `docs/testing/LAN-PAIRING.md`; vẫn khuyến nghị SAS trước GA.

Môi trường (không phải lỗi sản phẩm): `Pos.Core.Tests` nay chạy được — **718/718** — sau khi sửa nhãn
`tests/Pos.Core.Tests/bin/Debug/net10.0/testhost.exe` từ Low lên Medium (**đã được người dùng cho phép**, có
snapshot + xác nhận SHA/ACL không đổi). EXE publish mới thừa hưởng nhãn **Low** nên Server **không mở được TLS**
(Bằng chứng A/B: Low = tiến trình sống nhưng TLS không lên; Medium = TLS lên); công cụ
`artifacts/set-lane2e-exe-integrity.ps1` (đúng 3 file, snapshot, `-Restore`) áp nhãn Medium cho binary test.

## 2026-10-07 — Kiểm kê lại hiện hành, đang hoàn tất theo yêu cầu người dùng

**Không dùng các checkpoint lịch sử bên dưới như bằng chứng nghiệm thu hiện tại.** Source audit phát hiện:
- Shared Client đăng ký `OpenBillWorkspace`, chưa dùng `LanSalesBillWorkspace`: đường lưu bill generic chưa chứng minh Server định giá. Đang sửa wiring và coverage.
- EDC resolver đã có nhưng `SessionQr`/`SessionQrSettlement` chỉ truyền QR. Đã sửa truyền cả hai adapter; **chờ unit/host/native E2E**, không nhận là Done.
- Server startup eager/synchronous có thể làm chết UI; đã đổi lazy factory + observed startup state trên cả Windows/Android. **Chờ kiểm tra thực thi**; không khẳng định đây là nguyên nhân mọi Client crash.
- Synthetic provider thiếu amount trong xác nhận; đã sửa reference/amount riêng mỗi giao dịch, chờ native QR/split/EDC.
- Native QR UI đang bị Ignore, native deposit, split QR, integrated EDC, durable generic mutation receipts, customer/combo/pricing context, unsaved-cart recovery, live events, in/xuất hoá đơn và Android lifecycle vẫn cần hoàn tất/kiểm chứng.
- Android thật vivo V2134 đã online; sẽ dùng application id lane2e riêng, không xoá dữ liệu app đang có. Core LAN test mới **ABORTED trước khi chạy** vì testhost Access denied, không phải PASS.
- Quy kết WIP tuple syntax `ConfiguredLanClient.Draft.cs` gây crash ở vòng 73 **chưa có bằng chứng**, không được coi root cause. File được giữ nguyên.

Manual US-00/01/02/25/33/34 và LAN feature guides: **RETEST REQUIRED** cho startup/provider/save changes. Bộ E2E phải chạy opt-in trên binary mới; hardware merchant/terminal/printer, độc lập UAT và triển khai sạch không được suy ra từ provider synthetic.

## Lịch sử (có mục đã bị thay thế bởi kiểm kê trên)
**Vòng 73 — BINARY PUBLISH HỎNG vì WIP của phiên khác (nguyên nhân crash `-1073741189`):** sau khi publish lại cả hai role (vòng 72), **cả 6 test `LanEnrollment`** — vốn xanh ở các vòng trước — nay **đều crash** `POS exited with -1073741189` (0xC000027B, lỗi WinUI/bên trong ứng dụng), và kịch bản QR cũng crash tại `StartClientAsync`. `git status` cho thấy cây làm việc có **WIP của một phiên khác**: `src/Pos.App/ConfiguredLanClient.Draft.cs` (nằm trong **composition của client**). Publish của tôi **gồm cả file WIP đó** ⇒ binary bị hỏng lúc khởi động. **Tuyệt đối không sửa/stash file của phiên khác.**
**Cách làm đúng (bước kế tiếp):** `git worktree add <tmp> HEAD` rồi publish 3 role **từ worktree sạch đó** vào `artifacts/qr_settlement_e2e/<role>` (chỉ chứa code đã commit), sau đó chạy lại `Category=LanEnrollment` để xác nhận binary lành, rồi mới chạy kịch bản QR. Đây cũng là **giả thuyết cho hiện tượng "silent exit" đã ghi trong MEMORY**: binary E2E được build từ cây bẩn.
Kịch bản QR vẫn `[Ignore]` + lý do (không phải bằng chứng).
**Vòng 72 — thu hẹp thêm và một cải thiện thật:** (1) **Seam nay chỉ cần MỘT cờ** `--e2e-lan-synthetic-providers` (bỏ yêu cầu `--e2e-bootstrap`): ràng buộc cũ ghép seam vào một switch bootstrap không liên quan và làm Server E2E hành xử khác Server thường — nay `IsEnabled` chỉ kiểm cờ của chính nó (vẫn DEBUG-only, không có trong Release). (2) **Publish lại CẢ LanServer và LanClient** sau bản sửa capabilities (vòng 69 tôi chỉ publish LanServer ⇒ binary LanClient vẫn cũ, đủ để giải thích vì sao client không thấy `QrAvailable`) — đây là nghi phạm chính còn lại cho việc QR chưa hiện trên trang.
**Probe E2E (vẫn WIP, đã `[Ignore]` + lý do):** `Windows_e2e_server_claims_the_dynamic_qr_it_mounted` chạy tới Server thật nhưng **draft trực tiếp qua client pinned bị từ chối với `Invalid`** (đã thử: có/không ghi settings, có/không `LoginRawAsync(Raw,…)`) trong khi suite `WebViewLanTwoDeviceTests.Draft.cs` draft được qua **cùng** client ⇒ bước tiếp theo là **sao chép y hệt setup của suite Draft** (thứ tự login/settings/bàn + `ReserveTableAsync`) rồi so sánh; sau đó chạy lại kịch bản QR UI để xem QR đã hiện chưa.
**Vòng 71 — probe chốt được phía Server: claim ĐÚNG (host test 4/4).** `LanServerHostSessionQrTests.The_prepare_response_claims_the_operations_the_server_can_actually_perform`: khi có adapter QR được mount, response prepare live claim `CanCreateQr = true`, `CanComplete = true`, `CanAdvanceCard = true` (mode mặc định **Independent**, xác nhận tay không cần adapter), `CardMode = Independent` ⇒ **logic claim phía Server không phải nguyên nhân** khiến mode QR vẫn thiếu trên trang ở E2E native.
⇒ **Thu hẹp**: trong lần chạy E2E đó, **service provider chưa được mount** (seam `--e2e-lan-synthetic-providers` không tới được composition) hoặc `QrEnabled` trong receipt bị false. **Probe kế tiếp (phía E2E, rẻ)**: đọc `Capabilities.CanCreateQr` của một lần prepare thật qua client pinned (`f.Api.PrepareCheckoutAsync`) trong kịch bản QR — nếu false ⇒ seam/composition; nếu true ⇒ client không adopt.
**Vòng 70 — kịch bản QR đã vào được checkout, nhưng QR vẫn bị ẩn (bằng chứng ảnh):** dùng đúng chuỗi helper của kịch bản Thẻ (`ReopenSalesPageAsync` + `OpenBillCheckoutFromBillsAsync`: /bills → Chọn bill → "Mở bill bán hàng" → "Hoàn tất" → chờ `[data-checkout-stage='ready']`) thì trang **Thanh toán** mở đúng, nhưng danh sách phương thức chỉ có **"Tiền mặt"** và **"Thẻ"** — **không có "QR"**. Vậy bản sửa capabilities vòng 69 **chưa đủ**: hoặc Server **chưa claim** `CanCreateQr` cho client này, hoặc client **không adopt** claim live.
**Bước tiếp theo (probe rẻ, chưa làm):** dùng `f.Api` (LanPinnedClient) prepare một bill mới rồi **in `Capabilities.CanCreateQr`** trong assert: nếu **false** ⇒ lỗi phía Server (kiểm `_sessionQr` có non-null không — seam `--e2e-lan-synthetic-providers` có thực sự tới `ResolveQrProvider`/`ResolveEdcProvider` trong DI không; nhớ `--e2e-bootstrap` cũng phải có), nếu **true** ⇒ lỗi phía client (đường `_prepared[...] = prepared` / `CheckoutOpenResult` / `EnabledMethods`).
**Nhắc lại:** kịch bản vẫn `[Ignore]` + ghi lý do ⇒ **không phải bằng chứng** cho đường QR UI.
**Vòng 69 — BUG SẢN PHẨM THẬT do E2E bắt: capabilities LAN luôn báo thiếu ⇒ trang dùng chung ẩn QR/EDC/split.** `LanCheckoutGateway` dựng `CheckoutCapabilities(settings, QrAvailable: false, IntegratedEdcAvailable: false, SplitFeatureEnabled: false)` **hard-code** ⇒ `CanUseDynamicQr` false ⇒ mode QR **không bao giờ hiện** trên máy khách LAN dù Server đã phục vụ được (đúng loại "nhánh chết"). **Đã sửa:** (1) `LanSessionQrCreation` phơi `CanCreateQr`/`CanAdvanceEdc` (có adapter hay không); (2) `LanServerHost.CheckoutPreparation` trả **operations LIVE** trong response 200 (`CanCreateQr`, `CanAdvanceCash/Card`, `CanComplete`) trong khi **receipt vẫn giữ projection cấu hình thuần** (bất biến cũ: receipt `CanAdvanceCash/Card/CanCreateQr/CanComplete` phải false — validator không đổi); (3) `LanCheckoutGateway` suy ra `QrAvailable = QrEnabled && CanCreateQr`, `IntegratedEdcAvailable = CardEnabled && CardMode == Integrated && CanAdvanceCard`, `SplitFeatureEnabled = QrAvailable && SplitCashQrEnabled`. Bằng chứng: **156/156** trên nhóm checkout/QR/prepared, build 3 role xanh.
**E2E QR còn WIP (đã `[Ignore]`, ghi lý do chính xác):** kịch bản chạy tới bước chọn mode thì trang đang ở **`/bills`** — **ảnh chụp** xác nhận: sau khi lưu **bill mang đi**, app **không** tự vào checkout (khác kịch bản "Thẻ" vốn dùng **bill có bàn** + `SelectSharedTableAsync`). Bước tiếp theo: dùng bill có bàn như kịch bản Thẻ, hoặc từ `/bills` bấm "Mở bill bán hàng" rồi "Hoàn tất"; sau đó mở rộng cho split/EDC và chạy `POS_RUN_WEBVIEW_E2E=1` để lấy bằng chứng.
**Vòng 68 — E2E native QR: seam xong, kịch bản UI còn WIP (ghi rõ, không commit đỏ):** seam `E2eLanSyntheticProviders` (`--e2e-bootstrap --e2e-lan-synthetic-providers`, DEBUG-only) đã land và Server thật khởi động với nó; kịch bản `WebViewLanTwoDeviceTests.QrUi` đã viết (tạo QR trên trang dùng chung → provider synthetic fund → chốt đơn → khẳng định **đúng 1 order** với QR mang toàn bộ bill và **0 tiền mặt**) nhưng **chưa chạy được**: sau khi `Blazor.navigateTo('/checkout')`, **không thấy nút mode "QR"** theo accessible name — hoặc trang chưa render, hoặc mode selector dùng markup/aria khác giả định. Đã `[Ignore]` kèm lý do ⇒ **KHÔNG phải bằng chứng** cho đường QR UI.
**Cần làm tiếp (E2E QR)**: (1) tìm cách mở checkout đúng như các test UI khác (`WebViewLanTwoDeviceTests.Checkout.cs`/`Discount.cs` — discount dùng `[data-target='discounts-promotions']`, nên mode selector có thể là `data-*` chứ không phải accessible name); (2) xác nhận QR mode có **tự tạo QR** khi chọn hay cần bấm thêm (markup `Checkout.razor:136-157` chỉ hiện panel khi `_mode == Qr && CanUseDynamicQr`, nút tạo nằm ở đâu đó khác — cần đọc `SelectMethod`/`CreateQrAsync` của trang); (3) sau đó mở rộng kịch bản cho **split** và **EDC tích hợp** (cùng seam), và chạy với `POS_RUN_WEBVIEW_E2E=1` để lấy bằng chứng.
**CHỐT ĐƠN EDC TÍCH HỢP ĐÃ XONG — 56/56 không skip:** `CommitAsync(Card)` với `CardMode == Integrated` đi vào **nhánh settle provider** (`Kind = Edc`), **không** đòi tham chiếu thủ công (Server settle từ xác nhận của terminal); kịch bản khẳng định settle command mang kind Edc, session `Paid`, và các đường QR/split/replay/unfunded vẫn xanh.
**Nguyên nhân WIP (bài học test double, không phải lỗi sản phẩm):** fake server trả về **mã giao dịch khác** với mã mà chính nó đã ghi ở bước create; domain **từ chối đổi trạng thái cuối** khi mã khác (an toàn thật) ⇒ `ApplyProviderResult` ném ⇒ `Try` của gateway biến thành "chưa rõ". Sửa lần đầu lại làm **QR gãy**, vì attempt **đang chờ** cần mã **mới khác rỗng**, còn attempt **đã cuối** phải mô tả bằng **đúng mã cũ** — fake nay làm cả hai.
⇒ **Mục "khoảng trống LanCheckoutGateway" coi như hoàn tất**, trừ **in/xuất hoá đơn** (khoảng trống duy nhất còn lại, được báo trung thực: Server chưa có lệnh in) và **E2E native cho QR/EDC/chia tiền** (harness cần provider QR/terminal synthetic).
**Vòng 65 — hai phát hiện quan trọng:** (1) **`CheckoutTender.Split` CHƯA TỪNG vào nhánh settle provider** — lỗ hổng này trước đây được che bởi test "unsupported" mà tôi đã nghỉ hưu, nên không ai bắt; nay nhánh chọn theo **tender + capability** (QR/Split ⇒ kind QR; Card ⇒ kind Edc khi Server báo `CardMode == Integrated`), Split gửi phần tiền mặt như **ý định**, EDC tích hợp **không** đòi tham chiếu thủ công vì Server settle từ xác nhận của terminal; intent chờ **khác kind** bị từ chối thay vì tái dùng. (2) Fake server nay **áp kết quả terminal ngay** cho kind Edc, giống Server thật.
Bằng chứng: nhóm QR/EDC/gateway **64 passed / 1 skipped / 0 failed** (test Split mới + test underpaid/EDC-unfunded đã cập nhật).
**WIP còn lại:** chốt đơn **EDC tích hợp** ở gateway — nửa TẠO đã pass (ý định Edc, line `Card`, terminal fund), nhưng **transport từ chối phản hồi settle của fake server** ⇒ gateway báo *chưa rõ* thay vì commit. Đã skip có lý do; hướng soi: soát `SendSessionQrSettlementAsync` với phản hồi của fake (status/version/session id của phiên đã fund ngay), hoặc chính fake (nhánh settle khi attempt đã `Succeeded`).
**EDC — WIRING + GATEWAY TẠO ĐÃ XONG (commit mới nhất), 63/63:** service nhận **adapter thứ hai** cho kind terminal (adapter chính *và* terminal đều có thể null ⇒ shop chỉ có terminal hoặc chỉ có PayOS vẫn mount route, kind còn lại bị từ chối chứ **không mượn nhầm adapter**); composition resolve **cả hai** từ registry của Server (`ResolveQr`/`ResolveEdc`) và **không mount gì** khi không có cái nào. Gateway: `CreateEdcAsync` đi **cùng đường** với QR (một hiện thực, tham số hoá theo kind) — terminal nhận **toàn bộ phần còn lại**, QR nhận số cashier yêu cầu. Test "unsupported" cũ đã **nghỉ hưu** (mọi đường tiền nó liệt kê nay đã hiện thực) và thay bằng khẳng định **khoảng trống in hoá đơn** được báo trung thực (không phải exception).
**CÒN LẠI CỦA EDC (một nửa):** `CommitAsync` với tender `Card` khi `caps.CardMode == Integrated` **vẫn** ném "EDC tích hợp (chỉ hỗ trợ EDC độc lập…)" trong `TenderFor` (dòng ~694) ⇒ **chưa chốt được đơn EDC** dù session đã `Paid` sau khi terminal fund. Cần: định tuyến nhánh này vào **đường settle provider** với `Kind = Edc` (giống QR), rồi test gateway (fake server hỗ trợ kind) + test host với terminal synthetic + route inventory nếu thêm route.
**EDC — STORE ĐÃ XONG (commit `0ac401a`), 63/63 không skip:** settle session đã được terminal fund nay chạy qua nhánh `fundedAlready` (`CommitFundedSessionAsync`, dùng chung với nhánh provider-xác-nhận): không còn attempt chờ ⇒ không xác nhận lại, commit đơn qua `SavePaidAsync` **đúng một lần**.
**Nguyên nhân WIP vòng trước (đáng nhớ):** guard **đầu** của settle vẫn hard-code adapter `PayOS` ⇒ khoá của terminal tích hợp bị từ chối **trước khi** vào transaction — vì vậy dấu vết tạm đọc ra **rỗng**. Cả create và settle nay dùng cùng luật theo kind (QR phải là adapter PayOS; terminal tích hợp là adapter của Server và host chỉ truyền provider của chính nó).
**Bài học version:** kết quả terminal trả ngay làm session tăng version **hai lần** (thêm line chờ + áp kết quả) ⇒ client phải dùng **version Server trả về**, không phải `+1`.
**Còn lại của EDC:** (1) host/wiring: chọn provider theo kind (`ResolveEdc`) + mount service EDC khi có provider (fail-closed như QR); (2) gateway: `CreateEdcAsync` (intent `Kind = Edc`, `CashPart = 0`) và `CommitAsync(Card)` khi `caps.CardMode == Integrated` đi vào đường settle provider thay vì Unsupported; (3) route inventory + test host (provider terminal synthetic) + E2E.
**EDC — TIẾN ĐỘ vòng 62 (store theo `Kind` đã xong; settle phần EDC còn WIP):** store nay chọn theo `Kind`: QR ⇒ `QrEnabled` + `PaymentMethod.QrTransfer` + khoá `PayOS`; **EDC ⇒ `CardEnabled && CardMode == Integrated` + `PaymentMethod.Card` + chấp nhận khoá adapter của Server (bất kỳ, khác rỗng) + không có phần tiền mặt**; khoá idempotency EDC là `{sessionId}:edc:{version}:{amount}`; và **kết quả terminal được áp NGAY** khi observation đã ở trạng thái cuối (terminal tích hợp trả `Succeeded` trong chính lời gọi tạo) — điều này không đổi hành vi QR vì provider QR trả `Pending`.
Bằng chứng đang xanh: `LanSessionQrTests` + `LanSessionQrSettlementTests` + gateway = **53 passed / 1 skipped / 0 failed**. **Phần đã chứng minh cho EDC:** tạo với `Kind = Edc` ⇒ terminal fund trong **một** lời gọi, line là `Card`, session **`Paid`** ngay, số tiền 21.600, và **cổng QR không áp dụng** (yêu cầu QR trong shop đó bị từ chối trên settings, **không** gọi provider).
**WIP còn lại (đã skip có ghi lý do, không commit đỏ):** **settle** một session đã được terminal fund vẫn trả `Conflict`. Nhánh "đã fund" trong settle (`fundedAlready`: không còn attempt đang chờ, có attempt `Succeeded`, session `Paid` ⇒ `CommitFundedSessionAsync`) đã viết nhưng chưa chứng minh được; cần soi lại các guard CAS ở bước 1 (nghi `ExpectedSessionVersion`/`ExpectedBillRevision` sau khi tạo EDC làm version tăng hai lần) và thêm chẩn đoán vào nhánh đó. Sau khi xanh: `Kind` trên host/wiring EDC (`ResolveEdc`), `CreateEdcAsync` + `CommitAsync(Card)` tích hợp ở gateway, rồi route inventory + test host.
**EDC TÍCH HỢP — thiết kế đã chốt (hợp đồng `LanSessionProviderKind` đã land):** đường Local (`LocalCheckoutGateway.CreateEdcInternalAsync`) cho thấy EDC tích hợp **dùng đúng máy móc session-provider** như QR, chỉ khác: (a) provider lấy từ `IPaymentProviderRegistry.ResolveEdc(settings)` (điều khiển terminal) thay vì `ResolveQr`; (b) settings gate là `CardEnabled && CardMode == Integrated` thay vì `QrEnabled`; (c) line là `PaymentMethod.Card`; (d) không có "pre-POST lookup" nên gửi thẳng yêu cầu, khoá idempotency `{sessionId}:edc:{version}:{amount}`, và **nếu provider trả terminal ngay** (`Succeeded`/`Failed`) thì `ApplyProviderResult` ngay — đường settle hiện tại của tôi chỉ `AddPendingProvider` rồi để settle xác nhận, nên **EDC cần thêm bước áp kết quả tức thời** khi observation đã là trạng thái cuối.
Hợp đồng đã có: `LanSessionProviderKind { Qr, Edc }` + trường `Kind` trên `LanCreateSessionQrCommand`. **Còn lại:** (1) store chọn method/settings theo `Kind` và áp kết quả terminal ngay khi observation đã cuối; (2) `Kind` trên `LanSettleSessionQrCommand` + host chọn provider theo kind (một service giữ cả hai provider); (3) `CreateEdcAsync` phía gateway gửi intent `Kind = Edc`, `CashPart = 0`; (4) `CommitAsync(Card)` khi `caps.CardMode == Integrated` đi vào đường settle provider thay vì báo Unsupported; (5) wiring production: mount service EDC khi `ResolveEdc` trả provider (cùng luật fail-closed như QR); (6) test store/host + phân loại route inventory.
**CHIA TIỀN ĐÃ XONG (commit `3b455fd`):** `LanSettleSessionQrCommand` mang thêm **phần tiền mặt** (amount + tendered) như **ý định** (số VND tròn, không âm; tendered phải đủ; không có tiền mặt thì tendered = 0). Store **chỉ** thêm line tiền mặt khi phần tiền mặt **đúng bằng** phần còn lại mà QR đã fund (`updated.Remaining == CashAmount`) **và** settings của Server cho phép tiền mặt + `Combined` + `SplitCashQrEnabled`; sai ⇒ từ chối có kiểu, **không commit gì**. Đơn sau đó commit với **cả hai** line thanh toán qua cùng đường `SavePaidAsync`. Gateway định tuyến `CheckoutTender.Split` vào nhánh này và gửi `CashAllocation`/`SplitTendered`; danh sách "Unsupported" nay **chỉ còn EDC tích hợp**.
Bằng chứng: nhóm QR **59/59**. Kịch bản chia tiền: tạo QR cho **11.600** còn lại sau 10.000 tiền mặt → settle cash 10.000/tendered 20.000 ⇒ session `Paid` **2 line**, **1 order 21.600** mang **2 payment**; phần tiền mặt 5.000 (không khớp) ⇒ **Conflict, 0 order**.
**Hai luật domain được test ghim lại:** (1) provider phải xác nhận **đúng số tiền của line mà nó fund** (provider trả cả hoá đơn cho một QR một phần bị từ chối); (2) **remaining của session đã fund phải khớp chính xác** phần tiền mặt trước khi thêm line tiền mặt.
**SETTLE QR — STORE + ROUTE ĐÃ XONG (commit `b043884`, `10213b7`):** `SqliteOrderStore` hiện thực `ILanSessionQrSettlementStore`: ghi intent → CAS bill+session (session phải có attempt provider đang sống) → **hỏi chính provider** `GetStatusAsync` → áp quan sát dưới CAS version → **chỉ khi `Paid`** mới commit qua `Order.SavePaidAsync` (đường commit đơn-đã-trả-tiền của luồng online/webhook) → receipt; **replay trả từ receipt, không hỏi provider lần hai**. Route `POST /api/v1/payments/qr/session/settle` (+ `/settle/receipt` chỉ đọc: **không** hỏi provider, **không** commit, 404 khi chưa commit); inventory phân loại là mutation **có receipt recovery**.
Bằng chứng: host suite + store suite **9/9** trên host HTTPS thật (tạo QR → settle ⇒ **đúng 1 order**, **1 lần query provider**; receipt + replay trả từ storage, không order thứ hai, không query thứ hai; provider không tới được ⇒ **503, 0 order**).
**Quy tắc an toàn của domain (phát hiện nhờ lưu lý do từ chối):** `ApplyProviderResult` **từ chối fund** nếu câu trả lời thiếu bằng chứng — cần **mức xác minh ≠ Unverified**, **số tiền** khớp line, **mã giao dịch**, reference khớp ⇒ provider synthetic phải mô hình bằng chứng thật.
**Còn lại của QR/chia tiền:** (1) Client: transport + intent settle + `CommitAsync` tender `Qr`/chia tiền; (2) **settle CHIA TIỀN** (tiền mặt + QR trong một đơn) + settings `Combined`/`SplitCashQrEnabled`; (3) wiring provider production; (4) **E2E native**.
**SETTLE QR — kiểm chứng quan trọng (commit `f9f3e52`):** đường settle hiện tại **không dùng được** cho QR: `SqliteOrderStore.LanPreparedSettlement.cs` dòng 85 CAS `stored.Lines.Count != 0` ⇒ chỉ nhận session **rỗng**, còn session đã được provider trả tiền **có line của provider**. Dùng lại nó sẽ là **nhánh chết** (đã tránh). Server **đã có sẵn** mảnh đúng: `Order.SavePaidAsync(order, session)` — chính đường commit đơn đã trả tiền mà luồng online/webhook dùng.
Đã land hợp đồng `LanSettleSessionQrCommand(CommandId, BillId, ExpectedBillRevision, SessionId, ExpectedSessionVersion)` — **chỉ danh tính**: không tender, không số tiền, không tuyên bố "đã trả tiền", không trạng thái provider; **Server tự hỏi provider** và chỉ commit khi provider xác nhận. Validation biên y như intent tạo QR; overload tường minh để không truyền nhầm loại lệnh. Bằng chứng: validation + store + gateway **53/53**.
**Còn lại của settle QR:** (1) store/route phía Server: CAS bill+session (session phải có attempt provider đang chờ), **gọi `provider.GetStatusAsync(reference)`** để xác nhận, rồi commit bằng `SavePaidAsync` **trong cùng transaction** + receipt bền vững; `Recorded`/`Unknown`(503)/`Conflict`/`Missing`; (2) transport + intent phía Client + gateway `CommitAsync` với tender `Qr`/chia tiền; (3) settings chia tiền + E2E.
**Tầng CLIENT + GATEWAY đã xong (commit `3f44985`, `f88ba9c`):** transport `CreateSessionQrAsync`/`FindSessionQrAsync` (hợp đồng chặt: version CAO HƠN, có payload + attempt `QrTransfer`, round-trip JSON, lỗi chỉ mang outcome, **503 = chưa rõ**), intent bền vững (`pos.lan.client.checkout-session-qr-intent.v1`, reset E2E có xoá), và gateway `CreateQrAsync` (**suy `cashPart = remaining − amount`** từ `remaining` mà Server báo lần cuối — prepared state nay theo dõi `Remaining`, nên cọc đã áp không làm lệch phần chia), `CheckProviderAsync` (đối soát qua receipt), `RequirePrepared` dùng chung, xoá intent khi bị từ chối dứt khoát, và nhận version+remaining mới của Server khi thành công. Store intent QR là **tuỳ chọn** nên harness cũ giữ nguyên kỳ vọng "Unsupported" ✓.
Bằng chứng: role LanClient build; các bộ gateway/configured-storage/session-QR/host session-QR/prepared-deposit/validation **62/62**.
**Điểm cần sửa khi nối provider production:** Server không có service QR trả **501**, transport coi là "chưa rõ" ⇒ trang hiện "chưa rõ kết quả" thay vì "chưa hỗ trợ" (đã ghi nhận, không che).
**Task ngay tiếp theo (2026-10-03, settlement follow-up):** sửa/đối chiếu môi trường testhost parent-monitor + PFX import rồi rerun toàn bộ 41 recovery/settlement HTTPS cases và host/probe; latest attempted settlement case fail trước route (`lan-qr-settlement-https-attempt.trx`, 0/1). Synthetic import trực tiếp trong PowerShell thành công nhưng .NET testhost vẫn Access denied; không sửa certificate policy/Windows permissions để mask. Safe optional settlement/receipt + transport và provider-fault normalization đã test Core 132/132, non-HTTPS App 124/124. Tiếp theo production per-operation provider/settings/merchant binding rồi QR create/display/recovery UI. Không bật QR operator capability trước hoàn tất recovery/settlement safety. Chi tiết evidence/manual checklist: [LAN-QR-PAYMENT.md](../../../docs/testing/LAN-QR-PAYMENT.md).

**Tầng ROUTE đã xong (commit `bebac59`):** `POST /api/v1/payments/qr/session` (tạo QR cho session đã prepare) + `POST /api/v1/payments/qr/session/receipt` (đối soát khi mất phản hồi, **không hỏi lại provider**). Route authorize `SalesCheckout` + tables theo phiên bearer, từ chối intent dị dạng trước storage, chỉ mount khi Server có service, trả 200 kèm session+payload / 404 / 409 / **503 chưa rõ**; phản hồi lỗi **chỉ mang typed outcome**; `LanSessionQrCreation.FindAsync` là tra receipt chỉ đọc. Route inventory đã phân loại là mutation đường-tiền **có receipt recovery**.
Bằng chứng: `LanServerHostSessionQrTests` **2/2** trên host HTTPS thật + provider synthetic (`Key = "PayOS"`): Server suy **21.600**, ghi payload + attempt đang chờ (**1 lần gọi provider**), receipt và replay trả từ storage **không gọi lại**; ẩn danh/actor chỉ SalesAccess ⇒ **401**; intent dị dạng ⇒ 400; provider lỗi ⇒ **503 + không receipt (404), intent còn nguyên**; cash part khi setting chia tiền tắt ⇒ **409**. Chọn lọc rộng host/QR/draft: **236/237** (1 ca flake tranh cổng đã biết).
**LƯU Ý WIRING:** composition LanServer hiện **chưa** cấp provider QR (giống `qrRecovery`/`qrPayments` — "prototype, production DI disabled") ⇒ route chỉ mount khi có service. Bước nối production (credentials/secret PayOS) là việc **có chủ đích**, chưa làm.
**Task ngay tiếp theo (2026-10-03, settlement follow-up):** sửa/đối chiếu môi trường testhost parent-monitor + PFX import rồi rerun toàn bộ 41 recovery/settlement HTTPS cases và host/probe; latest attempted settlement case fail trước route (`lan-qr-settlement-https-attempt.trx`, 0/1). Synthetic import trực tiếp trong PowerShell thành công nhưng .NET testhost vẫn Access denied; không sửa certificate policy/Windows permissions để mask. Safe optional settlement/receipt + transport và provider-fault normalization đã test Core 132/132, non-HTTPS App 124/124. Tiếp theo production per-operation provider/settings/merchant binding rồi QR create/display/recovery UI. Không bật QR operator capability trước hoàn tất recovery/settlement safety. Chi tiết evidence/manual checklist: [LAN-QR-PAYMENT.md](../../../docs/testing/LAN-QR-PAYMENT.md).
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
## 2026-10-07 — QR ĐỘNG + CHIA TIỀN: kiểm kê, ĐÍNH CHÍNH thiết kế, và hợp đồng đã land

**ĐÍNH CHÍNH quan trọng (đã kiểm chứng bằng code):** kế hoạch "dùng lại `LanQrPaymentCreation`" là **nhánh chết**. Đường store của nó (`SqliteOrderStore.LanQr.PrepareQrAsync`, dòng 62/68) **từ chối bill đã có `PaymentSession`** và **tự tạo session riêng** — tức đó là đường QR *theo bill* thời kỳ đầu. Trang checkout dùng chung chỉ đưa ra QR **sau `prepare`**, trên **session Server đã lưu** ⇒ QR qua LAN **phải là đường theo session**.

**Hợp đồng đã land (commit `6b30c01`):**
- `LanCreateSessionQrCommand(CommandId, BillId, ExpectedBillRevision, SessionId, ExpectedSessionVersion, CashPart)` — **chỉ mang Ý ĐỊNH CHIA TIỀN** (khách trả bao nhiêu tiền mặt). Client **không bao giờ** gửi phần QR hay tổng: Server tự suy `qr = remaining - cash` từ session của mình và tự kiểm theo payment settings của mình.
- `LanSessionQrResult(Outcome, Session?, Payload?)` — `Recorded` = **đã ghi yêu cầu provider đang chờ** (KHÔNG phải bằng chứng khách đã trả); `Unknown` **không phải** thành công cũng **không phải** thất bại; `Payload` là chuỗi QR để trang hiển thị.
- `LanCreateSessionQrValidation` — biên trước khi chạm storage/provider: id bill/session canonical, revision/version > 0, `CashPart` là số VND tròn, không âm, ≤ 1 tỷ; bắt buộc actor + ca.
- Bằng chứng: `LanCreateSessionQrValidationTests` **5/5**.

**Tầng STORE đã xong (commit `5dba21a`):** `SqliteOrderStore` hiện thực `ILanSessionQrStore` với bảng receipt `lan_session_qr_commands`: **suy số tiền QR từ session của Server** (`remaining − cash`), **ghi intent trong một transaction TRƯỚC khi gọi provider**, CAS bill (revision, `PaymentInProgress`, chưa có order) + CAS session (id, version, status, cashier/ca, chưa có line), fail closed khi settings không đọc được / QR tắt, từ chối `cash > remaining`, và **bắt buộc setting chia tiền của Server** khi có tiền mặt; khoá idempotency gắn session + version + cash. Ghi kết quả provider **chỉ trên đúng version đã prepare**, `SaveSession` + lưu reference/payload. **Tra receipt chỉ đọc và trả `UNRESOLVED`** khi câu trả lời provider chưa tới ⇒ **không bao giờ đưa biên nhận cho QR có thể chưa tồn tại**.
Bằng chứng: `LanSessionQrTests` **3/3** (QR thuần suy 43.200 = 2×20.000 + VAT 8%, ghi payload, gọi provider **đúng 1 lần**, retry trả từ receipt, session lưu attempt đang chờ; chia tiền suy 23.200 từ cash 20.000, bị từ chối khi setting chia tiền tắt (không gọi provider) và khi cash vượt remaining; provider lỗi hoặc adapter sai khoá ⇒ **Unknown**, không receipt, không gọi lần hai). Cùng hợp đồng + validation + các bộ lân cận: **55/55**.

**Còn lại, theo thứ tự:**
1. **Store phía Server**: method bền vững theo khuôn receipt (`lan_qr_preparation_commands`): kiểm CAS bill+session (đúng session đã prepare, version khớp, `CashPart ≤ Remaining`), **ghi intent TRƯỚC khi gọi provider**, gọi provider (Key phải là `"PayOS"`, kể cả provider synthetic của harness), rồi `AddPendingProvider` + lưu session, trả `Payload`. Mọi nhánh "không rõ" ⇒ `Unknown` (503), không bao giờ thành công giả.
2. **Route** `POST /api/v1/payments/qr/session` (authorize `SalesCheckout` + tables) + phân loại trong `LanRouteContractTests`.
3. **Client**: transport + intent bền vững + `LanCheckoutGateway.CreateQrAsync`/`CheckProviderAsync` (recover route) + settle tender `Qr` (QR settle đã có).
4. **Chia tiền**: bật `PaymentMethod.Combined` + `SplitCashQrEnabled` phía Server; nhánh settle tiền mặt + QR; E2E (Server là thẩm quyền, replay idempotent).
5. Sau đó: **EDC tích hợp** → **in/xuất hoá đơn** → **cart crash-recovery + realtime**.
6. **Harness**: provider synthetic khai `Key => "PayOS"` (bẫy đã ghi ở MEMORY).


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
