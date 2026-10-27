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

- Windows: dùng **thư mục publish đầy đủ**, không sao chép riêng output `bin/Debug` để chạy ở chỗ khác. Lệnh Debug: `dotnet publish src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 -c Debug -p:PosDeploymentRole=Local -o <thu-muc-publish-moi>`, rồi chạy `Pos.App.exe` trong thư mục đó. Kiểm tra `wwwroot/_content/BlazorHybrid.TitleBarKit/titlebar.css` **và** `titlebar.js` tồn tại dạng không nén; bản ở `wwwroot/titlebar.css` hoặc chỉ `.gz/.br` không đủ. Thiếu CSS làm logo SVG tràn toàn cửa sổ dù tiến trình vẫn phản hồi. Release publish dùng `dotnet publish -c Release`, script `scripts/build-windows-package.ps1` nếu cần MSIX ký.
- Android: cài APK với `adb install --no-incremental <file.apk>`. LanServer và LanClient **dùng chung package ID** `com.beansandbills.pos` — một máy chỉ giữ một vai trò; đổi vai trò cần gỡ app (mất dữ liệu app) hoặc ký bằng cùng keystore.

### Tham số khi chạy (quan trọng theo vai trò)

| Vai trò | Yêu cầu khi khởi động |
|---|---|
| Local | Không cần argument gì thêm |
| LanServer | `--lan-listen=<IP Private literal>` (ví dụ `--lan-listen=192.168.1.20`). Thiếu/sai → app từ chối khởi động LAN, fail closed, không công bố endpoint/pin. Tùy chọn `--lan-port=<1024..65535>` (mặc định 8443). |
| LanClient | Ghép thiết bị qua UI `Kết nối máy chủ` (OTP/QR), hoặc argument một lần: `--lan-server=https://<ip-server>:<port>` + `--lan-cert-sha256=<64-hex>`. |

Thay đổi vai trò build, IP listen hoặc cấu hình Client đều **cần khởi động lại app** để có hiệu lực. Chi tiết đầy đủ: `docs/deployment/CONFIGURATION.md`.

## F5 trong Visual Studio (0xc000027b ngày 2026-10-06 — cập nhật 2026-10-07: không còn tái hiện)

**Trạng thái mới nhất (2026-10-07, HEAD hiện tại):** app Windows **chạy tốt** từ cả hai đường — thư mục publish (`dotnet publish -f net10.0-windows10.0.19041.0 -c Debug -o <dir>`) và trực tiếp `src\Pos.App\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Pos.App.exe`; mỗi bản sống >15 giây, không có event 1000 mới. Vì vậy nguyên nhân "thiếu runtime phải cài" trong bản ghi cũ là **không đúng**.

Runtime trên máy (kiểm tra 2026-10-07): **WebView2 Runtime 154.0.4258.53** (rất mới) và **WindowsAppRuntime 1.7 (7000.785.2325.0) / 1.6 / 1.1** — không có 1.8, nhưng DLL `Microsoft.UI.Xaml.dll` mà app nạp là **3.1.7.0**, khớp đúng runtime 1.7 đã cài, nên phiên bản không phải nguyên nhân.

Chẩn đoán cũ (giữ để tra cứu): 2026-10-06 chạy `Pos.App.exe` sập trong ~20 giây với `Faulting module: Microsoft.UI.Xaml.dll 3.1.7.0`, `Exception code: 0xc000027b`; kênh chẩn đoán DEBUG `--e2e-bootstrap --e2e-data=<thư mục>` không ghi được evidence ⇒ lỗi xảy ra trước hook `UnhandledException` của managed code. Sau đó cây nguồn được restore/rebuild nhiều lần (có xoá `src/Pos.App/obj`) và lỗi không còn tái hiện ⇒ **nghi vấn số một là trạng thái `obj`/assets cũ**, không phải runtime hay code.

### Mở DevTools trên Windows Debug (2026-10-22)

