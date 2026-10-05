---
id: SPEC-mobile-app-navigation
status: IN PROGRESS (mobile UI committed; real-app E2E acceptance pending)
owner: Development / Product QA
date: 2026-10-03
sources:
  - src/Pos.App/Components/Layout/MainLayout.razor
  - src/Pos.App/Components/Layout/NavMenu.razor
  - src/Pos.App/Components/Layout/CheckoutLayout.razor
  - src/Pos.App/Components/AppRouteView.razor
  - src/Pos.App/wwwroot/compact.css
  - src/Pos.App/wwwroot/index.html
  - tests/Pos.E2E.Tests/WebViewNavigationTests.cs
---

> **Trạng thái 2026-10-04:** UI đã commit `6793c5a` (bottom navbar và /functions), catalog/state dùng chung `2ffa548`/`32ecf48`; test E2E đã viết `92d8f1f`. Component/state/catalog 31/31 và shell/route/contracts 99/99 PASS. Lượt E2E đầu thất bại ở bootstrap; log đối chứng xác định module titlebar `_content` không có JS gốc trong Debug output. Chưa có bằng chứng process luồng khác gây lỗi. Đang xác minh bản publish trước khi chạy nhóm đầy đủ; xem `docs/testing/MOBILE-NAVIGATION-E2E.md`. US34 và các case hạ nguồn vẫn RETEST REQUIRED; chưa nghiệm thu mobile UI.

# Điều hướng kiểu ứng dụng di động cho màn hình nhỏ

## 1. Vấn đề

Hiện tại `MainLayout.razor` dùng cùng một mô hình điều hướng cho mọi cỡ màn hình:

- `≥ 768px`: `Sidebar` (`pos-desktop-sidebar`) + `SidebarTrigger`.
- `< 768px`: sidebar bị ẩn bằng CSS (`compact.css:595-601`), nút hamburger (`MainLayout.razor:11`) mở một `Sheet` trượt từ trái (`NavMenu.razor:57-65`) chứa **29 mục** xếp thành một danh sách dọc.

Trên điện thoại, đây là mô hình "web thu nhỏ": muốn đổi chức năng phải mở drawer, cuộn danh sách dài, chọn, drawer đóng. Thao tác thường dùng (bán hàng, bill, bàn) cũng tốn đúng bấy nhiêu bước như chức năng hiếm dùng (nhập dữ liệu, sao lưu).

## 2. Mục tiêu

Trên màn hình nhỏ, đổi sang mô hình app di động:

1. **Bottom navigation bar** chỉ chứa 4 chức năng hay dùng + 1 tab **Chức năng**.
2. Một màn hình **Chức năng** (`/functions`) chứa **toàn bộ** mục mà sidebar desktop có, xếp **lưới ô vuông**, mỗi chức năng là một thẻ/nút vuông (icon + nhãn).
3. Desktop/tablet ngang (`≥ 768px`) **giữ nguyên** sidebar như hiện tại.
4. Không thay đổi quyền, licence, shift, feature toggle hay logic nghiệp vụ. Đây là thay đổi **shell/điều hướng/giao diện**.

### Ngoài phạm vi

- Không đổi layout bên trong từng trang nghiệp vụ (bảng, form, `SalesWorkspace`…). Màn bán hàng trên điện thoại hiện xếp thực đơn + giỏ theo chiều dọc (`SalesWorkspace.razor:1-9`, `min-h-[28rem]` + `min-h-[38rem]`); tối ưu riêng màn này (ví dụ thanh tổng tiền dính đáy) là một spec khác.
- Không thay `CheckoutLayout` (thanh toán là bước giao dịch nuốt trọn màn hình, không có nav — giữ nguyên, bottom bar **không** hiện ở `/checkout`).
- Không thêm tính năng mới, không đổi route hiện có, không đổi schema/cấu hình/installer.
- Không giả định Client LAN đã có parity (xem 7.4).

## 3. Quyết định thiết kế

### 3.1 Ngưỡng và hành vi theo cỡ màn hình

