---
id: SPEC-receipt-printing-and-einvoice
companions:
  - stories.md
depends_on:
  - ../spec-multi-method-payment/SPEC.md
sources:
  - src/Pos.Core/Receipt.cs
  - src/Pos.Core/EscPos.cs
  - src/Pos.Core/Order.cs
  - src/Pos.Data/FilePreviewReceiptPrinter.cs
  - src/Pos.App/Components/Pages/Checkout.razor
  - src/Pos.App/Components/OrderDetailDialog.razor
  - src/Pos.App/Components/Pages/Settings.razor
legal_references:
  - https://vanban.chinhphu.vn/?docid=213179&pageid=27160
  - https://xaydungchinhsach.chinhphu.vn/tu-1-6-ca-nhan-kinh-doanh-doanh-nghiep-nao-se-phai-su-dung-hoa-don-dien-tu-khoi-tao-tu-may-tinh-tien-119250402153802661.htm
  - https://congbao.chinhphu.vn/tai-ve-van-ban-so-70-2025-nd-cp-44623-55799?format=pdf
---

> **Canonical contract.** SPEC này và các tệp trong `companions:` là hợp đồng đầy đủ để triển khai, kiểm thử và nghiệm thu việc in hóa đơn, hoàn tất giao dịch và tích hợp hóa đơn điện tử.

# In hóa đơn và hoàn tất giao dịch

## Why

Sau khi khoản thanh toán được xác nhận và lưu bền vững, thu ngân cần hoàn tất giao dịch nhanh, tự động in bill nhiệt, phục hồi được khi máy in hết giấy/kẹt giấy, và có thể phát hành hóa đơn điện tử khởi tạo từ máy tính tiền qua nhà cung cấp đã cấu hình. Lỗi thiết bị, mạng hoặc nhà cung cấp hóa đơn không được làm mất đơn, thu tiền lại, hoặc tạo trùng hóa đơn.

## Current-state gap

Ứng dụng hiện đã lưu đơn trước rồi gọi `IReceiptPrinter.PrintAsync`, bắt lỗi in, và hỗ trợ `In lại hóa đơn` từ dialog chi tiết đơn. `Receipt`/`EscPos` đã dựng nội dung 58/80 mm, cắt giấy và sinh lệnh mở két cho đơn tiền mặt. Tuy nhiên implementation production hiện chỉ là `FilePreviewReceiptPrinter`: ghi `.txt` và `.bin` ra thư mục, chưa gửi tới XP-Q805KL hoặc Windows spooler/TCP/USB thật. Không có cấu hình máy in, địa chỉ và MST cửa hàng, QR liên hệ, print-job bền vững, trạng thái lỗi/không rõ, phân biệt bản in lại, hoặc kiểm tra thiết bị. Lệnh mở két còn gắn vào byte in thay vì adapter két độc lập.

Ứng dụng chưa có mô hình, provider adapter, trạng thái, outbox, thông tin người mua, ký số, gửi cơ quan thuế, email/SMS, tra cứu, điều chỉnh hay audit cho hóa đơn điện tử.

## Legal baseline and product interpretation

