# E2E chống regression Server / Client multi-device

Development · schema 1 · LAN protocol 2 · Owner: Development / Product QA
Cập nhật: 2026-10-03 · **Chưa nghiệm thu toàn bộ multi-device; chưa được triển khai khách hàng.**

## Trả lời về coverage

Đã có test tương tác hai app, nhưng bộ cũ chủ yếu chứng minh prototype tạo bill/khóa/tiền mặt, EDC/chia tiền, tách bill và optional QR settlement/receipt. Những kết quả đó **không chứng minh Client dùng cùng trang và cùng thao tác với Server**. Các page quản trị, báo cáo, khách hàng, promotion, kitchen, inventory và checkout dùng chung còn thiếu remote workflow; không được coi route bị chặn là khác biệt sản phẩm cuối cùng được chấp nhận.

Bổ sung 30 scenario thường chạy và một gate parity riêng tại `tests/Pos.E2E.Tests`. Không cộng số test giữa các lần chạy để báo PASS toàn bộ. Các nhóm có mục đích khác nhau:

| Nhóm | Scenario | Đang kiểm tra | Giới hạn bằng chứng |
|---|---:|---|---|
| `LanMultiClient` | 7 | Hai Client thấy bill/khóa/payment của nhau; Server UI thấy dữ liệu; giữ/trả bàn; tranh bàn; CAS sửa bill; tranh thu tiền; catalogue/bàn thay đổi trên Server tự cập nhật; Server bán local đồng thời LAN | Các race dùng hai bearer/API độc lập; không giả vờ là hai click UI đồng thời. Case thanh toán tương tác dùng tiền mặt synthetic, không thiết bị thật |
| `LanSession` | 13 | Login sai/không tồn tại/inactive/no shift; logout đổi nhân viên; sai pin; anonymous/forged bearer; thu hồi user/quyền/ca; expired licence; Server down/restart; mọi route hiện chưa có adapter bị từ chối trước khi tạo local page | Denial route là bảo vệ **giai đoạn prototype**, không phải acceptance parity. Body rỗng trong auth sweep chỉ chứng minh auth trước validation; valid business intents được kiểm tra ở nhóm khác |
| `LanBillOps` | 7 | Quantity/note/options/add/remove/final void/transfer/merge/split; malformed/wrong-type/oversized; lock/release/underpayment/clean permission; exact receipts qua restart; actor isolation; audit+journal+table+money conservation; cursor/epoch | Native Server + pinned HTTPS command assertions; chỉ case edit/receipt có Client WebView kèm theo. Không thay thế UI feature-level E2E cho mọi thao tác editor/recovery |
| `LanRoleIsolation` | 3 | Local bỏ qua LAN args; Client không mở listener/DB; Server giữ local pages, HTTPS-only, enrolled pin | Local phải chạy đúng artifact role Local; test Server URI chỉ loopback, không chứng minh firewall/LAN vật lý |
| `LanParity` | 1, hiện Explicit | Cùng product search/configurator/cart/Hoàn tất/checkout và không có bước Client-only “Gửi đơn” | Chưa triển khai shared UI nên **NOT RUN / không PASS**. Phải bỏ Explicit và chạy khi chuyển shared pages; một happy-path gate chưa đủ parity toàn feature |

Nguồn: `WebViewLanTwoDeviceTests.MultiClient.cs`, `.Session.cs`, `.BillOps.cs`, `.Parity.cs`; harness `.Pair.cs`, `WebViewApp.cs`. Các file nằm cùng thư mục E2E, không phải suite API thay thế đặt ngoài designated folder.

## Evidence và lỗi phát hiện

- `lan-interaction-smoke.trx`: anonymous/business auth sweep **1/1 PASS** với `POS_RUN_WEBVIEW_E2E=1` và TEMP/TMP trong workspace.
- `lan-interaction-billops-1.trx`: **6/7 PASS**, receipt-quantity assertion sai vì receipt trả `Applied` thay vì yêu cầu `Replayed`. Assertion đã sửa thành có committed exact receipt; case quantity/note/options tiếp theo PASS trong `lan-interaction-rerun-2.trx`. Không coi hai lượt này là full-current 7/7.
- `lan-interaction-multi-session-1.trx`: **15/23 PASS, 8 failed**. Có sai giả định permission/shift/receipt/navigation, sai encoding test, lỗi startup Local và lỗi router thật; không gọi là accepted.
- `lan-interaction-rerun-2.trx`: **4/10 PASS, 6 failed**. Client admission log chứng minh renderer tạo local `OrderScreen` rồi thiếu `IOrderStore`; đây là lỗi admission/render, không phải lý do đăng ký SQLite trên Client. Shift case có Blazor error nhưng thiếu attachment, không suy đoán exception. Test harness được sửa để lưu final log/screenshot của mọi fixture synthetic, kể cả NUnit chưa công bố failed outcome trong `await using`.
- `lan-interaction-multiclient-utf8.trx`: **6/7 PASS, 1 failed** sau khôi phục UTF-8. Case Server-local sale đã commit paid order nhưng test đòi auto-return sau in; chưa có máy in vật lý nên paid receipt có thể ở lại checkout. Test sửa để xác minh paid order/receipt rồi dùng “Quay lại bán hàng”, không repost payment. Cần rerun.

