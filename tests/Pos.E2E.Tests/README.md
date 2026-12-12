# Uno Platform Desktop E2E Tests

Các test trong thư mục `Uno/` khởi chạy trực tiếp ứng dụng **Pos.Uno (`net11.0-desktop`)** qua `dotnet Pos.Uno.dll --e2e-data=<thư mục tạm cô lập>` và điều khiển bằng **Windows UIAutomation**.

## Yêu cầu
- Windows desktop có session tương tác
- .NET SDK 11 (`global.json`)
- Đã build `src/Pos.Uno/Pos.Uno.csproj` cho target `net11.0-desktop`

## Chạy toàn bộ E2E cho Uno Platform

```powershell
powershell -ExecutionPolicy Bypass -File scripts/run-e2e.ps1
```

Hoặc chạy trực tiếp bằng `dotnet test`:

```powershell
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop --verbosity minimal
$env:POS_RUN_UNO_E2E = '1'
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'TestCategory=Uno' --logger 'trx;LogFileName=uno-e2e.trx'
```

Chạy theo từng nhóm chức năng:
- Xác thực & khởi tạo: `--filter 'FullyQualifiedName~UnoStartupAndAuthTests'`
- Bán hàng, giỏ hàng & thanh toán: `--filter 'FullyQualifiedName~UnoSalesCartAndCheckoutTests'`
- Điều hướng & quản lý thực đơn: `--filter 'FullyQualifiedName~UnoNavigationAndMenuTests'`
- Đơn hàng, bill mở, lịch sử, báo cáo, sổ quỹ, kết ca: `--filter 'FullyQualifiedName~UnoOrdersHistoryAndReportsTests'`
- Nghiệp vụ quản trị (khách hàng, khuyến mãi, bảng giá, bàn, bếp, đặt bàn, cài đặt...): `--filter 'FullyQualifiedName~UnoBackofficeManagementTests'`
- LAN & QR tự gọi món: `--filter 'FullyQualifiedName~UnoLanAndSelfOrderTests'`

Các test real-app chạy theo mặc định (`POS_RUN_UNO_E2E` không đặt hoặc đặt `1`/`true`); đặt `0`/`false`/`skip` để bỏ qua cho vòng lặp nhanh chỉ-chạy-unit-test (`Skipped/Ignored`, không tính là pass). Thiếu bản build `Pos.Uno` sẽ fail to — không còn xanh giả. Nếu test fail, cây UIA tại thời điểm lỗi được lưu tự động vào thư mục `uno-e2e-artifacts/` và đính kèm kết quả NUnit.
