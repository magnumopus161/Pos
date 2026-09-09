---
status: done
story: US-13
title: QR self-order tại bàn
updated: 2026-09-08
---

# US-13 — QR self-order tại bàn

## Kết quả

Đã triển khai self-order chạy trực tiếp trên LAN của cửa hàng, không phụ thuộc cloud:

- Mỗi bàn có một phiên QR với token ngẫu nhiên 256-bit; SQLite chỉ lưu SHA-256 hash.
- QR có hạn dùng 5 phút–30 ngày, có thể thu hồi và tự rotate khi phát hành lại cho cùng bàn.
- Kestrel LAN host phục vụ public mobile menu và API submit trên port cấu hình; mặc định tắt.
- Public menu chỉ xuất các món/tùy chọn đang bán. Client chỉ gửi product ID, option ID, số lượng và ghi chú.
- POS tải lại catalog, option assignment, bảng giá theo kênh DineIn, phụ thu, promotion và VAT ở thời điểm submit; không nhận giá/discount/tax từ client.
- Submit có idempotency key, giới hạn 30 dòng, 99 món/dòng, body 64 KiB và rate limit 10 request/phút/IP+token.
- Chế độ `StaffApproval` đưa request vào hàng chờ để nhân viên xác nhận hoặc từ chối có lý do.
- Chế độ `AutoSendToKitchen` tạo/cập nhật open bill của bàn và gửi immutable ticket bar/bếp ngay sau submit.
- Request lưu source `QR tại bàn`, bàn, giá đã tính, trạng thái, actor, bill và audit transition; nhân viên xem tại `/self-orders`.
- CSP, no-store, nosniff và referrer policy được áp dụng cho public LAN surface.

## Vận hành

- Bật bằng `POS_SELF_ORDER_ENABLED=1`.
- Cấu hình `POS_SELF_ORDER_PUBLIC_URL=http://<IP-LAN>:<port>` và tùy chọn `POS_SELF_ORDER_PORT` (mặc định `8787`).
- Chỉ mở Windows Firewall cho private/trusted LAN; không NAT/forward port ra Internet.
- Nếu IP máy POS thay đổi, cập nhật URL và rotate/in lại QR.
- Public LAN HTTP được chấp nhận chỉ trong mạng cửa hàng tin cậy; cloud/public deployment phải đặt sau HTTPS reverse proxy và threat review riêng.

## Acceptance evidence

- Core/SQLite `SelfOrderTests`: token rotate/expiry/forgery fail-closed; server-side price/option/service charge/VAT; invalid option rejection; idempotent submit; staff approval; automatic bill/table/kitchen routing and audit.
- Real Windows WebView focused run `us13-focused-complete.trx`: **11 passed / 0 failed / 0 skipped**, gồm phát hành QR bằng library QR component, tải menu qua LAN HTTP, submit từ guest API, hiển thị source/table/server total, tự gửi ticket bar/bếp, navigation, route denial và surface audit.
- Shared design-system/accessibility contract tests pass; full App tests pass **79/79** and full Core tests pass **288/288**.

## Giới hạn có chủ ý

- LAN host mặc định tắt và không phải Internet-facing server.
- Cloud mode là optional và thuộc US-12; US-13 không phụ thuộc cloud.
- Combo self-order chưa được public; product và assigned option groups là phạm vi menu guest hiện tại. Combo cần schema selection riêng trước khi bật để tránh client tự tạo component/surcharge.
