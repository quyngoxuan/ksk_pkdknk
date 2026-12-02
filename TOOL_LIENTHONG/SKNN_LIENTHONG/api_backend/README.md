# SKNN API Backend — 2.1.0

Bước 1: chuẩn hóa backend. Bản nội bộ chạy tại http://127.0.0.1:8012; Swagger tại /api/v1/docs khi APP_ENV=development. API trên 192.168.100.135:8011 không bị thay thế.

## Định danh và cấu trúc

- phr_id: mã hồ sơ cá nhân, khóa phr_records.phr_id.
- exam_id: mã đợt khám, khóa healthcare_session.healthcare_id.
- examination_session_id: tên tường minh trong phản hồi liên thông mới, cùng ý nghĩa với exam_id của API dữ liệu.
- patient_id: mã người khám; một người có thể có nhiều hồ sơ.
- Chi tiết trả {data: ...}. Danh sách trả {data: [...], pagination: {page, page_size, total, total_pages}}.
- page >= 1; page_size từ 1 đến 200. Trang vượt tổng số trang trả mảng rỗng.
- Mọi API dữ liệu yêu cầu X-API-Key bằng OHC_LINK_API_KEY. Swagger có nút Authorize.
- Ngày khám gốc giữ trong exam_date (dd/MM/yyyy hoặc ISO). Ngày sinh MariaDB 0000-00-00 trả null, không tự suy đoán.
- updated_from là mốc bao gồm. Offset được chuyển sang UTC; mốc không có offset hiểu là UTC. Đã kiểm tra DB hiện tại dùng UTC; cần kiểm tra lại khi chuyển máy chủ DB.

## API chính

Tiền tố của các đường dẫn bên dưới: /api/v1.

| Phương thức | Đường dẫn | Chức năng |
|---|---|---|
| GET | /health/ready | Kiểm tra kết nối thật với MariaDB; cần API key |
| GET | /companies | Đơn vị: query, page, page_size |
| GET | /examination-sessions | Đợt khám: company_id và phân trang |
| GET | /health-records | Hồ sơ: company_id, exam_id (đợt khám), status, phân trang |
| GET | /health-records/changes | updated_from bắt buộc; company_id, exam_id, phân trang; có hồ sơ xóa mềm |
| GET | /health-records/{phr_id} | Chi tiết hồ sơ cá nhân |
| GET | /health-records/{phr_id}/test-results | Kết quả xét nghiệm |
| GET | /reference-data/record-statuses | Danh mục trạng thái nguồn OHC |
| GET | /reference-data/genders | Danh mục giới tính nguồn OHC |
| GET | /health-records/{phr_id}/linkage-readiness | Điều kiện liên thông; channel=hssk hoặc byt |
| GET | /health-records/{phr_id}/xml-preview | XML chưa ký, lỗi và cảnh báo |
| GET | /health-records/{phr_id}/json-preview | JSON chưa ký, lỗi và cảnh báo |
| GET/PUT | /health-records/{phr_id}/linkage-fields | Trường bổ sung lưu riêng, kiểm tra hash nguồn |
| GET/PUT | /linkage/configuration | Ánh xạ có kiểm tra kiểu dữ liệu và version_hash |
| GET | /linkage/status | Trạng thái cấu hình, không trả bí mật |

/health là liveness công khai và không truy vấn DB; /api/v1/health/ready mới kiểm tra DB thật. Các response dữ liệu chính có mô hình cụ thể trong Swagger.

Readiness/preview có data.phr_id, examination_session_id, channel, ready, errors, warnings, source_hash. XML preview thêm xml; JSON preview thêm payload. ready=false vẫn trả HTTP 200 vì kiểm tra đã thực hiện thành công; đó không phải lỗi kết nối API.

## Tương thích và nghiệp vụ liên thông

Các API /lien-thong/batches, cập nhật item, lịch sử, đối soát, prepare và push-envelope được giữ lại. Request/response batch có mô hình trong Swagger.

Trong request batch cũ, campaign_id là mã đợt khám, từng phần tử exam_ids là phr_id. Trường exam_id trong item nhật ký cũng lưu phr_id. Đây là tên tương thích, khác ý nghĩa exam_id trên API dữ liệu.

/exam-campaigns, /exams/{id}/lien-thong/... và /linkage/companies được đánh dấu deprecated, nhóm riêng trong Swagger. Tích hợp mới dùng đường dẫn theo health-records/{phr_id}.

MariaDB được đặt TRANSACTION READ ONLY cho từng phiên kết nối. Nhật ký, khóa chống gửi trùng, trường bổ sung và đối soát ghi vào SQLite riêng, không ghi vào bảng khám. Khi triển khai nên dùng tài khoản MariaDB chỉ có SELECT.

Dữ liệu được đọc từ các bảng OHC thực tế: patient, id_infomation_table, heathcare_result, final_conclusion, illnesses_heathcare_result/ihr_extra* và test_indicators_phr_result. Không coi exam_content là JSON vì đây là cột số nguyên. Chỉ xuất mã xét nghiệm chuẩn khi có ánh xạ.

## Lỗi và nhật ký

Lỗi giữ detail để tương thích; bổ sung error.code, error.request_id và header X-Request-ID.

Ví dụ: {"detail":"Invalid API key.","error":{"code":"UNAUTHORIZED","request_id":"..."}}

401: khóa sai/thiếu; 404: không có dữ liệu; 409: xung đột phiên bản/trạng thái; 422: tham số không hợp lệ; 503: DB/kho nhật ký/cấu hình không truy cập được. Lỗi không trả SQL, thông tin đăng nhập hay dữ liệu request. Log ứng dụng ghi mẫu đường dẫn, trạng thái, thời gian và request_id; script chạy tắt access log mặc định của Uvicorn.

## Cấu hình và cấu trúc

Chạy setup.ps1 rồi start.ps1 trên máy Windows mới. Không ghi đè .env hiện có bằng file ví dụ. Đường dẫn lưu trữ tương đối được giải quyết từ api_backend, không phụ thuộc thư mục gọi lệnh. APP_ENV=development bật Swagger; production tắt tài liệu công khai.

Thông tin HSSK nằm trong .env; thông tin cơ sở/ánh xạ nằm trong linkage_mapping.json. Trạng thái hoàn tất mặc định 7,9 theo danh mục nguồn đã kiểm tra. LINKAGE_FINAL_CONCLUSION_TYPE=1 cần đối chiếu với cách phân loại kết luận tại bản OHC sử dụng.

- app/core: cấu hình, xác thực, lỗi và request ID.
- app/schemas: hợp đồng dữ liệu, request/response và ánh xạ.
- app/routers: lớp HTTP và API tương thích.
- app/linkage/service.py: điều phối dữ liệu và tạo preview.
- app/linkage/source.py: đọc/ánh xạ OHC.
- app/linkage/audit.py: nhật ký SQLite.
- app/linkage/gateway.py: kết nối cổng nhận.

## Kiểm thử

Tại api_backend chạy: .\.venv_sknn\Scripts\python.exe -m pytest -q

Cài requirements-dev.txt nếu chưa có pytest. Kiểm thử dùng dữ liệu giả/kho tạm, không gửi dữ liệu thật. Kiểm tra dữ liệu thật chỉ đọc và kiểm tra cấu trúc. Đặc tả xuất tại openapi.v2.json.

Chuẩn hóa API không có nghĩa mọi hồ sơ đã đủ trường để gửi. Trường thiếu/mã chưa ánh xạ vẫn được báo trong readiness. Chưa thử gửi đến cổng thật trong bước này.
