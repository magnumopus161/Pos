# Kế hoạch đợt sản phẩm tiếp theo và đóng khoảng trống sign-off

**Trạng thái:** In progress — M0 hoàn tất; M1 phần tự động hoàn tất nhưng live UAT bị chặn; M2 phần kỹ thuật hoàn tất, chờ independent dry-run; M3–M6 phần kỹ thuật hoàn tất; manual/external sign-off còn mở
**Ngày lập:** 2026-09-22
**Baseline commit:** `fcfcfd95704e32bb15a4411ba878687c33776c34`
**Owner đề xuất:** Product/Engineering
**Phạm vi sản phẩm:** POS F&B offline-first, local SQLite; không bổ sung vendor cloud hoặc realtime multi-branch sync.

> Tài liệu này không phải bằng chứng PASS. Manual UAT, thiết bị vật lý, production provider, clean-machine và release approval phải do người có quyền thực hiện và ký trên đúng release candidate sạch.

## 1. Mục tiêu đã chọn

Triển khai theo thứ tự phụ thuộc:

1. **PayOS production readiness và live merchant UAT**.
2. **First-run setup wizard và nhập menu bằng file**.
3. **Recipe costing và tự động trừ kho**.
4. **Manager override và chấm công nhân viên**.
5. **Offline branch report pack**.
6. Song song, đóng các khoảng trống evidence/sign-off của US04, US19, US20, US21, US22, US25, US30, US33 và US34.

## 1.1. Tiến độ thực hiện

- **2026-09-22 — M0:** documentation/release quality preflight đạt 15/15; documentation gate đạt 33 guides/34 environment keys; US19/20/21 real-WebView preflight đạt 6/6.
- **2026-09-22 — M1 slice 1:** đóng sáu lỗi design/page-quality PayOS hiện hành. `QrCode` giờ đánh dấu canvas/ảnh fallback do qrcodejs tạo là decorative và thêm `alt=""`; TitleBarKit kế thừa font của host thay vì ép `system-ui`. Rerun hiện tại `TestResults/next-wave-m1-us25-quality-final-20260922.trx` đạt **7/7**, 0 failed/skipped ở hai trạng thái QR và bốn viewport `/payment-reconciliation` cùng case liên quan.
- **M1 live UAT:** vẫn chờ merchant/bank access và independent approver; chưa đổi các case manual US25 sang PASS.
- **2026-09-22 — M2 kỹ thuật:** thêm wizard `/store-setup` tám bước, lưu tiến độ trong SQLite, hướng first-admin qua login/open-shift tới wizard, cho phép vào bán hàng không bị khóa, và giữ CSV v1 làm contract import canonical. Core onboarding đạt **10/10**; full real-WebView onboarding đạt **5/5** (`TestResults/next-wave-m2-onboarding-final4-20260922.trx`); fresh-profile first-run đạt **1/1** (`TestResults/next-wave-m2-first-run-final5-20260922.trx`). XLSX không nằm trong slice này; clean-profile dry-run bởi tester độc lập vẫn chờ nên chưa phải GA sign-off.
- **2026-09-22 — M3 kỹ thuật:** gap audit xác nhận sale snapshot/idempotency, moving average và correction reversal hiện hữu; bổ sung chặn nguyên liệu inactive ở cả SQLite/in-memory, combo dùng đúng product/variant recipe, atomic preflight cho in-memory, và phân biệt cost `0` đã biết với thiếu cost trong gross margin. `InventoryTests` đạt **17/17** (`TestResults/next-wave-m3-inventory-gap-audit-final-20260922.trx`), correction/crash Core đạt **14/14** (`TestResults/next-wave-m3-corrections-core-20260922.trx`), và ba real-WebView recipe sale/variant/restart đạt **3/3** (`TestResults/next-wave-m3-recipe-webview-final-20260922.trx`). Recipe quantity luôn dùng trực tiếp đơn vị canonical của nguyên liệu; chưa có conversion table giữa `kg↔g` hoặc `l↔ml`, nên operator phải chuẩn hóa unit trước import/recipe.
- **2026-09-22 — M5 kỹ thuật:** audit xác nhận US-29 hiện đã có attendance tách cashier session, break, overnight schedule, reasoned/versioned correction, atomic swap, audit, retention, permissioned CSV và order/revenue attribution. Core workforce/scheduler đạt **12/12** (`TestResults/next-wave-m5-workforce-core-20260922.trx`), lifecycle/restart UI đạt **1/1** (`TestResults/next-wave-m5-workforce-webview-20260922.trx`), và workforce access/toggle/surface selection đạt **6/6** (`TestResults/next-wave-m5-workforce-access-final-20260922.trx`). Không thêm payroll calculation; manual release UAT vẫn riêng.
- **2026-09-22 — M4 kỹ thuật:** cashier có thể khởi tạo price/stock override nhưng không tự duyệt; manager credential được kiểm tra one-time bằng permission tương ứng, mật khẩu được xóa khỏi UI và không persist. Price snapshot cùng durable audit lưu requester/approver/reason/giá trước-sau; stock snapshot áp đúng product/combo và số lượng hiện tại, khóa tăng số lượng trên dòng đã duyệt, movement/audit lưu requester/approver/order/reason. Checkout SQLite và in-memory còn kiểm lại mỗi dòng tiêu thụ nguyên liệu thiếu tồn trong transaction, kể cả khi toggle cho tồn âm bật; thiếu approval phù hợp bị từ chối thay vì tạo paid order. Core pricing+inventory+correction/recovery đạt **48/48** (`tests/Pos.Core.Tests/TestResults/next-wave-m4-checkout-core-final.trx`), App design/accessibility **35/35**, price WebView **1/1** (`next-wave-m4-price-webview-final-20260922.trx`) và stock/restart WebView **1/1** (`tests/Pos.E2E.Tests/TestResults/next-wave-m4-checkout-stock-webview.trx`). US11-01/03/06/07 được chỉ định automated-only cho hành vi local synthetic sau E2E mở rộng **6/6** (`tests/Pos.E2E.Tests/TestResults/us11-expanded-final.trx`) kiểm paid sale/ngưỡng, hard/soft block, warning off/on, cashier approval sai/đúng, manager duyệt trực tiếp, audit và restart; bằng chứng manual cũ không được khôi phục. Independent clean-machine/rollout và release approval ở US20/22/30 vẫn còn mở.
- **2026-09-22 — M6 kỹ thuật:** `.posreport` được ghi qua file tạm rồi move hoàn chỉnh; bắt buộc định danh tổ chức; aggregation bỏ qua export ID hoặc re-export cùng branch/period, từ chối kỳ chồng lấn cùng branch và file khác tổ chức. Core branch report đạt **7/7** (`TestResults/next-wave-m6-branch-core-final-20260922.trx`) và real-WebView export/tamper/duplicate/restart đạt **1/1** (`TestResults/next-wave-m6-branch-webview-final-20260922.trx`). Pack dùng SHA-256 để phát hiện thay đổi, không phải chữ ký số; aggregation không lưu lịch sử import và không phát hiện branch thiếu file, nên independent two-branch dry-run vẫn cần trước GA.
- **Submodule handoff:** Unpoly commit local `f439679`; TitleBarKit commit local `58cb6dd` (bao gồm teardown fix trước đó `3ea4e1b`). Hai commit phải được push lên upstream trước khi chia sẻ parent pointer.

