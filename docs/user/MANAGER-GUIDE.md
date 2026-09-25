# Hướng dẫn Quản lý

> **2026-09-26 website ORKOI (bản Portal phát triển, schema 1):** Trang chủ có hai cột và hình thu ngân để giới thiệu cách hiển thị đơn; các con số, món và nút trong hình **chỉ minh hoạ**, không thể tạo hay thu tiền từ website. Xem gói qua **Bảng giá/Xem gói**, xem trang cài qua **Bản Windows/Tải và cài đặt**; Microsoft Store hiện chỉ mở tìm kiếm ORKOI, Google Play chưa có app. `/pricing` không lặp nút Store ở cuối. Nếu cần tra đơn cũ, dùng liên kết chân trang và kiểm mã đơn thật; không lấy mã mẫu #OR-8924 để đối soát. Pilot OFF: không chuyển khoản thuê bao theo hình mẫu. No impact POS bán hàng, sao lưu, license đã cấp, cấu hình hay gói cài; Owner Product Operations, browser synthetic 57/57, LICWEB-01/02/06/16/21/25/26 RETEST REQUIRED, UAT độc lập NOT RUN.

> **2026-09-25 Portal ORKOI navigation:** Header/footer nay hiển thị danh sách điều hướng nhất quán bằng component Shadcn; trên màn nhỏ, bốn link chính chia hai hàng. Dùng Tab/Enter hoặc chạm để mở giá, cài đặt, hỗ trợ, tài khoản; khi JavaScript không chạy, link vẫn mở trang đầy đủ. Nếu thiếu link sau cập nhật, refresh, thử URL `/pricing` hoặc `/account`, rồi báo hỗ trợ; đừng chuyển tiền lần hai khi chưa đối soát đơn. Không đổi chức năng POS tại quầy, dữ liệu/licence, config, backup hay cài đặt Windows. Edge synthetic 57/57, manual LICWEB-01/02/06/16/21/25/26 RETEST REQUIRED. Owner Product Operations, schema 1.

> **2026-09-25 website ORKOI · Unpoly + Shadcn:** Link Giá, Hỗ trợ, Cài đặt và Trang chủ nay mở nhanh phần nội dung, có thể dùng Tab/Back và vẫn mở trang bình thường khi tắt JavaScript. Chọn gói vào trang tài khoản rồi nhập email và bấm link dùng một lần; không điền mật khẩu. Khi chủ tài khoản tải licence kỳ/tra cứu đơn cũ, đó vẫn là tải/nộp trang đầy đủ; không đóng trang lúc chờ thanh toán và không thử chuyển khoản thêm nếu không thấy kết quả, hãy đối chiếu theo mã đơn. Nếu trang đổi không đúng hoặc báo lỗi, refresh rồi liên hệ hỗ trợ với mã đơn đã che PII. Pilot OFF: không thanh toán thuê bao. No impact đối với POS tại quầy, licence đã cấp, cấu hình, schema, backup và gói cài; manual LICWEB-01/02/06/16/21/25/26 RETEST REQUIRED. Owner Product Operations; evidence Edge synthetic 57/57, HTTPS/live UAT NOT RUN.

> **2026-09-25 ORKOI website:** Tên website/gói mới là ORKOI, bố cục trang đầu đổi sang hai mảng trắng/xanh; thao tác xem giá ở `/pricing`, lấy link email tại `/account`, tra đơn cũ ở chân trang không đổi. File `.bblicense`, mã đơn và tên publisher trong gói cài vẫn là phiên bản đã phát hành; khi hướng dẫn khách mở POS, dùng tên đang hiển thị trên máy của họ. Pilot thanh toán chưa mở; không yêu cầu chuyển khoản. No impact đối với bán hàng, backup, cấu hình, schema, POS installer; owner Product Operations, manual website UAT RETEST REQUIRED.