- Nghị định `70/2025/NĐ-CP` ban hành ngày 20/03/2025, có hiệu lực từ `01/06/2025`, sửa đổi Nghị định `123/2020/NĐ-CP`; Khoản 8 Điều 1 sửa Điều 11 về hóa đơn điện tử khởi tạo từ máy tính tiền.
- Đối tượng bắt buộc không chỉ được quyết định bằng một công tắc UI. Theo văn bản hiện hành, phạm vi có thể bao gồm hộ/cá nhân kinh doanh có doanh thu hằng năm **từ 1 tỷ đồng trở lên** thuộc trường hợp luật định và doanh nghiệp bán trực tiếp cho người tiêu dùng trong các lĩnh vực được liệt kê, gồm ăn uống/nhà hàng. Chủ cơ sở và đơn vị tư vấn thuế chịu trách nhiệm xác định nghĩa vụ cụ thể.
- Bill nhiệt là chứng từ phục vụ bán hàng; không mặc nhiên thay thế hóa đơn điện tử hợp pháp.
- Không phải mọi HĐĐT đều là “hóa đơn GTGT/VAT”; loại hóa đơn phụ thuộc phương pháp tính thuế và đăng ký của người bán. UI ưu tiên nhãn trung tính `Lấy thông tin hóa đơn điện tử?`, chỉ dùng `Hóa đơn GTGT` khi seller/provider configuration xác định đúng loại.
- Câu hỏi `Xuất hóa đơn VAT không?` trong yêu cầu được hiểu là hỏi khách có yêu cầu thông tin người mua và kênh nhận hay không. Khi cửa hàng được cấu hình ở chế độ bắt buộc phát hành HĐĐT từ máy tính tiền, việc phát hành không được bỏ qua chỉ vì khách chọn `Không`; hệ thống vẫn phát hành theo dữ liệu người mua mặc định/không lấy thông tin trong phạm vi provider và pháp luật cho phép.
- HĐĐT khởi tạo từ máy tính tiền thuộc Điều 11 **không bắt buộc có chữ ký số trên từng hóa đơn**. Provider có thể vẫn dùng cơ chế ký/chứng thư trong luồng tích hợp nếu loại hóa đơn hoặc hợp đồng triển khai yêu cầu; UI không được tuyên bố đây là yêu cầu chung của Nghị định 70.
- POS không tự tuyên bố tuân thủ, đã ký số hoặc được cơ quan thuế chấp nhận. Chỉ kết quả đã xác thực từ provider/tổ chức cung cấp giải pháp HĐĐT mới được hiển thị là `Đã phát hành`/`Cơ quan thuế đã tiếp nhận`.
- MISA meInvoice/CukCuk có thể là một provider adapter, không được hard-code thành nhà cung cấp duy nhất. Việc “liên hệ MISA” là hoạt động triển khai, không phải logic nghiệp vụ của POS.

## Capabilities

### CAP-1 — Hoàn tất tài chính trước tác vụ hậu kỳ

- **intent:** Một giao dịch chỉ được coi là thanh toán thành công sau khi order và payment đã commit bền vững.
- **success:** Trình tự là `xác nhận provider/tiền mặt -> commit order + payment -> tạo print job/invoice request idempotent -> mở két nếu cần -> in bill -> hiển thị hoàn tất`. Lỗi in, két hoặc HĐĐT sau commit không đảo trạng thái `Paid`, không tạo payment mới và không clear mất khả năng phục hồi.

### CAP-2 — Tự động in bill nhiệt

- **intent:** Ngay sau payment commit, POS tự gửi đúng một print job cho bill bán hàng.
- **success:** Với máy in sẵn sàng và kết nối cục bộ ổn định, mục tiêu từ lúc payment commit đến khi máy bắt đầu/hoàn tất in là `2–5 giây`; đo p95 tại thiết bị mục tiêu, không coi đây là bảo đảm khi spooler, mạng hoặc phần cứng lỗi. Job dùng snapshot bất biến của đơn và cấu hình cửa hàng tại thời điểm bán.

### CAP-3 — Nội dung bill có cấu hình

- **intent:** Bill cung cấp đủ thông tin bán hàng, thanh toán và liên hệ mà không phụ thuộc dữ liệu cấu hình bị sửa về sau.
- **success:** Bill hỗ trợ tên cửa hàng, địa chỉ, MST (nếu cấu hình), hotline, mã đơn, ngày giờ, thu ngân, danh sách món/option/combo/ghi chú, số lượng, đơn giá, thành tiền, tạm tính, thuế, tổng tiền, từng phương thức thanh toán, tiền khách đưa/tiền thối, lời cảm ơn, và QR liên hệ tùy chọn. QR tra cứu HĐĐT là trường riêng với QR liên hệ.

### CAP-4 — Adapter máy in và cấu hình thiết bị

- **intent:** Quản trị viên kết nối XP-Q805KL hoặc máy in ESC/POS tương đương mà không sửa mã nguồn.
- **success:** `Cài đặt > Máy in & hóa đơn` cho chọn adapter Windows spooler/RAW queue, TCP port 9100, USB/COM hoặc file preview; máy in, endpoint, giấy 58/80 mm, encoding/code page, số bản, feed/cut, tự in, và lệnh test. Cấu hình không hợp lệ hoặc test thất bại không được hiển thị là đã sẵn sàng.