## 2. Nguyên tắc thực hiện

- Không thay manual UAT bằng unit/component/WebView E2E.
- Không ghi `PASS` nếu chưa có tester, thời gian, candidate commit, môi trường và artifact đã redaction.
- Thay đổi code/config/route/shared UI phải cập nhật manual guide, operator guide, configuration, deployment/runbook và feature matrix trong cùng thay đổi.
- Mỗi migration SQLite phải idempotent và có test nâng cấp từ schema cũ.
- Payment/order đã commit là immutable; correction dùng ledger/reversal.
- Mọi thao tác nhạy cảm phải có permission, actor, approver, reason, timestamp và audit.
- Giữ quầy bán hàng hoạt động local khi provider hoặc mạng ngoài unavailable.

## 3. Workstream A — PayOS production readiness

### Deliverables

- Production preflight hiển thị merchant configuration hợp lệ mà không lộ secret.
- Guided low-value UAT: tạo QR, thanh toán thật, signed status/callback, exact amount/reference, checkout unlock, reconciliation.
- Pending/Unknown recovery không cho thu lại hoặc ghi paid hai lần.
- Merchant/bank/provider portal đối chiếu với local payment và report cuối ngày.
- Runbook revoke/replace credential, provider outage, mismatch, duplicate và missing transaction.

### Acceptance gates

- Existing deterministic Core/WebView suites vẫn pass.
- Một tester được phê duyệt chạy US25-01/02/03/05/06 với merchant test/production-approved account.
- Evidence không chứa Client ID đầy đủ, API/checksum key, buyer PII hoặc internal endpoint.
- Không đổi US25 sang manual PASS trước khi có bank settlement và reconciliation artifact.

### Ước lượng

