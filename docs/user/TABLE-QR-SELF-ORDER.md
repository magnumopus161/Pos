# Store QR — guest self-ordering

**Applies to:** app 1.0.0, schema 1 · **Owner:** shop manager / operations training · **Last reviewed:** 2026-12-12 ·
**Evidence:** [US-13](../testing/features/US-13-TABLE-QR-SELF-ORDER.md)

## For the manager

1. The POS and the guest phone must be on the same reachable Wi-Fi/LAN.
2. In **Cài đặt → Tính năng tùy chọn** enable **QR tự gọi món**. The app uses the default LAN address; a custom port/URL is an
   administrator setting (`POS_SELF_ORDER_PORT`, `POS_SELF_ORDER_PUBLIC_URL`) that needs a restart.
3. In **QR tự gọi món** choose **Tạo QR cửa hàng → Phát hành QR**. No table selection and no expiry are needed.
4. Save or print the QR and place it where guests can scan it; the guest picks the **Khu vực · Bàn** themselves.
5. Keep the **QR tự gọi món** screen open: a new request appears as soon as the guest submits, without pressing **Làm mới danh
   sách**.
6. When a request shows **Đã vào bill**, press **Mở bill đang mở**, pick the matching `QR-…` code, then **Mở bill bán hàng** to
   add items or take payment.
7. If the printed QR is lost, use **Thu hồi** and issue a new one; a revoked QR cannot open the menu.

## For the guest

1. Join the shop Wi-Fi and scan the QR — no app install and no sign-in.
2. Choose **Khu vực · Bàn** through the search box; an inactive table cannot be selected.
3. Search or filter the menu and tap a product card; in the dialog scroll the middle section to see Size, ice level, toppings,
   quantity and note.
4. Check the cart, remove a wrong line and add it again if needed.
5. Press **Gửi yêu cầu**. Treat it as successful only when the `QR-…` code and the "wait for staff" message appear; do not send
   again.
6. Staff review the request, add it to a bill and serve at the table; the guest pays with staff at the table or the counter.
7. If the response is lost, keep the page and cart and press send again — the same anti-duplicate code is reused. Do not change
   table or items while the result is unknown.

Prices and totals are always recomputed by the POS. Never pay on the guest page. An unsent cart is not kept across a reload; if
the page is lost before sending, start again.

## Limits and troubleshooting

- **Cannot open:** confirm the POS is running, the phone is on the right Wi-Fi/IP, the firewall allows the port, and Wi-Fi client
  isolation is off.
- **Nothing appears on the POS screen:** check the feature toggle, the QR validity, then press **Làm mới danh sách** once.
- **Duplicate request:** do not create a second cart; staff reject the duplicate in the request list.
- Self-ordering needs a reachable POS; it does not work offline and it never takes payment.
