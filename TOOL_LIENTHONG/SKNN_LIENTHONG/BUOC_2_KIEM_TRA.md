# Bước 2 — Kiểm tra điều kiện liên thông

Mở `publish/SKNN_LIENTHONG.exe`. Backend trên máy này dùng `http://127.0.0.1:8012`.

1. Chọn **Kiểm tra HSSK (XML)** hoặc **Kiểm tra BYT (JSON)** trên màn hình chính.
2. Tìm/chọn đơn vị, chọn đợt khám rồi bấm **Tải hồ sơ**. Danh sách ban đầu có trạng thái **Chưa kiểm tra**.
3. Bấm **Kiểm tra toàn bộ**, hoặc đánh dấu các dòng và bấm **Kiểm tra hồ sơ đã chọn**. Nếu chưa đánh dấu dòng nào, nút này kiểm tra dòng đang xem. Nhấp đúp một dòng để kiểm tra riêng.
4. Chọn một dòng để xem đầy đủ mã trường, tên thông tin, nguyên nhân và cảnh báo ở khung phía dưới.
5. Có thể lọc ngày khám, tìm tên/mã hồ sơ, lọc kết quả, xuất CSV hoặc xem dữ liệu XML/JSON sẽ gửi.
6. **Bổ sung thông tin** mở các trường chuẩn lưu riêng. Sau khi lưu, tool tự kiểm tra lại hồ sơ. Đối với mã xét nghiệm/thông tin cơ sở, mở **Danh mục & mã liên thông** từ màn hình chính rồi kiểm tra lại danh sách.

## Cách đọc kết quả

- **Chưa kiểm tra**: chưa có đánh giá; không coi là đủ điều kiện.
- **Thiếu / sai thông tin**: có lỗi bắt buộc theo cấu hình backend. Khung chi tiết nêu trường cần xử lý.
- **Đủ dữ liệu** và **Chưa gửi**: đủ dữ liệu theo cấu hình hiện tại và chưa có khóa gửi trong luồng đang xem.
- **Đủ dữ liệu** nhưng **Đang chờ batch / Đang ký / Đang gửi / Cần đối soát / Đã gửi thành công / Cổng từ chối**: không cho hiểu là có thể gửi mới. Cần xem nhật ký và đối soát theo quy trình.
- **Lỗi kiểm tra**: API không phản hồi, khóa truy cập sai hoặc cấu trúc kết quả không khớp. Đây không phải lỗi thiếu thông tin của bệnh nhân. Kiểm tra kết nối và bấm kiểm tra lại.

Màu xanh là đủ dữ liệu, vàng là thiếu/sai, đỏ nhạt là lỗi kiểm tra. Phải đọc thêm cột trạng thái gửi: màu xanh không tự có nghĩa là được gửi lại.

Khi bắt đầu kiểm tra lại, tool xóa đánh giá cũ của các hồ sơ được chọn. Dừng giữa chừng chỉ giữ kết quả mới đã kiểm tra xong; các hồ sơ còn lại trở về Chưa kiểm tra. Tối đa hai hồ sơ được kiểm tra đồng thời để hạn chế tải DB.

## Giới hạn của bước 2

Màn hình chính của bản này dẫn tới chức năng kiểm tra, không thực hiện ký hoặc gửi. Việc đánh giá đủ dữ liệu không xác nhận USB Token, PIN, tài khoản cổng hay khả năng cổng chấp nhận hồ sơ. Kết quả có hiệu lực tại thời điểm kiểm tra; cần kiểm tra lại nếu dữ liệu hoặc danh mục thay đổi. Cảnh báo vẫn cần được xem dù không có lỗi bắt buộc.

Tool sử dụng API chuẩn `companies`, `examination-sessions`, `health-records` và `health-records/{phr_id}/linkage-readiness`. Mã đợt khám và mã hồ sơ được kiểm tra khớp trước khi chấp nhận kết quả. Nhật ký XML và JSON được xét độc lập theo channel.

API readiness bổ sung `delivery_status` và `can_push`. `can_push` chỉ true khi đủ dữ liệu và không có khóa gửi trong đúng luồng, không bao gồm kiểm tra Token/cổng nhận.