| Viewport | Điều hướng |
|---|---|
| `< 768px` | Header gọn + nội dung + **bottom nav**. Không còn hamburger, không còn `Sheet` `mobile-navigation`. |
| `≥ 768px` | Sidebar y như hiện tại. Bottom nav ẩn. |

Giữ đúng ngưỡng 768px đang dùng trong `compact.css` và `md:` của Tailwind để không phát sinh vùng chết giữa hai mô hình. Điều hướng là **CSS-only** theo viewport (cùng DOM, cả hai render, một cái ẩn), nên xoay màn hình hoặc đổi kích thước cửa sổ không mất state trang.

### 3.2 Bottom navigation

Một thanh 5 ô cố định ở đáy vùng nội dung của `SidebarInset`, **nằm trong flex flow, không dùng `position: fixed`**. Lý do: khi bàn phím ảo mở, WebView co lại viewport, thanh nằm dưới nội dung chứ không đè lên ô nhập (xem 6).

Bốn ô đầu là chức năng hay dùng, ô thứ năm luôn là **Chức năng**.

Danh sách ưu tiên mặc định (lấy 4 mục **đầu tiên mà người dùng được thấy**):

| Ưu tiên | Route | Nhãn tab |
|---|---|---|
| 1 | `/` | Bán hàng |
| 2 | `/bills` | Bill |
| 3 | `/tables` | Bàn |
| 4 | `/orders` | Đơn hàng |
| 5 | `/kitchen` | Bar/bếp |
| 6 | `/history` | Lịch sử |
| 7 | `/reports/daily` | Báo cáo |
| 8 | `/cash-ledger` | Sổ quỹ |
| 9 | `/close-shift` | Kết ca |
| 10 | `/reservations` | Đặt bàn |

Ví dụ: thu ngân có `SalesAccess` nhưng không có `ReportsOrders` → `Bán hàng · Bill · Bàn · Bar/bếp · Chức năng`. Tài khoản chỉ có báo cáo → `Đơn hàng · Lịch sử · Báo cáo · Sổ quỹ · Chức năng`. Nếu < 4 mục hiển thị được, thanh có ít ô hơn (tối thiểu 1 ô + Chức năng). Danh sách ưu tiên là **hằng số cấu hình trong mã**, không phải cài đặt người dùng ở phase này.

Quy tắc trạng thái:

- Tab đang active theo route hiện tại (cùng quy tắc `IsActive` của `NavMenu`), có `aria-current="page"`.
- Khi đang ở một route **không** nằm trong 4 tab (ví dụ `/settings`), tab **Chức năng** được tô active — giống app di động thông thường.
- Nhãn luôn hiển thị (không chỉ icon), icon từ bộ Lucide hiện dùng cho sidebar, **cùng icon với sidebar** để người dùng nhận ra.
- Vùng chạm mỗi ô ≥ 44×44px, chiều cao thanh tối thiểu 3.5rem + `env(safe-area-inset-bottom)`.
- Không badge/đếm số ở phase này.

### 3.3 Màn hình "Chức năng" (`/functions`)

Route mới, dùng `PosPageHeader` + `ui-page-shell`/`ui-page-scroll`/`ui-page-content` đúng quy ước (AGENTS.md).

Cấu trúc:

1. **Khối tài khoản** (thay footer sidebar): tên người dùng, vai trò · ca hiện tại, nút **Đăng xuất**.
2. **Các nhóm** với tiêu đề nhóm nhỏ (`ui-section-title`), mỗi nhóm là lưới ô vuông.

Phân nhóm (đủ 29 mục của `NavMenu.Items`, không mục nào bị bỏ):

| Nhóm | Mục |
|---|---|
| Bán hàng & phục vụ (8) | Bán hàng, Bill đang mở, Bàn, Đặt bàn, Bar/bếp, Đơn online, QR tự gọi món, Thiết bị phục vụ LAN |
| Đơn & tiền (7) | Đơn hàng, Lịch sử, Sổ quỹ, Kết ca, Hủy/hoàn tiền, Đối soát thanh toán, Hóa đơn điện tử |
| Báo cáo (2) | Báo cáo, Báo cáo chi nhánh |
| Khách hàng & giá (3) | Khách hàng, Khuyến mãi, Bảng giá |
| Thực đơn & kho (2) | Quản lý món, Kho |
| Hệ thống & nhân sự (7) | Nhân sự, Cài đặt, Kiểm tra thiết bị, Sao lưu dữ liệu, Nhập dữ liệu, Hỗ trợ, Tài khoản |