### CAP-5 — Print job bền vững và phục hồi lỗi

- **intent:** Hết giấy, kẹt giấy, mất kết nối hoặc restart không làm mất khả năng in hóa đơn đã trả tiền.
- **success:** Print job được lưu trước khi gửi, có trạng thái `Queued`, `Sending`, `Printed`, `Failed`, `Unknown`, số lần thử và lỗi an toàn. Lỗi xác định chưa gửi có thể retry có giới hạn; timeout sau khi đã giao cho spooler/thiết bị là `Unknown`, không tự in lặp vô hạn. UI thông báo rõ đơn vẫn đã thanh toán và cung cấp `Thử lại/In lại`.

### CAP-6 — In lại từ lịch sử

- **intent:** Thu ngân tìm đơn đã thanh toán và in lại mà không tái tạo giao dịch.
- **success:** `Lịch sử giao dịch` và chi tiết đơn có `In lại hóa đơn`; thao tác dùng snapshot đã lưu, tạo print job mới có `Reason = Reprint`, actor/time/original-job reference, và bill được đánh dấu `BẢN IN LẠI` cùng số lần in lại. Nút khóa khi đang gửi để chống nhấn lặp.

### CAP-7 — Hỏi và thu thập yêu cầu HĐĐT

- **intent:** Sau payment commit, POS xác định có cần phát hành HĐĐT và thu dữ liệu người mua/kênh nhận phù hợp.
- **success:** Flow không chặn tự động in bill nhiệt. Nếu khách cần thông tin công ty, form nhận tên đơn vị/người mua, MST, địa chỉ, email và/hoặc số điện thoại; validate định dạng và hiển thị lỗi ngay dưới field. Nếu chế độ bắt buộc được bật, `Không lấy thông tin người mua` vẫn tạo invoice request theo quy tắc provider; nếu chế độ tùy chọn và khách từ chối, lưu quyết định có audit nhưng không tạo request.

### CAP-8 — Phát hành HĐĐT qua provider

- **intent:** POS gửi một yêu cầu HĐĐT idempotent tới provider được cấu hình và theo dõi đến kết quả cuối.
- **success:** Adapter chuẩn hóa `Create/IssueAsync`, `GetStatusAsync`, `SendToBuyerAsync`, và nghiệp vụ hủy/thay thế/điều chỉnh nếu provider hỗ trợ. Request snapshot đối chiếu order total, tax, payment, seller và buyer. Chỉ response đã xác thực, khớp merchant/order/amount, có mã provider duy nhất mới chuyển sang `Issued`.

### CAP-9 — Cơ quan thuế, ký số khi áp dụng và tra cứu

- **intent:** Thu ngân biết trạng thái thật thay vì suy đoán từ việc đã gửi request.
- **success:** Provider chịu trách nhiệm truyền dữ liệu cơ quan thuế và ký số khi loại hóa đơn/cấu hình thực tế yêu cầu; HĐĐT khởi tạo từ máy tính tiền không mặc định yêu cầu chữ ký số trên từng hóa đơn. POS lưu trạng thái gửi/tiếp nhận, trạng thái ký nếu có, ký hiệu, số hóa đơn, mã cơ quan thuế hoặc dữ liệu tra cứu, thời điểm phát hành, URL/QR tra cứu và lỗi an toàn. Không hiển thị “đã gửi cơ quan thuế” khi mới `Queued` hoặc `Submitting`.

### CAP-10 — Gửi hóa đơn cho khách

- **intent:** Khách nhận được HĐĐT qua kênh đã chọn mà không phải chờ tại quầy.
- **success:** Sau `Issued`, provider gửi email/SMS hoặc POS gọi adapter giao nhận; lưu kênh, địa chỉ/số điện thoại đã che bớt, trạng thái, thời điểm và lỗi. Gửi lại không phát hành hóa đơn thứ hai. Khi chưa có email/SMS, POS có thể in QR/URL tra cứu nếu provider trả dữ liệu hợp lệ.