- Engineering hardening: 2–4 ngày nếu không phát hiện provider-contract gap.
- Live UAT: 0.5–1 ngày, phụ thuộc merchant/bank access và approver.

## 4. Workstream B — First-run setup wizard và data import

### Scope

- Wizard resumable: store identity → admin/roles → tax/service charge → payment → printer → backup → import → go-live summary.
- Không ép cấu hình module không được cấp license hoặc đang disabled.
- Import ưu tiên **versioned CSV** theo contract US26; XLSX chỉ thêm nếu có thư viện/format contract rõ, không thay CSV canonical.
- Category, product, option, customer, ingredient, opening stock và supplier theo module bật.
- Preview/dry-run, row-local validation, explicit duplicate policy, atomic commit và rollback theo batch khi chưa có downstream dependency.

### Technical slices

1. `OnboardingState` và migration/persistence.
2. First-run route guard không khóa sales sau khi setup hoàn tất.
3. Shared import parser + validation report.
4. Catalog import trước; inventory/customer sau.
5. Rollback/audit và restart recovery.
6. Vietnamese operator/deployment documentation.

### Acceptance gates

- Fresh profile hoàn tất wizard và restart không chạy lại ngoài ý muốn.
- Invalid row không tạo partial mutation.
- Duplicate reject/skip/update cho kết quả deterministic.
- Import retry không nhân đôi dữ liệu.
- Clean-machine independent dry-run bắt buộc trước GA.

### Ước lượng

- 8–12 ngày, chia thành catalog wizard và extended import.

## 5. Workstream C — Recipe costing và tự động trừ kho

> US08–US11 đã có nền tảng và test hiện hữu. Bắt đầu bằng gap audit; không viết lại model nếu contract hiện tại đã đáp ứng.

### Scope

- Recipe snapshot cho product và option/topping tại thời điểm order commit.
- Paid order tạo stock movement idempotent.
- Partial/full refund hoặc void tạo reversal tương ứng, không xóa movement gốc.
- Moving-average cost nhất quán với purchase receipt.
- Cost/serving, gross margin và cảnh báo thiếu dữ liệu cost.
- Soft warning hoặc hard block theo setting; manager override thuộc Workstream D.

### Required edge cases

- Option/topping, combo, split/merge bill, quantity > 1.
- Recipe đổi sau khi bán.
- Partial refund, full refund, retry và crash/restart.
- Ingredient inactive, unit conversion, insufficient/negative stock policy.

### Acceptance gates

- Ledger balance giải thích được từ purchase/adjustment/sale/reversal.
- Paid retry tạo đúng một movement set.
- Historical COGS không đổi khi catalog/recipe hiện tại thay đổi.
- Reports phân biệt missing-cost với cost bằng 0.

### Ước lượng

- Gap audit 1–2 ngày; implementation còn thiếu 5–10 ngày.

## 6. Workstream D — Manager override và workforce

### Manager override trước

- Policy theo action/threshold: refund, void, large discount, price override, stock override, cash paid-out và reopen action nếu được hỗ trợ.
- Cashier khởi tạo yêu cầu; manager xác thực bằng credential/PIN phù hợp; không lưu PIN plaintext.
- Audit lưu requester, approver, action, amount/context, reason và work session.
- Denied/expired/replayed approval không mutation.

### Workforce sau

- Clock-in/out, break, overnight shift, correction có permission/reason/audit.
- Attendance tách khỏi cashier work session.
- Báo cáo giờ làm và sales/orders trong khoảng attendance; không tự tính payroll.

### Acceptance gates

- Least privilege và direct-action denial.
- Override retry/restart không tái sử dụng approval ngoài policy.
- Overnight/break/correction deterministic.
- Employee privacy/export/retention được tài liệu hóa.

### Ước lượng

- Manager override 5–8 ngày; workforce hardening 4–7 ngày.

## 7. Workstream E — Offline branch report pack

### Contract

- Export `.bbbranchpack` dạng ZIP có manifest schema version, branch identity, period, generated-at, source app/schema, file hashes và package hash/signature strategy.
- Chứa aggregate/snapshot cần thiết: sales, payment mix, cash ledger, adjustments, inventory movement, attendance và reconciliation.
- Không chứa secret, credential, raw database hoặc customer PII không cần thiết.
- Import/consolidation phát hiện duplicate bằng branch + period + pack ID/hash.
- Append/import idempotent; correction pack tham chiếu pack trước thay vì sửa ngầm.

### UX

- Export cuối ngày/tuần với preview và destination picker.
- Consolidation screen đọc nhiều pack offline, báo missing period/duplicate/schema mismatch.
- CSV/PDF human-readable là output bổ sung, không phải canonical import contract.

