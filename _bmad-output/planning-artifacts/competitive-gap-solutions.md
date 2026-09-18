# Vietnam Competitive Gap Solutions — POS

Owner: Mary / Business Analyst  
Date: 2026-09-10  
Market: Vietnam F&B POS for cafés, trà sữa shops, quán ăn, small restaurants, and 2–5 branch operators  
Purpose: concrete actions to close competitive gaps against KiotViet, Sapo, MISA CukCuk, iPOS, and local F&B POS suites.

## Positioning decision

Do **not** position as “another full-feature POS.” Vietnam already has strong generic players. The sharper wedge is:

> Offline-first POS for Vietnamese cafés, trà sữa shops, and small restaurants that keeps selling safely during peak hours even when internet, QR payment confirmation, printers, or the app fail.

This means the first commercial proof must be operational, not just feature-based:

- no lost bill when the app restarts;
- no duplicate paid order when payment is retried;
- cashier can close shift with cash/QR/payment exceptions clearly explained;
- owner can restore backup and continue selling;
- kitchen/bar/cup-label workflow works on real Vietnamese hardware;
- tax/e-invoice path is explicit and not misleading.

---

# 1. Production e-invoice and Vietnamese tax workflow

## Current gap

Large Vietnamese competitors sell compliance confidence: e-invoice, tax household/business workflows, invoice lookup, accounting export, and tax-office alignment. Your product must not look risky around invoices.

## Concrete Vietnam solution

### 1.1 Support two legal operating modes

Add a setting under `Settings → Hóa đơn / Thuế`:

1. **Phiếu tính tiền only**
   - For shops not issuing legal e-invoices from the POS yet.
   - Receipt must clearly say: `Phiếu tính tiền - không phải hóa đơn GTGT`.

2. **Hóa đơn điện tử production**
   - Enabled only after provider credentials and tenant certification pass.
   - UI must show provider name, MST, ký hiệu mẫu số/ký hiệu hóa đơn if applicable, and last provider health check.

Do not allow “sandbox invoice” to look like a legal invoice. Add a red/yellow badge:

- `Sandbox - không có giá trị pháp lý`
- `Production - đã cấu hình phát hành hóa đơn điện tử`

### 1.2 Choose one first provider path

Pick **one** primary provider for GA. Recommended sequence:

1. **SePay or existing payment/e-invoice provider path** if current code already has adapter scaffolding.
2. If the goal is strongest market trust, evaluate integration with large Vietnamese invoice providers such as **MISA meInvoice**, **VNPT Invoice**, **Viettel SInvoice**, or **BKAV eHoadon**.

Do not build five half-integrations. Certify one end-to-end first.

### 1.3 Required invoice operations in product

Build `/einvoices` as an operator dashboard with these exact actions/states:

| State | Meaning | Required operator action |
|---|---|---|
| Not configured | Provider credentials missing | Show setup checklist; no issue button |
| Ready | Provider health OK | Allow issue invoice |
| Queued | POS saved request but provider not confirmed | Retry automatically; allow manual retry |
| Issued | Provider returned legal invoice identity | Show lookup/PDF/XML actions |
| Failed retryable | Timeout/network/provider 5xx | Retry; keep order paid but invoice pending |
| Failed final | Provider validation/tax data error | Require correction by manager |
| Needs correction | Order was voided/refunded after invoice | Queue adjustment/replacement workflow |
| Corrected | Provider accepted correction | Link original and corrected invoice |
| Replaced | Provider accepted replacement | Link original and replacement invoice |

### 1.4 Exact fields to collect for invoice issuance

For each issued invoice store immutable snapshot:

- provider name;
- tenant/company name;
- MST seller;
- branch/store code;
- order ID;
- invoice request ID;
- invoice number/reference returned by provider;
- issued timestamp;
- currency `VND`;
- VAT rate per line;
- taxable amount;
- VAT amount;
- total amount;
- payment method;
- buyer name;
- buyer MST if B2B;
- buyer email if requested;
- correction/replacement reference if any.