### CAP-11 — Tra cứu và xử lý thất bại

- **intent:** Mất mạng/provider lỗi không khiến thu ngân thu lại tiền hoặc tạo trùng HĐĐT.
- **success:** Chi tiết đơn hiển thị riêng trạng thái thanh toán, bill nhiệt và HĐĐT; cho `Kiểm tra lại`, retry an toàn cùng idempotency key, gửi lại cho khách hoặc mở hướng dẫn xử lý. `Unknown` phải query cùng reference trước khi cho tạo request mới. Các nghiệp vụ điều chỉnh/thay thế/hủy tuân theo provider và được audit, không sửa/xóa invoice đã phát hành.

## Completion lifecycle

### Financial state

Nguồn sự thật là payment SPEC: chỉ payment đã commit mới tạo completion event. Không có thao tác print/invoice nào được phép chuyển đơn chưa thanh toán thành `Paid`.

### Print job state

`Queued -> Sending -> Printed | Failed | Unknown`

- `Printed` nghĩa là transport/spooler đã xác nhận ở mức adapter hỗ trợ; với thiết bị không có phản hồi giấy ra, POS không được khẳng định đã nhìn thấy tờ giấy.
- `Failed` chỉ dùng khi biết chắc job không được thiết bị/spooler chấp nhận.
- `Unknown` dùng khi timeout/mất kết nối sau thời điểm có thể đã gửi; retry tự động có thể gây in trùng nên phải dừng và yêu cầu người dùng xác minh.
- Reprint luôn là job mới liên kết job gốc, không sửa job lịch sử.

### E-invoice state

`NotRequested | Queued -> Submitting -> Issued | Failed | Unknown`

Delivery tách riêng: `NotRequested | Pending -> Delivered | Failed`.

- `Issued` là terminal và không được lùi về `Submitting`.
- `Failed` có thể retry cùng logical request/idempotency key khi provider xác nhận chưa phát hành.
- `Unknown` phải query status theo provider reference/idempotency key; không tạo hóa đơn mới.
- Điều chỉnh, thay thế hoặc hủy là record nghiệp vụ mới liên kết hóa đơn gốc; không mutate snapshot gốc.

## Receipt snapshot contract

Snapshot bill tối thiểu gồm:

- Seller: legal/display name, address, tax code, phone, branch/counter.
- Order: code, paid timestamp, cashier/work session, customer-safe reference.
- Line items: immutable names, options/combo components/notes, quantity, unit price, line total.
- Totals: subtotal, discounts when implemented, VAT rate/tax, total.
- Payments: every succeeded payment line, provider-safe label/reference, cash tendered/change.
- Footer: thank-you text, contact label/URL and optional QR payload.
- Print profile: paper width, encoding, locale and template version.

Re-render/reprint phải dùng snapshot này. Không lấy tên/giá món hoặc thông tin cửa hàng hiện tại để thay đổi hóa đơn cũ. QR payload có giới hạn kích thước, validate scheme (`https`, `tel`, provider-defined safe payload), và không chứa secret.

## Printer adapter contract

Introduce abstractions equivalent to:

- `IReceiptRenderer.Render(snapshot, printContext)` trả nội dung/ESC-POS payload, không I/O.
- `IReceiptPrinter.SendAsync(printJob, payload, cancellationToken)` trả accepted/failed/unknown cùng diagnostic code an toàn.
- `IPrintJobStore` tạo idempotent auto-print job theo `orderId + completionVersion`, cập nhật trạng thái và query job lỗi.
- `PrinterProfile`: adapter type, device/queue/host/port, paper width, encoding, cut/feed, copies, auto-print, timeout.

Yêu cầu transport:

- Windows spooler dùng tên queue ổn định và RAW bytes khi driver/profile yêu cầu; không shell-print file tạm.
- TCP kiểm tra host/port, timeout kết nối/ghi và không giữ SQLite transaction trong lúc I/O.
- USB/COM phải có adapter nền tảng riêng, cancellation/timeout và hướng dẫn driver.
- File preview chỉ là adapter development/test, không được báo là máy in production.
- Lệnh mở két thuộc `ICashDrawer`, không mặc định ghép vào mọi print payload. Chỉ payment completion có tiền mặt và cấu hình cho phép mới mở két theo payment SPEC.

