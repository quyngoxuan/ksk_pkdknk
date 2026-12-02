# Đưa SKNN API lên VPS Ubuntu/Debian có tên miền

Mô hình: Tool Windows → HTTPS cổng 443 → Nginx → API nội bộ 127.0.0.1:8012 → MariaDB trên VPS.

Trong hướng dẫn, thay `api.example.com` bằng tên miền phụ thực tế và `IP_VPS` bằng IP tĩnh của VPS. Database phải có cấu trúc OHC tương ứng với bộ backend; hướng dẫn này không nhập hay ghi đè database đang có.

## 1. DNS và cổng mạng

Tạo bản ghi DNS loại A: tên `api`, giá trị IP tĩnh của VPS. Tên đầy đủ ví dụ `api.example.com`. Nếu có bản ghi AAAA thì IPv6 đó cũng phải trỏ đúng VPS, nếu không cần chỉnh/xóa bản ghi sai trước khi xin HTTPS.

Trong firewall của nhà cung cấp cloud, cho phép TCP 80 và 443 đến VPS. Giữ nguyên quyền SSH hiện tại. Backend 8012 và MariaDB 3306 không cần công khai. Nếu UFW đã hoạt động, cho phép thêm 80/tcp và 443/tcp; không bật hay đặt lại firewall một cách máy móc vì có thể ảnh hưởng SSH/dịch vụ đang chạy.

Nếu VPS đang chạy Nginx, Apache, Docker hoặc một bảng quản trị chiếm cổng 80/443, cấu hình tên miền phụ tại hệ thống đó. Không khởi chạy Nginx thứ hai tranh cổng. Các bước Nginx bên dưới dành cho Nginx cài trực tiếp trên VPS.

## 2. Chép mã backend

Chép **nội dung thư mục api_backend** từ máy này vào:

```
/opt/SKNN_LIENTHONG/api_backend
```

Các thành phần cần có: `app/`, `deploy/`, `requirements.txt`, `.env.example`, `linkage_mapping.json`. Có thể dùng SFTP/WinSCP để chép. Không chép `.venv`, `.venv_sknn`, `.env` của máy cá nhân, log, file PID hoặc database SQLite đang mở. Chuyển nhật ký cũ là bước riêng, cần dừng backend và sao lưu trước.

Chạy trên VPS bằng tài khoản có sudo:

```bash
sudo apt update
sudo apt install -y python3 python3-venv python3-pip nginx certbot python3-certbot-nginx
python3 --version
```

Python phải từ 3.10 trở lên. Nếu thấp hơn, cần cài Python phù hợp với bản Ubuntu/Debian trước khi tiếp tục.

Tạo tài khoản chạy dịch vụ riêng, chỉ tạo một lần:

```bash
sudo useradd --system --user-group --home-dir /opt/SKNN_LIENTHONG --shell /usr/sbin/nologin sknn-api
sudo chown -R sknn-api:sknn-api /opt/SKNN_LIENTHONG/api_backend
cd /opt/SKNN_LIENTHONG/api_backend
sudo -u sknn-api python3 -m venv .venv_sknn
sudo -u sknn-api .venv_sknn/bin/python -m pip install -r requirements.txt
sudo -u sknn-api mkdir -p data
```

Nếu tài khoản `sknn-api` đã tồn tại, bỏ qua lệnh useradd. Chỉ đổi quyền thư mục backend vừa chép, không đổi quyền toàn bộ website/database trên VPS.

## 3. Tạo tài khoản database chỉ đọc

Nếu MariaDB nằm ngay trên VPS và lắng nghe TCP 127.0.0.1:3306, mở công cụ quản trị DB, chạy SQL dưới đây. Thay `ohc062026` nếu tên DB thực tế khác, thay mật khẩu ví dụ bằng mật khẩu mạnh riêng:

```sql
CREATE USER 'sknn_reader'@'127.0.0.1' IDENTIFIED BY 'THAY_MAT_KHAU_MANH';
GRANT SELECT ON `ohc062026`.* TO 'sknn_reader'@'127.0.0.1';
```

