# Hướng dẫn Quản lý

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập

## Khi nào dùng và quyền

Dành cho **Quản lý**. Quyền tối thiểu điển hình: `SettingsManage và các quyền phê duyệt`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.

## Quy trình chuẩn

Quản lý menu/người dùng/ca/khuyến mãi/kho/đặt bàn; phê duyệt override/correction; xem report; chạy backup và diagnostic.

1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.

## Quản lý bàn và khu vực

- Tên khu vực phải duy nhất sau khi bỏ khoảng trắng thừa và không phân biệt hoa/thường. Tên bàn phải duy nhất trong cùng khu vực theo quy tắc tương tự; cùng tên ở hai khu vực khác nhau vẫn hợp lệ.
- Nếu dữ liệu cũ đã có tên trùng, đổi tên từng bản ghi hiện có trước khi tạo/sửa thêm. Không sửa SQLite trực tiếp; sao lưu rồi dùng màn **Bàn** hoặc liên hệ hỗ trợ nếu không thể phân biệt bản ghi.
- Thay đổi này không thêm cấu hình, không đổi schema và không yêu cầu restart; dữ liệu bàn/bill/order snapshot hiện có được giữ nguyên.

## Quản lý menu, tùy chọn và combo

- Tên danh mục, món, nhóm tùy chọn và combo phải duy nhất, kể cả so với mục **Đã lưu trữ**. Khi trùng mục đã lưu trữ, hãy khôi phục mục đó hoặc xác nhận xóa vĩnh viễn trước; không tạo tên biến thể để lách kiểm tra.
- Với nhiều món dùng chung option, mở **Áp tùy chọn hàng loạt**, chọn **Thêm** hoặc **Gỡ**, chọn nhóm và món; có thể thêm nhanh toàn bộ món của một danh mục. Kiểm tra badge option trên từng món sau khi áp dụng.
- **Lưu trữ** giữ mục để khôi phục. **Xóa** chỉ có trên mục đã lưu trữ và cần xác nhận; sao lưu trước thao tác xóa hàng loạt hoặc dữ liệu khách hàng quan trọng.
- Lưu trữ nhóm tùy chọn sẽ gỡ assignment của nhóm khỏi các món. Lịch sử đơn đã thanh toán vẫn dùng snapshot cũ; không sửa catalog để thay đổi lịch sử.
- Nếu dialog báo lỗi, sửa ngay field viền đỏ và thông báo bên dưới. **Hủy** không lưu dữ liệu; sau conflict có thể sửa dữ liệu rồi lưu lại mà không tạo bản ghi trùng.

## An toàn dữ liệu local

- Mở **Sao lưu & khôi phục**, chọn **OneDrive**, **Google Drive** hoặc **USB / NAS / thư mục khác**, sau đó bật lịch backup. POS tự phát hiện cloud client phổ biến; nếu chưa tìm thấy, cài/đăng nhập ứng dụng provider rồi dùng **Chọn thư mục** để chọn thư mục đồng bộ, không cần nhập đường dẫn thủ công. Không chỉ lưu cùng ổ vật lý với database.
- Chạy **Sao lưu ngay** ở đầu trang hoặc **Sao lưu thủ công** trong thẻ trạng thái lần đầu và xác nhận không còn cảnh báo chưa có backup. Thông báo thành công của POS chỉ có nghĩa file `.bbbackup` hoàn chỉnh đã được tạo trên máy; phải chờ ứng dụng cloud báo đồng bộ xong và kiểm tra file trên website OneDrive/Google Drive. Ứng dụng cảnh báo nếu lịch tắt, backup chưa từng thành công, lần chạy gần nhất lỗi hoặc quá hạn.
- Khi lịch đã cấu hình, kết ca thành công sẽ tạo thêm backup. Nếu ca đã kết nhưng backup lỗi, giữ nguyên kết quả ca, ghi lại thông báo và sửa thư mục/quyền ghi rồi chạy backup thủ công; không kết ca lần nữa để thử.
- Trước restore, kiểm tra preview phải đúng tổ chức/chi nhánh/thiết bị và app/schema tương thích. Không chọn chính file database đang chạy làm điểm đến backup. Package hỏng/hash sai phải bị từ chối mà không đổi dữ liệu live; nếu restore lỗi, đóng/mở lại app và xác nhận không còn trạng thái phục hồi chờ xử lý trước khi retry. Khi restore được xếp lịch, toast chỉ xác nhận ngắn gọn; đường dẫn safety backup đầy đủ nằm trong alert trên trang và phải xuống dòng, không được che hoặc làm tràn giao diện.
- Sau restore và restart, kiểm tra order/ca/report cùng tài sản người dùng (ví dụ ảnh món), rồi tạo backup mới trước khi mở bán.
- File backup thuộc quyền sở hữu của khách hàng và không tự gửi lên cloud Pos.

## Thiết lập cửa hàng và nhập dữ liệu ban đầu

- Sau khi tạo quản trị viên đầu tiên, đăng nhập và mở ca, app mở `/store-setup`. Wizard tám bước lưu tiến độ trên máy; có thể bấm **Vào bán hàng** và quay lại **Nhập dữ liệu → Hướng dẫn thiết lập** để tiếp tục, không cần hoàn tất mọi tích hợp trước khi dùng local sales.
- Mở **Nhập dữ liệu** và dùng đúng template CSV được app cung cấp cho danh mục, món, option, khách hàng, nguyên liệu, tồn đầu kỳ và nhà cung cấp. CSV v1 là format canonical; XLSX chưa được hỗ trợ. Preview toàn bộ lỗi trước khi commit.
- Chọn rõ policy duplicate: **Từ chối** để dừng an toàn, **Bỏ qua** để giữ bản ghi cũ, hoặc **Cập nhật** để thay dữ liệu có cùng stable key. Không đổi policy giữa preview và commit.
- Import theo thứ tự phụ thuộc; rollback batch mới nhất trước. Nếu app báo có batch phụ thuộc mới hơn, không sửa/xóa SQLite: rollback dependency trước hoặc giữ nguyên và escalation.