> 2026-09-25 Portal UI update: ZANA website puts plan comparison only on `/pricing`; account access remains via emailed one-time link, even with new checkout disabled. Existing one-time licences remain valid; use footer **Tra cứu đơn cũ** to retrieve an issued file. `/portal` redirects to pricing; installer instructions are under Tải và cài đặt. No POS workflow, config, data format or backup change. Website/UI manual retest required; pilot is not open for payments.

**Mở ca — nhập tiền đầu ca (desktop development/schema 1, 2026-09-25):** Nhập hoặc dán số tiền VND, chữ/ký tự không phải số sẽ bị lọc ngay khi gõ; màn hình thêm dấu phân cách hàng nghìn. Trống hoặc lớn hơn 999.999.999.999 ₫ thì báo lỗi dưới ô, không tạo ca. Sau khi bấm **Bắt đầu ca**, kiểm tra ca và tiền đầu ca đã lưu trước khi thử lại nếu phản hồi chậm; không mở trùng. Phiên bản desktop mới phải được cập nhật sau backup và khởi động lại; không cần thay cài đặt hay quyền. Owner Product Operations; US00-05/09…16 manual RETEST REQUIRED; bUnit/WebView tự động không thay kiểm tra gõ, dán, blur, restart trên máy thử.

**HĐĐT Xinvoice — bản thử nghiệm 2026-09-25, schema 1:** Sau khi có pháp nhân và tài khoản Casso/Xinvoice, người quản trị nhập `app_id`/`app_secret` trong Cài đặt (không gửi qua chat), nhập ký hiệu hóa đơn đã được cấp, bấm kiểm tra kết nối. Kiểm tra kết nối **không** chứng minh quyền phát hành; chưa bật Mandatory hoặc dùng cho đơn thật trước khi kế toán xác nhận hồ sơ, ký hiệu và UAT provider. Bản thử nghiệm chỉ tự xuất đơn không thuế, không giảm giá/phí, khớp tổng thanh toán. Nếu mất phản hồi hoặc thấy **Chưa rõ**, giữ nguyên yêu cầu, tra cứu bằng mã đơn trên cổng Xinvoice và hỏi Casso; không nhấn phát hành lại. Điều chỉnh, tải file và gửi lại email thực hiện trên cổng nhà cung cấp. Đơn SePay cũ không chuyển thành Xinvoice và phải đối soát riêng. Owner: Product Operations; live issuer evidence NOT RUN; no impact to PayOS or data schema.

**Checkout (desktop candidate 2026-09-24):** Gắn/đổi khách tại màn hình **Bán hàng** trước khi thanh toán; checkout không lặp ô khách hàng, nhưng hồ sơ đã gắn vẫn đi vào đơn đã trả. Bên cạnh **Đơn hàng**, nhấn **Ghi chú** để nhập/sửa; **Hủy** bỏ thay đổi, **Lưu ghi chú** đưa ghi chú vào đơn khi thanh toán. Sau khi đơn đã chốt không sửa ghi chú ở checkout. QR không hiển thị tham chiếu trong giao diện checkout; khi lỗi cần hỗ trợ đối soát theo mã đơn và reference đã lưu ở dữ liệu thanh toán/đối soát, không tạo QR hoặc yêu cầu trả thêm.

**QR PayOS (candidate 2026-09-25, schema 1):** Chọn **QR** để POS tự tạo mã. Khi PayOS xác minh đúng chữ ký, reference và **toàn bộ số tiền**, POS **tự lưu đơn** và chuyển về Bán hàng; không cần nhấn **Xác nhận thanh toán** lần nữa. Nếu chưa xác minh/mất mạng, giữ nguyên đơn, dùng **Kiểm tra lại** cùng reference; không yêu cầu khách chuyển lần nữa. Sau restart hình QR có thể mất nhưng reference vẫn dùng để tra cứu. Nếu PayOS đã báo PAID mà POS chưa lưu đơn, **không quét/chuyển lại**; kiểm tra đối soát rồi thử xác nhận lại trên cùng phiên hoặc liên hệ hỗ trợ. Nếu chỉ in lỗi, đơn đã paid và có thể in lại. Split tiền mặt + QR, tiền mặt và thẻ độc lập vẫn cần thu ngân xác nhận. Owner xác nhận ngày 2026-09-25 đã thử trên bản cài mới: PayOS báo thành công và POS tự lưu đơn không cần bấm xác nhận (**US25-01 PASS lịch sử do owner xác nhận; RETEST REQUIRED trên bản có xử lý licence hết hạn 2026-09-25**). Chưa có xác nhận riêng về lỗi lưu/in, thanh toán kết hợp hay đối chiếu sao kê độc lập; kiểm theo quy trình hỗ trợ trước khi dùng cho ca bán rộng.

