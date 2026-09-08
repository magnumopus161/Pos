# US-26 — Nhập dữ liệu và onboarding cửa hàng

**Status:** Done  
**Completed:** 2026-09-08

## Phạm vi đã hoàn tất

- CSV template version 1 có metadata `#beans-and-bills-import,1,<module>`, UTF-8, parser hỗ trợ quoted field/newline, giới hạn 10 MB và 10.000 dòng.
- Hỗ trợ các module bắt buộc: danh mục, món, option group/value, khách hàng, nguyên liệu, tồn đầu kỳ và nhà cung cấp.
- Module kho/nhà cung cấp chỉ import khi feature tương ứng được bật.
- Preview/dry-run hiển thị hành động và lỗi từng dòng; không ghi dữ liệu.
- Validation kiểm tra header, template version/module, stable key, dữ liệu định danh trùng trong file, kiểu boolean/số VND/ngày, liên kết category/ingredient và các ràng buộc module.
- Duplicate policy explicit: Reject, Skip hoặc Update theo stable key. Stable key được ánh xạ bền vững tới entity ID.
- Fingerprint khóa file, module, policy, action và trạng thái entity tại thời điểm preview; file hoặc dữ liệu thay đổi phải preview lại.
- Commit toàn batch chạy trong một SQLite transaction. Fault injection giữa các dòng xác nhận không commit một phần.
- Mỗi batch lưu file hash, module, policy, số lượng create/update/skip, actor, thời gian, mutation before/after và trạng thái rollback.
- Rollback khôi phục bản ghi update hoặc xóa bản ghi create trong một transaction; bị chặn khi có batch mới hơn, order, product, option assignment, recipe hoặc movement kho phụ thuộc. Batch bị chặn có thể thử lại sau khi dependency hợp lệ được xử lý.
- Checklist go-live bằng tiếng Việt kiểm tra seller/VAT, payment, máy in thật, backup thành công/điểm đến, full administrator, menu mẫu và kho/tồn đầu kỳ khi module kho bật.
- Xác nhận go-live chỉ khả dụng khi mọi mục bắt buộc đạt và lưu actor/timestamp/snapshot checklist.
- UI `/data-onboarding` dùng component `Unpoly.Blazor.Shadcn`, có trạng thái empty/error/loading, template download, file upload, preview, commit, checklist, batch history và rollback.
- Permission `DataImportManage` và migration `20260908-add-data-import-permission` chỉ cấp bổ sung cho vai trò full administrator trước migration.

## Quy tắc vận hành

1. Tải template đúng module và giữ nguyên metadata/version/header.
2. Import danh mục trước món; import nguyên liệu trước tồn đầu kỳ.
3. Luôn chạy Preview / dry-run và xử lý toàn bộ lỗi trước commit.
4. Chọn duplicate policy có chủ đích; Update chỉ dùng stable key đã quản lý.
5. Không sửa SQLite trực tiếp. Dùng batch history để rollback.
6. Tạo backup thành công và hoàn tất checklist trước khi xác nhận go-live.

## Bằng chứng tự động

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore`: **261/261 passed**.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore`: **77/77 passed**.
- `dotnet build src/Pos.App/Pos.App.csproj --no-restore`: **0 warning, 0 error**.
- `dotnet build tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore`: **0 warning, 0 error**.
- `WebViewDataOnboardingTests`: **2/2 passed** trên code cuối, không skip (`us26-data-onboarding-final.trx`). Nhóm onboarding + navigation cũng passed **7/7** (`us26-onboarding-navigation-final.trx`).
- Core regressions gồm parser/version, dry-run, mọi module, stable reference, Reject/Skip/Update, changed-preview fingerprint, disabled modules, atomic fault rollback, dependency-blocked rollback, dedicated authorization, permission migration và checklist blocker.

Full WebView suite không chạy vì thay đổi giới hạn ở import/onboarding, permission và navigation; focused WebView đã bao phủ upload thật, preview, atomic commit, restart persistence, rollback, invalid-row blocking, checklist và route/icon navigation. Full suite được dành cho release validation theo chính sách dự án.
