# Manual feature test — License & Purchase Portal website (local-first)

> **RETEST REQUIRED — 2026-09-25 small-F&B copy (LICWEB-01/02/26):** Trang chủ nay nói rõ đối tượng quán ăn nhỏ, cà phê/trà sữa, người bán ngoài trời; nhóm ngoài trời phone-only **chưa** được hỗ trợ thu ngân mobile offline. Trang giá ghi chỉ hỗ trợ Windows, thiết bị kiểm tra tương thích, PayOS cần mạng; loa VietQR không tự đối soát bill. Kiểm desktop/mobile 320/390/1440, heading, cuộn không tràn, bàn phím, CTA, pilot-off, nội dung giữa `/` và `/pricing`; đối chiếu với app Windows thực tế, hỏi khách về quy trình nhận tiền trước khi hứa. Focused Edge loopback 1/1 trên bản phát triển (không phải UAT thực địa); manual chưa chạy. Owner Product QA, schema 1.

> **RETEST REQUIRED — 2026-09-25 pricing candidate (LICWEB-01/02/26):** `/` có link gói triển khai, `/pricing` có 4 báo giá dịch vụ năm đầu (990k/1490k/1990k/2990k) bên cạnh 4 gói thuê bao giữ nguyên; không có nút thanh toán dịch vụ. Kiểm 320/390/1440, bàn phím/cuộn, giá config thay đổi sau restart, thiếu một gói hoặc giá âm phải từ chối khởi động, CTA liên hệ, pilot-off không nhận tiền; năm hai là gia hạn thuê bao, không phải licence vĩnh viễn. Đối chiếu thiết bị riêng, phạm vi hỗ trợ, VAT và hợp đồng với người phụ trách; không dùng test giá thuê bao để coi dịch vụ đã mở bán. Manual chưa chạy; owner Product QA, schema development/1, evidence focused Portal 3/3 (không thay UAT).

> **2026-09-24 candidate update (ZANA/passwordless):** Website dùng nhãn ZANA và font Be Vietnam Pro/Manrope tự host; phần hero/pricing rút gọn. `/guides/backup` chuyển vĩnh viễn sang `/guides/install`, không còn trang hoặc link backup trên website; hướng dẫn backup trong POS/tài liệu vận hành giữ nguyên. Chọn Lite → nhập email → mở link dùng một lần → bấm xác nhận → vào tài khoản giữ `plan=lite`; link cũ không dùng lại được. Lỗi route POST `/account/verify` trùng Razor đã sửa bằng endpoint `/account/confirm-link`. Edge loopback synthetic 320/390/1440, cookie/logout/one-use/anonymous download, trang legacy và tài liệu route: Portal Release 55/55 (`POS_RUN_PORTAL_E2E=1`, 2026-09-24). Email thực qua Brevo, PayOS thực, phân quyền POS, screen reader/zoom và clean host vẫn NOT RUN. LICWEB-01/02/21/25/26 và US20-01/04/05 (nếu từng PASS) là **RETEST REQUIRED** sau đổi thương hiệu, nội dung và đăng nhập; không coi 55/55 là manual PASS.