- `lan-interaction-current2.trx`: **29/30 PASS, 1 failed** trên binary publish mới (router fix + shared UI trong cây làm việc). Case fail là `Windows_client_login_is_refused_without_a_session_for_invalid_accounts("unknown-user")`, dừng ở bước chờ **Server WebView render** trong `PairFixture.CreateAsync` (readiness 30 s), không phải một assertion nghiệp vụ; 29 test khác start cùng Server build bình thường. Chưa kết luận flake hay lỗi sản phẩm — cần lượt rerun riêng để phân biệt, và không tính case này là PASS.
- `lan-interaction-current.trx` (lượt hỏng môi trường, giữ lại làm lịch sử): 2/30 vì EXE publish mới thừa hưởng Low integrity, xem pitfall ở mục chạy bên dưới.
- `lan-login-refusal-rerun.trx`: 4/4 PASS cho riêng nhóm login bị từ chối, chạy 1 m 43 s. Timeout `unknown-user` không tái hiện trong lượt này; chưa chứng minh nguyên nhân là tải máy và không dùng rerun để xóa failure lịch sử. Budget chờ render trong `WebViewApp` nâng 30 s → 60 s, bằng các bước CDP/page. Unhandled renderer exception vẫn có thể biểu hiện dưới dạng timeout; phải đọc browser log, không mặc định timeout là lỗi môi trường.
- `lan-interaction-final.trx`: **25/30 PASS, 5 failed**. Bốn case (revocation ×3, table reservation) dừng ở `PairFixture.StartClientAsync`. Browser log đã đọc cho một startup (`20261003-141750-0-1256-c685dd30`) ghi **Access denied** với `securestorage.dat` tại `ConfiguredLanClient..ctor` và `NotifyUnhandledException`. Client EXE kiểm tra sau lượt chạy mang Low integrity, hash apphost mới và mtime **21:11:41**; Server EXE vẫn Medium. Có evidence binary thay đổi, nhưng chưa xác định tiến trình nào ghi đè và chưa đọc đủ log để quy cùng nguyên nhân cho cả bốn failure. Case còn lại timeout pointer click “Quay lại bán hàng”; chưa chứng minh title bar là nguyên nhân. Test coexistence nay dispatch handler trực tiếp: không được coi đây là evidence pointer control hoạt động.

- User cho phép chạy lại script integrity có allowlist; snapshot mới `artifacts/qr_runtime_diagnostic/exe-integrity-backup-a6177d22200a4d68b42850ac0d170991.json`. Hai role EXE được xác minh Medium, DACL/owner/group giữ nguyên; testhost đã Medium nên không đổi. `lan-env-gate.trx`: 4/4 PASS.
- `lan-interaction-clean.trx`: **29/30 PASS**, failure chờ `h1` ở Server role route sweep. `lan-role-isolation-server.trx`: 1/1 PASS sau đổi assertion sang URL. URL-only không chứng minh render: assertion hiện tại đã tăng cường yêu cầu heading riêng của từng route và Blazor error UI ẩn, cần evidence mới riêng.
- `lan-interaction-clean2.trx`: **29/30 PASS**, Server-local sale timeout tìm seeded product. `lan-local-sale-verify.trx`: 1/1 PASS sau bổ sung bounded re-entry catalogue (fixture seed trực tiếp SQLite sau startup). Đây không phải evidence live catalogue refresh của Server; case Client propagation không dùng workaround này.
- `lan-interaction-final2.trx`: **29/30 PASS, 1 failed, 0 skipped**, 37 m 20 s. Hai role EXE vẫn Medium và mtime không đổi ở cuối lượt. Failure: `Windows_client_logout_requires_a_fresh_login_and_allows_a_different_staff_member`, chờ sales sau login thứ hai. Attachment `TestResults/nguye_DESKTOP-TIJS8A2_2026-10-03_22_39_40/In/e10ac963-1e3b-4515-9a4a-ddc9fad975e2/DESKTOP-TIJS8A2/lan-pair-final-client1-browser.log:80-84` chứng minh **NotifyUnhandledException / There is no browser renderer with ID 3** sau document navigation. Đây là defect lifecycle cần điều tra, không kết luận lỗi môi trường hay bỏ qua bằng retry; triệu chứng tương tự defect force-load đã ghi ở Android nhưng chưa chứng minh cùng root cause.

