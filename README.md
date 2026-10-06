# Pos — Beans & Bills

Phần mềm bán hàng (POS) cho quán cà phê. .NET 10, MAUI Blazor Hybrid.

## Cấu trúc

```
src/Pos.Core     Logic nghiệp vụ thuần (tiền, VAT). Không phụ thuộc MAUI.
src/Pos.App      Ứng dụng quầy thu ngân Windows, UI bằng Razor.
tests/Pos.Core.Tests   Unit test cho Pos.Core.
vendor/BlazorHybrid.TitleBarKit   Custom Windows title bar (git submodule).
```

Kiến trúc dồn mọi thứ tính toán xuống `Pos.Core` để test được mà không cần thiết bị.
MAUI Hybrid được chọn vì quầy cần in bill ESC/POS, mở ngăn kéo tiền và bán khi mất mạng —
web thuần không làm được. Sau này thêm `Pos.Web` (Blazor Static SSR) cho self-order QR
sẽ tái dùng chung `Pos.Core`.

## Chạy

> **Hướng dẫn đầy đủ build 4 cấu hình (Windows/Android × LanServer/LanClient/Local) và xử lý lỗi F5:** [`docs/deployment/RUN-FROM-SOURCE.md`](docs/deployment/RUN-FROM-SOURCE.md)

Khởi tạo dependency được pin trước khi build:

```bash
git submodule update --init --recursive
```

```bash
dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0
dotnet test  tests/Pos.Core.Tests/Pos.Core.Tests.csproj
```

Vai trò LanServer / LanClient và nền tảng Android được chọn bằng tham số build (`-p:PosDeploymentRole=…`, `-p:EnablePosAndroid=true`) — xem bảng lệnh chi tiết trong [`docs/deployment/RUN-FROM-SOURCE.md`](docs/deployment/RUN-FROM-SOURCE.md).

**Cần Node.js.** `Pos.App.csproj` chạy Tailwind CLI trước mỗi build để sinh
`wwwroot/app.css` từ `Styles/app.tailwind.css`. Không sửa tay `wwwroot/app.css`.

## Thiết kế

- Component: `Unpoly.Blazor.Shadcn` (shadcn-style). **Không dùng HTML native khi thư viện đã có component tương ứng**: dùng `Card/CardHeader/CardContent` cho khối dạng thẻ thay vì `div`, `Button` thay vì `button`, `Input` thay vì `input`, `Field/FieldLabel` thay vì `label` trần, `Table*` thay vì `table/tr/td`, `Empty*` cho trạng thái rỗng, `Separator` thay vì `div` kẻ đường, `Item*` cho row/list item.
- Token thương hiệu: `src/Pos.App/wwwroot/brand.css` — **nơi duy nhất được có mã màu**.
  Mọi chỗ khác dùng token (`bg-card`, `text-muted-foreground`, …).
- Chữ: Playfair Display (thương hiệu + tổng tiền) và Be Vietnam Pro (UI), tự host
  trong `wwwroot/fonts/` để app chạy offline.
- Ảnh sản phẩm: thả vào `wwwroot/img/products/`, khai trong `Product.Image`.
  Món chưa có ảnh hiển thị icon theo nhóm hàng.

Kiểm tra không có màu hardcode lọt vào:

```bash
grep -rnE '#[0-9a-fA-F]{3,8}|hsl\(|rgb\(' src --include=*.razor --include=*.css \
  --exclude-dir=bin --exclude-dir=obj --exclude=brand.css
```

## Công cụ agent

`.agents/` và `.claude/skills/` không được commit. Cài lại theo `skills-lock.json`:

```bash
npx skills add github.com/Brain2k-0005/Lumeo/skills/lumeo
```
