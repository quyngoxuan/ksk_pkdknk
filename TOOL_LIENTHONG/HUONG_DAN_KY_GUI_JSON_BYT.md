# Ký/gửi BYT JSON và kiểm tra trạng thái

> Cập nhật 08/12/2026: các mục bên dưới lưu lại các giai đoạn triển khai trước. Bản thử hiện tại ký hai trường hồ sơ bằng cùng USB Token cơ sở theo yêu cầu thử nghiệm, còn checksum bản tin dùng cặp khóa RSA cấu hình riêng. Việc này chưa xác nhận chữ ký người kết luận hay định dạng chữ ký hồ sơ được BYT chấp nhận. JSON gửi thử chi tiết 5 chỉ số sinh hóa, kết luận X-quang/điện tim khi có dữ liệu; mã tạm cần đối chiếu, mã X-quang PA đứng 1070058 cần xác nhận tư thế và mã dịch vụ phụ thuộc kích thước phim. Xem JSON và phản hồi xử lý trước khi sử dụng. Chỉ số chưa có dữ liệu không được tự tạo.

Backend cần cập nhật `KSK_API/app/main.py`, `app/schemas.py`, `app/byt_json_3670.py` rồi khởi động lại. EXE mới nằm ở `publish_json_3670_send_20261204`.

## Điều kiện trước khi chọn gửi

1. Cấu hình API PKNK, Batch API key, cổng BYT, Agent Account, Sender ID và Receiver ID trong ứng dụng. Chọn chứng thư RSA có khóa riêng đã đăng ký với Trục BYT.
2. Chọn đúng đơn vị và đợt khám, tải hồ sơ, xem JSON và cảnh báo. Chỉ dòng có `json_ready=true`, trạng thái chưa gửi hoặc đã thất bại/từ chối mới được chọn gửi. Hồ sơ `Accepted`, `Processing`, `Uncertain` cần đối soát trước khi gửi lại.
3. Với từng kết quả cận lâm sàng có `ParaclinicalResultId=N`, nhập trường `MA_DICH_VU_N` và `MA_CHI_SO_N` bằng mã chuẩn BYT qua API `PUT /api/v1/exams/{exam_id}/lien-thong/fields`. Ví dụ mã trường `MA_DICH_VU_123`, `MA_CHI_SO_123`. Chỉ dùng mã đã xác nhận, không dùng TestCode nội bộ. Nếu hồ sơ chỉ có một kết quả, các trường `MA_DICH_VU`, `MA_CHI_SO` hiện có vẫn được hỗ trợ.
4. `CKS_NGUOI_KET_LUAN`, `CKS_BENH_VIEN`, `MA_LK` và các trường bắt buộc khác phải có dữ liệu thật. Hai chữ ký phải gắn với **từng hồ sơ** qua trường liên thông của hồ sơ; giá trị chữ ký dùng chung trong `.env` không được lấy vào JSON. Ảnh chữ ký PNG/JPEG/GIF/BMP mã hóa Base64 bị chặn. Kiểm tra Base64 tại API chỉ sàng lọc định dạng và ảnh, chưa xác thực chữ ký mật mã hoặc chứng thư; cần đối chiếu đặc tả chữ ký trong trường hồ sơ với BYT trước khi gửi thật. `PHAN_LOAI_SK=99` được chấp nhận theo QĐ 3670.
5. Tạm thời JSON chỉ gửi kết luận CLS dạng tổng hợp; các chỉ số chi tiết và mã CLS không chặn điều kiện gửi. Những kết quả dạng số hoặc chưa có kết luận rõ ràng không được tự chuyển thành kết luận, và được cảnh báo. Cần kiểm tra cách tiếp nhận thực tế trên sandbox BYT.

Ảnh chữ ký bác sĩ trong `doctorCatalog.html` là PNG/JPEG Base64 để hiển thị trên phiếu; không điền ảnh đó vào `CKS_NGUOI_KET_LUAN`. USB Token của cơ sở có thể được chọn trong màn hình ký bản tin từ kho `CurrentUser\\My` hoặc `LocalMachine\\My`, nhưng chữ ký checksum bản tin không tự thay cho hai chữ ký số của từng hồ sơ trong `chukydonvi`. Nếu có nhiều chứng thư, người vận hành phải chọn đúng chứng thư đã đăng ký với Trục BYT.

