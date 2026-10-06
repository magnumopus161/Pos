# Xây dựng và chạy từ mã nguồn (Windows / Android, LanServer / LanClient / Local)

Owner: Development. Áp dụng cho app 1.0.0, schema 1. Kiểm tra lần cuối 2026-10-06 trên máy phát triển Windows 11 / VS 18.6 / .NET SDK 10.0.400.

Cả bốn cấu hình **dùng chung một mã nguồn** `src/Pos.App` (MAUI Blazor Hybrid). Không có project riêng cho Client/Server: vai trò và nền tảng được quyết định bằng **tham số MSBuild** lúc build, bất biến trong file nhị phân kết quả.

## Điều kiện tiên quyết (máy phát triển)

1. **.NET SDK 10** (`global.json` yêu cầu `10.0.300`, cho phép band cao hơn):
   ```powershell
   dotnet --list-sdks   # cần 10.0.3xx hoặc 10.0.4xx
   ```
2. **Submodules** (bắt buộc trước lần build đầu):
   ```bash
   git submodule update --init --recursive
   ```
   `vendor/Unpoly.Blazor.Shadcn` và `vendor/BlazorHybrid.TitleBarKit` là thành phần build, thiếu sẽ không compile.
3. **Node.js** trên PATH. `Pos.App.csproj` chạy Tailwind CLI trước mỗi build để sinh `wwwroot/app.css` từ `Styles/app.tailwind.css` (không sửa tay `app.css`). Target Tailwind v3 probe tự chạy `npm ci` vào `vendor/Unpoly.Blazor.Shadcn/tools` và `demo/Unpoly.Blazor.Shadcn.Demo` nếu thiếu `node_modules`; trên máy chậm lần build đầu sẽ lâu hơn vì bước này.
4. **Visual Studio**: cài workload ".NET desktop development" + ".NET Multi-platform App UI development" (MAUI). VS bản 18.x (2026) là cần thiết vì dự án dùng .NET 10.

## Bốn cấu hình build

| # | Nền tảng | Vai trò | Tham số |
|---|---|---|---|
| 1 | Windows | Local (quầy đơn lẻ, SQLite cục bộ, LAN listener tắt) | *(mặc định)* |
| 2 | Windows | LanServer | `-p:PosDeploymentRole=LanServer` |
| 3 | Windows | LanClient | `-p:PosDeploymentRole=LanClient` |
| 4 | Android | Local / LanServer / LanClient | `-p:EnablePosAndroid=true` + `-p:PosDeploymentRole=…` |

Lệnh mẫu:

```bash
# 1. Windows – Local (mặc định)
dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0

# 2. Windows – LanServer
dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 -p:PosDeploymentRole=LanServer

# 3. Windows – LanClient
dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 -p:PosDeploymentRole=LanClient

# 4. Android – ví dụ LanServer (Debug, nhúng assemblies, chạy trực tiếp trên máy thật/giả lập)
rm -rf src/Pos.App/obj   # BẮT BUỘC cho Android sau khi từng build Windows/test – xem "Bẫy obj" bên dưới
dotnet build src/Pos.App/Pos.App.csproj -f net10.0-android -c Debug -p:EnablePosAndroid=true -p:PosDeploymentRole=LanServer -p:RuntimeIdentifier=android-x64 -p:EmbedAssembliesIntoApk=true
```

Giá trị `PosDeploymentRole` hợp lệ: `Local` (mặc định), `LanServer`, `LanClient`; giá trị khác làm build **thất bại có chủ ý** — vai trò là bất biến trong nhị phân, không đổi được khi chạy.

### Bẫy đã xác nhận — nhớ trước khi xen kẽ Windows/Android

- **Xoá `src/Pos.App/obj` trước khi build Android** nếu trước đó vừa build Windows hoặc test. Static web assets chia sẻ trạng thái `obj`; khi xung đột sẽ lỗi `ApplyCompressionNegotiation` / `blazor.modules.json` / "No file exists for the asset wwwroot/index.v3.html".
- **Không chạy song song build Windows/test với build Android** trong cùng project — cùng nguyên nhân trên.
- Đổi vai trò (`-p:PosDeploymentRole=…`) cần build sạch (`--no-incremental` hoặc xoá `obj`), không hoàn lại incremental giữa hai vai trò.

## Chạy app sau khi build