Sau khi publish/deploy lại và khởi động app, click vào nội dung web rồi nhấn **F12** hoặc **Ctrl+Shift+I**. Nếu phím không tới WebView, chạy bản Windows Debug với `Pos.App.exe --open-devtools`: app mở một cửa sổ DevTools sau lần navigation đầu, qua UI dispatcher thay vì trong khởi tạo WebView. Cờ mặc định vắng mặt, sai tên không có tác dụng, chỉ có trong `DEBUG && WINDOWS`; đổi cờ cần khởi động lại. DevTools không tự mở khi không có cờ; Release/Android không thay đổi. Xem tab **Console** để đọc lỗi giao diện; che thông tin khách hàng, token và thông tin đăng nhập trước khi chia sẻ ảnh/log. Không cần bật cổng remote debugging. Nếu dùng bản cũ trong thư mục deploy khác thì cần thay bằng bản build mới trước; sửa source không cập nhật tiến trình đang chạy.

### Workspace có nhãn bảo mật Low (xác minh 2026-10-22)

Nếu executable được build trong workspace mang nhãn `Mandatory Label\\Low Mandatory Level`, Windows có thể chạy POS ở Low integrity. Khi đó hồ sơ dữ liệu bình thường ở `%LOCALAPPDATA%\\BeansAndBills\\POS` không ghi được: bằng chứng lần này là `UnauthorizedAccessException` tại `LocalDatabaseAuthorityLease.Acquire` khi mở `POS.authority.lock`, sau đó WinUI thoát với `0xc000027b`. Một bản chạy với `--e2e-data` trong workspace có thể vẫn mở được; đó **không** phải bằng chứng bản dùng dữ liệu bình thường hoạt động.

Kiểm tra nhãn bằng `icacls <đường-dẫn-Pos.App.exe>`. Không xóa file khóa, reset hồ sơ, hạ nhãn thư mục dữ liệu hoặc cấp thêm quyền một cách suy đoán. Giải pháp đã kiểm chứng: publish đầy đủ vào **một thư mục mới bên ngoài workspace** (không sao chép `bin/Debug` thay cho publish; kiểm tra các titlebar RCL asset không nén như hướng dẫn ở trên), chẳng hạn `%LOCALAPPDATA%\\BeansAndBills\\DevApp-<mã-build>`, để bản sao kế thừa quyền/nhãn bình thường của thư mục đích; kiểm tra executable đích không còn nhãn Low rồi chạy tại đó. Giữ nguyên hồ sơ POS, không sao chép dữ liệu bán hàng vào thư mục build. Đây là workaround triển khai trên máy phát triển, không phải thay đổi schema, cấu hình sản phẩm hay cơ chế khóa một-tiến-trình.

### Nếu F5 vẫn lỗi, làm theo thứ tự này

1. Kiểm tra **Application arguments** trong Debug → Properties đúng theo vai trò (LanServer cần `--lan-listen=<IP>`, LanClient cần `--lan-server` + `--lan-cert-sha256` hoặc ghép qua UI). Local không cần argument.
2. Xoá trạng thái build rồi restore lại:
   ```powershell
   Remove-Item src\Pos.App\obj -Recurse -Force
   dotnet restore src/Pos.App/Pos.App.csproj
   dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 -c Debug
   ```
3. Chạy thử exe vừa build (nếu sống ≥60 giây thì lỗi nằm ở launch profile của VS, không phải sản phẩm) và thử cả bản publish.
4. Đóng VS, xoá `.vs/`, mở lại solution, chọn đúng **Windows Machine** làm debug target.
5. Nếu vẫn `0xc000027b`: gửi Event Log Application ID 1000 mới nhất (kèm Report Id) cho Development; đừng kết luận "phải cài runtime" khi runtime đã đủ như danh sách trên.

Tiêu chí "đã fix": exe/F5 của build vai trò đó sống **≥ 60 giây** và không có event 1000 mới của `Pos.App.exe`.

## Tài liệu liên quan

- Bản ghi CI + Firebase: `docs/deployment/CI-BUILDS.md`
- Tham số build/runtime đầy đủ: `docs/deployment/CONFIGURATION.md`
- Hướng dẫn cài đặt bản đóng gói UAT: `docs/deployment/INSTALL-WINDOWS.md`
- E2E native: `docs/testing/MOBILE-NAVIGATION-E2E.md` (cảnh báo asset/preflight)
