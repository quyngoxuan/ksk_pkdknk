# Đối chiếu nguồn các trường HSSK XML

## Đã xác nhận và sửa

- NGAY_SINH: patient.birthdate; khi trống hoặc không hợp lệ, ghép đủ birthdate_year/month/day. Không tự thêm ngày/tháng.
- DIA_CHI: id_infomation_table.current_accommodation; khi trống, lấy patient.address nếu có. Không dùng địa chỉ công ty hoặc tự coi household là nơi đang cư trú.
- STATUS: đọc phr_records.status; thông báo mới phân biệt danh sách cấu hình trống với trạng thái hiện tại không thuộc danh sách.
- Ngày lỗi không còn báo gộp NGAY_SINH/NGAY_VAO trùng với lỗi thiếu ngày.

## Giữ nguồn đã biết, cần kiểm tra hồ sơ trên VPS

- PHAN_LOAI_SK: final_conclusion.heath_classification qua heathcare_result.result_id, chọn type theo LINKAGE_FINAL_CONCLUSION_TYPE (mặc định 1).
  Không tự lấy heath_classification_tmp hoặc đổi sang type khác vì chưa xác nhận nghĩa nghiệp vụ.
- STATUS: danh mục tại DB máy này: 7=Hoàn thiện, 9=Đã trả trên APP. Báo cáo sẽ đọc tên trạng thái thực tế trên VPS.

## Chưa xác nhận cột nguồn

MA_DAN_TOC, MATINH_CU_TRU, MAXA_CU_TRU, MA_NGHE_NGHIEP,
LY_DO_VV, DOI_TUONG, NGUON_CHI_TRA, MA_LOAI_KCB,
CKS_NGUOI_KET_LUAN, CKS_BENH_VIEN.

Các trường này chưa có nguồn trong mapping hiện tại. Không suy từ địa chỉ văn bản thành mã tỉnh/xã,
không coi tên nghề là mã nghề và không coi tên người duyệt/ảnh đại diện là chữ ký.
Cần schema và nguồn thực tế trên VPS; chưa kết luận là thiếu dữ liệu.

## Cài bản sửa trên VPS

Giải nén trên Windows. Trước khi chép, chạy trên VPS:

cp /opt/SKNN_LIENTHONG/api_backend/app/linkage/source.py /opt/SKNN_LIENTHONG/api_backend/app/linkage/source.py.before_source_fix

Chép các thư mục app và tools trong gói này vào /opt/SKNN_LIENTHONG/api_backend/.
Chỉ có 2 file cập nhật: app/linkage/source.py và tools/diagnose_linkage_source.py.
Không thay .env, linkage_mapping.json hoặc data. Không cần thay EXE.

Sau khi chép:

systemctl restart sknn-api
cd /opt/SKNN_LIENTHONG/api_backend
sudo -u sknn-api .venv_sknn/bin/python tools/diagnose_linkage_source.py 126966

Gửi toàn bộ báo cáo để sửa tiếp ánh xạ trên dữ liệu cloud.
Báo cáo chỉ có mã liên kết, trạng thái, tên bảng/cột và thông tin có/không; không in họ tên,
ngày sinh, CCCD, địa chỉ, chữ ký hoặc mật khẩu.

## Kiểm thử

48 tests passed. Đã chạy chẩn đoán v2 trên MariaDB tại máy phát triển, chưa truy cập VPS.
File SQL kèm theo là lựa chọn kiểm tra trong MariaDB nếu không chạy được script Python.