- Windows: chạy `src/Pos.App/bin/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe` (Release publish dùng `dotnet publish -c Release`, script `scripts/build-windows-package.ps1` nếu cần MSIX ký).
- Android: cài APK với `adb install --no-incremental <file.apk>`. LanServer và LanClient **dùng chung package ID** `com.beansandbills.pos` — một máy chỉ giữ một vai trò; đổi vai trò cần gỡ app (mất dữ liệu app) hoặc ký bằng cùng keystore.

### Tham số khi chạy (quan trọng theo vai trò)

| Vai trò | Yêu cầu khi khởi động |
|---|---|
| Local | Không cần argument gì thêm |
| LanServer | `--lan-listen=<IP Private literal>` (ví dụ `--lan-listen=192.168.1.20`). Thiếu/sai → app từ chối khởi động LAN, fail closed, không công bố endpoint/pin. Tùy chọn `--lan-port=<1024..65535>` (mặc định 8443). |
| LanClient | Ghép thiết bị qua UI `Kết nối máy chủ` (OTP/QR), hoặc argument một lần: `--lan-server=https://<ip-server>:<port>` + `--lan-cert-sha256=<64-hex>`. |

Thay đổi vai trò build, IP listen hoặc cấu hình Client đều **cần khởi động lại app** để có hiệu lực. Chi tiết đầy đủ: `docs/deployment/CONFIGURATION.md`.

## F5 trong Visual Studio (đang lỗi — đã chẩn đoán 2026-10-06)

Trạng thái hiện tại trên máy phát triển: **build CLI thành công nhưng chạy app từ `Pos.App.exe` đều crash 0xc000027b trong `Microsoft.UI.Xaml.dll`**, dẫn tới F5 / `dotnet build -t:Run` cũng thất bại với `MSB3073: exited with code -1073741189`.

Dữ liệu (Event Log Application, ID 1000):

- Crash xảy ra ngay sau khi process bắt đầu: `Faulting module: Microsoft.UI.Xaml.dll 3.1.7.0`, `Exception code: 0xc000027b` (WinUI unhandled exception), không có dấu hiệu lỗi logic nghiệp vụ.
- Bật DEBUG với `--e2e-bootstrap --e2e-data=<thư_mục_tạm>` (kênh chẩn đoán trong `Platforms/Windows/App.xaml.cs` + `E2eStartupEvidence.cs`) **không ghi được evidence** ⇒ lỗi trước điểm hook `UnhandledException`, tức thời điểm khởi động WinUI/XAML, chưa tới Managed MauiProgram.
- Rebuild sạch `--no-incremental` vẫn tái hiện → không phải trạng thái incremental cũ.

### Bước xử lý đề xuất theo thứ tự

1. Chạy vai trò LanServer / LanClient: kiểm tra **Application arguments** trong Debug → Properties là đúng (bản LanServer thiếu `--lan-listen` cũng chết tương tự). Vai trò Local không cần argument.
2. Click trực tiếp `src\Pos.App\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Pos.App.exe` — nếu vẫn sập thì **không phải lỗi VS/F5**, là runtime môi trường.
3. Cài / cập nhật runtime nền:
   - **Windows App SDK runtime** (phiên bản 1.8+ x64 nếu unpackaged) 
   - **WebView2 driver** (Evergreen đủ mới)
   - `Microsoft.Maui.Controls` `10.0.20` cần runtime tương ứng cài trên máy.
4. Tắt/bật lại VS, chạy `dotnet restore`, xoá `.vs/` repo, thử lại F5. Nếu vẫn lỗi với cùng mã 0xc000027b sau khi đã cập nhật runtime, báo lại cho Development kèm Event Log ID 1000 mới nhất (Report Id giúp tra cứu dump).

Không đánh giá "đã fix" cho đến khi click file exe / F5 cho build vai trò đó **sống ≥ 60 giây** và không có event 1000 mới của `Pos.App.exe`.

## Tài liệu liên quan

- Bản ghi CI + Firebase: `docs/deployment/CI-BUILDS.md`
- Tham số build/runtime đầy đủ: `docs/deployment/CONFIGURATION.md`
- Hướng dẫn cài đặt bản đóng gói UAT: `docs/deployment/INSTALL-WINDOWS.md`
- E2E native: `docs/testing/MOBILE-NAVIGATION-E2E.md` (cảnh báo asset/preflight)
