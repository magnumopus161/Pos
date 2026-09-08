# US-24 — Bảng giá, phụ thu và giá theo kênh/khung giờ

**Status:** Done  
**Completed:** 2026-09-08

## Phạm vi đã hoàn thành

- Price book có ID/code/version, trạng thái draft/published/archived, priority, kênh bán, chi nhánh (`*` hoặc branch tương lai), khoảng hiệu lực, múi giờ, ngày trong tuần và khung giờ.
- Scheduled pricing dùng boundary `[start, end)`, hỗ trợ ca qua nửa đêm và quy ngày sau nửa đêm về ngày bắt đầu lịch.
- Service charge hỗ trợ phần trăm hoặc VND cố định, minimum spend, nhóm xung đột/combinable và VAT treatment taxable/non-taxable.
- Thứ tự tính cố định: `BasePrice -> ScheduledPrice -> Discount -> ServiceCharge -> VAT`.
- Engine chọn winner xác định theo priority, branch specificity, effective-from và stable rule ID.
- Trang `/pricing` dùng component Shadcn chung, có quản lý draft/phát hành, product combobox, kênh/chi nhánh/timezone, preview xung đột bắt buộc và audit gần đây.
- Rule đã published không được sửa cùng version; thay đổi phải tạo version mới. Lý do và actor là bắt buộc khi lưu.
- Cart tự định giá theo kênh Takeaway/DineIn; đổi bàn tự đổi channel và reprice. Draft crash recovery giữ channel, branch, applied rule/service snapshots và giá đã khóa.
- Override giá dòng yêu cầu `Pricing.Override`, lý do bắt buộc, snapshot before/after/actor/time và audit nguyên tử khi order paid.
- Order/SQLite lưu bất biến channel, branch, applied price rule/version, service charge rule/version/VAT treatment, override và calculation order; migration giữ tương thích order cũ.
- Receipt, order detail, checkout và daily report tách giá niêm yết, giảm giá, phụ thu và VAT. HĐĐT nhận cùng immutable `ReceiptSnapshot`.
- Quyền mới: `Pricing.Manage` và `Pricing.Override`; built-in administrator được đồng bộ qua permission migration, custom role không bị mở rộng ngoài ý muốn.

## Quy tắc nghiệp vụ

1. Khoảng hiệu lực và khung giờ dùng inclusive-start/exclusive-end.
2. Rule qua đêm 22:00–02:00 tại 01:00 thuộc schedule day trước.
3. Scheduled price thay catalog base trước option/combo adjustment; explicit manager override là giá cuối của unit.
4. Discount tính sau scheduled price.
5. Percentage service charge tính trên subtotal sau discount; fixed charge là VND nguyên.
6. Chỉ service charge taxable được cộng vào VAT base; mọi service charge vẫn cộng vào total.
7. Không áp fixed service charge cho cart rỗng.
8. Paid order không đọc lại rule hiện tại; mọi con số và rule/version dùng snapshot đã commit.

## Kiểm thử

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore`: **251/251 passed**, gồm migration cấp quyền pricing cho administrator hiện hữu và regression không tính lặp option khi override giá cuối.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore`: **77/77 passed**.
- `dotnet build src/Pos.App/Pos.App.csproj --no-restore`: **0 warnings, 0 errors**.
- `dotnet build tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore`: **0 warnings, 0 errors**.
- `WebViewPricingTests`: **3/3 passed**, gồm publish/apply/restart, reset state create/edit, preview validation và permissioned audited override (`us24-pricing-final-current.trx`). `WebViewPricingTests` + `WebViewNavigationTests` cũng passed **8/8** (`us24-pricing-navigation-current.trx`).
- Nhóm Cart/Payment/Report/History/Pricing/Navigation: lần chạy chung trước đó **39/43 passed**, 4 lỗi đều do icon route Bảng giá dùng build cũ/adapter icon; sau rebuild, toàn bộ `WebViewNavigationTests` **5/5 passed** (`us24-navigation-final.trx`). Các 39 case Cart/Payment/Report/History/Pricing còn lại không có lỗi.

Không chạy toàn bộ WebView suite: thay đổi giới hạn ở pricing, cart/checkout, order snapshot, receipt/report và navigation; các nhóm downstream tương ứng đã được chọn. Full WebView vẫn được khuyến nghị cho release validation.
