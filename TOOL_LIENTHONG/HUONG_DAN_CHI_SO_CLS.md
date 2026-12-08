# Cập nhật chỉ số cận lâm sàng cho JSON BYT

## Trạng thái triển khai

- SQL Server `PKNK_KSK`: đã tạo `dbo.ClsBytMappings` và `dbo.ExamParaclinicalIndicators` bằng [migration](../KSK_API/tools/create_cls_byt_mapping_tables.sql). Hai bảng mới khởi đầu rỗng; không sửa 36.675 kết quả CLS hiện có.
- Backend `KSK_API`: có API tra danh mục BYT, lưu ánh xạ, nhập/sửa/xóa chỉ số theo hồ sơ và endpoint tiếp nhận dữ liệu đã chuẩn hóa từ API nguồn.
- Desktop: [bản EXE mới](publish_cls_indicators_20261207/KskLienthong.exe) có nút **Cập nhật chỉ số CLS** trong màn hình liên thông JSON BYT.
- Danh sách xét nghiệm trong form CLS hiện hiển thị trạng thái **Đã ánh xạ**, **Thiếu mã BYT** hoặc **Cần tách chỉ số** và tự chọn mục đầu tiên còn thiếu.
- Form chỉ gợi ý sẵn mã cho `GLUCOSE`, `UREA`, `AST`, `ALT` khi chưa có ánh xạ; ô **Đã đối chiếu và xác nhận hai mã BYT** luôn để trống. Cần kiểm tra phiếu xét nghiệm, mẫu bệnh phẩm và đơn vị trước khi tích xác nhận. Creatinin và X-quang ngực không được tự gợi ý một mã vì danh mục có nhiều biến thể.
- API nguồn tự động: chưa thể kết nối trực tiếp vì chưa có URL, cách xác thực và mẫu phản hồi. Nút **Lấy từ API nguồn** báo trạng thái này. Endpoint nhập dữ liệu chuẩn hóa đã sẵn sàng cho bước tích hợp sau.

## Quan hệ dữ liệu

`ExamParaclinicalResults.ParaclinicalResultId` → `ExamParaclinicalIndicators.ParaclinicalResultId` (nhiều chỉ số cho một kết quả CLS gốc).

`ExamParaclinicalResults.TestCode` + `ExamParaclinicalIndicators.ComponentCode` → `ClsBytMappings` → `ma_dich_vu_byt` và `ma_chi_so_byt`. Chỉ ánh xạ `IsApproved=1` mới được dùng trong JSON. Với xét nghiệm một giá trị chưa tách chi tiết, `ComponentCode=RESULT` và giá trị gốc vẫn được dùng.

## Nhập thủ công

1. Bật KSK API bằng `C:\PKNK_KSK\KSK_API\run_api_5500.ps1` (hoặc `start_api.bat`). Kiểm tra `http://127.0.0.1:5500/health`.
2. Chạy EXE mới, mở **Liên thông CSDL sức khỏe BYT - JSON**, tải hồ sơ và chọn một hồ sơ.
3. Nhấn **Cập nhật chỉ số CLS**, chọn xét nghiệm gốc. Với chỉ số mới, nhấn **Thêm chỉ số mới**, điền mã thành phần nội bộ, tên, giá trị và đơn vị. Với chỉ số đã có, chọn dòng để sửa hoặc xóa.
4. Tra mã dịch vụ và mã chỉ số BYT; xác nhận sau khi đã đối chiếu mẫu bệnh phẩm và phương pháp. Nhấn **Lưu chỉ số**.
5. Mở **Xem JSON hồ sơ đang chọn** và kiểm tra lại XML11/`kham_can_lam_sang` cùng điều kiện ký gửi.

API JSON hiện chặn kết quả nhóm chưa tách chỉ số và từng dòng chưa có cặp mã đã phê duyệt. Khi lưu ánh xạ, chọn **Đã đối chiếu và xác nhận hai mã BYT** sau khi kiểm tra đúng loại xét nghiệm và chỉ số; tải lại danh sách hồ sơ rồi xem JSON để kiểm tra mã xuất ra ở từng phần tử XML11. Việc đã nạp 2 danh mục BYT không tự tạo ánh xạ từ mã nội bộ.

Hai API ghi yêu cầu `X-KSK-Batch-Key`, lấy từ Cài đặt của tool. Không ghi khóa vào script hay URL.

## Dữ liệu từ API nguồn ở bước sau

Backend đã có `POST /api/v1/exams/{exam_id}/cls-indicators/import` để nhận dữ liệu đã chuẩn hóa, ví dụ cấu trúc:

```json
{
  "source_system": "TEN_NGUON_CLS",
  "overwrite_manual": false,
  "items": [
    {
      "paraclinical_result_id": 123,
      "component_code": "GLUCOSE",
      "component_name": "Định lượng Glucose [Máu]",
      "result_value": "5.7",
      "unit": "mmol/L",
      "reference_range": "",
      "conclusion": "",
      "source_record_key": "ma-ket-qua-tai-nguon"
    }
  ]
}
```

`paraclinical_result_id` phải thuộc hồ sơ trong URL. Gửi lại cùng mã thành phần sẽ cập nhật dòng hiện có. Mặc định dữ liệu API không ghi đè dòng đã nhập thủ công. Khi có tài liệu API nguồn, cần viết bộ chuyển đổi từ phản hồi của nguồn sang cấu trúc trên và kiểm tra mã hồ sơ, mã xét nghiệm, mẫu bệnh phẩm trước khi cho đồng bộ tự động.