Nhóm không còn mục nào hiển thị (do quyền/licence/toggle) thì **ẩn cả nhóm**, kể cả tiêu đề. Nếu không còn mục nào: trạng thái rỗng nói rõ "Tài khoản này chưa được cấp chức năng nào" + gợi ý liên hệ quản trị viên.

Thẻ chức năng:

- Là **liên kết** (`<a href>`), không phải `div` có `onclick`. Cả thẻ là vùng bấm.
- Hình vuông (`aspect-square`). **Mỗi hàng chỉ 2 hoặc 3 cột** tùy độ rộng, không bao giờ nhiều hơn (quyết định 2026-10-03):
  - `< 360px` (gồm 320px): **2 cột**.
  - `≥ 360px` đến `767px`: **3 cột** (ô tự to ra ở 600–767px, không thêm cột).
  - Dùng breakpoint cố định (`grid-cols-2 min-[360px]:grid-cols-3`), không dùng `auto-fill`. Khoảng cách `gap` theo thang 8px.
- Nội dung: icon 24px (nền tinted `accent`) ở trên, nhãn ở dưới căn giữa, `0.75rem`/medium theo thang card, **cho xuống dòng tối đa 3 dòng, không cắt chữ bằng `…`** để các nhãn dài như "Thiết bị phục vụ LAN" vẫn đọc được.
- Phẳng: viền `--border`, nền `--card`, bo `--radius`, **không shadow**. Hover/active dùng `--accent`. Mục của route hiện tại có trạng thái chọn (viền/nền `primary-container`) — vì màn này chỉ đến từ tab Chức năng nên trạng thái này chủ yếu dùng khi người dùng quay lại.
- Có cursor pointer, focus-visible theo vòng `--ring`, `forced-colors` có outline hệ thống (theo khối `@media (forced-colors: active)` có sẵn).
- `prefers-reduced-motion`: không dùng animation scale; chỉ đổi màu.

`/functions` là route chỉ dành cho màn hình nhỏ. Tab **Chức năng** và trang này **ẩn đi ở `≥ 768px`** (quyết định 2026-10-03): ở màn hình rộng, sidebar đã có đủ mọi mục.

- Không có liên kết nào tới `/functions` ở màn hình rộng (bottom nav ẩn).
- Nếu người dùng đang ở `/functions` rồi đổi sang `≥ 768px` (xoay máy, kéo rộng cửa sổ) hoặc mở thẳng URL ở màn hình rộng, trang tự chuyển (thay thế mục lịch sử, không thêm bước Back) sang `Auth.HomePath`. Việc theo dõi dùng `matchMedia('(min-width: 768px)')` qua một JS interop nhỏ, hủy đăng ký khi trang dispose. Chuyển trang chỉ đổi route, không làm mất giỏ/draft.
- Đây là ngoại lệ có chủ đích với quy tắc "cùng DOM, CSS-only" ở 3.1: chỉ riêng trang này cần biết cỡ màn hình để không để lại một màn trống rời rạc trên desktop.

### 3.4 Header mobile

Bỏ nút hamburger và `Sheet`. Header `h-12` hiện tại chỉ còn thương hiệu "Beans & Bills" trên `< 768px`. Từng trang vẫn có `PosPageHeader` (h1) của nó. Không thêm nút Back riêng — dùng back của hệ điều hành/WebView như hiện nay.

## 4. Kiến trúc: một nguồn sự thật cho điều hướng

Hiện `Items` và `CanSee` (quyền + subscription + feature toggle + LAN role) nằm **riêng trong `NavMenu.razor`** (`:81-157`). Bottom nav và `/functions` cần đúng logic này; **sao chép sẽ làm lệch quyền** — rủi ro lớn nhất của thay đổi này.

Việc cần làm:

1. Tách `NavItem`, danh sách 29 mục, `NavGroup`, danh sách ưu tiên bottom tab và toàn bộ `CanSee`/`SubscriptionEnabled`/`FeatureEnabled` thành một thành phần dùng chung trong `Components/Layout`, ví dụ `PosNavigationCatalog` (dữ liệu tĩnh) + `PosNavigationState` (scoped/singleton theo cách `Cart`/`IPosSession` đang đăng ký; giữ license/feature/auth đã nạp, phát sự kiện `Changed`). `NavMenu`, `BottomNavBar`, `FunctionsPage` cùng dùng nó.
2. Hành vi hiện có phải giữ nguyên: nạp lại feature toggle khi đổi route/auth/license, fail-closed khi license/settings không đọc được (`NavMenu.razor:174-194`), chưa nạp xong thì **không** hiện mục trả phí.
3. `AppRouteView` vẫn là chốt chặn thật sự (quyền, shift, subscription, toggle, LAN role). Điều hướng chỉ là gợi ý hiển thị; mọi test phải xác nhận gõ thẳng URL vẫn bị chặn. Không cố gộp `FeatureEnabled` của `NavMenu` với `IsFeatureEnabledAsync` của `AppRouteView` trong thay đổi này (rủi ro hồi quy lớn); chỉ ghi chú là nợ kỹ thuật và thêm test khớp nhau (mục 8).
4. Danh mục thêm `Group` cho từng mục. Test hợp đồng bắt buộc: mỗi `@page` điều hướng được trong `Components/Pages` hoặc có mặt trong catalog hoặc nằm trong danh sách ngoại lệ có chủ đích (login, setup, checkout, open-shift, access-denied, waiter…) để mục mới không "mất" khỏi lưới.

Component mới (tất cả dưới `src/Pos.App/Components/Layout` trừ trang):

| Thành phần | Trách nhiệm |
|---|---|
| `PosNavigationCatalog` / `PosNavigationState` | Nguồn dữ liệu + quyền hiển thị chung |
| `BottomNavBar.razor` | `<nav aria-label="Điều hướng chính">` 5 ô, chỉ hiện `< md` |
| `Pages/Functions.razor` (`@page "/functions"`) | Lưới chức năng + khối tài khoản |
| `FeatureTile.razor` (dùng chung) | Thẻ vuông, dùng lại ở nơi khác nếu cần |
| Sửa `MainLayout.razor`, `NavMenu.razor`, `compact.css`/theme | Gắn bottom nav, bỏ hamburger/Sheet, CSS |

Tuân thủ `AGENTS.md`: ưu tiên component `Unpoly.Blazor.Shadcn` (kiểm tra ở bước 0 xem `Button`/`Item`/`Card` có hỗ trợ render dạng liên kết `Href` không; nếu thư viện không có điều hướng đáy tương đương thì dùng `<nav>` + `<a>` ngữ nghĩa và ghi lý do vào PR); kiểu dáng đặt trong theme/component dùng chung, không viết utility lẻ theo trang; phẳng, không shadow.

CSS thêm: `.pos-bottom-nav` (flex, `border-top`, nền `--card`, `padding-bottom: env(safe-area-inset-bottom)`), `.pos-feature-grid`, ẩn bottom nav `md:hidden`; gỡ `.pos-mobile-navigation` và quy tắc ẩn sidebar nếu vẫn cần (sidebar vẫn phải ẩn `< 768px`). `index.html` đã có `viewport-fit=cover`.

## 5. Ràng buộc từ mã hiện tại

- **Cart là singleton** (`MauiProgram.cs:44`) và `OrderScreen` tự khôi phục draft (`CartRecoveryCoordinator`). Chuyển tab không được xóa giỏ; chỉ route mới được xử lý như điều hướng sidebar hiện tại (`Order.IsPaymentLocked` đã redirect sang `/checkout` ở `OrderScreen.razor:843`, giữ nguyên).
- **Checkout không có nav** (`CheckoutLayout.razor`). Bottom nav không xuất hiện ở đó; không đưa lại đường thoát khác.
- **`AppRouteView` giữ shell khi kiểm tra quyền** (`ShouldRender() => !_checking`, `AppRouteView.razor:35-39`). Bottom nav nằm trong `MainLayout` nên không được remount khi đổi route; E2E `Page_navigation_preserves_shell_and_document` phải vẫn đúng với bottom nav.
- **Shift/Auth**: không có ca mở → `AppRouteView` chuyển `/open-shift`. `/functions` đi qua cùng cổng này; không đặc cách.
- **LAN Client** (xem 7.4).