### 1.5 Manual test scenarios for Vietnam

Before claiming “production e-invoice ready,” run these on a real tenant:

1. Issue invoice for normal dine-in order.
2. Issue invoice for takeaway order.
3. Issue invoice with 0% VAT item.
4. Issue invoice with mixed VAT rates if supported.
5. Issue invoice with discount.
6. Issue invoice after QR/bank transfer payment.
7. Issue invoice for buyer with MST.
8. Retry when provider times out after POS order is paid.
9. Void/refund an invoiced order and create legal correction/replacement path.
10. Download PDF/XML and verify totals match POS order.
11. Verify invoice appears in provider portal.
12. Verify customer email delivery if enabled.
13. Verify sandbox badge cannot be removed without production credentials.

## Sellable claim after done

> Hỗ trợ phát hành và theo dõi hóa đơn điện tử qua nhà cung cấp đã cấu hình, có trạng thái rõ ràng và quy trình xử lý lỗi/điều chỉnh.

Avoid claiming direct tax compliance until legal/accounting review signs off.

---

# 2. Physical hardware certification for Vietnam shops

## Current gap

Competitors often bundle POS software with printers, drawers, tablets/POS terminals, barcode scanners, and installation support. Your software diagnostics are not enough unless customers know which device to buy.

## Concrete Vietnam solution

### 2.1 Publish a Vietnamese hardware matrix

Create `docs/deployment/HARDWARE-COMPATIBILITY.md` with this exact table structure:

| Device type | Brand/model | Connection | Driver/profile | Status | Notes |
|---|---|---|---|---|---|
| Receipt printer | Xprinter XP-Q200 / XP-58IIH or equivalent | USB/LAN | ESC/POS | Certified/Tested | Vietnamese font/cut/cash drawer pulse |
| Label printer | Xprinter XP-350B / HPRT / Godex class | USB/LAN | TSPL | Certified/Tested | Cup label size, Vietnamese accents |
| Cash drawer | RJ11 drawer connected via receipt printer | RJ11 | ESC/POS pulse | Certified/Tested | Open drawer from sale/paid-in/out |
| Barcode scanner | Honeywell/Zebra/Datalogic or low-cost USB HID scanner | USB HID | Keyboard wedge | Tested | Product lookup/import later |
| POS terminal | Windows mini-PC/tablet | Windows 10/11 | App installer | Certified/Tested | Touch, DPI, printer drivers |
| Network | Store LAN router | LAN/Wi-Fi | Static IP recommended | Tested | Kitchen printer/waiter LAN |

Use actual models only after physical test. Until then mark as `Candidate`, not `Certified`.

### 2.2 First certified bundle

Create one recommended bundle for pilot stores:

- Windows 11 mini-PC or POS terminal;
- 80mm LAN receipt printer;
- RJ11 cash drawer connected through printer;
- TSPL label printer for trà sữa cup labels;
- optional Android phone/tablet for waiter LAN;
- local router with fixed LAN IP for printers.

### 2.3 In-app setup checklist

Add `Hardware Setup` flow:

1. Select receipt printer connection: disabled, Windows printer, ESC/POS LAN, file preview.
2. Print Vietnamese test receipt: `Cà phê sữa đá - Trà đào cam sả - Tổng cộng`.
3. Test paper cut.
4. Test cash drawer pulse.
5. Select label printer connection.
6. Print cup label with Vietnamese accents and long topping list.
7. Test kitchen/bar station printer if used.
8. Save result as a support diagnostic record.

### 2.4 Pilot certification script

At each pilot store, run:

- 20 test receipts in a row;
- 20 cup labels in a row;
- one full lunch/coffee rush with at least 50 orders;
- unplug/replug printer;
- restart app and print again;
- disconnect LAN printer and verify safe error;
- close shift and export diagnostics.

## Sellable claim after done

> Có danh sách thiết bị đã kiểm thử tại Việt Nam, kèm hướng dẫn cài đặt và kiểm tra máy in/ngăn kéo tiền trong ứng dụng.