Một số cấu hình MariaDB phân giải kết nối loopback thành localhost; khi đó tạo thêm tài khoản `'sknn_reader'@'localhost'` với cùng quyền SELECT và cấu hình phù hợp. Không dùng tài khoản root của DB cho API.

Nếu database nằm trong Docker, 127.0.0.1 chỉ dùng được khi container đã publish một cổng về VPS. DB_HOST/DB_PORT phải là địa chỉ/cổng VPS thật sự truy cập được; quyền tài khoản MariaDB phải khớp nguồn kết nối. Nếu database là dịch vụ tách riêng, cần xác nhận mạng riêng và yêu cầu TLS của nhà cung cấp trước; không áp dụng nguyên xi mẫu loopback.

## 4. Cấu hình .env trên VPS

Chỉ sao chép mẫu nếu CHƯA có .env:

```bash
cd /opt/SKNN_LIENTHONG/api_backend
sudo -u sknn-api cp -n .env.example .env
sudo nano .env
```

Sửa các dòng chính:

```dotenv
APP_ENV=production
API_PREFIX=/api/v1
DB_HOST=127.0.0.1
DB_PORT=3306
DB_NAME=ohc062026
DB_USER=sknn_reader
DB_PASSWORD="MAT_KHAU_DATABASE_VUA_TAO"
OHC_LINK_API_KEY="KHOA_API_NGAU_NHIEN"
CORS_ORIGINS=
LINKAGE_AUDIT_PATH=data/linkage.sqlite3
LINKAGE_MAPPING_PATH=linkage_mapping.json
LINKAGE_COMPLETED_STATUSES=7,9
LINKAGE_FINAL_CONCLUSION_TYPE=1
LINKAGE_RETENTION_DAYS=90
```

Sinh khóa API bằng `openssl rand -hex 32`, rồi chép kết quả trực tiếp vào OHC_LINK_API_KEY. Lưu riêng để nhập vào tool; không đưa khóa vào URL hoặc mã nguồn. DB_PASSWORD và API key là hai giá trị khác nhau. Có thể để trống cấu hình cổng HSSK ở bước kiểm tra/lấy dữ liệu này.

```bash
sudo chown sknn-api:sknn-api .env
sudo chmod 600 .env
```

Đảm bảo `linkage_mapping.json` đúng thông tin cơ sở trên VPS. Tài khoản dịch vụ cần ghi được thư mục backend để cập nhật file ánh xạ bằng thao tác thay thế file nguyên tử; kho SQLite cần ghi được vào data.

## 5. Chạy API thành dịch vụ

```bash
sudo cp deploy/sknn-api.service /etc/systemd/system/sknn-api.service
sudo systemctl daemon-reload
sudo systemctl enable --now sknn-api
sudo systemctl status sknn-api --no-pager
curl -fsS http://127.0.0.1:8012/health
```

Kết quả /health phải có `status: ok`. Kiểm tra thêm DB thực sự kết nối được, nhập khóa tại lời nhắc để tránh ghi khóa vào dòng lệnh/history:

```bash
read -rsp 'API key: ' SKNN_TEST_KEY; echo
printf 'header = "X-API-Key: %s"\n' "$SKNN_TEST_KEY" | curl --config - -fsS http://127.0.0.1:8012/api/v1/health/ready
unset SKNN_TEST_KEY
```

Kết quả đúng: `status: ready`, `database: reachable`. /health chỉ kiểm tra tiến trình; /health/ready mới kiểm tra DB.

## 6. Nginx và HTTPS

```bash
sudo cp deploy/sknn-api.nginx.conf /etc/nginx/sites-available/sknn-api
sudo nano /etc/nginx/sites-available/sknn-api
```

Thay `api.example.com` trong server_name bằng tên miền thực tế, rồi:

```bash
sudo ln -s /etc/nginx/sites-available/sknn-api /etc/nginx/sites-enabled/sknn-api
sudo nginx -t
sudo systemctl reload nginx
sudo certbot --nginx -d api.example.com
sudo certbot renew --dry-run
```

