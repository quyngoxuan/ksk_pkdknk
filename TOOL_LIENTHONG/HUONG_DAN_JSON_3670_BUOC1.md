# Bước 1: Tạo JSON xem trước từ CSDL PKNK

Backend: `C:\PKNK_KSK\KSK_API`. Nguồn đối chiếu: Quyết định 3670/QĐ-BYT, Phụ lục 01 và ví dụ JSON ở Phụ lục 02, trang 58–63.

## Xem JSON của một hồ sơ

Gọi `GET /api/v1/exams/{exam_id}/lien-thong/json-preview?campaign_id={campaign_id}` trên KSK_API sau khi đăng nhập theo cơ chế hiện có. Phản hồi chứa `payload.khamsuckhoe`. Tra cứu `exam_id` và `campaign_id` trong giao diện hồ sơ của PKNK. JSON có dữ liệu cá nhân; chỉ lưu/chia sẻ theo quy trình bảo mật của đơn vị.

Từ bản ký/gửi tiếp theo, `ready` phản ánh điều kiện dữ liệu JSON. Xem `readiness_errors` trước khi gửi; trạng thái gửi và đồng bộ được lưu riêng theo batch BYT JSON.

## Dữ liệu đã lấy

| Nhóm JSON | Nguồn hiện có trong PKNK |
| --- | --- |
| XML1 `thong_tin_hanh_chinh` | Patient, trường chuẩn của HealthExam và KskFieldValue: định danh, ngày sinh, địa chỉ, dân tộc, nghề nghiệp, thông tin công việc, lý do khám |
| XML2 `thong_tin_chung_ve_lan_kham` | HealthExam, Facility, KskFieldValue: MA_LK (dùng exam_code khi visit_code trống), SO_KSK nếu đã nhập, mã cơ sở, đối tượng, nguồn chi trả, loại khám, ngày khám |
| XML7 `kham_lam_sang` | ExamClinicalResult và KskFieldValue |
| XML9 `tien_su_benh_tat` | ExamPersonalHistory, ExamFamilyHistory, ExamAdditionalHistory và KskFieldValue |
| XML10 `kham_the_luc` | HealthExam: chiều cao, cân nặng, BMI, mạch, huyết áp, phân loại thể lực |
| XML11 `kham_can_lam_sang` | Mỗi ExamParaclinicalResult thành một phần tử: tên xét nghiệm, giá trị, đơn vị |
| XML12 `ket_luan_va_tu_van` | Kết luận và phân loại sức khỏe hiện lưu trên HealthExam/KskFieldValue |
| `chukydonvi` | Hai trường chữ ký cấu hình hiện có; mới hiển thị để rà soát, chưa ký dữ liệu |

## Việc cần đối chiếu trước bước ký/gửi

- Ví dụ JSON trong quyết định là hồ sơ trẻ em. Cần xác nhận với bộ mẫu của BYT cấu trúc `filehoso` và `type` áp dụng cho hồ sơ người lớn. Các trường không có dữ liệu được để trống; không suy diễn mã chuẩn.
- Mã dịch vụ và mã chỉ số chuẩn của từng kết quả cận lâm sàng chưa có ánh xạ từ `test_code` nội bộ. XML11 hiện để trống hai mã này và cảnh báo.
- Ngày sinh/ngày khám hiện được dựng dạng `YYYYMMDD`; cần xác nhận dạng 12 ký tự theo quy định liên quan trước khi gửi.
- Cần xác minh giá trị chữ ký số, danh mục mã và điều kiện bắt buộc bằng hồ sơ thật. Máy phát triển hiện chưa kết nối được CSDL PKNK để chạy thử hồ sơ thực tế.