**Capability:** US-L6/US-L7/US-L8/US-L9 — public pricing/download/guide pages, licence purchase, payment, issuance and download · **Applies to:** current development build · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> **2026-09-24 current candidate:** header/hero màu trắng–xanh dương theo ảnh tham chiếu; `/` và `/pricing` dùng cùng pricing card: mỗi module một hàng **✓ Có / — Không**, giá tháng/năm từ `Portal.SubscriptionPrices` trong `appsettings.json` qua lịch giá server-owned. Theme WebView từng khóa overflow html/body; Portal đã sửa để cuộn web. `/portal` nay chỉ thông báo chuyển thuê bao, không có form mua vĩnh viễn; backend đã bỏ `PurchaseAsync` và form input. Route `/don-hang`, `/license/{reference}`, ký/cấp lại cho **đơn cũ** vẫn giữ để không vô hiệu hóa licence đã cấp hoặc làm mất đơn chờ đối soát. Pilot thuê bao mặc định tắt: CTA liên hệ hỗ trợ; KHÔNG tuyên bố đã mở bán. Browser Edge loopback 320/390/1440 kiểm scroll thật, không tràn ngang, card 4×17 hàng chức năng (3 hàng bán hàng chung module), tài khoản pilot và tải lại licence cũ; Portal Release 53/53 với `POS_RUN_PORTAL_E2E=1` (synthetic, không phải PayOS thật). LICWEB-03/05/07/10/11/13 dưới đây có bước *mua mới vĩnh viễn* đã **superseded** và không được tiếp tục chạy như hành vi hiện tại; thay bằng ca thuê bao LICWEB-21…24 và ca từ chối checkout guest bên dưới. Manual bàn phím/screen reader, zoom 200%, staging config/PayOS và clean host độc lập vẫn NOT RUN. Không đổi schema hoặc POS desktop; redeploy CSS, appsettings và build cùng nhau.
>
> Trạng thái chứng cứ: guide này chưa có kết quả chạy thật của người độc lập. Các nhận định dưới đây chỉ từ automated test và một lượt chạy smoke trên máy phát triển; **không** thay thế UAT, thanh toán thật trên cổng production hay rehearsal trên máy sạch.
>
> **2026-09-24 prototype chưa mở bán:** thêm cột đơn account/subscription/period rỗng mặc định, bảng account/period ledger và signer để ký kỳ hạn tháng/năm (grace 7 ngày). Tài khoản có SMTP STARTTLS, cookie session 8 giờ, CSRF và trang /account thử nghiệm (chỉ đăng ký khi SMTP/TLS được cấu hình); PayOS webhook gắn account đã xác minh ghi paid+licence trong một transaction, duplicate không gia hạn. Checkout ghi riêng URL khi link PayOS trả về để webhook về nhanh không bị ghi đè trạng thái paid/licence; test callback ngay trong lúc tạo link xác minh ca này. Chặn đơn thứ hai cùng subscription còn pending và chặn đường legacy mark-paid ở SQL. Backend tải licence kỳ chỉ nhận account đã xác minh và bản ghi kỳ đã commit; test từ chối đơn unpaid/account khác và đọc lại sau restart. Không có route tải công khai vì chưa có session. Checkout công khai cũ vẫn chỉ mua vĩnh viễn; manual confirmation phải từ chối tag thuê bao. `subscription-payment-owned-final.trx` 53/53 (luồng browser **mua vĩnh viễn** + Core-compatible signed-period unit test); chưa có account công khai, session, checkout kỳ công khai hay kiểm quyền module tại POS. LICWEB-21…24 bên dưới đều **NOT RUN**. Đánh lại mọi chứng cứ manual cũ liên quan đăng ký, cấp licence, cấu trúc DB và import là RETEST REQUIRED nếu từng ghi PASS; guide hiện không có PASS xác nhận.
>
> **Đổi mới 2026-09-11:** website trở thành một project độc lập `src/Pos.Portal.Web`, không còn đăng nhập/OIDC và không phụ thuộc `Pos.Core`/`Pos.Data`; website có database đơn hàng của chính nó và **phát hành license tự động**. Vì vậy các case đăng nhập/xác minh email cũ đã bị xoá và được thay bằng các case LICWEB-11…LICWEB-20 bên dưới.

## Cách dùng checklist

1. Ghi build/commit, môi trường và ngày giờ vào bảng bên dưới.
2. Chạy từng case theo thứ tự; ghi `PASS`, `FAIL`, `BLOCKED` hoặc `NOT RUN`.
3. Khi `FAIL/BLOCKED`, ghi issue và evidence đã che dữ liệu ngay trên dòng đó.
4. Ghi lại **mã đơn test** đã dùng cho từng case để đối soát với cổng thanh toán/ngân hàng.

| Build/commit | Môi trường | Host | Tester | Ngày giờ |
|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ |

## Phạm vi

Các route `/`, `/pricing`, `/download`, `/guides/install`, `/guides/backup`, `/contact`, `/portal`, `/don-hang`, `/admin`, `/health/live` và hai endpoint máy (`POST /api/payments/payos/webhook`, `GET /license/{reference}`) của `src/Pos.Portal.Web`. Ngoài phạm vi: nền tảng Commercial cũ (đã xoá — xem `COMMERCIAL-ACCOUNT-REGISTRATION.md`) và dữ liệu bán hàng của quán (không bao giờ đi qua website này).

## Điều kiện tiên quyết

- Host chạy `src/Pos.Portal.Web` với: `POS_LICENSE_PRIVATE_KEY_PEM`, `POS_PORTAL_ADMIN_TOKEN`, `POS_PORTAL_DATA_DIR` và cấu hình thanh toán (`POS_PAYMENT_PROVIDER=payos` + 3 khóa PayOS, hoặc `manual` + `POS_PORTAL_BANK_TRANSFER_INFO`).
- Một bộ khóa P-256 test (không dùng khóa production) và một app Pos cài trên máy test trỏ `POS_LICENSE_PUBLIC_KEY_PEM` vào đúng khóa công khai của host test.
- Nếu dùng PayOS: tài khoản sandbox và khả năng bắn lại webhook từ dashboard. Nếu dùng `manual`: quyền sửa `POS_PORTAL_ADMIN_TOKEN`.
- Trình duyệt hỗ trợ 320px/390px/1024px/1440px; có axe hoặc tương đương; có `curl` cho các case webhook.
- Thư mục dữ liệu test có thể backup/khôi phục mà không ảnh hưởng khách hàng thật.

## Kịch bản kiểm thử