**Thanh toán kết hợp (desktop candidate 2026-09-24):** Mặc định POS chỉ hiện các cách thanh toán riêng; Kết hợp (tiền mặt + PayOS QR) được ẩn cả trong checkout lẫn cài đặt. Khi cửa hàng thực sự cần, quản trị triển khai đặt `POS_SPLIT_CASH_QR_ENABLED=1` và khởi động lại POS; vẫn cần bật Tiền mặt và cấu hình PayOS hợp lệ. Tắt flag không xóa lịch sử hay giao dịch split đang chờ: kiểm tra đúng reference cũ trước khi xác nhận, không yêu cầu khách chuyển lần hai. Cấu hình chuẩn: [CONFIGURATION.md](../deployment/CONFIGURATION.md). UAT thực tế chưa ký.

**HĐĐT Xinvoice bản Debug (2026-09-25, development/schema 1):** Cài đặt → Máy in & hóa đơn → HĐĐT Tùy chọn → Xinvoice; bản Debug chỉ tạo nháp, không phát hành thật. Chỉ người phụ trách duyệt trên cổng Xinvoice; nháp không phải hóa đơn hợp pháp. Trước khi thử phải rotate secret đã lộ, nhập credential mới trên máy thử, cấp scope draft + read nhưng không cấp issue. Nếu báo chưa rõ, kiểm tra trên Xinvoice theo mã đơn, không bấm tạo lại. Bản Release vẫn gọi phát hành thật, chưa nghiệm thu; không dùng với khách. Không thay cấu hình hệ thống/schema/backup, cần cài bản desktop mới và restart. Owner Product QA, chưa có UAT độc lập.

**Bảng giá website (2026-09-25 candidate):** quán tự cài xem giá tháng/năm của 4 gói; muốn hỗ trợ cài đặt xem 4 báo giá gói năm đầu tại `/pricing` rồi liên hệ ORKOI, **không thanh toán gói triển khai trên website**. Đây không phải mua vĩnh viễn: hết năm đầu cần gia hạn thuê bao theo giá được thông báo tại thời điểm đặt kỳ mới. Thiết bị, VAT, lịch hỗ trợ và phạm vi nhập menu phải được xác nhận riêng; pilot đang tắt thì không chuyển khoản. Không cần mua máy của ORKOI, nhưng phải kiểm tương thích thiết bị trước khi cam kết.

**Website ZANA (2026-09-24 candidate):** Khách chọn gói trên `/pricing`, nhập email ở `/account` và mở link xác minh một lần (15 phút) trước khi xem đơn của mình. Không yêu cầu tạo mật khẩu. Chưa hướng khách chuyển khoản: pilot thanh toán mặc định tắt, quyền theo gói trong POS chưa hoàn tất. Website không còn trang backup; chỉ thực hiện sao lưu/khôi phục theo mục **Sao lưu & khôi phục** của ứng dụng và quy trình dưới đây. Licence vĩnh viễn đã cấp giữ nguyên. Operator owner: Product Operations; synthetic Portal 55/55; email thực, PayOS, triển khai độc lập NOT RUN.