---

# 3. Installer, update, rollback, and licensing for Vietnamese SMBs

## Current gap

A small restaurant owner does not care about architecture. They care: “Cài có dễ không? Mất dữ liệu không? Đang bán có tự cập nhật làm hỏng không?”

## Concrete Vietnam solution

### 3.1 Installer requirements

For Windows desktop POS:

- app name: `Beans & Bills POS` or final Vietnamese commercial name;
- Start Menu shortcut;
- desktop shortcut optional;
- stable data folder under `%ProgramData%` or documented local app data path;
- logs path documented;
- backup folder configurable;
- installer shows version and publisher;
- signed installer before Stable release.

### 3.2 Update policy

Implement three channels:

| Channel | Audience | Rule |
|---|---|---|
| Internal | developer/team only | May break data |
| Pilot | selected customers | Backup required; rollback tested |
| Stable | paying customers | Signed, migration-tested, support-approved |

Update must be blocked if:

- payment is in progress;
- shift is closing;
- database backup failed;
- migration preview fails;
- disk space is below threshold;
- license is invalid and update server cannot verify policy.

### 3.3 Vietnamese support workflow

Add support screen fields:

- Phiên bản ứng dụng;
- Phiên bản cơ sở dữ liệu;
- Kênh cập nhật;
- Trạng thái giấy phép;
- Lần sao lưu gần nhất;
- Đường dẫn dữ liệu;
- Mã lỗi/correlation ID;
- Nút xuất gói hỗ trợ đã che thông tin nhạy cảm.

### 3.4 Clean-machine test checklist

Run on a fresh Windows profile:

1. Install app.
2. Create admin.
3. Import/create menu.
4. Configure printer preview.
5. Create paid order.
6. Backup.
7. Upgrade to next version.
8. Verify old order/menu/report still exists.
9. Attempt update during payment and verify blocked.
10. Roll back to previous allowed version if policy supports it.
11. Uninstall and verify data retention behavior matches documentation.

## Sellable claim after done

> Cập nhật an toàn: trước khi nâng cấp hệ thống tự kiểm tra sao lưu, ca bán, thanh toán đang xử lý và khả năng khôi phục.

---

# 4. Payment and delivery integrations for Vietnam

## Current gap

Vietnam F&B customers expect QR/bank transfer confirmation, e-wallet/card support, and delivery app operations. Large competitors talk about Sapo Pay, QR, GrabFood/ShopeeFood, etc.

## Concrete Vietnam solution

### 4.1 Payment priority for Vietnam

Implement in this order:

1. **Bank transfer QR / VietQR reconciliation**
   - Most practical for small shops.
   - Match by exact VND amount and reference/order code.

2. **SePay or bank transaction webhook/polling**
   - Use provider statement as source of truth.
   - Never mark paid just because cashier says customer showed screenshot unless manual approval is explicitly recorded.

3. **Card / EDC manual tracking**
   - If no certified EDC integration, support manual card record with terminal batch/reference number.

4. **Momo/ZaloPay/VNPay**
   - Add only after official merchant integration, refund semantics, and reconciliation are clear.

### 4.2 QR payment UX

At checkout show:

- total amount;
- QR code;
- order reference content, e.g. `BB12345`;
- waiting state: `Đang chờ chuyển khoản`;
- matched state: `Đã nhận đúng số tiền`;
- mismatch state: `Nhận sai số tiền / sai nội dung`;
- timeout state: `Chưa xác nhận được giao dịch`;
- manager override action with reason.

### 4.3 Reconciliation exception queue

Create `/payment-reconciliation` buckets:

| Bucket | Example | Action |
|---|---|---|
| Exact match | 85,000 VND + correct reference | Commit paid order |
| Amount mismatch | Customer transferred 80,000 for 85,000 bill | collect remainder / refund / manager decision |
| Reference mismatch | Correct amount but wrong note | manually match with audit |
| Duplicate transaction | Same provider transaction ID reused | reject duplicate |
| Late transaction | Customer paid after timeout/cancel | manager reconciliation |
| Provider outage | Cannot poll provider | order remains pending/unknown |