> Các ca lịch sử yêu cầu **tạo đơn vĩnh viễn mới** (LICWEB-03/05/07/10/11/13 và các bước mua mới của LICWEB-04/12/17/19) không còn áp dụng cho build này; không đánh PASS dựa vào đường cũ. Dùng đơn test đã phát hành từ môi trường cô lập để kiểm `/don-hang`/`/license` hậu mãi. Không xóa case lịch sử vì cần tra soát kết quả cũ.
>
> **Ca mới LICWEB-25 — đóng bán vĩnh viễn / hậu mãi:** Ở 320/390/1440 mở `/portal` và cuộn `/`; xác nhận không có form mua vĩnh viễn, link gói thuê bao/tra cứu đơn cũ bấm được. Gọi service trong unit contract: không có `PurchaseAsync`; thử `/don-hang` sai điện thoại, token download sai/unpaid/cross-account, đúng mã+điện thoại/token với đơn đã cấp thì trả đúng licence ký; đơn cũ pending đối soát bởi operator không bị cấp trùng. Sau restart còn nguyên file. Dọn DB test. Automated Portal synthetic (cần chạy lại sau thay đổi catalogue/CTA); independent manual/hardware **NOT RUN**.
>
> **Ca mới LICWEB-26 — cấu hình giá + feature card:** Cho `Portal.SubscriptionPrices` đủ 4 gói, kiểm `/` + `/pricing` cùng giá tháng/năm và từng dòng tính năng Có/Không (Mini không có bàn, Lite có bàn/hồ sơ khách/khuyến mãi, Pro có kho/loyalty; bar/bếp không còn trong gói thuê bao), 320/390/1440 không tràn ngang, cuộn đến footer bằng chuột/phím. Thử bỏ một gói, giá âm/chuỗi và giá năm sai: host phải từ chối khởi động; khôi phục config. Tạo đơn kỳ test với giá A trên isolated pilot PayOS, đổi sang B rồi restart, webhook ký đúng A cấp một lần, webhook sai giá không cấp. Không dùng production, không đưa secret vào chứng cứ. Automated Core/Portal synthetic; independent manual **NOT RUN**.
>
| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| LICWEB-01 | Happy path | Mở lần lượt `/`, `/pricing`, `/download`, `/guides/install`, `/guides/backup`, `/contact`, `/portal` ở 1440px. | Mỗi trang có `h1` duy nhất, nội dung local-first rõ, điều hướng tới các trang còn lại; không trang nào yêu cầu đăng nhập; `/pricing` hiển thị đúng 4 gói Mini/Lite/Standard/Pro F&B kèm giá thuê bao tháng/năm theo cấu hình; chọn gói dẫn đến `/account?plan=...` và khi pilot tắt không có yêu cầu chuyển khoản hay đơn mới. | NOT RUN | ____ |
| LICWEB-02 | Happy path / RETEST REQUIRED (2026-09-24) | Mở `/` và `/pricing`; bấm chọn Lite, kiểm `?plan=lite` giữ qua login và chọn đúng gói trong form; đối chiếu 16 hàng trên 4 card với ma trận thuê bao (3 tác vụ menu/bán hàng/bill cùng module sales), thử giá tháng/năm thay đổi bằng config, cả màn 320/390/1440. | Cùng giá và nhãn Có/Không trên hai trang; không dùng giá/giới hạn chi nhánh thiết bị của licence mua vĩnh viễn để quảng cáo thuê bao; các giới hạn thuê bao còn TBD, không hiển thị con số cũ. | NOT RUN | ____ |
| LICWEB-03 | Happy path | Mua một gói bằng thanh toán thật (sandbox): điền tên, số điện thoại, email, tên quán ở `/portal` rồi hoàn tất thanh toán. | Đơn được tạo với mã `POS-XXXXXX`; sau khi cổng thanh toán xác nhận, log ghi `Payment confirmed and licence issued for order …`; `/don-hang` hiển thị **Đã thanh toán**; không cần người bán thao tác. | NOT RUN | ____ |
| LICWEB-04 | Happy path | Nhập mã đơn + số điện thoại ở `/don-hang`, tải `lic-POS-XXXXXX.bblicense`, rồi import trong app Pos tại **Hỗ trợ**. | File tải đúng tên đơn; app báo **Hoạt động**; gói, hạn hỗ trợ/cập nhật và giới hạn chi nhánh/thiết bị khớp gói đã mua; license là mua một lần và vẫn dùng được sau hạn hỗ trợ. | NOT RUN | ____ |
| LICWEB-05 | Invalid/boundary | Gửi form mua với: tên trống, tên 1 ký tự, số điện thoại 5 số, số điện thoại 12 số, email sai định dạng, tên quán trống; sau đó thử gói không tồn tại và kỳ vọng giá không lấy từ trình duyệt. | Mỗi lỗi hiển thị bằng `FieldError` **ngay dưới đúng ô nhập**, ô đó có `aria-invalid="true"`, form không tạo đơn; lỗi gói hiện dưới ô chọn gói; sửa lại thì tạo được đơn; số tiền của đơn luôn bằng giá niêm yết. | NOT RUN | ____ |
| LICWEB-06 | Invalid/boundary | Thu nhỏ 320px/390px và phóng 200% ở 1024px trên các trang chính, gồm `/portal`, `/don-hang`, `/admin`. | Không cuộn ngang; bảng đơn hàng ở `/admin` cuộn trong khung của nó; nút và liên kết vẫn bấm được. | NOT RUN | ____ |
| LICWEB-07 | Disabled/unavailable | Khởi động host **thiếu** `POS_LICENSE_PRIVATE_KEY_PEM` (và ở lần hai thiếu một khóa PayOS), rồi mở `/pricing` và `/portal`. | Trang thông tin vẫn xem bình thường; `/portal` hiển thị cảnh báo "Chưa bật được bước thanh toán" kèm đúng lý do, nút thanh toán bị vô hiệu; log ghi `Licence purchase is not fully configured`; không tạo đơn nào. | NOT RUN | ____ |
| LICWEB-08 | Permission denial | Gọi `/don-hang` với số điện thoại sai; gọi `/license/<mã đơn>?token=sai`; gọi `/admin` với mã quản trị sai; thử `/account/register`, `/fit`, `/offers`. | `/don-hang` không trả thông tin đơn (báo không khớp), `/license` trả 404 kèm thông báo token không hợp lệ, `/admin` báo "Mã quản trị không đúng." và không hiện đơn hay khóa ký, các route tài khoản trả 404; không tạo cookie phiên nào. | NOT RUN | ____ |
| LICWEB-09 | Failure/retry/recovery | Bắn webhook 2 lần cho cùng một đơn đã thanh toán; sau đó bắn một webhook có nội dung bị sửa (sai chữ ký) và một webhook sai số tiền. | Webhook trùng trả `200 {"success":true}` và **không** tạo license thứ hai (giữ nguyên thời điểm thanh toán và nội dung file); webhook sai chữ ký trả **401** và log `Rejected payment notification`; webhook sai số tiền **không** đánh dấu đã thanh toán, đơn chuyển **Sai số tiền** và hiện ghi chú ở `/admin`. | NOT RUN | ____ |
| LICWEB-10 | Failure/retry/recovery | Dừng host giữa lúc khách đang mua (sau khi tạo đơn nhưng trước khi thanh toán), khởi động lại, rồi tra cứu đơn. | Đơn vẫn còn trong `/don-hang` và `/admin` sau khi host chạy lại; khách thanh toán lại/lần đầu thành công và vẫn nhận được license; không có đơn trùng. | NOT RUN | ____ |
| LICWEB-11 | Failure/retry/recovery | Vô hiệu hóa cổng thanh toán (khóa sai) rồi thử mua; sau đó khôi phục khóa và mua lại. | Lần lỗi: đơn vẫn được ghi (mã đơn hiển thị kèm cảnh báo chưa tạo được link thanh toán), khách được hướng dẫn liên hệ hỗ trợ; sau khi khôi phục, mua mới thành công; người bán vẫn xác nhận được đơn cũ ở `/admin`. | NOT RUN | ____ |
| LICWEB-12 | Persistence/restart | Khởi động lại host (không đổi cấu hình, không đổi `POS_PORTAL_DATA_DIR`); sau đó tra cứu và tải lại license của một đơn đã trả tiền. | Đơn, trạng thái thanh toán và **nội dung file license** không đổi; tải lại cho ra file giống bản đã phát hành trước đó. | NOT RUN | ____ |
| LICWEB-13 | Operator reconciliation | Chạy chế độ `manual`: tạo đơn, chuyển khoản, rồi vào `/admin` và bấm **Xác nhận đã nhận tiền** hai lần. | License được phát hành ngay sau lần đầu; lần thứ hai không tạo thêm license và không đổi thời điểm thanh toán; nút **Tải license** trên dòng đơn trả đúng file của đơn đó. | NOT RUN | ____ |
| LICWEB-14 | Boundary dữ liệu | Bắn webhook cho order code không tồn tại; bắn webhook thiếu trường `data`. | Webhook cho order code lạ trả 404 và log `Payment notification for unknown order code`; webhook thiếu `data` trả 401 kèm thông báo không có dữ liệu; cả hai không tạo đơn hay license nào. | NOT RUN | ____ |
| LICWEB-15 | Nội dung an toàn | Tìm trong HTML/asset/log các chuỗi secret, khóa riêng, endpoint nội bộ, localhost, số điện thoại/email thật; kiểm tra `/admin` không hiển thị khóa riêng. | Không có khóa riêng, token PayOS, mã quản trị hay PII thật trong HTML/log; `/admin` chỉ hiển thị **khóa công khai** và địa chỉ webhook; log chỉ có mã đơn, không có token hay số tài khoản đầy đủ. | NOT RUN | ____ |
| LICWEB-16 | Accessibility | Điều hướng bằng bàn phím toàn bộ header/nav, form mua, form tra cứu và trang `/admin`; chạy axe. | Thứ tự tab hợp lý, mọi điều khiển có nhãn, lỗi form được đọc lên (aria-invalid + FieldError), không có vi phạm serious/critical; bảng đơn hàng có `aria-label` và header `th`. | NOT RUN | ____ |
| LICWEB-17 | Downstream | Sau khi import license ở LICWEB-04, mở POS desktop: đăng nhập, mở ca, bán một đơn, in hóa đơn, xem báo cáo ngày. | Không có gói/module nào bị chặn ngoài dự kiến; báo cáo và backup desktop vẫn hoạt động; website không ghi gì vào database POS. | NOT RUN | ____ |
| LICWEB-18 | Backup/khôi phục phía người bán | Backup `POS_PORTAL_DATA_DIR`, xóa/đổi tên database, khôi phục lại rồi tra cứu đơn cũ. | Sau khôi phục, `/don-hang` và `/admin` trả lại đúng đơn và license đã phát hành; ghi lại thời điểm backup phục vụ đối soát. | NOT RUN | ____ |
| LICWEB-19 | Clean profile rehearsal | Trên máy/profile sạch (không có build trước): publish, cấu hình env, mua một gói, tải và import license vào app mới cài. | Toàn bộ luồng chạy được từ đầu chỉ với tài liệu [LICENSE-PORTAL-HOSTING.md](../../deployment/LICENSE-PORTAL-HOSTING.md); không cần sửa file tay hay thao tác ngoài tài liệu. Người thực hiện phải **khác** tác giả. | NOT RUN | ____ |
| LICWEB-20 | Cleanup | Xóa các file `.bblicense` test, ảnh chụp, đơn test và (nếu dùng) khóa test khỏi host; xác nhận không còn cấu hình test. | Không còn dữ liệu khách hàng test, không còn khóa test, không còn đơn test trong database production; ghi lại các mã đơn đã tạo và đã xóa. | NOT RUN | ____ |

