# SKNN LIÊN THÔNG

> Bản hiện tại dừng ở **Bước 2: kiểm tra điều kiện dữ liệu**. Hai lựa chọn trên màn hình chính mở màn hình kiểm tra XML/JSON; chưa ký/gửi. Xem `BUOC_2_KIEM_TRA.md` để thao tác. Các mô tả luồng gửi bên dưới là phần mã đã chuẩn bị, chưa phải phạm vi kiểm thử bước này.

Ứng dụng Windows riêng cho dữ liệu OHC/MariaDB, kèm FastAPI mở rộng. Bản trên máy này dùng API `http://127.0.0.1:8012`. API cũ `192.168.100.135:8011` không bị thay thế.

## Mở ứng dụng

Mở `publish/SKNN_LIENTHONG.exe`. Máy cần .NET 8 Desktop Runtime và driver USB Token; không cần WebView2. API key đã được cấu hình trên máy này bằng Windows DPAPI. Khi chuyển sang máy hoặc tài khoản Windows khác, nhập lại API key trong Cài đặt.

Sau khi khởi động lại máy, mở PowerShell tại `api_backend` và chạy `./start.ps1` trước khi mở tool. Để cài môi trường API trên máy khác, chạy `./setup.ps1`, rồi sửa `.env` theo `.env.example`. Không chuyển file `.env` hoặc `ini.txt` qua kênh công khai.

## Chức năng

- Chọn/tìm đơn vị, chọn đợt khám; tải đủ các trang hồ sơ; lọc ngày khám và trạng thái gửi ở luồng XML.
- Xem chi tiết hồ sơ OHC, xem/lưu XML, xem/lưu JSON.
- Bổ sung trường dữ liệu chuẩn cho từng hồ sơ; lưu riêng trong SQLite, không sửa dữ liệu khám gốc.
- Menu **Danh mục & mã liên thông**: nhập thông tin cơ sở, giá trị dùng chung và ánh xạ mã xét nghiệm nội bộ sang mã chuẩn.
- Chọn chứng thư từ Windows CurrentUser/My, ký RSA-SHA256 tuần tự bằng CSP/KSP và xác minh chữ ký trước khi gửi.
- Gửi HSSK XML qua backend; gửi BYT JSON trực tiếp từ desktop, giữ cách tạo header và chuỗi ký của tool hiện có.
- Nhật ký riêng cho HSSK/BYT, mã giao dịch, phản hồi, xuất lỗi XML ra Excel, thử lại batch Failed, công cụ ảnh chữ ký/Base64.
- Khóa hồ sơ đang xử lý/đã thành công/chưa rõ kết quả; thay đổi dữ liệu nguồn hoặc cấu hình sau khi tạo batch sẽ chặn ký/gửi và yêu cầu tạo lại.

## Cấu trúc và định danh

`desktop/` là mã nguồn ứng dụng .NET 8 WinForms. `api_backend/` là FastAPI cũ đã được bổ sung các chức năng liên thông. `publish/` là bản chạy. `api_backend/data/linkage.sqlite3` chứa nhật ký và trường bổ sung; cần sao lưu cùng backend.

Trong OHC, `healthcare_session.healthcare_id` / `phr_records.exam_id` là **mã đợt khám**. `phr_records.phr_id` là **mã hồ sơ cá nhân**. Các endpoint tương thích `/exams/{id}/...` của tool dùng **phr_id**, còn `campaign_id` dùng mã đợt khám. Không hoán đổi hai loại mã này.

## Dữ liệu đã đối chiếu

Đã đọc cấu trúc MariaDB `ohc062026` và API nguồn bằng cấu hình có sẵn trên máy. Danh mục xác nhận giới tính 1 = Nam, 2 = Nữ; trạng thái 7 = Hoàn thiện, 9 = Đã trả trên APP. Mặc định chỉ hai trạng thái này được xét đủ điều kiện.

Backend đọc `patient`, `id_infomation_table`, `heathcare_result`, `final_conclusion`, các bảng khám lâm sàng `illnesses_heathcare_result`/`ihr_extra*` và xét nghiệm `test_indicators_phr_result`. Không coi `exam_content` là JSON vì cột này thực tế là số nguyên. Ngày khám hỗ trợ ISO và dd/MM/yyyy.

`LINKAGE_FINAL_CONCLUSION_TYPE=1` chọn kết luận loại 1; cần kiểm tra loại kết luận phù hợp ở bản OHC đang sử dụng. Nội khoa tổng hợp không tự tách thành kết luận từng chuyên khoa nếu không có dữ liệu tương ứng. Không tự điền giá trị “bình thường”, mã địa bàn, mã nghề nghiệp hoặc mã xét nghiệm chuẩn.

## Cấu hình trước khi gửi

