---
id: SPEC-multi-method-payment
companions:
  - stories.md
sources:
  - src/Pos.Core/Payment.cs
  - src/Pos.Core/Order.cs
  - src/Pos.App/Components/Pages/Checkout.razor
  - src/Pos.Data/SqliteOrderStore.cs
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete contract for implementing, testing, and validating multi-method payment.

# Xử lý thanh toán đa phương thức

## Why

Thu ngân cần hoàn tất một đơn bằng tiền mặt, chuyển khoản QR, thẻ EDC, hoặc kết hợp tiền mặt với QR mà không ghi nhận đơn đã thanh toán trước khi tiền thực sự được xác nhận. Quy trình phải tính tiền thối chính xác, chống thu hai lần, lưu được bằng chứng giao dịch, hỗ trợ thiết bị tích hợp lẫn thao tác thủ công, và tiếp tục hoạt động an toàn khi mạng hoặc thiết bị gặp sự cố.

## Current-state gap

Ứng dụng hiện có một `PaymentMethod` duy nhất trên `Order`, cùng `Tendered` và `Change`. Mọi phương thức ngoài tiền mặt được xem là thành công ngay khi thu ngân nhấn xác nhận. Chưa có payment intent/attempt, trạng thái chờ xác nhận, mã giao dịch nhà cung cấp, chi tiết chia thanh toán, QR động, adapter EDC, adapter két tiền, cấu hình mở két, truy vấn lại giao dịch không rõ trạng thái, hoặc cơ chế idempotency. Mô hình hiện tại không đủ để triển khai yêu cầu này một cách an toàn.

## Capabilities

### CAP-1 — Bắt đầu thanh toán từ đơn đã xác nhận

- **intent:** Sau khi thu ngân xác nhận nội dung đơn, nút `Thanh toán` mở màn hình checkout với tổng tiền bất biến cho lần thanh toán đó.
- **success:** Checkout hiển thị mã đơn, các dòng hàng, tạm tính, VAT, tổng phải trả, số đã thanh toán và số còn lại. Đơn chưa mang trạng thái `Paid` cho đến khi tổng các khoản thanh toán thành công bằng đúng tổng đơn.

### CAP-2 — Thanh toán tiền mặt

- **intent:** Thu ngân nhập tiền khách đưa và nhận ngay số tiền phải thối.
- **success:** Với đơn 145.000đ và khách đưa 200.000đ, giao diện hiển thị rõ `Tiền thối: 55.000đ`; không cho xác nhận nếu tiền khách đưa thiếu; số tiền khách đưa, tiền thực thu và tiền thối được snapshot trên giao dịch và hóa đơn.

### CAP-3 — Chuyển khoản QR động

- **intent:** Thu ngân tạo QR chuyển khoản đúng số tiền cần thu và chỉ hoàn tất khi nhà cung cấp xác nhận.
- **success:** PayOS được biểu diễn bằng provider adapter cấu hình được. POS tạo payment attempt với mã tham chiếu duy nhất, hiển thị QR động chứa đúng số tiền và nội dung định danh trên màn hình POS hoặc màn hình khách hàng đã kết nối, sau đó chủ động truy vấn trạng thái. Chỉ trạng thái xác nhận thành công từ provider mới được tính vào số đã thanh toán.

### CAP-4 — Thanh toán thẻ qua EDC

- **intent:** Cửa hàng dùng được cả EDC tích hợp và EDC độc lập.
- **success:** Ở chế độ tích hợp, POS gửi đúng số tiền và tham chiếu sang EDC, hiển thị trạng thái xử lý và nhận kết quả thành công/thất bại/hủy/không rõ. Ở chế độ độc lập, POS hướng dẫn thu ngân nhập số tiền trên EDC và chỉ cho ghi nhận thủ công sau khi terminal báo thành công; phương thức ghi nhận thủ công được đánh dấu và lưu dấu vết kiểm toán.

### CAP-5 — Thanh toán kết hợp tiền mặt + QR

- **intent:** Một đơn có thể được trả một phần bằng tiền mặt và phần còn lại bằng QR/chuyển khoản.
- **success:** Thu ngân nhập khoản phân bổ tiền mặt; POS hiển thị phần còn lại và tạo QR đúng phần còn lại. Đơn chỉ hoàn tất khi khoản tiền mặt đã được xác nhận và giao dịch QR đã thành công. Tổng giá trị các payment line thành công phải bằng tổng đơn; không được âm hoặc vượt tổng.

### CAP-6 — Chống thanh toán trùng và xử lý trạng thái không chắc chắn