### Thuê bao mới — giao diện/backend thử nghiệm, CHƯA mở bán; KHÔNG chạy trên production

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| LICWEB-21 | Đăng ký/tài khoản | Đăng ký + xác minh email, đăng nhập, hết hạn phiên/CSRF/bruteforce, thử đọc đơn người khác; chọn Lite từ card, email xác minh rồi đăng nhập và xem lựa chọn gói còn đúng. | Chủ tài khoản được xác minh mới xem/đặt kỳ; không lộ đơn/PII của người khác. | NOT RUN | Có SMTP STARTTLS + cookie session + CSRF + khóa 15 phút sau 5 lần sai; unit account/architecture 9/9 và Edge browser /account (SMTP-disabled, login sai, session cookie sau login đúng, logout, anonymous download 401, manual provider không tạo đơn thuê bao) 1/1, Release Portal 56/56 (2026-09-24), nhưng chưa test SMTP thật, session expiry, cross-account paid-period E2E ; rate limit 10 yêu cầu/phút theo IP chưa chạy browser/proxy E2E. |
| LICWEB-22 | Thanh toán kỳ | Trả PayOS tháng/năm giá chính xác; gửi webhook chữ ký hợp lệ/trùng/sai số tiền/thất bại. | Mỗi đơn chỉ gia hạn một kỳ, không được cấp licence trước xác nhận, không double extend. | NOT RUN | Backend đã test ledger/PayOS signed webhook và callback nhanh, nhưng có form checkout public sau đăng nhập nhưng chưa test browser thuê bao/PayOS thật; các kết quả Portal lịch sử (bao gồm browser gói vĩnh viễn, account unit) , không phải E2E thuê bao. |
| LICWEB-23 | POS quyền gói | Tải licence kỳ đã kí, import vào app mới, thử Mini/Lite/Standard/Pro ở route, store/action; chờ hết hạn/grace, nâng/hạ gói, offline/restart. | Chặn đúng module nhưng vẫn cho backup/export; không chặn gói vĩnh viễn cũ. | NOT RUN | Backend đọc bản ghi kỳ chỉ cho account chủ sở hữu đã xác minh; có download route theo session; chưa có action/store entitlement enforcement trong POS. |
| LICWEB-24 | Triển khai/migration | Sao lưu database cũ, mở bằng phiên bản mới, tra cứu/tải lại licence vĩnh viễn đã cấp, khôi phục/rollback trên profile sạch, kiểm số đơn. | Cột mới mặc định rỗng, không đổi licence cũ; không mất đơn thanh toán; người khác tác giả xác nhận. | NOT RUN | Chưa dry-run độc lập. |