- `lan-final-assertion-verification.trx`: **2/2 PASS**, 0 skipped, 2 m 41 s; build 0 warning/error. Xác minh Server route sweep với URL + heading riêng + error UI ẩn và rerun riêng logout/login. Logout không tái hiện ở lượt riêng này; exception renderer trong lượt full vẫn là defect intermittent chưa sửa, không bị xóa bởi rerun xanh.

- `lan-session-generation2.trx`: **139/139 PASS** (bUnit/unit, không phải native): gồm 12 case mới `LanSessionGenerationTests`. Kiểm tra đột biến: trên `LanClientPosSession` bản HEAD cũ, đúng 12/12 case này **FAIL**; trên bản sửa PASS. Phủ: refresh/login-read hoàn tất sau logout hoặc sau khi actor khác đăng nhập (typed và legacy client), 401 cũ không xóa actor mới, refresh khi đã anonymous không gọi transport, login mới chờ logout cũ (kể cả revocation lỗi), login trả lời sau logout bị loại và được thu hồi trước login kế tiếp. Chỉ giải quyết race **shell session phía Client**; chưa phải bằng chứng bỏ `forceLoad`, và `Login.razor`/`Logout.razor` vẫn force-load.
- Khoảng trống đã xác định, chưa sửa: `CartRecoveryCoordinator.RecoverAsync` và `AuthSession.RefreshAsync` (Local) hoàn tất sau logout vẫn có thể phục hồi/ghi danh tính cũ; `LanPinnedClient.LoginAsync` đứng riêng không an toàn khi hai login chồng nhau (chỉ an toàn qua cổng tuần tự của `ConfiguredLanClient`). Cần test có cổng điều khiển trước khi đổi navigation.

**Chưa có một lượt 30/30 sạch và chưa đạt acceptance multi-device.** Bộ coverage giữ nguyên guard logout đang đỏ; shared Client parity vẫn Explicit, không tính là PASS. Pointer actionability, shared UI, durable recovery và downstream flows dưới đây vẫn cần hoàn thiện. Không chạy lại nguyên bộ chỉ để săn một lượt xanh.

## Chạy có kiểm soát

1. Update thư viện theo AGENTS, kiểm tra local edits/unpushed commits trước `pull --ff-only`. Pointer đang đối chiếu `7e1d06c91160cf8a24c68f12481f018c7753f1c9`; không tự commit submodule pointer.
2. Publish matching Debug `LanServer`, `LanClient`, `Local` từ cùng source/library/assets, không dùng output bị lần build role khác ghi đè. Ghi hash của binary + DLL/JS/CSS và version. Không sửa quyền/label để làm test xanh; chỉ dùng phạm vi môi trường đã được người dùng cho phép trong `LAN-QR-CERTIFICATE-ENVIRONMENT.md`.
   **Pitfall đã chứng minh (2026-10-03):** `dotnet publish` vào một thư mục mới làm `Pos.App.exe` thừa hưởng Low integrity; process Low không ghi được user crypto key store nên `LanServerHost.LoadOrCreateCertificateAsync` ném `CryptographicException HResult=0x80090010` và app thoát `0xC000027B` (stowed exception) trước khi WebView mở. Triệu chứng: mọi test dùng Server build fail ngay lúc start trong khi Local/Client vẫn pass. Đây là lỗi môi trường, không phải lỗi sản phẩm; không được "sửa" bằng `Assert.Ignore`, bằng bỏ test, hay bằng đăng ký local store. Cách xử lý không đổi security metadata: publish ra thư mục tạm rồi copy **mọi file trừ `Pos.App.exe`** vào thư mục role đã có EXE Medium label:

   ```powershell
   Copy-Item -Path "<new-publish>\*" -Destination "artifacts/qr_settlement_e2e/LanServer" -Recurse -Force -Exclude 'Pos.App.exe'
   ```

   Apphost hash của EXE giữ nguyên (đối chiếu snapshot `exe-integrity-backup-b8720e8002e546f7acc182dc5ad9fca4.json`) nên đường restore vẫn hợp lệ, và apphost chỉ là launcher generic nên DLL managed mới tương thích. Không tự chạy lại script đổi label cho binary mới và không copy EXE mới đè lên EXE đã label.