**Gói thuê bao — bản thử 2026-09-25 (development/schema 1):** Chưa mua gói mới để dùng thật: pilot thu tiền mặc định tắt, menu desktop/mobile ẩn các mục ngoài gói sau khi import licence đã ký hoặc khởi động lại; trong màn bán hàng cũng ẩn tạo/gắn khách, chuyển bàn, gửi bếp, coupon/khuyến mãi và đổi điểm nếu gói không có quyền tương ứng (giảm thủ công vẫn là thao tác bán hàng). Nếu licence thuê bao hết hạn khi khách đã chuyển khoản PayOS cho **QR đầy đủ đã tạo trước hạn**, dùng **Kiểm tra lại** trên đúng tham chiếu cũ, không tạo QR mới; POS chỉ lưu đơn sau xác minh provider. Đối soát với ngân hàng và gia hạn nếu giao dịch vẫn Pending/Unknown; bán hàng mới bị chặn. Mở URL trực tiếp của module ngoài gói cũng bị từ chối. Hỗ trợ, cài đặt và sao lưu vẫn dùng được theo quyền/toggle để gia hạn và xuất dữ liệu. server tự chặn gói thiếu `self-order`/`waiter-lan` khi gửi yêu cầu QR hay tạo/sửa bill waiter và chặn nhập/hoàn tất đơn online khi gói thuê bao thiếu `sales` hoặc hết hạn. Đơn online đã nhập nhưng chưa hoàn tất phải đợi gia hạn; không ghi nhận đã thanh toán ở POS cho đến lúc hoàn tất. Việc giới hạn tính năng chưa hoàn tất ở mọi đường ghi dữ liệu. Khi một trang báo không đủ quyền, quản lý kiểm riêng quyền nhân viên và gói/hạn dùng ở Hỗ trợ; không đổi gói bằng cách sửa file/SQLite, không trả tiền lần nữa nếu giao dịch PayOS đang chờ. Trước cập nhật sao lưu, cài đúng bản desktop và khởi động lại; quay về bản đã duyệt chỉ theo hướng dẫn Support, không dùng để lách licence. No impact đến dữ liệu/backup/uninstall hay cài đặt của cửa hàng từ lát thử này; kiểm thử máy Store và Android chưa chạy.

**Bản quyền — 2026-09-25 (development/schema 1):** Ở **Hỗ trợ**, chọn file `.bblicense` rồi **Kích hoạt**. File rỗng, JSON sai, chữ ký sai, ngày không hợp lệ hoặc licence cũ hơn sẽ báo lỗi ngay dưới ô file và không thay bản quyền đang dùng. Chọn lại file hợp lệ, không tạo giao dịch mua mới chỉ để thử lỗi. Sau khi nhập, đóng/mở lại POS và xem trạng thái cùng mã licence ở **Hỗ trợ**. Licence hết hạn chặn bán mới nhưng vẫn mở màn hình hỗ trợ; không có kênh cập nhật thì không có gói tải. Đây là hướng dẫn bản desktop mới: Windows WebView 4/4 (gồm file quá cỡ, nhấn hai lần và retry update bị từ chối kết nối), POS quyền 2/2; chưa xác nhận trên MSIX production, máy sạch hoặc update/rollback. Owner Product QA; backup/config/schema không đổi, desktop cần cập nhật.

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập

## Ghi chú bản thử bảo vệ installer — 2026-09-24

No impact đến thao tác quản lý, quyền, dữ liệu và sao lưu: `-ProtectAssemblies` chỉ là tùy chọn build thử của người triển khai, không phải cài đặt tại cửa hàng. Không cài bản protected MSIX khi chưa có gói được Microsoft Store phân phối, kết quả thử chức năng trên gói đã cài và phê duyệt US-20 (chứng thư production riêng chỉ áp dụng nếu sau này phát hành trực tiếp); khi hỗ trợ lỗi khởi động/licence sau cập nhật, giữ backup và liên hệ Deployment theo [runbook](../support/RUNBOOKS.md). Phiên bản/schema: current development build/1; owner: Product Operations; bằng chứng: US-20 guide 2026-09-24; chưa được dry-run độc lập.

## Chọn gói licence cho quán — đề xuất 2026-09-24