## Ảnh hưởng liên quan

Website chỉ lưu dữ liệu **đơn mua license**: gói, tên/số điện thoại/email người mua, tên quán, trạng thái thanh toán và nội dung license đã phát hành. Nếu thấy dữ liệu POS (doanh thu, đơn bán, menu, kho, khách hàng của quán) hoặc khóa riêng trong database, log hay trang web, dừng test và escalation ngay.

## Dọn dẹp

Xóa file `.bblicense` và ảnh chụp test khỏi máy tester; xóa/đánh dấu các đơn test trong `/admin` theo quy trình của người bán (không xóa database production); đổi lại mọi khóa test về giá trị production sau khi kết thúc buổi test.

## Automated test mapping

- `tests/Pos.Portal.Web.Tests/PortalOrderTests.cs`: giá luôn lấy từ catalogue, chuẩn hóa/kiểm tra dữ liệu người mua (kể cả field bị thiếu → null), chặn khi thiếu hoặc lệch khóa ký, phát hành license một lần, webhook trùng/không hợp lệ/sai số tiền, quyền tải license, tra cứu theo mã đơn + số điện thoại, tồn tại qua restart.
- `tests/Pos.Portal.Web.Tests/PortalLicenseCompatibilityTests.cs`: license do website ký được `Pos.Core.SignedEnvelopeVerifier` và `LicensePolicy` của app chấp nhận (payload, module, giới hạn, perpetual), chữ ký/tên trường không lệch, chữ ký hỏng hoặc khóa khác bị từ chối.
- `tests/Pos.Portal.Web.Tests/PayOsSignatureTests.cs`: chữ ký HMAC-SHA256 của request/webhook (đối chiếu bằng HMAC tính độc lập), chống sửa nội dung, sai khóa, thiếu chữ ký.
- `tests/Pos.Portal.Web.Tests/PortalArchitectureTests.cs`: website độc lập (chỉ thư viện component + SQLite cục bộ), không `using Pos.Core/Pos.Data`, không chứa khóa riêng, host không có authentication/authorization/external database, không có route tài khoản, `/admin` không xuất hiện trong nav công khai.
- `tests/Pos.Portal.Web.Tests/LicensePortalContractTests.cs`: route coverage, chỉ dùng component thư viện (trừ hidden input), không hardcode giá, không lộ secret/endpoint nội bộ, nội dung an toàn.
- `tests/Pos.Core.Tests/PortalPricingTests.cs`: chặn lệch giá/module/giới hạn giữa `PortalPlanCatalog` và `Pos.Core.LicensePlans`.
- `tests/Pos.Core.Tests/DistributionTests.cs`: policy license (perpetual, subscription, grace) mà app dùng khi import `.bblicense`.

## Bằng chứng thủ công

| Test case fail/blocked | Screenshot/log đã redaction | Issue | Retest result |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Người phê duyệt: ____ · Chữ ký: ____

## Giới hạn đã biết

- Reset thiết bị và đổi gói vẫn xử lý thủ công; guide này không chứng nhận quy trình thương mại production.
- Chưa có thanh toán thật trên cổng production, chưa có rehearsal trên máy sạch do người khác thực hiện (LICWEB-19 = NOT RUN), và chưa kiểm thử TLS/host production thật.
- Automated test chạy gateway giả/PayOS sandbox contract; không chứng minh được tiền thật về tài khoản.
- Database đơn hàng là SQLite cục bộ trên host: một host = một database, chưa hỗ trợ nhiều host cùng lúc.