3. Đặt process-local `TEMP`/`TMP` vào thư mục disposable trong workspace: Playwright node Low-label không tạo được thư mục artifact dưới TEMP Medium. Đây là đổi đường dẫn runner, không là đổi Windows security/TLS/pin.
4. Đặt `POS_RUN_WEBVIEW_E2E=1`, `POS_E2E_LAN_SERVER_APP_PATH`, `POS_E2E_LAN_CLIENT_APP_PATH` và `POS_E2E_APP_PATH=<fresh Local artifact>`. Không trỏ vào app/profile production.
5. Chạy fast App router/session/role/component tests trước; sau đó:

```powershell
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'TestCategory=LanMultiClient|TestCategory=LanSession|TestCategory=LanBillOps|TestCategory=LanRoleIsolation' --logger 'trx;LogFileName=lan-interaction-current.trx'
```

Nếu runner NUnit đang dùng property `Category`, dùng cùng expression với `Category=`. Kiểm tra số discovered/executed; 0 case hoặc skipped không phải PASS.

6. Chạy existing single-device affected suites trên **Server role**, vì Server phải giữ nguyên tính năng local:

```powershell
$env:POS_E2E_APP_PATH = $env:POS_E2E_LAN_SERVER_APP_PATH
$env:POS_E2E_LAN_SERVER_COMPAT = '1'
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'FullyQualifiedName~WebViewSalesTests|FullyQualifiedName~WebViewCartTests|FullyQualifiedName~WebViewPaymentTests|FullyQualifiedName~WebViewHistoryTests|FullyQualifiedName~WebViewReportTests|FullyQualifiedName~WebViewNavigationTests' --logger 'trx;LogFileName=lan-server-local-regression.trx'
```

`POS_E2E_LAN_SERVER_COMPAT` chỉ cho runner tự thêm listener loopback trên free port nếu test chưa truyền `--lan-listen`; mặc định unset, không là config app/customer. Không dùng cho Client hoặc gọi output Local là Server. Unset sau lượt chạy. Full WebView suite không chạy mặc định; đây vẫn là selection rộng do router/session/checkout downstream.

## Cổng còn thiếu trước “đầy đủ / Done”

- Shared-page parity **mọi route operational**: cùng control/action/state/validation/quyền/feature toggle/licence giữa Server và Client; không local business SQLite, không Client-only workflow. Mỗi feature có happy, invalid/boundary, disabled/unavailable, permission/shift, persistence/restart, failure/retry/recovery, concurrency/idempotency và audit/report/state effects.
- Actual Client UI editor/recovery cho quantity/note/options/add/remove/void/transfer/merge/split/release/clean với mất response thật trước/sau commit, durable intent sau kill/restart, exact receipt trước retry. Discard result body không được gọi là network-drop.
- Customer/loyalty/promotion/coupon/discount/price override/deposit/combo/VAT/pricing/inventory/kitchen/print workflow từ Client qua Server; data/config changes và remote admin/import/report/support/hardware commands. Unsupported contracts là unfinished, không acceptance bằng hidden controls.
- Cash/EDC/QR creation/provider binding/operator recovery và downstream orders/history/daily reports/cash audit; invalid tenders, provider unavailable, retry, simultaneous checkout, denied permissions và pending intents qua restart. QR settlement synthetic không chứng minh merchant QR production.
- Server legacy flows trên fresh immutable Server role; Local baseline trên fresh Local; auth/routes downstream sau router fix. Native Android, signed installer/update/backup/rollback và physical two-device LAN chưa chạy.

### Manual UAT và cleanup

US00/01/02/25/33/34 **RETEST REQUIRED** sau runtime router change. Dùng hai profile/device disposable + Server: làm happy path, invalid/negative/oversized/duplicate input, route/permission/shift/licence denial, feature unavailable, Server outage/reconnect, kill/restart trong Unknown, simultaneous edits/payments, xem audit/order/report/table/ledger, sau đó reconcile mọi pending intent rồi mới cleanup. Không xóa Client SecureStorage/profile hoặc sửa DB để vượt Unknown. Trên cùng Windows user, MAUI SecureStorage slots được chia sẻ giữa các Client process: các concurrent payment/edit commands dùng independent API sessions; durable storage isolation cần hai OS user/device thật. Independent QA/operator dry-run và hardware verification không được thay bằng automation.

## Documentation/deployment impact

Test additions: No impact tới business schema, backup format, customer port/pin/secret/provider setting, installer defaults hoặc permissions. `POS_E2E_LAN_SERVER_COMPAT` là runner-only opt-in, ghi trong CONFIGURATION. Router fix thay hành vi admission/render; cần rebuild matching roles/restart và manual navigation/auth retest. Không train prototype route denial/Gửi đơn thành hành vi sản phẩm cuối cùng. Không nâng feature status thành Done trong matrix.