### 4.4 Delivery app strategy

Official APIs are not always available to small vendors. Use staged implementation:

**Phase 1 — manual online order queue**
- Staff enters GrabFood/ShopeeFood order manually.
- Mark source channel.
- External payment is recorded separately from POS payment.
- Kitchen receives ticket.
- Reports show online channel revenue separately.

**Phase 2 — CSV/import bridge**
- Import daily provider order file if available.
- Reconcile provider order IDs against POS orders.

**Phase 3 — official API**
- Only after contract/API access.
- Must support idempotent provider order ID, cancellation, item mapping, unavailable item handling.

### 4.5 Required delivery fields

- provider: GrabFood, ShopeeFood, BeFood, manual, other;
- provider order ID;
- customer display name or masked ID;
- external paid amount;
- commission/fee if available;
- menu item mapping status;
- kitchen status;
- cancellation reason;
- settlement status.

## Sellable claim after done

> Đối soát chuyển khoản/QR theo đúng số tiền và mã đơn; đơn online được tách nguồn doanh thu và không làm rối sổ quỹ tại quầy.

---

# 5. CRM and marketing automation for Vietnamese cafés/trà sữa

## Current gap

Competitors mention customer care, voucher, loyalty, Zalo/SMS, segmentation. Your current loyalty/promotions are strong but need shop-owner marketing workflows.

## Concrete Vietnam solution

### 5.1 Start with practical owner segments

Add `Customers → Segments`:

- Khách mới trong 30 ngày;
- Khách quay lại;
- Khách chưa quay lại 30/60/90 ngày;
- Top khách theo doanh thu;
- Sinh nhật trong tháng;
- Khách thích nhóm sản phẩm: coffee, trà sữa, bánh, combo lunch;
- Khách có điểm sắp hết hạn;
- Khách từng dùng coupon nhưng chưa quay lại.

### 5.2 Campaign types

Add simple campaign builder:

1. **Birthday voucher**
   - Target: birthday this month.
   - Coupon: fixed amount or percent.

2. **Win-back voucher**
   - Target: no purchase in 45/60 days.
   - Coupon: time-limited.

3. **Top customer thank-you**
   - Target: top spenders.
   - Coupon or free topping.

4. **Slow-hour promotion**
   - Target: all customers or members.
   - Valid only 14:00–17:00.

5. **New product launch**
   - Target: customers who bought similar category.

### 5.3 Zalo/SMS path

Do not integrate outbound messaging until consent exists. Add first:

- consent checkbox: `Đồng ý nhận ưu đãi qua điện thoại/Zalo/SMS`;
- opt-out flag;
- last consent update timestamp;
- export audit.

Then support:

- CSV export for Zalo OA/manual upload;
- later provider integration.

### 5.4 Campaign ROI report

For each campaign show:

- number of customers targeted;
- number of coupons issued;
- redeemed count;
- revenue from redeemed orders;
- discount cost;
- gross margin if recipe costs available;
- repeat purchase after campaign.

## Sellable claim after done

> Chủ quán tạo nhóm khách, phát mã ưu đãi và đo doanh thu đổi mã mà không cần công cụ marketing phức tạp.

---

# 6. Multi-branch operations for Vietnam small chains

## Current gap

iPOS/Sapo/KiotViet-style competitors appeal to chains with centralized reporting, branch comparison, catalog/pricing control, and remote owner dashboard.

## Concrete Vietnam solution

### 6.1 Target only 2–5 branch operators first

Do not chase enterprise chains. Target:

- 2–5 coffee shops;
- trà sữa kiosks;
- small restaurant groups;
- owner operates across multiple districts.

### 6.2 Multi-branch roadmap