### Acceptance gates

- Hai branch synthetic cùng mã order không collision.
- Tampered pack bị từ chối.
- Import lại cùng pack không double count.
- Old supported schema upgrade được test.

### Ước lượng

- Contract/prototype 3–5 ngày; export/import/report 8–12 ngày.

## 8. Sequencing và milestone

| Milestone | Nội dung | Dependency | Exit criteria |
|---|---|---|---|
| M0 | Evidence preflight và sign-off pack | Không | Automated checks current; external blockers được ghi rõ |
| M1 | PayOS production readiness | Merchant access | US25 live UAT signed hoặc ghi BLOCKED có lý do |
| M2 | Setup wizard + catalog import | Backup/restore stable | Fresh-profile and atomic-import E2E pass |
| M3 | Recipe/cost gap closure | Inventory ledger stable | Sale/reversal/COGS tests pass |
| M4 | Manager override | M3 cho stock override | Sensitive actions require audited approval |
| M5 | Workforce hardening | Stable user model | Attendance lifecycle/restart/report pass |
| M6 | Branch report pack | Stable report snapshots | Integrity/idempotency/cross-branch tests pass |
| MGA | GA sign-off | M0–M6 + P0 gates | Release gate GO with signed evidence |

Không nên chạy song song M2 và M3 nếu cả hai cùng thay catalog/import/ingredient schema. M4 có thể phát triển song song M2 nếu owner tách domain/UI files. M6 bắt đầu contract design sớm nhưng chỉ chốt schema sau M3/M5.

## 9. Kế hoạch đóng evidence/sign-off hiện tại

| Story | Việc có thể tự động hóa/chạy trong repo | Việc bắt buộc con người/bên ngoài | Điều kiện đóng |
|---|---|---|---|
| US19 | E-invoice Core/WebView sandbox, timeout/retry/idempotency, redaction | Tenant production, legal/provider issuance và correction acceptance | Provider UAT artifact + approver |
| US20 | Distribution/license tests, package/hash/manifest checks | Signed production certificate, clean-machine install/upgrade/rollback/uninstall | Independent signed rehearsal |
| US21 | Loopback/preview diagnostics, bundle redaction, bounded retry | Exact receipt/label/drawer models and physical disconnect/recovery | Compatibility matrix rows signed |
| US22 | Documentation/release gate, full non-skipped E2E, security/dependency scan | Security review, rollback, DPI/hardware, known-issue and GO approval | Candidate-specific evidence file passes gate |
| US25 | PayOS deterministic contract/WebView/reconciliation | Live merchant/bank transfer and provider portal match | US25 manual rows signed |
| US30 | DocumentationQualityTests and documentation script | Non-author dry-run, training/handover | US30 checklist signed |
| US04 | Label preview/config/boundary/reprint E2E | TSPL hardware, denied permission, disconnect/recovery, rapid click | US04-01/03/04/06 signed |
| US33 | ESC/POS loopback/reprint/idempotency E2E | Physical receipt printer and production provider behavior | US33-01 signed |
| US34 | WebView/native Win32 automation | Real mouse-border resize, DPI 100/150/200, Windows HC, screen reader | US34-01/02 manual rerun signed |

## 10. UAT session order

1. Freeze a clean candidate commit; do not use current dirty worktree as release evidence.
2. Run documentation gate and focused automated suites.
3. Build/sign immutable package and record SHA-256.
4. Independent clean-machine install and US20 rehearsal.
5. Run native Windows/DPI/accessibility US34 session.
6. Run physical receipt/label/drawer/network US04/US21/US33 session.
7. Run live PayOS US25 and e-invoice US19 sessions using approved low-value data.
8. Non-author documentation/training dry-run US30.
9. Security/known-issues/rollback review.
10. Populate `release-evidence.json`; run full release gate. Any missing applicable item remains **NO-GO**.

## 11. Inputs cần người dùng cung cấp để hoàn tất manual sign-off

- Máy/profile Windows sạch và independent tester.
- Production signing certificate và previous/current installer artifacts.
- Danh sách model/driver/firmware/connection của receipt printer, TSPL label printer và drawer.
- PayOS merchant test/approved account và tài khoản ngân hàng UAT.
- E-invoice provider tenant/sandbox-production contract và người phê duyệt pháp lý.
- Screen reader target (khuyến nghị Windows Narrator tối thiểu) và DPI displays/settings.
- Product owner, QA/security và deployment approvers.

Nếu thiếu các đầu vào này, trạng thái đúng là `NOT RUN` hoặc `BLOCKED`, không phải `PASS`.