## 6. Giao diện thiết bị thật

- `safe-area-inset-bottom` (gesture bar iOS/Android); nội dung cuộn không bị thanh che (thanh nằm trong flow nên không cần `padding-bottom` bù).
- Bàn phím ảo: thanh nằm trong flow, co theo viewport; không dùng `position: fixed`. Cần kiểm tra thủ công/emulator vì Playwright không mô phỏng IME thật.
- Dialog/Sheet/Combobox native `<dialog>`/popover ở top layer che bottom nav là mong muốn; thanh không có z-index riêng cao hơn.
- Xoay màn hình và đổi giữa 767↔768px giữa phiên: không mất state trang/giỏ.
- Zoom 200% / 320px: không cuộn ngang; lưới tự giảm cột.
- Mobile chạy qua Windows WebView (cửa sổ hẹp) **và** Android (`ANDROID-OFFLINE-POS-PLAN.md` chưa hỗ trợ). Phase này chỉ chứng minh được trên Windows (cửa sổ/viewport hẹp); Android native chưa có build thương mại nên phải ghi rõ `NOT RUN`.

## 7. Phân tích tác động và rủi ro

### 7.1 Tác động
Shell dùng chung (`MainLayout`, `NavMenu`, theme CSS) ⇒ theo `AGENTS.md` phải mở rộng nhóm E2E cho mọi luồng hạ nguồn bị ảnh hưởng. Mọi trang trong `MainLayout` đổi chiều cao khả dụng khi `< 768px` (mất khoảng thanh đáy ~56px).

### 7.2 Rủi ro
| Rủi ro | Giảm thiểu |
|---|---|
| Lệch quyền giữa sidebar/bottom nav/lưới | Một catalog chung + test khớp 3 nơi với nhiều vai trò |
| Mất cuộn/chiều cao các trang `h-full`/`overflow-hidden` do thêm thanh đáy | Thanh nằm trong flex flow; chạy lại E2E responsive theo từng trang chính ở 320/390 |
| Màn bán hàng dài hơn do mất 56px | Chấp nhận ở phase này; spec riêng cho layout bán hàng mobile |
| Ô nhãn tiếng Việt dài vỡ layout | Nhãn xuống dòng ≤3, test 320px với nhãn dài nhất |
| Test cũ phụ thuộc Sheet | Cập nhật (mục 9.3) |
| Trang `/functions` tự chuyển khi đổi cỡ màn (JS `matchMedia`) có thể vòng lặp hoặc rò listener | Chỉ chuyển một chiều (rộng → trang chủ, `replace`); hủy đăng ký khi dispose; test 9.2 |

### 7.3 Phase lặp lại E2E
Vì chạm shell/routing, cần chạy các nhóm `WebViewNavigationTests`, `WebViewDistributionTests`, `WebViewUserTests`, `WebViewCartTests`, `WebViewPaymentTests` (qua `/checkout` quay lại), `WebViewHistoryTests`, `WebViewReportTests`, `WebViewSettingsTests`, `WebViewLanClientRoleTests` — **không** chạy toàn bộ suite mặc định.

### 7.4 LAN Client — không hợp thức hóa prototype
`MEMORY.md` (đầu file) ghi rõ: Client phải dùng **cùng UI/route** với Server, chỉ khác lớp dữ liệu. Hiện `AppRouteView` chỉ cho Client các route `/login /logout /access-denied /not-found /` (`:171-176`) và `NavMenu.CanSee` ẩn mọi mục khác trừ `/`. Spec này:

- Dùng **cùng** `PosNavigationState`; vì vậy khi parity được mở rộng, bottom nav/lưới tự theo, không cần sửa riêng.
- Với Client hiện tại, bottom nav chỉ có `Bán hàng` + `Chức năng`, và `Chức năng` chủ yếu chứa khối tài khoản/Đăng xuất. Để làm được điều này phải thêm `/functions` vào `IsLanClientRoute`. Đây là ngoại lệ **chỉ cho trang shell không có dữ liệu nghiệp vụ**, ghi rõ trong mã và test. **Không** thêm route nghiệp vụ nào khác cho Client trong thay đổi này.
- Không được thêm nút/mục dành riêng cho Client.

## 8. Kế hoạch triển khai

### Phase 0 — Chuẩn bị (không đổi hành vi)
1. Đọc `vendor/Unpoly.Blazor.Shadcn` (`API.md`) để chọn component: link-button/Item/Card cho thẻ, có hay không navigation bar.
2. Chạy baseline `WebViewNavigationTests` + `AccessibilityAuditTests` + `DesignSystemContractTests` + `LanRouteContractTests` + `LanDeploymentRoleTests` trước khi sửa để biết lỗi có sẵn (ghi nhận: test hiện tại liệt kê 28 liên kết sidebar nhưng `NavMenu.Items` có 29 — thiếu `/inventory`; xác minh đây là lệch test hay do toggle trước khi dựa vào test này).

### Phase 1 — Tách catalog dùng chung (refactor thuần)
- Tạo `PosNavigationCatalog`/`PosNavigationState`, chuyển `NavMenu` sang dùng nó. Không đổi DOM sidebar.
- Gate: test sidebar hiện có vẫn xanh nguyên văn; thêm unit/component test cho state (quyền, subscription, toggle, LAN, chưa nạp license).

### Phase 2 — `BottomNavBar` + CSS + sửa `MainLayout`
- Thêm thanh, thêm quy tắc chọn 4 tab theo ưu tiên, quy tắc active/`Chức năng` fallback.
- Bỏ hamburger + `Sheet` (`NavMenu` mục mobile) và CSS `.pos-mobile-navigation`.

### Phase 3 — Trang `/functions`
- Thêm `Functions.razor`, `FeatureTile`, nhóm, khối tài khoản, empty state.
- Cập nhật `IsLanClientRoute` (7.4) và danh sách route trong `LanRouteContractTests`/inventory.
- Cập nhật `AccessibilityAuditTests` fake services nếu thêm `@inject` mới (MEMORY §7).

### Phase 4 — Test, tài liệu, rà soát thủ công (mục 9, 10)

## 9. Test (theo `AGENTS.md`: E2E đầy đủ cho feature mới)

### 9.1 Unit/component (`tests/Pos.App.Tests`)
- `PosNavigationState`: ma trận vai trò × licence (Trial/perpetual/subscription thiếu module/hết hạn/license không đọc được) × feature toggle × LAN Client → danh sách mục; **bằng đúng danh sách mà sidebar hiển thị**.
- Chọn 4 tab: thu ngân, quản lý, chỉ-báo-cáo, chỉ `Settings`, không quyền nào, LAN Client.
- Tab active & fallback `Chức năng`; không mục trùng giữa 4 tab; luôn có `Chức năng`.
- `Functions`: đủ 29 mục khi admin; nhóm ẩn khi rỗng; empty state; mọi thẻ là `<a>` có tên truy cập, icon, `href` đúng.
- Hợp đồng thiết kế: không native control thay thế thư viện, không shadow, dùng `PosPageHeader`/page-shell; `DesignSystemContractTests` quét mọi file trong `Components/Pages` gồm `Functions.razor`.
- `AccessibilityAuditTests`: `nav` có tên, `aria-current`, vùng chạm, tương phản; cập nhật fake services.
- `LanRouteContractTests`: `/functions` có trong inventory; Client chỉ thêm đúng route này. Component test cho `Functions`: lớp lưới là 2 cột mặc định và 3 cột từ 360px, không có lớp ≥ 4 cột.
- `AppRouteView`: gõ thẳng URL các route bị ẩn vẫn bị chặn ở mọi vai trò.