**Phase 1 — owner read-only cloud dashboard**
- Today sales by branch;
- yesterday/week/month comparison;
- top products by branch;
- payment method mix;
- open shift status;
- last sync time;
- branch offline warning.

**Phase 2 — central reports**
- consolidated revenue;
- branch ranking;
- cashier performance;
- inventory alert summary;
- refund/void exception summary.

**Phase 3 — central catalog and price publish**
- create catalog version centrally;
- preview branch impact;
- schedule effective time;
- branch receives update when online;
- rollback to previous catalog version.

**Phase 4 — central policy**
- role templates;
- discount approval limits;
- price override rules;
- backup compliance status.

### 6.3 Must preserve offline-first branch POS

Rules:

- branch can sell if cloud is down;
- branch keeps local database authoritative for sales;
- cloud projections are read-only until central publish is explicitly designed;
- central catalog changes must be versioned and auditable;
- owner dashboard must show stale data clearly.

## Sellable claim after done

> Chủ chuỗi nhỏ xem doanh thu từng chi nhánh từ xa, nhưng từng cửa hàng vẫn bán bình thường khi mất mạng.

---

# 7. Accounting and tax ecosystem

## Current gap

Vietnam shop owners often ask: “Cuối tháng gửi kế toán cái gì?” MISA/Sapo are strong here. Your product needs accountant-ready outputs.

## Concrete Vietnam solution

### 7.1 Monthly accountant pack

Add `Reports → Xuất gói kế toán tháng` producing a ZIP:

1. `daily-sales-summary.csv`
   - date, gross sales, discounts, refunds, net sales, VAT, order count.

2. `payment-method-summary.csv`
   - cash, bank transfer/QR, card, wallet, external delivery payment.

3. `vat-summary.csv`
   - VAT rate, taxable amount, VAT amount, total.

4. `cash-ledger.csv`
   - opening cash, sales cash, change, paid-in, paid-out, refunds, expected close, actual close, variance.

5. `corrections-ledger.csv`
   - voids, full refunds, partial refunds, reason, approver, timestamp.

6. `einvoice-status.csv`
   - order ID, invoice status, invoice reference, issued/corrected/replaced state.

7. `inventory-valuation.csv`
   - if inventory enabled: ingredient, opening, received, used, adjusted, closing, average cost.

8. `readme-accountant.md`
   - explains which file to use and known limitations.

### 7.2 Reconciliation rules

Add report checks:

- net sales = gross sales - discounts - refunds/voids;
- payment total = net sales unless unpaid/external channels are separated;
- cash expected = opening + cash sales + paid-in - change - cash refunds - paid-out;
- invoice issued total should equal invoiced paid order total;
- inventory cost report only valid when all sold products have recipe snapshots.

### 7.3 Vietnamese wording

Use labels owners/accountants understand:

- Doanh thu gộp;
- Chiết khấu;
- Hủy đơn;
- Hoàn tiền;
- Doanh thu thuần;
- Tiền mặt;
- Chuyển khoản/QR;
- Chênh lệch két;
- Hóa đơn đã phát hành;
- Hóa đơn cần xử lý;
- Giá vốn tạm tính.

## Sellable claim after done

> Cuối tháng xuất một gói báo cáo cho kế toán: doanh thu, phương thức thanh toán, VAT, sổ quỹ, hoàn/hủy và trạng thái hóa đơn.

---

# 8. Mobile waiter and staff-device polish

## Current gap

Competitors market PDA/tablet ordering and QR ordering as speed features. Your LAN waiter exists but needs a commercial-grade setup and usage story.

## Concrete Vietnam solution

### 8.1 Waiter setup flow

Add `Self Orders / Waiter LAN → Thiết lập nhân viên gọi món`:

1. Enable waiter LAN.
2. Show local network URL and QR pairing code.
3. Manager selects employee.
4. Waiter scans QR on phone/tablet.
5. Device appears in active devices list.
6. Manager can revoke device.
7. Test order button sends sample item to POS/kitchen.

### 8.2 Waiter ordering UI for Vietnamese service