1. Trong **Danh mục & mã liên thông**, nhập mã cơ sở/GLN và những giá trị thực sự dùng chung; ánh xạ các xét nghiệm. Các trường bắt buộc chưa có dữ liệu sẽ hiển thị trên danh sách.
2. Chọn hồ sơ và mở **Bổ sung dữ liệu chuẩn** để điền các trường còn thiếu, ví dụ mã dân tộc, địa bàn, nghề nghiệp, chữ ký người kết luận. Việc sửa các trường này không ghi vào MariaDB.
3. HSSK XML: cấu hình `LIEN_THONG_BASE_URL`, tài khoản, mật khẩu, Sender ID/Receiver ID trong `api_backend/.env`, rồi khởi động lại API.
4. BYT JSON: cấu hình cổng Sandbox/Production, Agent account, mật khẩu và Sender ID/Receiver ID tại Cài đặt desktop. Các bí mật được lưu bằng DPAPI.
5. Kiểm tra mẫu tại Sandbox với tài khoản được cấp. Chưa xác minh chữ ký/gói gửi với cổng thật. Cách chuẩn hóa chuỗi ký và quy ước nhiều kết quả CLS của JSON được giữ theo tool cũ: các cột phân cách bằng dấu chấm phẩy, giữ cùng thứ tự. XML dùng một nhóm CLS cho mỗi chỉ số.

Không lưu PIN/khóa riêng của Token. Không tự thử PIN. Chỉ ghi nhận thành công khi có phản hồi chấp nhận; HTTP 200 không có mã xác nhận được giữ ở trạng thái chưa rõ kết quả.

## API bổ sung

Mọi đường dẫn bên dưới có tiền tố `/api/v1` và yêu cầu `X-API-Key` bằng `OHC_LINK_API_KEY`. Các API đọc cũ được giữ nguyên.

| Phương thức | Đường dẫn | Chức năng |
|---|---|---|
| GET | `/linkage/status` | Kiểm tra phiên bản và cấu hình liên thông |
| GET | `/linkage/companies` | Danh sách đơn vị theo cấu trúc desktop |
| GET | `/exam-campaigns?company_id=...` | Danh sách đợt khám |
| GET | `/exam-campaigns/{id}/exams` | Hồ sơ; company_id, exam_date, channel, page, page_size |
| GET | `/exams/{phr_id}/lien-thong/xml-preview?campaign_id=...` | XML và lỗi dữ liệu |
| GET | `/exams/{phr_id}/lien-thong/json-preview?campaign_id=...` | JSON và lỗi dữ liệu |
| GET/PUT | `/health-records/{phr_id}/linkage-fields` | Đọc/lưu trường bổ sung với kiểm tra phiên bản nguồn |
| GET/PUT | `/linkage/configuration` | Đọc/lưu ánh xạ và danh mục xét nghiệm |
| POST/GET | `/lien-thong/batches` | Tạo batch / đọc nhật ký theo channel=hssk hoặc byt |
| PATCH | `/lien-thong/batches/{batch_id}/items/{item_id}` | Cập nhật trạng thái theo trình tự |
| POST | `/lien-thong/batches/{batch_id}/items/{item_id}/reconcile` | Ghi kết quả đối soát thủ công kèm căn cứ |
| GET | `/lien-thong/exams/{phr_id}/history?channel=...` | Lịch sử từng hồ sơ |
| POST | `/lien-thong/prepare` | Tạo envelope HSSK từ XML đã ký |
| POST | `/lien-thong/push-envelope` | Gửi chính xác envelope đã chuẩn bị; kiểm tra hash/batch/message ID |

Đối soát thủ công qua API: `outcome` là `Success`/`Rejected`/`Failed`, `evidence` mô tả căn cứ ít nhất 10 ký tự; `Success` cần `transaction_code`. Chỉ dùng `Failed` khi đã xác nhận cổng **chưa nhận** để mở khóa tạo batch mới. Nhật ký đối soát được lưu riêng. Trạng thái `Success` không được tự chuyển lại để gửi trùng.

Phản hồi/lỗi chi tiết được xóa nội dung sau `LINKAGE_RETENTION_DAYS` (mặc định 90) khi đọc nhật ký. Mã hồ sơ, trạng thái, hash, mã giao dịch và khóa chống gửi trùng được giữ lại. Trường bổ sung và căn cứ đối soát nằm trong SQLite; bảo vệ và quản lý thời hạn lưu trữ theo chính sách đơn vị. XML, chữ ký số, PIN và token đăng nhập không lưu vào nhật ký.

## Kiểm thử và đóng gói

`api_backend/.venv_sknn/Scripts/python.exe -m pytest -q` (chạy tại api_backend). Cài `requirements-dev.txt` nếu môi trường chưa có pytest. `build.ps1` đóng gói desktop vào publish. Gói ZIP phát hành không chứa `.env`, `ini.txt`, dữ liệu SQLite, log hay môi trường Python.

Đã kiểm tra: 13 kiểm thử backend; đọc danh sách đơn vị, đọc hồ sơ thật, sinh XML/JSON; build .NET thành công. Chưa kiểm thử ký USB Token và gửi dữ liệu thật. Kiểm tra giao diện tự động chưa thực hiện được vì Computer Use hết thời gian chờ cấp quyền mở ứng dụng.

## Triển khai máy chủ sau này

Thư mục `api_backend/deploy` có mẫu systemd cho cổng 8011. Cài dependencies, cấu hình `.env` bằng tài khoản MariaDB chỉ có SELECT, cấp quyền ghi cho thư mục data và `linkage_mapping.json`, sao lưu SQLite. Dùng một worker để vận hành ban đầu. Không thay file cấu hình/bí mật đang dùng bằng file ví dụ. Khi chuyển desktop sang máy chủ, sửa API gốc trong Cài đặt và nhập API key của máy chủ đó.