## E-invoice provider contract

Introduce concepts equivalent to:

- `EInvoiceConfiguration`: enabled, operation mode (`Optional`/`Mandatory`), provider, seller/tax identity, credential reference, signing mode (`NotRequired`/`ProviderManaged`/provider-specific), default buyer behavior, delivery channels.
- `EInvoiceRequest`: ID, order/payment IDs, idempotency key, immutable seller/buyer/item/tax/total/payment snapshot, state, actor, timestamps.
- `EInvoiceRecord`: provider reference, template/serial/invoice number, tax authority code/status, issued time, lookup URL/token/QR, safe signed-document reference.
- `EInvoiceDelivery`: request ID, channel, masked destination, state, attempts/timestamps/error.
- `IEInvoiceProvider`: capability discovery, issue, status query, send/resend and supported correction operations.

Rules:

- Một order/completion version chỉ có tối đa một logical invoice request; unique idempotency key và non-empty provider reference/invoice identity.
- Validate tổng dòng, thuế và tổng thanh toán trước khi gọi provider; mismatch không được gửi.
- Không giữ DB transaction khi gọi provider. Dùng transactional outbox: lưu request/outbox trước, gọi ngoài transaction, rồi persist response monotonic.
- Callback/webhook nếu có phải xác thực signature, merchant, reference và chống replay. Desktop không nhận callback được thì polling/status query là bắt buộc.
- Credential, private key và signing secret không lưu plaintext trong SQLite/log; dùng OS secure storage hoặc secret reference. Không log full invoice payload chứa PII.
- MST, email, số điện thoại và địa chỉ là PII/business-sensitive: giới hạn quyền xem, mask trong danh sách/log, mã hóa khi yêu cầu và áp dụng retention/export theo chính sách triển khai.
- Provider-specific required fields, certificate/signing setup and tax registration must pass a configuration health check before production issuance is enabled.

## UI contract

- Dùng `Unpoly.Blazor.Shadcn`; không dùng native HTML control khi thư viện có component tương ứng.
- Giữ compact theme, flat/no-shadow và tiếng Việt.
- Sau payment success, hiển thị trạng thái độc lập: `Đã thanh toán`, `Đang in/Đã gửi máy in/In lỗi`, `HĐĐT chưa yêu cầu/đang phát hành/đã phát hành/lỗi/chưa rõ`.
- HĐĐT buyer form dùng `Dialog`, `Field`, `FieldLabel`, `Input`, `RadioGroup/Checkbox` phù hợp, `Alert`, `Button`; lỗi field nằm ngay dưới input.
- Không giữ khách tại quầy chỉ vì email/SMS đang gửi; cung cấp trạng thái và retry trong lịch sử.
- Lịch sử/chi tiết đơn có `In lại`, `Phát hành HĐĐT` khi được phép, `Kiểm tra lại`, `Gửi lại`, và liên kết/QR tra cứu khi có.
- Toast chỉ thông báo tác vụ thành công; lỗi cần hành động phải dùng Alert/trạng thái bền vững, không chỉ toast thoáng qua.

## Settings and diagnostics

`Cài đặt > Máy in & hóa đơn` gồm:

- Thông tin người bán và footer/QR liên hệ.
- Printer profile, tự in, giấy, encoding, cut/feed, số bản, timeout, `In thử`.
- Trạng thái gần nhất và hướng dẫn hết giấy/kẹt giấy/mất kết nối.
- HĐĐT: mode, provider, seller identity, secret reference, signing/certificate mode khi áp dụng, mẫu/ký hiệu theo provider, delivery, `Kiểm tra kết nối/cấu hình`.
- Cảnh báo nổi bật nếu bật `Mandatory` nhưng provider health check không đạt; checkout vẫn được thu tiền nhưng tạo invoice request lỗi/queued có thể phục hồi, không giả vờ phát hành thành công.