- **intent:** Mất mạng, timeout, nhấn lặp hoặc khởi động lại không được tạo khoản thu trùng.
- **success:** Mỗi lần thanh toán có idempotency key ổn định theo order/payment attempt. Nút xác nhận bị khóa khi đang xử lý. Attempt `Pending` hoặc `Unknown` không được tự động gửi lại; POS phải truy vấn lại bằng cùng tham chiếu. Giao diện cảnh báo thu ngân không thanh toán lại và yêu cầu kiểm tra trạng thái/số dư trước khi xử lý thủ công.

### CAP-7 — Két tiền

- **intent:** Két có thể tự mở sau thanh toán tiền mặt hoặc được mở thủ công có kiểm soát.
- **success:** Nếu `Tự mở két sau thanh toán` được bật và giao dịch hoàn tất có thành phần tiền mặt, POS gọi cash-drawer adapter sau khi dữ liệu thanh toán đã được lưu bền vững. Lỗi mở két không đảo ngược khoản thanh toán, nhưng phải hiển thị cảnh báo và ghi audit log. Menu cung cấp `Mở két thủ công` cho tài khoản có quyền, cũng được ghi audit log.

### CAP-8 — In hóa đơn và lịch sử

- **intent:** Hóa đơn và lịch sử phản ánh đúng cách khách đã trả tiền.
- **success:** Sau khi lưu giao dịch thành công, POS in hóa đơn chứa từng payment line, provider/mode, số tham chiếu phù hợp, tiền khách đưa và tiền thối. Lỗi in không tạo lại giao dịch; `In lại` dùng snapshot đã lưu. Lịch sử hiển thị `Tiền mặt`, `QR`, `Thẻ`, hoặc `Kết hợp` và mở được chi tiết từng khoản.

### CAP-9 — Cấu hình và chẩn đoán thiết bị

- **intent:** Quản trị viên cấu hình phương thức thanh toán và thiết bị mà không sửa mã nguồn.
- **success:** `Cài đặt > Thanh toán` quản lý phương thức được bật, QR provider/tài khoản nhận tiền, EDC tích hợp hoặc độc lập. `Cài đặt > Két tiền` quản lý adapter/cổng, tự mở sau thanh toán và lệnh thử mở két. Bí mật provider không lưu dưới dạng plaintext trong SQLite hoặc log.

## Payment lifecycle

### Checkout state

`Draft -> AwaitingPayment -> PartiallyPaid -> Paid`

- `Draft`: giỏ/đơn còn được chỉnh sửa.
- `AwaitingPayment`: tổng đơn đã được snapshot cho checkout.
- `PartiallyPaid`: ít nhất một payment line thành công nhưng tổng còn thiếu.
- `Paid`: tổng payment line thành công bằng tổng đơn.
- Không cho sửa mặt hàng, VAT hoặc tổng tiền sau khi đã có payment attempt `Pending`, `Unknown`, hoặc `Succeeded`; muốn sửa phải hủy attempt còn hủy được và bắt đầu checkout mới.

### Payment attempt state

`Created -> Pending -> Succeeded | Failed | Cancelled | Expired | Unknown`

- Chỉ `Succeeded` được cộng vào số đã thanh toán.
- `Failed`, `Cancelled`, `Expired` có thể tạo attempt mới với idempotency key mới sau khi trạng thái cuối đã được lưu.
- `Unknown` yêu cầu truy vấn/đối soát; không cho gửi lại tự động.
- Provider transaction ID phải là duy nhất khi có giá trị.
- Callback/poll response lặp lại phải idempotent.

## Payment allocation rules

- Mọi số tiền là số nguyên VND không âm; không dùng binary floating point.
- `remaining = order total - sum(succeeded payment line amounts)`.
- Thanh toán đơn phương thức phân bổ toàn bộ `remaining` cho phương thức đã chọn.
- Với tiền mặt toàn phần: `cash amount = order total`, `change = max(tendered - cash amount, 0)` và `tendered >= cash amount`.
- Với chia thanh toán: thu ngân nhập `cash amount` trong khoảng `1..remaining-1`; nếu theo dõi tiền khách đưa cho phần tiền mặt thì `cash tendered >= cash amount` và `cash change = tendered - cash amount`. QR được tạo cho đúng `remaining` sau phần tiền mặt.
- Tổng allocation thành công không được vượt tổng đơn. Tiền thối không được tính là doanh thu hoặc payment amount.
- Phiên bản đầu chỉ hỗ trợ tối đa hai phần theo cặp `Cash + QR`. Kiến trúc payment-line không được ngăn mở rộng sang cặp khác sau này.

## QR/provider behavior

