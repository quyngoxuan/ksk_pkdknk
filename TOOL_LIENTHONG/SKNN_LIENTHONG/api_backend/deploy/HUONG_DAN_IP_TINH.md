# Chạy API qua IP tĩnh và cổng 8012

Áp dụng VPS Ubuntu/Debian. URL trên tool: `http://IP_VPS:8012`.

HTTP không mã hóa API key và dữ liệu hồ sơ trên đường truyền. Giới hạn cổng 8012 chỉ cho IP Internet của phòng khám/máy được phép; việc giới hạn IP không thay thế mã hóa. Khi có tên miền, chuyển sang cấu hình HTTPS.

## 1. Chuẩn bị backend và database

Thực hiện các bước 2, 3, 4 trong `HUONG_DAN_VPS.md` để chép mã, cài Python, tạo user sknn-api, tạo tài khoản database chỉ đọc và điền .env. Không cần thực hiện bước DNS, Nginx hoặc Certbot cho phương án này.

Thư mục trên VPS: `/opt/SKNN_LIENTHONG/api_backend`. Giữ DB_HOST=127.0.0.1 nếu MariaDB chạy trực tiếp trên cùng VPS; DB_PORT là cổng DB thực tế. Điền đúng DB_NAME/DB_USER/DB_PASSWORD và khóa OHC_LINK_API_KEY mới cho máy chủ.

## 2. Cài dịch vụ truy cập trực tiếp

Các lệnh sau dùng tài khoản có sudo trên VPS. Cài file direct làm dịch vụ sknn-api; đây là phương án thay thế file service loopback dùng cho Nginx.

```bash
cd /opt/SKNN_LIENTHONG/api_backend
sudo cp deploy/sknn-api-direct.service /etc/systemd/system/sknn-api.service
sudo systemctl daemon-reload
sudo systemctl enable sknn-api
sudo systemctl restart sknn-api
sudo systemctl status sknn-api --no-pager
sudo ss -ltnp 'sport = :8012'
curl -fsS http://127.0.0.1:8012/health
```

Kết quả ss phải có `0.0.0.0:8012`; /health phải trả status=ok. Nếu cổng đã có ứng dụng khác, chọn cổng trống khác và thay đồng nhất trong file service, firewall và tool. Không chạy đồng thời hai dịch vụ khác nhau trên cùng cổng.

## 3. Mở cổng mạng

Tại bảng quản trị cloud/security group, thêm inbound:

| Thuộc tính | Giá trị |
|---|---|
| Protocol | TCP |
| Port | 8012 |
| Source | IP Internet phòng khám/32 |

Không chọn source 0.0.0.0/0 khi có thể giới hạn IP. IP nguồn ở đây là IP Internet của đường mạng chạy tool, không phải IP LAN 192.168.x.x. Nếu IP nguồn thay đổi, cập nhật rule trước khi kết nối lại.

Nếu UFW trên VPS đang hoạt động, thêm rule tương ứng. Thay IP_PHONG_KHAM bằng IP nguồn thật:

```bash
sudo ufw status numbered
sudo ufw allow from IP_PHONG_KHAM to any port 8012 proto tcp
sudo ufw status numbered
```

Kiểm tra và loại bỏ rule cũ cho phép 8012 từ mọi nơi nếu có, bằng đúng số rule đã kiểm tra. Không chạy ufw reset, không tự bật UFW trên VPS đang vận hành mà chưa kiểm tra quyền SSH và các dịch vụ khác. Nếu dùng firewall khác, cấu hình tương đương tại đó.

Không mở cổng MariaDB 3306 ra Internet cho tool; backend kết nối DB nội bộ.

## 4. Kiểm tra từ máy Windows chạy tool

Trong PowerShell, thay IP_VPS bằng IP thật:

```powershell
Test-NetConnection IP_VPS -Port 8012
Invoke-RestMethod 'http://IP_VPS:8012/health'
```

TcpTestSucceeded phải True và status phải ok. Kiểm tra kết nối DB bằng API có khóa:

```powershell
$sknnKey = Read-Host 'Nhap API key' -AsSecureString
$sknnPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sknnKey)
try {
    $sknnPlain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($sknnPointer)
    Invoke-RestMethod 'http://IP_VPS:8012/api/v1/health/ready' -Headers @{ 'X-API-Key' = $sknnPlain }
} finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($sknnPointer)
    Remove-Variable sknnPlain,sknnKey,sknnPointer -ErrorAction SilentlyContinue
}
```

Kết quả đúng: status=ready và database=reachable. Khóa được nhập ẩn trong PowerShell nhưng vẫn truyền HTTP không mã hóa theo phương án này.

## 5. Cấu hình tool

Mở bản tool mới → Cài đặt:

- API gốc: `http://IP_VPS:8012`.
- API key (X-API-Key): cùng giá trị OHC_LINK_API_KEY trong .env VPS.
- Không thêm `/api/v1`, `/docs`, hay `/health` vào API gốc.
- Lưu và mở lại tool. Chọn đơn vị/đợt khám → Tải hồ sơ → Kiểm tra toàn bộ.

Không cần khai CORS cho ứng dụng desktop. APP_ENV=production tắt Swagger công khai nhưng không tắt các API dữ liệu.

## Xử lý nhanh

- Không kết nối cổng: kiểm tra firewall cloud, firewall VPS, IP nguồn và API có bind 0.0.0.0:8012 chưa.
- 401: khóa tool khác OHC_LINK_API_KEY trên VPS.
- /health ok nhưng /health/ready trả 503: kiểm tra thông tin DB và quyền SELECT.
- Xem log: `sudo journalctl -u sknn-api -n 100 --no-pager`.
- Đổi .env hoặc cổng: `sudo systemctl restart sknn-api`; đổi file unit thì chạy daemon-reload trước.

File này là hướng dẫn cấu hình. Chưa mở cổng hay triển khai từ xa vì chưa có địa chỉ và phiên quản trị VPS trong cuộc trò chuyện.
