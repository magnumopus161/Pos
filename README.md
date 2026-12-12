# ORKOI POS

Phần mềm bán hàng (POS) local-first cho quán cà phê và F&B. Xây dựng trên **.NET 11** (`global.json`: `11.0.100`, `Uno.Sdk` `7.0.22`) bằng **Uno Platform**.

## Cấu trúc

- `src/Pos.Core` — Logic nghiệp vụ thuần (tính tiền, chính sách VAT, dàn trang hóa đơn ESC/POS, ca làm việc, hợp đồng LAN, self-update). Không phụ thuộc UI.
- `src/Pos.Data` — Lưu trữ SQLite cục bộ (`sqlite-net-pcl`), migration schema, sao lưu/khôi phục và bảo vệ bí mật DPAPI.
- `src/Pos.Uno.Presentation` — Tầng presentation MVUX (`Uno.Extensions.Reactive`), điều hướng phân tách vai trò triển khai, máy chủ LAN (`Watson` HTTPS), LAN Client và dịch vụ thiết bị ngoại vi.
- `src/Pos.Uno` — Ứng dụng POS đa nền tảng Uno (`ORKOI`, id `com.orkoi.pos`) nhắm `net11.0-desktop` (Skia Desktop), `net11.0-windows10.0.19041.0` (Windows) và tùy chọn `net11.0-android` (`-p:EnablePosAndroid=true`). Chứa XAML UI, shared controls và resource tokens.
- `src/Pos.Portal.Web` — Website giới thiệu, tải bộ cài, mua gói và cấp license (`net11.0` ASP.NET Core; dùng HTML thuần trong `Html/*.html` và `wwwroot/portal.css`, tách biệt độc lập với `Pos.Core`).
- `tests/` — Gồm `Pos.Core.Tests`, `Pos.Uno.Tests`, `Pos.Portal.Web.Tests` và `Pos.E2E.Tests` (UI Automation E2E trên ứng dụng `Pos.Uno` Skia thật).
- `tools/` — Công cụ đóng gói bộ cài Windows và kiểm tra phát hành (`Pos.WindowsSetup`, `Pos.ReleaseGate`, `Pos.DocumentationGate`, `Pos.UpgradeProbe`).

Kiến trúc dồn toàn bộ logic tính toán xuống `Pos.Core` để kiểm thử nhanh không cần thiết bị, đồng thời chạy offline bằng SQLite và kết nối trực tiếp máy in nhiệt ESC/POS, ngăn kéo tiền và đồng bộ quầy LAN.

## Yêu cầu & build từ mã nguồn

> Hướng dẫn chi tiết 4 cấu hình (Windows / Android × `Local` / `LanServer` / `LanClient`), tham số dòng lệnh và cách xử lý lỗi F5 xem tại [`docs/deployment/RUN-FROM-SOURCE.md`](docs/deployment/RUN-FROM-SOURCE.md).

- Cần **.NET 11 SDK** (`11.0.100` trở lên theo `global.json`) và workload Desktop/Uno tương ứng (thêm workload Android khi build APK).
- **Không cần git submodule và không cần Node.js / Tailwind**: repo không còn thư viện ngoài hay bước build CSS bằng npm.

```bash
# 1. Windows WinAppSDK – Local (mặc định)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0

# 2. Skia Desktop – Local (phát triển nhanh & chạy E2E UI)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop

# 3. Build theo vai trò LAN (thay LanServer hoặc LanClient)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop -p:PosDeploymentRole=LanServer
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop -p:PosDeploymentRole=LanClient

# 4. Android APK (xóa src/Pos.Uno/obj trước nếu vừa build Windows)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-android -p:EnablePosAndroid=true

# 5. Chạy Portal web cục bộ
dotnet run --project src/Pos.Portal.Web/Pos.Portal.Web.csproj
```

Các vai trò hợp lệ cho `PosDeploymentRole` là `Local` (mặc định), `LanServer` (`--lan-listen=<IP>`) và `LanClient` (ghép nối qua giao diện **Kết nối máy chủ LAN** hoặc `--lan-server=... --lan-cert-sha256=...`).

## Kiểm thử

```bash
dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj
dotnet test tests/Pos.Portal.Web.Tests/Pos.Portal.Web.Tests.csproj
dotnet test tests/Pos.Uno.Tests/Pos.Uno.Tests.csproj
```

- Với E2E ứng dụng thật (`tests/Pos.E2E.Tests`, yêu cầu `POS_RUN_UNO_E2E=1` và bản build `Pos.Uno` Skia), xem hướng dẫn chạy từ thư mục harness ngoài workspace và trạng thái kiểm thử tại [`docs/testing/UNO-E2E-STATUS.md`](docs/testing/UNO-E2E-STATUS.md).

## Giao diện & tài nguyên

- Control dùng chung: [`src/Pos.Uno/Controls/`](src/Pos.Uno/Controls/) (`PosPageHeader`, `PosField`, `PosAlert`, v.v.).
- Token thiết kế phẳng (bảng màu terracotta / kem và typography): [`src/Pos.Uno/Styles/BrandTokens.xaml`](src/Pos.Uno/Styles/BrandTokens.xaml) và [`src/Pos.Uno/Styles/CompactControls.xaml`](src/Pos.Uno/Styles/CompactControls.xaml).
- Ảnh sản phẩm mẫu: [`src/Pos.Uno/Assets/img/products/`](src/Pos.Uno/Assets/img/products/) (khai báo qua `Product.Image`; món chưa có ảnh hiển thị chữ viết tắt/nhóm mặc định).

## Tài liệu

- Mục lục tài liệu đầy đủ: [`docs/README.md`](docs/README.md)
- Tham chiếu cấu hình & biến môi trường: [`docs/deployment/CONFIGURATION.md`](docs/deployment/CONFIGURATION.md)
- Cài đặt Windows & máy in ESC/POS: [`docs/deployment/INSTALL-WINDOWS.md`](docs/deployment/INSTALL-WINDOWS.md), [`docs/deployment/PRINTER-SETUP-WINDOWS.md`](docs/deployment/PRINTER-SETUP-WINDOWS.md)

## Bản quyền & công cụ agent

- Bản quyền phần mềm: [`LICENSE`](LICENSE) (Proprietary Software License — ORKOI POS).
- `.agents/` và `.claude/skills/` không được commit; danh sách skill khai báo trong [`skills-lock.json`](skills-lock.json).