- Adapter chuẩn hóa các thao tác: `CreateAsync`, `GetStatusAsync`, `CancelAsync` (nếu provider hỗ trợ), và xác thực callback.
- QR động phải chứa số tiền, currency VND, merchant/account đích, order reference và thời hạn.
- UI hiển thị provider, số tiền, countdown/thời hạn, mã tham chiếu, trạng thái và nút `Kiểm tra lại`.
- QR hết hạn không được ghi nhận thành công; thu ngân có thể tạo attempt mới sau khi xác nhận trạng thái cuối.
- Callback phải được xác thực chữ ký/secret, chống replay, và đối chiếu amount, currency, merchant và reference trước khi chuyển `Succeeded`.
- Nếu môi trường desktop local không thể nhận callback trực tiếp, polling là bắt buộc; callback qua backend relay là tùy chọn triển khai.
- QR tĩnh hoặc xác nhận bằng mắt không được mô tả là xác nhận tự động. Nếu cung cấp fallback thủ công, giao dịch phải có `ConfirmationSource = Manual`, người xác nhận, thời điểm và audit reason.

## EDC behavior

- Adapter tích hợp chuẩn hóa `StartPaymentAsync`, `GetStatusAsync`, `CancelAsync` và kết quả terminal.
- Không lưu PAN đầy đủ, PIN, CVV hoặc track data. Chỉ snapshot dữ liệu an toàn do terminal trả về như provider, terminal ID, masked PAN, card scheme, approval code và transaction reference.
- Ở chế độ EDC độc lập, POS không tuyên bố đã gửi tiền sang terminal. Giao diện hiển thị rõ `Nhập thủ công trên máy EDC` và yêu cầu xác nhận terminal đã báo thành công.
- Timeout sau khi terminal có thể đã thu tiền phải chuyển `Unknown`, không phải `Failed`.

## Cash drawer behavior

- Cash drawer adapter tách biệt khỏi receipt printer, nhưng có thể dùng printer-port implementation khi két nối cổng `DRAWER`.
- Trình tự thành công: lưu order + payment atomically -> đánh dấu `Paid` -> yêu cầu mở két nếu có cash -> in hóa đơn -> điều hướng hoàn tất.
- Chỉ gọi tự mở két một lần cho mỗi completion event; retry kỹ thuật phải idempotent trong cùng tiến trình.
- Mở két thủ công yêu cầu claim `CashDrawer.Open`; cấu hình/test adapter yêu cầu `Settings.Manage`.
- Audit tối thiểu: user, work session, timestamp, reason (`Payment`/`Manual`/`Test`), order code nếu có và kết quả thiết bị.

## Domain and persistence contract

Introduce concepts equivalent to:

- `PaymentSession`: ID, order code/draft ID, immutable total, status, created/updated timestamps, cashier/work-session snapshots, version/concurrency token.
- `PaymentLine`: ID, session ID, method (`Cash`, `QrTransfer`, `Card`, `Combined`, `DepositCredit`, `ExternalOnline`), provider, allocated amount, tendered/change for cash, status, confirmation source, timestamps.
- `PaymentAttempt`: ID, payment line ID, idempotency key, provider reference, provider transaction ID, status, expiry, safe response metadata, failure code/message, last checked time.
- `CashDrawerEvent`: ID, reason, order/payment reference, actor/work session, timestamp and result.

Persistence requirements:

- Saving successful payment lines and moving the order to `Paid` is one local SQLite transaction.
- Enforce uniqueness for idempotency key and non-empty provider transaction ID.
- Use optimistic concurrency or equivalent serialization so two confirmations cannot overpay one order.
- Provider callback/status updates are monotonic: a terminal `Succeeded` cannot regress to `Pending` or be applied twice.
- Historical orders remain immutable and readable if settings/providers later change.
- Existing orders migrate to one synthetic succeeded payment line using legacy `Method`, `Tendered`, and `Change`; no historical amount is recalculated.
- Keep legacy columns readable during migration, then treat payment lines as source of truth for new orders.

## Authorization

- Starting and completing checkout requires `Sales.Checkout` and an active work session.
- Manual confirmation of QR/EDC, if enabled by settings, requires `Sales.Checkout` and records actor identity; deployments may assign a stricter dedicated claim later.
- Manual drawer opening requires `CashDrawer.Open`.
- Payment/device/provider configuration and drawer test operations require `Settings.Manage`.
- Service-layer checks are mandatory; hiding controls is not authorization.

## UI contract

