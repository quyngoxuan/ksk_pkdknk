# Liên thông batch native

Ứng dụng mở một màn hình WinForms native. Chọn **Liên thông nhiều hồ sơ (mới)** để lọc theo đơn vị/đợt khám, kiểm tra điều kiện, chọn chứng thư Windows và ký/gửi tuần tự từng hồ sơ. **Giao diện liên thông cũ** vẫn có thể mở riêng trong WebView2; màn hình batch không dùng WebView2.

Mỗi lần chạy tạo một `LienThongBatch` và một `LienThongBatchItem` cho từng lần khám. API chỉ lưu hash SHA-256 của XML, thời điểm ký/gửi, message ID, mã giao dịch, trạng thái/lỗi và response (tối đa 200 KB); XML, chữ ký Base64 và JSON envelope không được ghi vào database. Thay đổi dữ liệu sau khi tạo XML yêu cầu tạo/ký XML mới. Timeout khi gửi được đánh dấu `Uncertain`; cần đối soát với cổng trước khi gửi lại.

## Cấu hình server

1. Từ thư mục dự án, chạy `KSK_API\.venv\Scripts\python.exe KSK_API\tools\deploy_lienthong_batch.py` để áp migration `deploy_lienthong_batch.sql` lên database `PKNK_KSK` (hoặc chạy SQL migration bằng SSMS).
2. Trong `KSK_API/.env`, đặt `KSK_BATCH_API_KEY` thành một chuỗi ngẫu nhiên dài và đặt `LIEN_THONG_BATCH_RETENTION_DAYS` theo chính sách lưu trữ của đơn vị (mặc định 90 ngày).
3. Khởi động lại FastAPI để nạp cấu hình.

API sẽ xóa batch đã quá hạn khi khởi động, tối đa mỗi 24 giờ và trước khi truy vấn nhật ký. Các endpoint đọc/ghi nhật ký batch yêu cầu header API key.

Có thể sinh khóa bằng `KSK_API\.venv\Scripts\python.exe -c "import secrets; print(secrets.token_urlsafe(48))"`. Không đưa khóa đó vào mã nguồn hoặc gửi qua chat; nhập vào `.env` trực tiếp trên server và vào ô cấu hình desktop tại máy ký.

## Cấu hình desktop

Mở **Cấu hình API**, nhập cùng `KSK_BATCH_API_KEY` trong ô **Batch API key**, rồi lưu. Ứng dụng mã hóa khóa bằng Windows DPAPI cho tài khoản Windows hiện tại trong `ini.txt`. Không sao chép chuỗi đã mã hóa sang tài khoản Windows khác; nhập lại khóa trên từng máy ký.

USB Token/private key và PIN không được ghi vào database hay file cấu hình. Chứng thư được dùng tuần tự qua Windows CSP/KSP. Chưa có thử ký/gửi thực tế nếu máy chưa cắm Token và chưa được chủ đơn vị phê duyệt việc gửi dữ liệu thật.

## Cổng CSDL sức khỏe Bộ Y tế - JSON

Màn hình **Liên thông CSDL sức khỏe BYT (JSON)** là luồng riêng, không thay đổi luồng XML/HSSK cũ. Luồng này lấy dữ liệu JSON `tren_18` từ API KSK theo ví dụ tại Phụ lục 02 của tài liệu kết nối 2026, sau đó gọi:

- `POST /api/auth/login` để lấy Bearer Token;
- `POST /api/platform/data-sync/push` với header `service-type: 100` và `data_type: json/base64`.

Trong **Cấu hình API**, nhập Base URL Sandbox/Production, Agent Account, mật khẩu, Sender ID và Receiver ID do Trục dữ liệu Bộ Y tế cấp. Tài khoản và mật khẩu được bảo vệ bằng Windows DPAPI theo tài khoản Windows đang sử dụng; không lưu PIN USB Token.

Luồng BYT JSON hiện ký RSA-SHA256 trên chuỗi `UPPERCASE(SHA256(header)) + "." + UPPERCASE(SHA256(data))`; `data` là chuỗi Base64. Mã phiên bản lấy từ phản hồi đăng nhập. Sau khi Trục tiếp nhận, công cụ gọi `/api/platform/audit/status` và chỉ ghi thành công khi có xác nhận đồng bộ. Xem [hướng dẫn ký/gửi JSON](HUONG_DAN_KY_GUI_JSON_BYT.md) để kiểm tra từng hồ sơ và nhật ký.