Optimize for fast table service:

- table-first flow;
- large category buttons;
- search item by Vietnamese name without accents if possible;
- favorites/recent items;
- quick quantity +/-;
- common notes: `ít đá`, `ít ngọt`, `không hành`, `mang về`, `làm trước`;
- modifier shortcuts for toppings/options;
- send-to-kitchen confirmation;
- clear sync status: `Đã gửi`, `Đang gửi lại`, `Mất kết nối`.

### 8.3 Device/security controls

Add manager screen:

- device name;
- employee;
- paired time;
- last active;
- IP/device fingerprint;
- current role;
- revoke one device;
- revoke all devices;
- audit trail of orders sent by device.

### 8.4 Recommended device policy

For pilots:

- Android phone/tablet on same LAN;
- no public internet exposure;
- WPA2/WPA3 store Wi-Fi;
- separate guest Wi-Fi from POS network if possible;
- manager rotates pairing if staff leaves.

## Sellable claim after done

> Nhân viên phục vụ dùng điện thoại trong cùng mạng quán để gọi món vào bill/bếp, chủ quán có thể thu hồi thiết bị ngay khi đổi ca hoặc nghỉ việc.

---

# 9. Customer success and onboarding assets

## Current gap

Large vendors win because setup feels safe. You need a concrete implementation path for a Vietnamese shop owner, not just documentation.

## Concrete Vietnam solution

### 9.1 60-minute go-live plan

Create a one-page implementer checklist:

**0–10 minutes — system setup**
- install app;
- create owner/admin;
- set backup folder;
- choose business type: café, trà sữa, quán ăn, restaurant.

**10–25 minutes — menu setup**
- import starter template or CSV;
- create categories;
- create top 20 products;
- add toppings/options for drinks;
- set VAT/service charge if needed.

**25–35 minutes — table/kitchen/hardware**
- create areas/tables;
- configure kitchen/bar station;
- test receipt printer;
- test label printer;
- test cash drawer.

**35–45 minutes — staff and shift**
- create cashier/waiter/kitchen accounts;
- configure shifts;
- open test shift.

**45–55 minutes — test sale**
- create dine-in bill;
- send kitchen ticket;
- print cup label;
- checkout cash;
- checkout QR/manual payment;
- refund test order.

**55–60 minutes — owner handoff**
- close shift;
- view daily report;
- export backup;
- show support diagnostics.

### 9.2 Starter templates

Ship sample templates:

1. **Café nhỏ**
   - Cà phê đen, cà phê sữa, bạc xỉu, trà đào, nước suối;
   - sizes S/M/L;
   - options: ít đường, ít đá.

2. **Trà sữa**
   - milk tea base;
   - toppings: trân châu, pudding, thạch;
   - sugar/ice levels;
   - cup label enabled.

3. **Quán ăn**
   - cơm, bún, phở, món thêm;
   - kitchen station;
   - tables enabled.

4. **Quick service / takeaway**
   - no tables;
   - pay-first flow;
   - kitchen/cup label optional.

### 9.3 Training mode

Add `Training mode`:

- clearly watermarked;
- uses sample data;
- payments do not affect real ledger;
- printouts say `Đào tạo - không thu tiền`;
- reset training data button.

### 9.4 Role-based guides

Create Vietnamese quick cards:

- cashier: open shift, sell, checkout, handle unknown QR payment, close shift;
- waiter: create bill, add item, send kitchen, transfer/merge/split bill;
- kitchen/bar: receive ticket, mark ready, reprint;
- owner: reports, users, backup, promotions, inventory;
- accountant: monthly pack, invoice status, cash ledger.

## Sellable claim after done

> Quán mới có thể lên menu, cấu hình máy in, tạo nhân viên, chạy đơn thử và đóng ca mẫu trong khoảng 60 phút.

---

# 10. Brand trust and social proof in Vietnam

## Current gap

KiotViet/Sapo/MISA/iPOS have market trust, case studies, sales teams, and support channels. You need proof that is believable locally.