### 9.2 E2E thật (`tests/Pos.E2E.Tests`, `POS_RUN_WEBVIEW_E2E=1`, tệp mới `WebViewMobileNavigationTests.cs`, dùng `WebViewFeatureFixture`)
Viewport: 320, 360, 390, 600, 767 (mobile) và 768, 1024, 1440 (desktop).
- Happy: bottom nav hiện ở `< 768`, sidebar ẩn; ngược lại ở `≥ 768`; 4 tab + Chức năng; bấm từng tab điều hướng đúng; `Chức năng` mở lưới đủ mục, bấm một thẻ vào đúng trang, tab Chức năng được tô active.
- Shell không remount khi đổi tab (tái dùng probe của `Page_navigation_preserves_shell_and_document`).
- Giỏ hàng/bill: thêm món → sang `/bills` → về `/` → giỏ còn nguyên; draft recovery sau restart.
- Quyền: thu ngân/quản lý/vai trò tùy chỉnh thấy đúng danh sách; gõ URL bị chặn ở route ẩn; mất quyền/đổi vai trò giữa phiên cập nhật nav.
- Licence/toggle: tắt module (ví dụ reservations) → mục biến mất khỏi sidebar, tab, lưới; subscription thiếu module; license hết hạn.
- Không có ca → vẫn `/open-shift`; `/checkout` không có bottom nav; payment-locked → redirect checkout.
- Biên: 320px không cuộn ngang, nhãn dài nhất đọc được; 767↔768 đổi mô hình giữa phiên mà không mất state; zoom 200%; `forced-colors` focus nhìn thấy; `prefers-reduced-motion`.
- Lưới: đúng 2 cột ở 319/320/359px, đúng 3 cột ở 360/390/600/767px, không bao giờ ≥ 4 cột; mỗi thẻ vuông (rộng = cao).
- `/functions` ở màn rộng: ở 768/1024/1440 không có tab Chức năng; mở thẳng `/functions` → về `Auth.HomePath`; đang ở `/functions` ở 767 rồi kéo lên 768 → về trang chủ, giỏ/draft còn nguyên, không thêm mục lịch sử (Back không quay lại `/functions`); rời trang không rò listener `matchMedia`.
- Bàn phím: Tab/Shift+Tab/Enter/Space trên bottom nav và lưới; focus không bị che.
- Dialog mở (sửa món/tùy chọn) không bị bottom nav che; đóng dialog trả focus.
- Persistence/restart: restart native app ở `/functions` và ở tab khác → mở đúng nơi, nav đúng.
- Lỗi/phục hồi: licence/settings không đọc được → fail-closed, vẫn thấy Cài đặt/Hỗ trợ theo quy tắc cũ, thông báo rõ.
- Tải đồng thời/lặp: bấm nhanh liên tiếp nhiều tab không tạo điều hướng sai/giỏ trùng.
- Downstream: Settings (toggle) → nav, Users (vai trò) → nav, history/report vẫn đúng sau chuyển qua nav mới.
- LAN Client (`WebViewLanClientRoleTests`/`WebViewLanTwoDeviceTests` pattern): chỉ Bán hàng + Chức năng, `/functions` vào được, route khác vẫn `/access-denied`, không có `pos.db3`.
- Ghi nhận rõ các giới hạn không mô phỏng được: IME thật, safe-area thật, thiết bị Android.

### 9.3 Cập nhật test hiện có (sẽ hỏng nếu sửa Sheet)
- `WebViewNavigationTests.Mobile_navigation_does_not_hide_main_and_supports_escape_and_route_selection` (`:768-792`): viết lại cho bottom nav/lưới.
- `WebViewDistributionTests.cs:110-111`: dùng `Button("Mở điều hướng")` + `Dialog("mobile-navigation")` → đổi sang tab Chức năng.
- `Sidebar_items_have_real_icons_standard_density_and_collapse` (desktop): không đổi hành vi, cập nhật danh sách nếu cần.
- Kiểm tra mọi test khác đặt viewport hẹp rồi bấm sidebar.

## 10. Tài liệu & chuyển giao (cùng một thay đổi khi code)