Lite dự kiến đủ các tác vụ hằng ngày: quản lý món/thực đơn, bán hàng/thanh toán, đơn hàng/bill đang mở, bàn/khu vực, hồ sơ khách hàng và khuyến mãi; Mini chỉ dành cho bán tại quầy không quản lý bàn. Standard gồm Lite và thêm đặt bàn, QR tự gọi món, thiết bị phục vụ LAN, nhân sự và giá nâng cao;  Pro F&B thêm kho/công thức, loyalty và báo cáo chi nhánh bằng file. Backup local và báo cáo cơ bản có trong cả bốn gói. Trang tài khoản/checkout/tải licence kỳ chỉ có trong pilot tắt mặc định; chưa qua PayOS thật và chưa khóa quyền gói trong POS, nên thao tác vận hành không đổi. **Website bản thử này đã dừng tạo đơn mua một lần mới**; các file licence vĩnh viễn đã cấp vẫn hoạt động và có thể tra cứu/tải lại theo mã đơn + số điện thoại. Giá thuê bao được cấu hình trên server (mặc định 39/69/99/149 nghìn đồng/tháng, giá năm mặc định bằng 10 tháng nhưng có thể cấu hình riêng), hiển thị 16 hàng chức năng Có/Không (ba hàng thực đơn/bán hàng/bill cùng quyền `sales`) nhưng **chưa mở bán chính thức** — không thu định kỳ hay hứa tự động gia hạn với khách. Xem [ma trận đề xuất và giới hạn hiện tại](../product/PLAN-FEATURES.md): phiên bản này **chưa kiểm soát quyền module đồng nhất trên route/store**; không hứa với quán rằng mua Lite đã khóa toàn bộ module Pro cho đến khi có bản ký tin cậy qua retest. Không cam kết giới hạn chi nhánh/thiết bị theo con số của gói cũ: chính sách thuê bao còn TBD. Không hướng khách mới đến `/portal` để mua một lần nữa; dùng trang `/pricing` để xem gói, và `/contact` khi pilot thuê bao chưa mở. Chủ đơn cũ giữ mã đơn, số điện thoại và link tải licence, không chia sẻ chúng công khai. No impact đến cách thao tác POS, schema, backup hay đường dẫn dữ liệu; cần đào tạo người bán về thay đổi diễn đạt gói trước khi giới thiệu giá. Owner: Product Operations; evidence: US-20 synthetic tests 2026-09-24; chưa dry-run độc lập.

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

**Điều khiển icon (bản desktop dev/schema 1, 2026-09-25):** Nhóm nút phân trang của Khách hàng/Bàn/Đơn hàng/Lịch sử chỉ có mũi tên *trong* nút Trước/Sau; nút ở trang đầu/cuối vẫn bị khóa đúng trạng thái. Kho chỉ hiện icon X trong **Hủy sửa** khi đang sửa, không có icon X đứng riêng khi tạo mới. Dialog Hủy/hoàn tiền không có icon X rời trước các lựa chọn. Nếu vẫn thấy icon rời sau khi cập nhật và khởi động lại desktop, chụp màn hình đã che dữ liệu rồi báo hỗ trợ; không chỉnh SQLite. Không đổi số trang, kết quả lọc hoặc ledger. Owner Product Operations; manual màn hẹp/bàn phím chưa xác nhận.

- Dưới danh sách món, dùng **Trước** / **Sau** để chuyển trang; mỗi nút có một mũi tên và số trang nằm giữa. Trang đầu khóa **Trước**, trang cuối khóa **Sau**; đổi bộ lọc đưa danh sách về trang đầu. Nếu còn mũi tên đứng riêng ngoài nút, kiểm tra phiên bản ứng dụng rồi báo hỗ trợ (bản desktop development/schema 1, 2026-09-25).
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
- **Đổi giá:** kiểm tra món, giá trước/sau và lý do trước khi duyệt. Nếu để trống lý do hoặc nhập giá không hợp lệ, sửa tại chính ô báo lỗi trước khi duyệt; không xác nhận một đơn chưa có lý do. Audit của đơn lưu riêng người yêu cầu và người duyệt.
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