- Continue using `Unpoly.Blazor.Shadcn`; do not use native HTML controls when a library component exists.
- Preserve the app-wide compact theme and flat/no-shadow style.
- Checkout presents enabled methods only, with clear selected, pending, success, failure, expiry and unknown states.
- Cash view shows total, `Tiền khách đưa`, quick tender suggestions, `Tiền thối`, validation and `Xác nhận thanh toán`.
- QR view shows provider, amount, QR, expiry, reference, progress, `Kiểm tra lại`, and safe recovery guidance; if a customer display is configured, it mirrors only customer-safe QR/payment status content.
- Card view distinguishes integrated EDC from independent/manual EDC and never claims automatic confirmation in manual mode.
- Split view shows cash allocation, cash tender/change when applicable, QR remainder and a two-line completion summary.
- While an external attempt is pending, disable duplicate submission but allow safe status refresh and supported cancellation.
- All customer-facing and cashier-facing text is Vietnamese.

## Failure and recovery rules

- **Save failure:** do not open drawer, print, clear cart, or show payment success.
- **Print failure after save:** order remains paid; show warning and allow reprint without recreating payment.
- **Drawer failure after save:** order remains paid; show warning and manual recovery action if authorized.
- **Network loss before provider accepts:** mark failed only when provider proves failure; otherwise `Unknown`.
- **Network loss after provider may accept:** retain same attempt/reference and expose `Kiểm tra lại`; do not create another charge automatically.
- **App restart:** restore pending/unknown session and resume status checks.
- **Amount mismatch:** never auto-complete; quarantine as reconciliation-required and show administrator guidance.
- **Duplicate callback:** acknowledge safely and make no second financial mutation.

## Constraints

- Must support Windows MAUI/WebView2 and local SQLite operation.
- Cash and independent EDC remain usable offline. Dynamic QR and integrated provider confirmation may require network and must communicate that dependency.
- No order may be marked paid solely because a QR was displayed or an EDC command was sent.
- No external call may hold an SQLite transaction open.
- Secrets and sensitive card data must not enter application logs, receipt text, or general SQLite records.
- All financial events retain cashier, role and work-session attribution.

## Non-goals

- Refund allocation across split tenders, partial refunds and chargebacks.
- Installment card payments, tips, loyalty points, gift cards, buy-now-pay-later, foreign currencies, or crypto.
- Bank settlement/reconciliation dashboards and accounting ledger integration.
- Certification for a specific EDC vendor before its SDK/API contract is supplied.
- General N-way split bills among customers; initial split scope is one cash line plus one QR line.
- Building a public callback relay service as part of the desktop application.

## Acceptance scenarios

1. A 145.000đ cash checkout with 200.000đ tendered shows 55.000đ change, saves once, optionally opens the drawer, prints once, and clears the cart only after save.
2. Cash tendered below the required cash amount cannot be confirmed.
3. A QR attempt displays the exact remaining amount and does not mark the order paid while only `Pending`.
4. A valid provider success for matching merchant/reference/amount changes the line once to `Succeeded` and completes the order.
5. Repeated success callbacks or repeated confirm clicks do not create duplicate payment lines or duplicate orders.
6. Timeout after QR scan produces `Unknown`; the screen warns against retry and can query the same reference after restart.
7. Integrated EDC success completes payment; EDC decline leaves the order unpaid and permits a deliberate new attempt.
8. Independent EDC mode clearly requires manual terminal entry and records manual confirmation metadata.
9. A split 145.000đ payment with 45.000đ cash creates a QR for exactly 100.000đ and completes only after both lines succeed.
10. Changing split cash allocation after QR creation requires cancellation/finalization of the existing attempt and regeneration; it cannot silently reuse a QR with the wrong amount.
11. Drawer failure after a persisted cash payment shows a warning but does not duplicate or roll back payment.
12. Print failure allows reprint of the saved snapshot without charging again.
13. An unauthorized user cannot configure providers, test/open the drawer, or bypass payment confirmation via direct service calls.
14. Legacy paid orders remain readable and show an equivalent single payment line after migration.

## Success signal

A cashier can safely complete cash, QR, EDC, and cash-plus-QR payments; every paid order has an immutable, auditable payment breakdown; uncertain provider outcomes cannot cause automatic double collection; and device/printing failures can be recovered without corrupting the financial record.

## Assumptions

- Provider credentials, callback/polling contracts, VietQR account details, printer/drawer command, and EDC SDK vary by deployment and are supplied through adapters and settings.
- PayOS represents bank-transfer QR. A future wallet product requires a separate approved story and must not reuse the QR-transfer payment method.
- Automatic payment confirmation is only promised for a configured provider integration that returns verifiable transaction status.
- Hardware fiscalization requirements, if any, are outside this SPEC and require a jurisdiction/vendor-specific extension.
