# Manual feature testing

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa dry-run độc lập

Thư mục [`features`](features/) chứa đúng một hướng dẫn UAT cho mỗi US-01 đến US-30. Mỗi guide dùng dữ liệu synthetic và kiểm tra happy path, invalid/boundary, disabled/unavailable, permission denial, restart/offline, failure/retry/recovery, persisted/report effects và cleanup.

## Cách chạy

1. Ghi app version, schema, commit, OS/profile và baseline dữ liệu.
2. Chọn guide theo US; kiểm tra precondition và nguồn cấu hình canonical.
3. Chạy automated filter được map với `POS_RUN_WEBVIEW_E2E=1` nếu là WebView; skipped là chưa chạy.
4. Một người không phải tác giả chạy toàn bộ manual scenarios trên profile/database sạch.
5. Điền bảng evidence, đính kèm artifact đã redaction và tạo issue cho mọi fail/blocker.
6. Không chuyển Done/Go nếu chữ ký, provider/hardware hoặc clean-machine evidence còn trống.

## Kiểm soát drift

Chạy `powershell -File scripts/test-documentation.ps1`. Gate yêu cầu đủ 30 guide, metadata/sections/scenarios, local links hợp lệ, catalog đủ literal environment keys và không có assignment secret đáng ngờ. Kết quả được lưu dưới `artifacts/documentation-gate/` và release gate thu thập thành evidence bắt buộc.

Automated coverage lịch sử và lệnh chạy nằm tại [`tests/Pos.E2E.Tests/COVERAGE.md`](../../tests/Pos.E2E.Tests/COVERAGE.md). Manual UAT không thay thế unit/component/E2E; automated tests không thay thế manual UAT, training hoặc external certification.