- `docs/testing/features/US-34-SETTINGS-NAVIGATION-UI-ACCESSIBILITY.md`: thêm nhóm case mobile (happy/biên/bị tắt/quyền/restart/hồi phục/hạ nguồn/dọn dẹp).
- Hướng dẫn thu ngân/phục vụ tiếng Việt (`docs/user/CASHIER-GUIDE.md`, `SERVICE-GUIDE.md`): cách dùng bottom nav, màn Chức năng.
- `_bmad-output/feature-matrix.md`, `docs/support/RUNBOOKS.md` (khách báo "mất menu": kiểm quyền/toggle/licence/vai trò). 
- `docs/deployment/CONFIGURATION.md`: **No impact** (không có cấu hình/biến môi trường/schema/backup/installer mới) — ghi rõ sau khi rà soát.
- `MEMORY.md`: cập nhật quyết định thiết kế và baseline test.
- **Chuyển `PASS` → `RETEST REQUIRED`** (ngày thay đổi) cho: US-34-01/02 (điều hướng/mobile/khả năng truy cập), US-00 (login/shift/route admission), US-01/02/33 (bán hàng, bill, bàn, checkout vào/ra qua điều hướng), mọi case manual có bước "mở menu/hamburger/sidebar trên màn hẹp", và các case permission/route-denial chạy qua điều hướng (US-31). Danh sách chính xác được rà khi triển khai; không đổi trạng thái cho tới khi mã thay đổi.
- Rà soát thủ công bởi người ≠ tác giả: điện thoại Android/iOS thật qua cửa sổ hẹp hoặc tablet, bàn phím ảo, safe-area, TalkBack/VoiceOver, ngoài trời; Android native vẫn `NOT RUN` cho tới khi có build.

## 11. Tiêu chí hoàn thành

1. `< 768px`: không còn hamburger/Sheet; bottom nav 5 ô (4 hay dùng + Chức năng) và màn `/functions` lưới ô vuông chứa **mọi** mục sidebar mà người dùng có quyền thấy.
2. `≥ 768px`: sidebar y như trước (so sánh DOM/liên kết/icon/mật độ).
3. Ba nơi (sidebar, bottom nav, lưới) luôn cùng danh sách theo vai trò/licence/toggle/LAN role; truy cập URL trực tiếp vẫn bị chặn.
4. Không mất giỏ/draft/state khi đổi tab; checkout không có bottom nav.
5. A11y: nav có tên, `aria-current`, vùng chạm ≥44px, focus nhìn thấy, forced-colors, reduced-motion, 320px không cuộn ngang.
6. Mọi test 9.1–9.3 xanh với bằng chứng (TRX); E2E thật đã chạy với `POS_RUN_WEBVIEW_E2E=1` — bị skip hoặc không khởi động được thì chưa xong.
7. Tài liệu mục 10 đã cập nhật, case bị ảnh hưởng chuyển `RETEST REQUIRED`, danh sách báo cho người dùng.

## 12. Quyết định đã chốt (2026-10-03)

1. Bottom nav = 4 chức năng hay dùng + **một tab riêng để xem toàn bộ chức năng** (`Chức năng`, luôn là ô cuối, không bao giờ bị thay bằng mục khác dù ít quyền). Bốn mục hay dùng giữ mặc định `Bán hàng · Bill · Bàn · Đơn hàng` (theo ưu tiên ở 3.2).
2. Lưới chức năng: mỗi hàng **2 hoặc 3 cột** tùy độ rộng (3.3). Giữ tiêu đề nhóm như 3.3; phần bỏ hay giữ tiêu đề nhóm có thể đổi nhanh sau khi xem giao diện thật.
3. `/functions` và tab Chức năng **ẩn ở màn hình rộng** (≥ 768px), tự chuyển về trang chủ nếu đang ở `/functions` khi đổi sang màn rộng (3.3).
4. Tối ưu riêng màn **Bán hàng** trên điện thoại (thanh tổng tiền/giỏ dính đáy) tách thành spec sau.

Ghi chú thực thi thêm từ quyết định 3: bổ sung vào mục 9.2 các case `/functions` ở 768/1024/1440 (không hiện tab; mở thẳng URL → về trang chủ), đổi kích thước 767↔768 khi đang ở `/functions` → về trang chủ mà giỏ còn nguyên, và đăng ký/hủy `matchMedia` không rò listener khi rời trang.