Không hard-code model XP-Q805KL. Model này dùng adapter ESC/POS tương thích sau khi xác nhận driver, interface/encoding/cut command bằng test print thực tế.

## Authorization and audit

Đề xuất claim role-configurable:

- `Receipts.Reprint` — in lại bill đã thanh toán.
- `Invoices.Issue` — nhập buyer info và yêu cầu phát hành/gửi lại HĐĐT.
- `Invoices.Manage` — cấu hình provider, kiểm tra kết nối, xem lỗi kỹ thuật và thực hiện nghiệp vụ điều chỉnh/thay thế/hủy được hỗ trợ.
- `Settings.Manage` vẫn bắt buộc cho printer profile và seller settings.

Auto-print sau checkout chạy trong completion service đã được `Sales.Checkout` bảo vệ. Hiding control không thay authorization ở service.

Audit tối thiểu: actor/account/work session, order, action, reason (`AutoPrint`, `Reprint`, `Issue`, `StatusCheck`, `Resend`, `Adjust`, `Replace`, `Cancel`), timestamp, idempotency/reference, before/after state và safe result code. Không ghi secret hoặc raw PII payload.

## Failure and recovery rules

- **Payment save fails:** không mở két, không tạo print job/invoice request, không clear cart, không báo thành công.
- **Print fails after payment:** order vẫn `Paid`; trạng thái lỗi bền vững, hướng dẫn kiểm tra giấy/kẹt/kết nối và cho reprint.
- **Print outcome unknown:** không auto-loop; cảnh báo khả năng đã in và yêu cầu kiểm tra trước khi in lại.
- **Printer unavailable during rush:** payment vẫn hoàn tất; job nằm hàng đợi/lỗi; thu ngân có thể gửi HĐĐT/QR tra cứu nếu đã phát hành.
- **Invoice provider offline:** lưu `Queued/Failed/Unknown` theo mức chắc chắn, không rollback payment/print, retry idempotent hoặc query cùng reference.
- **App restart:** khôi phục print jobs và invoice requests chưa terminal; không tạo auto-print/invoice duplicate từ order đã xử lý.
- **Delivery fails:** invoice vẫn `Issued`; cho gửi lại cùng invoice, không issue mới.
- **Amount/tax mismatch:** chặn issuance, giữ audit và yêu cầu quản trị xử lý; không tự sửa snapshot order.
- **Invalid buyer destination:** lỗi dưới field trước submit; không gửi email/SMS tới destination không hợp lệ.
- **Provider says duplicate:** query existing invoice by idempotency/reference và reconcile, không tạo lần hai.

## Constraints

- Hỗ trợ Windows MAUI/WebView2 và SQLite local.
- Cash checkout và lưu order phải hoạt động khi offline; in cục bộ tùy transport. HĐĐT có thể queue khi mất mạng theo provider và quy định áp dụng.
- Không external I/O trong SQLite transaction.
- Không thể bảo đảm exactly-once vật lý với máy in không phản hồi; thiết kế phải minh bạch `Unknown` và audit reprint.
- Mọi số tiền dùng decimal/số nguyên VND theo payment contract; snapshot không dùng floating point.
- Thời gian hệ thống, timezone và clock drift phải được quản lý; lưu UTC offset và thời điểm provider trả về.
- Tuyên bố tuân thủ pháp lý cuối cùng cần được rà soát với nhà cung cấp HĐĐT và chuyên gia thuế trước production.

## Non-goals

- Tự xây dịch vụ ký số, cấp mã hoặc gateway cơ quan thuế thay cho provider được chứng nhận/kết nối hợp lệ.
- Cam kết tích hợp MISA khi chưa có API contract, credential, sandbox và thỏa thuận thương mại; adapter MISA là một integration story/provider cụ thể.
- Thiết kế hóa đơn PDF/XML pháp lý ngoài format provider; POS chỉ lưu reference/snapshot và bản an toàn được provider cho phép.
- Hỗ trợ mọi giao thức proprietary của mọi máy in; triển khai adapter theo profile thiết bị đã kiểm thử.
- Quy trình kế toán hoàn chỉnh cho điều chỉnh/thay thế/hủy, báo cáo thuế, đối soát hoặc lưu trữ pháp lý dài hạn; SPEC chỉ yêu cầu không phá vỡ khả năng mở rộng và audit.
- In bếp/KDS, tem nhãn, báo cáo cuối ca và quản lý kho giấy.

