# Shared LAN Client bill-save validation

Owner: LAN shared-save workstream. Source review: 2026-10-07. Applicable to the current working-tree LAN Client build; no schema/configuration change. **RETEST REQUIRED; no build/test was run in this delegated change** (parent owns the serialized build queue). Library already updated safely to `bceb11b` by the parent.

## Contract and limits

The shared Client pages resolve `ISalesBillWorkspace` to `LanSalesBillWorkspace`, not `OpenBillWorkspace`. New saves send IDs, quantities, option selections, notes and manual discount intent through the durable draft protocol. Server catalogue prices, VAT, discount permissions and computed amounts replace provisional Client values. The Server assigns the persisted order code (`LAN-*` for counter drafts, the booking code for seated bookings).

Tracked unchanged bills remain read-only. One line-note, options, plain unique-product quantity, appended-product addition or non-final-line removal can be saved using the existing CAS command and durable edit-intent protocol. Persist before POST; lookup before POST; recovery is lookup-only; hydrate and compare the entire desired context/line intent before clearing. Multiple changes are refused rather than partially applied. Quantity commands do not support noted/configured/duplicate-product lines. Edited bills with discounts or booking context remain unsupported. Empty/final-line deletion requires the separate void workflow.

Customer records, combos, coupons/promotions/loyalty, contextual pricing/service charges, non-default branch, overrides, non-counter sources, incompatible channels and orphan booking context are explicitly refused. Published Server pricing/promotion/inventory policies remain unsupported by draft storage; this wiring does not make those shops compatible. Manual discount has no shared-page operator affordance yet; its provisional-money/permission proof is composition-level plus native pinned-API coverage, not a UI discount acceptance claim.

Remaining recovery limitations: unresolved drafts/edits are retained and block new work; this workspace does not provide a separate explicit same-intent resend action after a proven uncommitted request, support reset, or a cross-actor recovery UI. Generic service persistence remains an independently exposed protocol: changing the shared workspace is not hardening every `/services` method.

## Parent run selection

Fast App tests (after the parent builds):

```text
FullyQualifiedName~LanSharedBillSaveCompositionTests|FullyQualifiedName~LanSalesBillWorkspaceTests|FullyQualifiedName~LanDraftBillWorkflowTests|FullyQualifiedName~LanDraftBillDiscountTests|FullyQualifiedName~ConfiguredLanDraftStorageTests|FullyQualifiedName~LanDraftBillBookingTests|FullyQualifiedName~LanDeploymentRoleTests.Actual_lan_client_composition
```

Native opt-in: `POS_RUN_WEBVIEW_E2E=1`; fresh immutable Debug Local/Server/Client role binaries and all existing app-path environment variables per the central configuration guide. Target:

```text
TestCategory=LanSharedBillSave|TestCategory=LanDraftBill
```

Broader affected shared checkout follow-up: `LanParity`, `LanCheckoutPreparation`, `LanPendingSession`, `LanQrSettlement`. Old assertions that demand `ORD-` from a Client provisional code need updating to assert the Server's returned code. Do not use the Local build or an old Client publish as proof of this wiring.

New native shared-save tests drive actual Client product selection and `/bills` save after the Server changes price/VAT, prove unavailable products produce no bill, assert draft receipt/audit cardinality and no Client database, repeat an unchanged save and restart both processes. Native discount cases use the pinned Server API while both roles run, prove pricing and missing `DiscountApply` refusal and replay. Existing draft tests cover malformed input, permission/shift/license denial, exact-intent concurrency/replay and restart. Actual shared UI drop-response/retry and the full edit scenario matrix are still required for feature-level acceptance; do not label this feature Done from those API scenarios alone.

## Vietnamese operator retest checklist

1. Trên Client thêm món khi giá cũ đang hiển thị; đổi giá/VAT trên Server rồi lưu bill. Bill phải lấy giá/VAT Server, không giữ giá dự kiến trên Client. Kiểm tra mã bill Server, nhật ký và không phát sinh thanh toán.
2. Tắt món trước khi lưu: phải báo từ chối, không tạo bill/biên nhận. Không đổi giỏ hoặc tạo yêu cầu mới khi kết quả chưa rõ; đối soát với hỗ trợ.
3. Lưu bill không đổi hai lần, khởi động lại Server/Client: chỉ một bill, dữ liệu và số tiền giữ nguyên.
4. Sửa một ghi chú/options/số lượng dòng đơn giản hoặc thêm/xóa một dòng: kiểm tra phiên bản Server tăng một lần. Sửa đồng thời từ Client khác phải bị chặn khi phiên bản cũ.
5. Không có quyền giảm giá: Server từ chối dù Client có số tiền dự kiến. Giảm giá hợp lệ lấy số tiền tính trên Server. UI nhập giảm giá chưa có: không coi trường hợp này là manual PASS.
6. Combo/khách hàng/chính sách/đặt bàn hoặc giảm giá khi sửa/nhiều thay đổi phải được từ chối rõ, không được bỏ ngữ cảnh hoặc lưu một phần. Thử đóng ca/đăng xuất/mất mạng giữa lưu và đọc lại; giữ yêu cầu gốc, không thu tiền hoặc tạo bill mới.
7. Dọn dữ liệu thử bằng profile E2E riêng; không xóa secure intent của shop thật để làm bài test xanh.

## Deployment/support review

No new environment variable, setting, secret key, migration, backup format or installation/uninstall behavior. Publish/restart the LAN Client to activate composition; Server draft/edit APIs already exist. Preserve pending device-bound intents during update/rollback and reconcile before changing endpoint/pin. Manual US-00/01/02/25/33/34 and LAN acceptance remain RETEST REQUIRED; parent maintains central status/configuration/feature matrix. Automated results and independent operator UAT are pending.