## Công thức, trừ kho và giá vốn

- Khai báo một đơn vị canonical cho từng nguyên liệu và dùng đúng đơn vị đó trong tồn đầu kỳ, nhập hàng và công thức. Phiên bản này chưa tự quy đổi `kg↔g` hoặc `l↔ml`; cần chuẩn hóa dữ liệu trước khi import.
- Công thức biến thể thay thế công thức mặc định của món. Với combo, mỗi component dùng công thức product/variant của chính component; kiểm tra tồn thử trước khi mở bán.
- Không lưu trữ nguyên liệu đang được dùng bởi món còn bán. Nguyên liệu inactive sẽ chặn movement bán để tránh trừ kho thiếu một phần; cập nhật công thức hoặc kích hoạt lại nguyên liệu trước khi retry.
- Giá vốn `0` chỉ được coi là đã biết khi có phiếu nhận hàng giá `0` hợp lệ (ví dụ hàng tặng). Tồn tạo bằng kiểm kê nhưng chưa có giá phải tiếp tục hiện cảnh báo thiếu giá vốn; không nhập receipt giả để làm báo cáo “đủ”.
- Hoàn một phần/toàn bộ hoặc hủy giao dịch tạo movement đảo tương ứng và giữ movement gốc. Không điều chỉnh/xóa ledger bằng SQLite; đối chiếu order code, actor, ca và lý do trong lịch sử.

## Duyệt một lần cho đổi giá và bán vượt tồn

- Thu ngân có thể mở yêu cầu nhưng không thể tự duyệt. Quản lý nhập tài khoản/mật khẩu trực tiếp trong dialog; mật khẩu bị xóa ngay sau lần thử và không được lưu vào đơn hoặc audit.
- **Đổi giá:** kiểm tra món, giá trước/sau và lý do trước khi duyệt. Audit của đơn lưu riêng người yêu cầu và người duyệt.
- **Bán vượt tồn:** chỉ duyệt sau khi kiểm tra số thiếu và lý do nhập bù. Phê duyệt chỉ áp dụng cho món/combo và số lượng đang hiển thị; muốn tăng số lượng phải tạo lần duyệt mới.
- Không đọc mật khẩu cho thu ngân, không dùng chung tài khoản và không duyệt khi lý do mơ hồ. Sau thanh toán, đối chiếu movement kho, mã order và audit requester/approver.

## Báo cáo chi nhánh (chuỗi nhỏ, không cloud)

- Mỗi chi nhánh chạy database riêng. Cuối kỳ, mở **Báo cáo chi nhánh**, chọn đúng kỳ và lưu file `.posreport` vào thư mục gửi cho quản lý chuỗi.
- File có checksum SHA-256 nên thay đổi ngoài ý muốn sẽ bị từ chối khi tổng hợp. Đây không phải chữ ký số; chỉ nhận file qua kênh nội bộ đã duyệt và không chỉnh sửa file bằng tay.
- Ở bộ chọn ngày, bấm ngày trong Calendar và nhìn lại ngày hiển thị trên nút trước khi xuất (nhất là kỳ qua tháng). File JSON sai/thiếu, rỗng hoặc quá 8 MB sẽ hiện tên file và lý do; các file hợp lệ còn lại vẫn được tổng hợp. Người chỉ có quyền `Reports.Orders` có thể xuất nhưng không được nhập/tổng hợp. Nếu không thấy file vừa chuyển, kiểm tra thư mục/đường dẫn rồi chọn lại file, không chỉnh sửa file gốc.
- Tại quản lý chuỗi, cần quyền `Data.ImportManage` để chọn nhiều file và xem tổng hợp. Export ID trùng hoặc bản xuất lại cùng chi nhánh/kỳ bị bỏ qua; kỳ chồng lấn cùng chi nhánh và file thuộc tổ chức khác bị từ chối.
- Không có đồng bộ realtime hoặc lịch sử import: mỗi lần tổng hợp phải chọn trọn bộ file của kỳ, tự đối chiếu đủ chi nhánh và đọc toàn bộ cảnh báo trước khi dùng số liệu.
- Sau khi xuất/nhập, đối chiếu doanh thu hôm nay, đơn trong lịch sử và sổ quỹ ở **từng chi nhánh**; nhập báo cáo không được tạo đơn/bút toán. Trước khi restore từ `.bbbackup`, đóng mọi công cụ ngoài POS đang mở database SQLite, làm theo quy trình backup/restore và kiểm lại ba màn hình sau khi khởi động lại. Không restore trên dữ liệu thật chỉ để thử báo cáo.

## Không được làm

Không chia sẻ secret, không ép restore khi payment unresolved, không xem preview/loopback là chứng nhận thiết bị. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.

## Lỗi thường gặp và xử lý an toàn

- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.

## Bài thực hành và tiêu chí đạt

**Bài tập:** Cấu hình một flow, từ chối thao tác thiếu lý do, đối soát report/cash/audit và xuất diagnostic đã redaction.

Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).

## Offline, provider và thiết bị

Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).
