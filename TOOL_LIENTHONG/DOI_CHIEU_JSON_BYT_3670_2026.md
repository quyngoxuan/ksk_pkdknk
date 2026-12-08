# Đối chiếu JSON PKNK với Quyết định 3670/QĐ-BYT

Nguồn: `C:\PKNK_KSK\LIENTHONG_DULIEU\2026.11.26_QD sua doi QD.2062.signed.pdf`, có hiệu lực 01/12/2026 (trang 1, 4). Phạm vi: luồng người từ đủ 18 tuổi của `KSK_API/app/main.py` và `TOOL_LIENTHONG/MinistryJsonLinkageForm.cs`. Chưa kiểm tra một hồ sơ cụ thể hoặc phản hồi đẩy dữ liệu thực tế.

## Kết quả

**Chưa nên bấm “Ký và đẩy JSON” trên EXE PKNK hiện tại.** Login thành công chỉ xác nhận tài khoản. Các sai khác dưới đây nằm ở payload và checksum gửi dữ liệu.

| Mức | Quy định / ví dụ trong tài liệu | Mã hiện tại | Cần xử lý |
| --- | --- | --- | --- |
| Chặn gửi | Ví dụ JSON Phụ lục 02: `khamsuckhoe.thongtinhoso.danhsachhoso.hoso.filehoso[]` (tr. 58–63) | `build_exam_json_preview` trả `tren_18` | Dựng lại envelope JSON; từng `filehoso` có `loaihoso` và `noidungfile`, dữ liệu người lớn phải đối chiếu đúng nhóm phiếu. |
| Chặn gửi | Checksum: SHA256 của `header` và của chuỗi Base64 `data`, ghép hai hash hex in hoa bằng dấu chấm, rồi ký RSA-SHA256 (tr. 42–43) | Desktop ký trực tiếp JSON `{header,data}` | Viết lại chuỗi ký; xác nhận quy tắc bỏ khoảng trắng và biểu diễn chữ ký với bộ Postman mẫu của đơn vị. Không dùng khóa chưa được phía Trục đăng ký. |
| Chặn gửi | `CKS_NGUOI_KET_LUAN`, `CKS_BENH_VIEN`, `MA_LK` bắt buộc (tr. 3, 20, 27) | Hai chữ ký được đặt trong `ket_luan`; `MA_LK` chưa nằm trong danh mục bắt buộc SQL | Đưa chữ ký vào đúng `chukydonvi` theo ví dụ và kiểm tra giá trị thật; cập nhật migration/validator cho `MA_LK`. |
| Chặn gửi | Phân loại sức khỏe cho phép `99` = không phân loại (tr. 3, 26–27) | Validator chỉ nhận 1–5; migration đặt chiều dài 1 | Cho phép 99, chiều dài 2; không tự chuyển hồ sơ chưa phân loại thành 99. |
| Cần bổ sung | `SO_KSK` được thêm, không bắt buộc (tr. 3, 20) | JSON builder không có trường này | Bổ sung ánh xạ nếu có số giấy thật. |
| Cần đối chiếu | `NGAY_SINH`, `NGAY_VAO` tối đa 12 ký tự, theo QĐ 3176; ví dụ trong phụ lục dùng 12 chữ số (tr. 19–21, 59) | `_standard_values` sinh 8 chữ số `YYYYMMDD` | Xác nhận định dạng QĐ 3176 và chuẩn hóa trước khi gửi. |
| Cần đối chiếu | Ví dụ `kham_can_lam_sang` là danh sách từng chỉ số (tr. 63) | Desktop API gộp nhiều chỉ số thành một chuỗi phân tách `;` | Tạo phần tử riêng với mã dịch vụ/mã chỉ số chuẩn cho từng kết quả. |
| Cần đối chiếu | Response `CM_SUCCESS` là tiếp nhận; có API `/api/platform/audit/status` để xem tiến trình đồng bộ và mã ETL (tr. 46–52) | Tool đánh dấu `Success` ngay sau push và chưa gọi audit/status | Lưu `txn_id`/`msg_id`; chỉ kết luận đồng bộ xong khi trạng thái xử lý xác nhận thành công. |
| Cần xác nhận | Phụ lục mới nêu `receiver_id` ví dụ `TDLBYT` (tr. 45), tài liệu hướng dẫn API ngày 06/08/2026 nêu `TTYQG` | Tool mặc định `TDLBYT` | Hỏi đầu mối Trục giá trị áp dụng cho tài khoản hiện tại trước khi gửi; không tự đổi theo ví dụ. |
| Cần xác nhận | `header.version` là phiên bản hiện tại của Trục (tr. 45); response login trước đó có `1.0.6` | Tool cố định `1.0` | Lấy phiên bản được Trục chỉ định; tránh hardcode giá trị cũ. |

## Điều kiện dữ liệu người lớn cần kiểm tra cho từng hồ sơ

Theo Phụ lục 01 trang 19–27: họ tên, giới tính, ngày sinh, dân tộc, số định danh, địa chỉ, mã tỉnh/xã, mã nghề nghiệp, lý do khám; `MA_LK`, mã cơ sở 5 ký tự, GLN 13 ký tự, đối tượng, nguồn chi trả, loại hình khám, ngày khám; `PHAN_LOAI_SK` và hai chữ ký số. `SO_KSK` có thể trống. Các mã phải là mã chuẩn của đúng danh mục, không dùng mã nội bộ hoặc giá trị mặc định khi chưa xác nhận.

Để kiểm tra dữ liệu một hồ sơ thật, cần `ExamId` của PKNK hoặc bản JSON preview đã che tên, số định danh và địa chỉ. Không ghi dữ liệu người bệnh hay token vào báo cáo này.
