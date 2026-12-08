# Danh mục mã liên thông Bộ Y tế

Thư mục này lưu **hai bảng tra cứu mã dùng chung** để ánh xạ dữ liệu cận lâm sàng trước khi tạo JSON XML11. Mã dịch vụ và mã chỉ số là hai danh mục khác nhau; không suy ra một mã từ mã còn lại hoặc từ `TestCode` nội bộ.

| Bảng trong `danh_muc_byt.sqlite` | Mã khóa | Nguồn trích xuất |
| --- | --- | --- |
| `ma_dich_vu_byt` | `ma_dich_vu` | Phụ lục 01 và phần bổ sung `_GT` của Quyết định 2010/QĐ-BYT năm 2025 |
| `ma_chi_so_byt` | `ma_chi_so` | Phụ lục 01–05 (đợt 1) của Quyết định 1227/QĐ-BYT năm 2025 |

Hai tệp CSV cùng tên bảng dùng mã hóa UTF-8 có BOM, mở được bằng Excel. `trang_pdf` là số trang vật lý, bắt đầu từ 1, của PDF tương ứng. Hai PDF gốc được giữ trong cùng thư mục để đối chiếu. `extraction_report.txt` ghi số dòng và các mã trùng tên khác nhau, nếu có.

Ba mã chỉ số `1010122`, `1010123`, `1010330` có ô tên để trống ngay trong phụ lục gốc. Bảng giữ các mã này và đánh dấu `[Tên trống trong phụ lục; xem trang PDF]`; không lấy nhầm mã kỹ thuật từ cột kế bên làm tên.

Nguồn trực tuyến:

- [Quyết định 2010/QĐ-BYT và phụ lục](https://bvdkbaclieu.gov.vn/upload/1000079/20250715/583_Quyet_dinh-2010-QD-BYT_256a10e6ec.pdf)
- [Quyết định 1227/QĐ-BYT và phụ lục](https://bvdkbaclieu.gov.vn/upload/1000079/20250625/556_Quyet_dinh-1227-QD-BYT_e116857c78.pdf)

## Xem dữ liệu

```sql
SELECT ma_dich_vu, ten_dich_vu, ma_ky_thuat_tt23
FROM ma_dich_vu_byt
WHERE ten_dich_vu LIKE '%glucose%';

SELECT ma_chi_so, ten_chi_so, nhom
FROM ma_chi_so_byt
WHERE ten_chi_so LIKE '%glucose%';
```

Chạy lại bộ trích xuất bằng `python build_catalog.py` sau khi cài `pymupdf`. Script tái tạo hai CSV và SQLite từ hai PDF gốc. Để tích hợp với CSDL vận hành, cần tạo bảng ánh xạ riêng giữa mã dịch vụ/chỉ số nội bộ và mã dùng chung sau khi xác nhận từng xét nghiệm cụ thể; hai bảng này chỉ là danh mục chuẩn để tra cứu.

Nếu CSDL vận hành là SQL Server, `import_sqlserver.py` tạo và nạp cùng hai bảng vào schema `dbo` khi được chạy với biến môi trường `BYT_SQLSERVER_CONNECTION_STRING` (chuỗi kết nối `pyodbc`). Script có thể chạy lại để cập nhật danh mục, không xóa các mã khác đã có. Ví dụ PowerShell:

## Chạy trực tiếp trên SQL Server của KSK_API

Mở tệp **`tao_bang_va_nap_ma_byt_PKNK_KSK.sql`** trong SQL Server Management Studio (SSMS), kết nối tới SQL Server đang phục vụ `KSK_API`, rồi nhấn **Execute**. Tệp tự chọn database `PKNK_KSK`, tạo hai bảng `dbo.ma_dich_vu_byt` và `dbo.ma_chi_so_byt`, nạp 9.987 và 2.964 mã, sau đó trả về số dòng. Chạy lại sẽ cập nhật mã hiện có và chỉ thêm mã mới. Script này tự chứa toàn bộ dữ liệu, không cần đặt CSV trên máy SQL Server.

Sau khi có CSV danh mục mới, chạy `python generate_sqlserver_script.py` để tạo lại tệp SQL. Tệp được lưu UTF-8 có BOM để SSMS đọc tiếng Việt.

Nếu muốn nạp qua Python thay vì SSMS, dùng `import_sqlserver.py` như ví dụ dưới đây:

```powershell
$env:BYT_SQLSERVER_CONNECTION_STRING = 'DRIVER={ODBC Driver 18 for SQL Server};SERVER=...;DATABASE=...;UID=...;PWD=...;Encrypt=yes;TrustServerCertificate=yes'
python import_sqlserver.py
```

Chỉ chạy lệnh trên máy có quyền truy cập CSDL đích. Không lưu mật khẩu trong thư mục này.

**Phạm vi:** Danh mục mã chỉ số ở đây là đợt 1 của Quyết định 1227, chưa bao gồm những đợt bổ sung được ban hành sau đó. Một dòng không tìm thấy trong danh mục này cần được đối chiếu quy định hiện hành trước khi gửi; không tự tạo mã chuẩn.