Sau khi cập nhật `KSK_API`, cần khởi động lại tiến trình API. Bản EXE kiểm tra hai cờ `per_exam_signatures` và `reject_image_signatures` tại `/api/v1/lien-thong/json-capabilities` trước khi gửi; backend cũ vẫn cho xem JSON nhưng bị chặn ký/gửi.

Với JSON, `NGAY_SINH` dùng `yyyyMMddHHmm`; khi CSDL chỉ có ngày sinh, phần giờ/phút được điền `0000` theo QĐ 3176. `NGAY_VAO` dùng `yyyyMMddHHmm`, lấy ngày giờ khám đã lưu; nếu chỉ có ngày, dùng `0000` theo yêu cầu vận hành của đơn vị. `00:00` là giá trị thay thế khi chưa biết giờ, không xác nhận thời điểm khám thực tế. Có thể nhập `NGAY_VAO` thực tế bằng nút trên tool.

## Trạng thái và nhật ký

- `Signed`/`Sending`: đã ký hoặc đang gửi; chưa có xác nhận tiếp nhận.
- `Accepted`: Trục đã nhận, chưa xác nhận đồng bộ vào kho.
- `Processing`: Trục đang xử lý.
- `Success`: API kiểm tra trạng thái trả đồng bộ thành công (`data_state=2` hoặc mã thành công tương ứng).
- `Rejected`: Trục từ chối hoặc đồng bộ thất bại.
- `Uncertain`: gửi có thể đã đến Trục nhưng chưa xác nhận được; không gửi lại ngay.

Sau khi gửi, công cụ kiểm tra trạng thái một lần. Có thể chọn hồ sơ và bấm **Kiểm tra trạng thái BYT** để kiểm tra tiếp. Bấm **Mở thư mục log** để mở đúng đường dẫn trên máy đang chạy EXE. Batch và phản hồi cuối được lưu trong CSDL PKNK; nhật ký chuyển trạng thái dạng JSONL chỉ chứa ID hồ sơ, ID bản tin/giao dịch, trạng thái và mã phản hồi tại `%LOCALAPPDATA%\KskLienthong\logs\byt-json-YYYYMMDD.jsonl`. Thư mục được tạo khi mở màn hình JSON; file chỉ xuất hiện sau khi có trạng thái ký/gửi hoặc kiểm tra một giao dịch đang chờ. Không ghi token, mật khẩu, chữ ký hay nội dung hồ sơ vào file log.

Nên thử một hồ sơ trên Sandbox trước. Cách biểu diễn chữ ký RSA của Trục cần xác nhận bằng phản hồi thực tế; tài liệu QĐ 3670 nêu RSA-SHA256 trên chuỗi `SHA256(header).SHA256(data)`, hash hex in hoa và `data` là Base64. Cấu trúc `filehoso` người lớn vẫn cần đối chiếu với mẫu của BYT.

## Gửi thử một hồ sơ không có chữ ký hồ sơ

Theo yêu cầu vận hành, màn hình JSON có nút **Thử gửi 1 hồ sơ**: chọn dòng hồ sơ và chứng thư USB Token, xác nhận đích gửi, tool bỏ `CKS_NGUOI_KET_LUAN` và `CKS_BENH_VIEN`, chỉ gửi kết luận CLS dạng chữ và ký bản tin. Nếu cổng đang cấu hình production, đây là bản tin thực và có thể được tiếp nhận. Sau khi có mã giao dịch, chọn dòng và bấm **Kiểm tra giao dịch thử**; tiếp nhận bản tin chưa có nghĩa hồ sơ đã đồng bộ thành công.

Nhật ký riêng `byt-trial-{exam_id}.json` được lưu trong thư mục log trên máy đang chạy EXE trước khi gửi, ghi mã bản tin, giao dịch và trạng thái; không chứa JSON hồ sơ hoặc chữ ký. Nếu mất kết nối hoặc chưa rõ kết quả, cần đối soát mã bản tin với BYT trước khi gửi lại. Nhật ký này lưu trên từng máy, không đồng bộ giữa các máy hay vào lịch sử batch của backend; cần kiểm tra tại máy đã gửi và trên cổng BYT trước khi gửi từ máy khác.
