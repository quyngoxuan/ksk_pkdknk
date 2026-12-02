# Làm việc tiếp trên máy Windows khác

1. Cài Git, Python 3.10, .NET 8 SDK và WebView2 Runtime. Cài driver USB Token nếu cần thử ký.
2. Clone repository, hoặc `git pull origin main` trong bản clone hiện có.
3. Tại `KSK_API`, tạo môi trường Python và cài thư viện:

   ```powershell
   python -m venv .venv
   .\.venv\Scripts\python.exe -m pip install -r requirements.txt
   Copy-Item .env.example .env
   ```

   Điền kết nối SQL Server và API key của máy mới vào `.env` từ kênh quản lý bí mật của đơn vị. Chạy `./run_api_5500.ps1` để mở API PKNK.
4. Tại `TOOL_LIENTHONG`, chạy `dotnet restore .\KskLienthong.Desktop.csproj` rồi `dotnet run --project .\KskLienthong.Desktop.csproj`. Nếu dùng file EXE, chạy lệnh `dotnet publish` trong `README.md` để tạo lại thư mục `publish`.
5. Với bộ SKNN mới, tại `TOOL_LIENTHONG\SKNN_LIENTHONG\api_backend` chạy `./setup.ps1`, điền `.env` của máy mới rồi `./start.ps1`. Tại `TOOL_LIENTHONG\SKNN_LIENTHONG` chạy `./build.ps1` để tạo EXE.

Các file `.env`, `ini.txt`, khóa riêng, mật khẩu, dữ liệu khám, môi trường Python, `node_modules`, cache WebView và bản build không được đồng bộ bằng Git. Nhập lại API key và tài khoản BYT trong Cài đặt của EXE trên máy mới vì DPAPI gắn với tài khoản Windows cũ.

Các mẫu Word trong `Mẫu KSK TT25` và CSV danh mục trong `THAMKHAO` được lưu cùng mã nguồn. Bản sao đóng gói `.package_staging_full_20261019` và các thư mục `publish_*` không cần thiết để tiếp tục phát triển; tạo lại từ mã nguồn.