Lệnh ln chỉ chạy lần đầu. Chỉ reload khi nginx -t thành công. DNS và cổng 80 phải hoạt động trước khi Certbot xác minh. Nếu công cụ hỏi chuyển HTTP sang HTTPS, chọn chuyển hướng. Mẫu này bổ sung virtual host riêng, không yêu cầu xóa website đang có.

Kiểm tra trên máy cá nhân:

```
https://api.example.com/health
```

HTTP 401 khi mở một API dữ liệu trực tiếp bằng trình duyệt mà chưa gửi khóa là đúng. Trong APP_ENV=production, `/api/v1/docs` trả 404 theo thiết kế; tool vẫn truy cập API được.

## 7. Cấu hình tool Windows

Mở `SKNN_LIENTHONG.exe` → Cài đặt:

- API gốc: `https://api.example.com` — không thêm /api/v1 hoặc /docs.
- API key (X-API-Key): đúng giá trị OHC_LINK_API_KEY trong .env trên VPS.
- Lưu, đóng/mở lại tool để kiểm tra trạng thái kết nối.

Chọn Kiểm tra HSSK XML/BYT JSON → chọn đơn vị → đợt khám → Tải hồ sơ → Kiểm tra toàn bộ. Các yêu cầu này đọc dữ liệu trên database cloud qua backend cloud. Không cần cài MariaDB trên máy chạy tool.

Đủ dữ liệu theo API không có nghĩa tài khoản cổng/USB Token đã sẵn sàng. Bước này chưa cấu hình gửi thực tế lên cổng nhận.

## 8. Vận hành và lỗi thường gặp

```bash
sudo journalctl -u sknn-api -n 100 --no-pager
sudo systemctl restart sknn-api
```

Khởi động lại dịch vụ sau khi đổi .env. Sao lưu .env, linkage_mapping.json và kho data bằng bản sao SQLite nhất quán; dừng API trong lúc sao lưu nếu chưa có quy trình SQLite backup. Giữ data và .env khi cập nhật mã nguồn.

- 502 từ Nginx: API chưa chạy, sai cổng hoặc dịch vụ khởi động lỗi.
- 401: khóa trên tool không khớp VPS.
- 503 DATABASE_UNAVAILABLE: sai host/cổng/DB/mật khẩu hoặc thiếu quyền SELECT; kiểm tra log bằng request_id.
- 500 SOURCE_DATA_INVALID: cấu trúc/kiểu dữ liệu DB cloud khác nguồn đã kiểm tra; cần đối chiếu dữ liệu và schema.
- Lỗi chứng chỉ: kiểm tra DNS, HTTPS và thời gian hệ thống; không tắt kiểm tra chứng chỉ trong tool.
- /health thành công nhưng không có đơn vị: kiểm tra đúng tên DB và dữ liệu/xóa mềm.

Backend hiện truy vấn schema OHC cụ thể. Nếu cloud chỉ có một database khác cấu trúc, phải chuyển/đối chiếu schema và ánh xạ trước khi dùng.

## Truy cập bằng IP tĩnh

IP tĩnh dùng để trỏ DNS. Cấu hình tool hiện yêu cầu HTTPS khi gửi API key tới địa chỉ công khai. Vì vậy không dùng `http://IP_VPS:8012` để truy cập trực tiếp. HTTPS bằng IP chỉ phù hợp nếu có chứng chỉ tin cậy chứa chính IP đó trong SAN và đã cấu hình Nginx tương ứng. Tên miền phụ có HTTPS là cách triển khai theo hướng dẫn này.

## Tài liệu tham khảo

- Uvicorn deployment: https://uvicorn.dev/deployment/
- Ubuntu — TLS/Certbot: https://ubuntu.com/server/docs/how-to/security/obtain-tls-certificates/
- MariaDB CREATE USER: https://github.com/mariadb-corporation/mariadb-docs/blob/main/server/reference/sql-statements/account-management-sql-statements/create-user.md

Các cấu hình này được chuẩn bị từ mã backend hiện tại; chưa đăng nhập hay triển khai lên VPS của bạn.