## Acceptance scenarios

1. Payment commit thành công tạo đúng một auto-print job; máy in sẵn sàng nhận bill trong mục tiêu 2–5 giây và cart chỉ clear sau commit.
2. Bill 58/80 mm chứa seller snapshot, mã/thời gian đơn, món/option/combo, giá, VAT, tổng và chi tiết phương thức thanh toán; mọi dòng/payload hợp lệ với profile.
3. Đơn tiền mặt in tendered/change; đơn QR/thẻ không mở két và không in dữ liệu provider nhạy cảm.
4. Nhấn xác nhận thanh toán lặp không tạo order, print job hoặc invoice request trùng.
5. Hết giấy/kẹt giấy sau payment giữ order `Paid`, ghi print failure và hiển thị thao tác in lại.
6. Timeout khi gửi khiến job `Unknown`; POS không tự in vô hạn và cảnh báo kiểm tra tờ bill trước khi reprint.
7. In lại từ lịch sử dùng snapshot cũ, tạo audit job riêng, đánh dấu `BẢN IN LẠI`, và không gọi payment provider.
8. Sửa tên/địa chỉ cửa hàng hoặc giá món không thay nội dung reprint của đơn cũ.
9. Cửa hàng ở mode optional, khách không yêu cầu HĐĐT: lưu quyết định, không tạo invoice request.
10. Cửa hàng ở mode mandatory, khách không cung cấp thông tin: vẫn tạo một invoice request theo buyer-default/provider rule; không bỏ phát hành chỉ vì chọn Không.
11. Khách yêu cầu thông tin công ty: MST/tên/địa chỉ và email/SMS hợp lệ được snapshot; lỗi hiển thị ngay dưới field.
12. Provider issue thành công và response khớp chuyển `Issued`, lưu số/ký hiệu/mã hoặc lookup URL, rồi gửi đúng kênh một lần.
13. Provider timeout sau submit chuyển `Unknown`; restart/query lại cùng reference tìm thấy invoice đã phát hành và không issue duplicate.
14. Email/SMS fail không làm invoice mất trạng thái `Issued`; `Gửi lại` dùng cùng invoice.
15. Người không có claim không thể reprint, issue/resend hoặc cấu hình printer/provider qua UI, direct navigation hay service.
16. File preview và provider sandbox chạy được trong automated tests; production health check không coi file preview là máy in thật.
17. Contact QR và invoice lookup QR không bị tráo; payload không chứa credential/secret.
18. Lỗi in và lỗi HĐĐT được truy vấn lại sau app restart cùng đầy đủ order/actor/work-session audit.

## Success signal

Mọi payment đã commit tạo một completion flow phục hồi được; bill nhiệt được gửi tự động trong mục tiêu vận hành khi thiết bị khỏe; lỗi máy in không làm thu lại tiền và có reprint rõ ràng; HĐĐT được phát hành idempotent qua provider, theo dõi đúng trạng thái ký/cơ quan thuế/giao nhận; và không có đường lỗi hoặc restart nào tạo trùng payment, bill tự động hoặc hóa đơn điện tử.

## Assumptions

- Cửa hàng cung cấp driver/queue/IP/port và cho phép test trực tiếp XP-Q805KL trước production.
- Provider HĐĐT cung cấp API contract, sandbox, credential, quy tắc ký số nếu áp dụng, mẫu/ký hiệu, callback/polling và retention.
- Nghĩa vụ pháp lý/mode Mandatory do chủ cơ sở xác nhận; POS không tự suy ra chỉ từ doanh thu nhập tay.
- Email/SMS có thể do provider gửi; nếu POS tự gửi thì cần adapter và credential riêng.
- Multi-method payment SPEC cung cấp immutable payment lines để render bill; cho đến khi triển khai, legacy `Order.Method/Tendered/Change` vẫn được đọc tương thích.