## Concrete Vietnam solution

### 10.1 Pilot design

Run 3–5 pilots, each from a different common model:

1. café small counter-sale;
2. trà sữa with toppings/cup labels;
3. quán ăn with tables/kitchen;
4. restaurant with reservations/open bills;
5. 2-branch mini-chain if possible.

### 10.2 What to measure in each pilot

Collect before/after evidence:

- number of orders per day;
- peak-hour orders per hour;
- checkout time;
- number of payment exceptions;
- refund/void count;
- close-shift variance;
- printer failures;
- app restarts/crash recovery events;
- owner satisfaction quote;
- staff training time;
- support tickets during first week.

### 10.3 Case study template

Each case study should include:

- store type and district/province if customer allows;
- old workflow pain;
- installation time;
- hardware used;
- features used;
- measurable result;
- one concrete incident handled safely, e.g. lost internet, QR delay, printer disconnect;
- customer quote;
- limitations honestly disclosed.

### 10.4 Trust assets to publish

Create public or sales-deck assets:

- hardware compatibility matrix;
- release evidence summary;
- security/privacy statement;
- backup/restore explanation;
- “What happens if internet is down?” page;
- “What happens if customer transferred but POS has not confirmed?” page;
- pricing page with pilot onboarding package;
- support SLA options.

## Sellable claim after done

> Đã chạy pilot tại các mô hình quán Việt Nam thực tế, có bằng chứng vận hành giờ cao điểm, thiết bị, sao lưu và xử lý sự cố thanh toán.

---

# 11. Competitive feature table — concrete Vietnam focus

| Area | KiotViet/Sapo/MISA/iPOS likely strength | Your required counter-move |
|---|---|---|
| Brand trust | Known names, large customer base | 3–5 public/private pilot references with measured proof |
| Tax/e-invoice | Strong tax narrative | One certified provider, legal workflow dashboard, accountant pack |
| Hardware | Sales/support bundles | Certified low-cost Vietnamese hardware matrix and reseller bundle |
| Payment | QR/wallet/payment products | Exact-match VietQR/bank reconciliation and exception queue |
| Delivery | FoodApp/online channel messaging | Manual queue → import bridge → official API when available |
| CRM | Zalo/SMS/voucher/member care | Segments, coupon campaigns, ROI, consent/opt-out first |
| Chain | Multi-branch management | 2–5 branch read-only dashboard while preserving offline sales |
| Setup | Sales team/onboarding | 60-minute go-live script, templates, training mode |
| Reports | Owner/accounting reports | Monthly accountant ZIP and reconciliation checks |
| Reliability | Assumed SaaS reliability | Make offline/crash/payment safety visible and measurable |

---

# 12. Exact 30/60/90-day execution plan

## Next 30 days — make pilot sellable

1. Create Vietnamese landing/demo message around offline and payment safety.
2. Build guided onboarding checklist in app or as a companion document.
3. Create four starter menu templates: café, trà sữa, quán ăn, quick service.
4. Draft hardware compatibility matrix with Candidate/Tested/Certified statuses.
5. Select first receipt printer and label printer to physically test.
6. Define production e-invoice provider certification checklist.
7. Add or polish payment exception queue copy for VietQR/bank transfer.
8. Prepare pilot agreement listing limitations: e-invoice, hardware, integrations, support hours.

## Next 60 days — prove operational reliability

1. Complete clean-machine installer/upgrade/rollback test.
2. Run one full-shift pilot with real orders.
3. Certify first hardware bundle.
4. Produce first monthly accountant export pack.
5. Improve waiter LAN setup and active-device revocation screen.
6. Add CRM customer segments and coupon campaign export.
7. Record support issues and convert them into onboarding fixes.

## Next 90 days — prove market repeatability

1. Complete 3 pilot stores.
2. Publish or privately package case studies.
3. Complete production payment reconciliation proof.
4. Complete real e-invoice tenant evidence or clearly separate as paid add-on not GA core.
5. Start two-branch read-only dashboard pilot.
6. Sign one hardware reseller/installer partner.
7. Prepare sales demo script against KiotViet/Sapo/MISA/iPOS objections.

---

# 13. Sales objection handling

## Objection: “KiotViet/Sapo/MISA is more famous.”

Answer:

> Đúng, họ là nền tảng lớn. Beans & Bills phù hợp nếu quán cần bán ổn định tại quầy kể cả khi mạng hoặc xác nhận chuyển khoản gặp sự cố. Chúng tôi tập trung vào an toàn đơn hàng, ca bán, bill đang mở, bếp/bar và sao lưu dữ liệu cho mô hình FnB nhỏ.

## Objection: “Có hóa đơn điện tử chưa?”

Answer before certification:

> Hiện hệ thống có luồng quản lý hóa đơn và trạng thái xử lý, nhưng phát hành hóa đơn điện tử production phụ thuộc nhà cung cấp đã cấu hình và chứng nhận tenant. Với pilot, chúng tôi ghi rõ chế độ sandbox/production để không nhầm với hóa đơn pháp lý.

Answer after certification:

> Có, qua nhà cung cấp đã cấu hình. Hệ thống theo dõi phát hành, lỗi, tải PDF/XML và xử lý điều chỉnh/thay thế theo quy trình đã kiểm thử.

## Objection: “Mất mạng có bán được không?”

Answer:

> Có. Bán hàng tại quầy, bill, bếp, ca bán và sao lưu cục bộ được thiết kế offline-first. Những chức năng cần nhà cung cấp bên ngoài như xác nhận chuyển khoản hoặc cloud dashboard sẽ hiển thị trạng thái chờ/không xác định thay vì tự đánh dấu sai.

## Objection: “Nếu khách chuyển khoản rồi nhưng POS chưa báo thì sao?”

Answer:

> Đơn sẽ vào trạng thái chờ/không xác định. Khi giao dịch khớp đúng số tiền và mã đơn, hệ thống mới ghi nhận thanh toán. Nếu sai nội dung, sai số tiền hoặc giao dịch đến muộn, quản lý xử lý trong màn hình đối soát với lý do và nhật ký rõ ràng.

## Objection: “Có hỗ trợ máy in của tôi không?”

Answer:

> Chúng tôi có danh sách thiết bị đã kiểm thử. Nếu thiết bị chưa có trong danh sách, có thể chạy bài test: in bill tiếng Việt, cắt giấy, mở két, in tem ly, mất/kết nối lại. Kết quả sẽ được lưu vào gói hỗ trợ.

---

# 14. Product requirements generated from this analysis

## Must build before broader GA

1. Production e-invoice certification evidence for one provider.
2. Hardware compatibility matrix with at least one certified bundle.
3. Clean-machine installer/update/rollback evidence.
4. Guided onboarding checklist and starter templates.
5. Monthly accountant export ZIP.
6. Payment reconciliation exception queue polished for VietQR/bank transfer.
7. Pilot case study evidence template.

## Should build after first pilots

1. CRM segments and coupon campaign ROI.
2. Waiter LAN guided pairing and device management polish.
3. Two-branch read-only cloud dashboard pilot.
4. Delivery manual queue/import bridge improvements.
5. Reseller/installer partner toolkit.

## Defer until traction exists

1. Full native mobile app.
2. Full enterprise chain central administration.
3. Multiple e-invoice providers.
4. Multiple wallet/card official integrations.
5. Advanced marketing automation beyond consented campaign export.

---

# Final strategic recommendation

Win Vietnam by being concrete where large vendors are generic:

- name the hardware that works;
- show exactly what happens when QR payment is delayed;
- show exact backup/restore proof;
- show exact invoice state and legal limitation;
- show exact setup steps for a café/trà sữa/quán ăn;
- show exact pilot evidence from real shops.

The product should become the safest choice for Vietnamese small F&B operators who fear operational chaos more than they desire a huge SaaS ecosystem.
