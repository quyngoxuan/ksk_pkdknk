"""Adult payload builders, retaining the existing tool's XML/JSON field layout."""
from datetime import date, datetime
from types import SimpleNamespace
import xml.etree.ElementTree as ET


def _as_text(value):
    return '' if value is None else str(value).strip()


def _standard_values(exam):
    return exam.values


def make_exam(data, patient, values, tests):
    try:
        birth = datetime.strptime(values.get('NGAY_SINH', ''), '%Y%m%d').date()
    except ValueError:
        birth = None
    try:
        exam_date = datetime.strptime(values.get('NGAY_VAO', '')[:8], '%Y%m%d')
    except (ValueError, TypeError):
        exam_date = datetime(1900, 1, 1)
    return SimpleNamespace(values=values, exam_code=data.get('code') or str(data['phr_id']),
        exam_date=exam_date, patient=SimpleNamespace(date_of_birth=birth), clinical_results=[],
        paraclinical_results=[SimpleNamespace(test_code=t['MA_DICH_VU'], test_name=t['MO_TA'],
            result_value=t['GIA_TRI'], unit=t['DON_VI_DO'], reference_range='') for t in tests],
        family_history=None, additional_history=None)

def build_exam_xml_preview(exam) -> tuple[str, list[str]]:
    """Create an unsigned XML preview using the adult-form groups and field codes in QD 2062."""
    values = _standard_values(exam)
    root = ET.Element("TREN_18")
    missing_fields: list[str] = []
    warnings = [
        "XML theo nhóm trường ADULT của Phụ lục 01/02 QĐ 2062; đây là bản xem trước chưa ký số.",
    ]

    def add_fields(parent: ET.Element, fields: tuple[str, ...]) -> None:
        """Emit the standard field tags in order, including empty optional fields."""
        for code in fields:
            value = values.get(code)
            ET.SubElement(parent, code).text = value or ""
            if not value:
                missing_fields.append(code)

    def add_group(parent: ET.Element, tag: str, fields: tuple[str, ...]) -> ET.Element:
        group = ET.SubElement(parent, tag)
        add_fields(group, fields)
        return group

    add_group(root, "THONG_TIN_HANH_CHINH", (
        "HO_TEN", "GIOI_TINH", "NGAY_SINH", "MA_DAN_TOC", "SO_CCCD", "NGAYCAP_CCCD",
        "NOICAP_CCCD", "DIA_CHI", "MATINH_CU_TRU", "MAXA_CU_TRU", "MA_NGHE_NGHIEP",
        "NOI_LAM_VIEC_HOC_TAP", "DIEN_THOAI", "NHOM_MAU", "LY_DO_VV",
    ))
    common = add_group(root, "THONG_TIN_CHUNG_VE_LAN_KHAM", (
        "MA_LK", "MA_CSKCB", "MA_GTIN_CSKCB", "DOI_TUONG", "NGUON_CHI_TRA", "MA_LOAI_KCB", "NGAY_VAO",
    ))
    if not values.get("MA_LK"):
        common.find("MA_LK").text = exam.exam_code

    history = ET.SubElement(root, "TIEN_SU_BENH_TAT")
    add_group(history, "TIEN_SU_GIA_DINH", ("TSGD_MAC_BENH", "TSGD_MA_BENH"))
    personal_history = ET.SubElement(history, "TIEN_SU_BAN_THAN")
    personal_codes = (
        "TSBT_BENH_TRONG_5_NAM_QUA", "TSBT_BENH_THAN_KINH", "TSBT_BENH_MAT", "TSBT_BENH_TAI",
        "TSBT_BENH_TIM", "TSBT_PHAU_THUAT_TIM", "TSBT_TANG_HUYET_AP", "TSBT_KHO_THO",
        "TSBT_BENH_PHOI", "TSBT_BENH_THAN", "TSBT_NGHIEN_RUOU", "TSBT_DAI_THAO_DUONG",
        "TSBT_BENH_TAM_THAN", "TSBT_MAT_Y_THUC", "TSBT_NGAT", "TSBT_BENH_TIEU_HOA",
        "TSBT_ROI_LOAN_GIAC_NGU", "TSBT_TAI_BIEN", "TSBT_BENH_COT_SONG", "TSBT_RUOU_THUONG_XUYEN",
        "TSBT_MA_TUY", "TSBT_BENH_KHAC", "TSBT_MA_BENH_KHAC", "TSBT_DANG_DIEU_TRI_BENH",
        "TSBT_MA_BENH", "TSBT_TEN_THUOC_LIEU_LUONG", "TSBT_THAI_SAN", "TSBT_MA_BENH_THAI_SAN",
        "TSBT_TEN_THUOC_THAI_SAN",
    )
    add_fields(personal_history, personal_codes)

    add_group(root, "KHAM_THE_LUC", ("CHIEU_CAO", "CAN_NANG", "CHI_SO_BMI", "MACH", "HUYET_AP", "KHAM_THE_LUC_PL"))

    clinical_root = ET.SubElement(root, "KHAM_LAM_SANG")
    clinical_by_code = {item.examination_code: item for item in exam.clinical_results}
    group_codes = {
        "NOI_KHOA": (
            "NOI_KHOA_TUAN_HOAN", "NOI_KHOA_TUAN_HOAN_PL", "CKDT_NOI_KHOA_TUAN_HOAN",
            "NOI_KHOA_HO_HAP", "NOI_KHOA_HO_HAP_PL", "CKDT_NOI_KHOA_HO_HAP",
            "NOI_KHOA_TIEU_HOA", "NOI_KHOA_TIEU_HOA_PL", "CKDT_NOI_KHOA_TIEU_HOA",
            "NOI_KHOA_THAN_TN_SD", "NOI_KHOA_THAN_TN_SD_PL", "CKDT_NOI_KHOA_THAN_TN_SD",
            "NOI_KHOA_NOI_TIET", "NOI_KHOA_NOI_TIET_PL", "CKDT_NOI_KHOA_NOI_TIET",
            "NOI_KHOA_CO_XUONG_KHOP", "NOI_KHOA_CO_XUONG_KHOP_PL", "CKDT_NOI_KHOA_CO_XUONG_KHOP",
            "NOI_KHOA_THAN_KINH", "NOI_KHOA_THAN_KINH_PL", "CKDT_NOI_KHOA_THAN_KINH",
            "NOI_KHOA_TAM_THAN", "NOI_KHOA_TAM_THAN_PL", "CKDT_NOI_KHOA_TAM_THAN",
        ),
        "NGOAI_KHOA_DA_LIEU": (
            "KET_QUA_KHAM_NGOAI_KHOA", "KHAM_NGOAI_KHOA_PL", "CKDT_KHAM_NGOAI_KHOA",
            "KET_QUA_KHAM_DA_LIEU", "KHAM_DA_LIEU_PL", "CKDT_KHAM_DA_LIEU",
        ),
        "SAN_PHU_KHOA": ("KET_QUA_KHAM_SAN_PHU_KHOA", "KHAM_SAN_PHU_KHOA_PL", "CKDT_KHAM_SAN_PHU_KHOA"),
        "MAT": ("KHONG_KINH_MAT_PHAI", "KHONG_KINH_MAT_TRAI", "CO_KINH_MAT_PHAI", "CO_KINH_MAT_TRAI", "BENH_KHAC_MAT", "KHAM_MAT_PL", "CKDT_KHAM_MAT"),
        "TAI_MUI_HONG": ("TAI_TRAI_NOI_THUONG", "TAI_TRAI_NOI_THAM", "TAI_PHAI_NOI_THUONG", "TAI_PHAI_NOI_THAM", "BENH_TAI_MUI_HONG", "KHAM_TAI_MUI_HONG_PL", "CKDT_KHAM_TAI_MUI_HONG"),
        "RANG_HAM_MAT": ("HAM_TREN", "HAM_DUOI", "BENH_RANG_HAM_MAT", "KHAM_RANG_HAM_MAT_PL", "CKDT_KHAM_RANG_HAM_MAT"),
    }
    clinical_field_map = {
        "INTERNAL_CIRCULATION": ("NOI_KHOA_TUAN_HOAN", "NOI_KHOA_TUAN_HOAN_PL", "CKDT_NOI_KHOA_TUAN_HOAN"),
        "INTERNAL_RESPIRATORY": ("NOI_KHOA_HO_HAP", "NOI_KHOA_HO_HAP_PL", "CKDT_NOI_KHOA_HO_HAP"),
        "INTERNAL_DIGESTIVE": ("NOI_KHOA_TIEU_HOA", "NOI_KHOA_TIEU_HOA_PL", "CKDT_NOI_KHOA_TIEU_HOA"),
        "INTERNAL_UROGENITAL": ("NOI_KHOA_THAN_TN_SD", "NOI_KHOA_THAN_TN_SD_PL", "CKDT_NOI_KHOA_THAN_TN_SD"),
        "INTERNAL_ENDOCRINE": ("NOI_KHOA_NOI_TIET", "NOI_KHOA_NOI_TIET_PL", "CKDT_NOI_KHOA_NOI_TIET"),
        "INTERNAL_MUSCULOSKELETAL": ("NOI_KHOA_CO_XUONG_KHOP", "NOI_KHOA_CO_XUONG_KHOP_PL", "CKDT_NOI_KHOA_CO_XUONG_KHOP"),
        "INTERNAL_NEUROLOGY": ("NOI_KHOA_THAN_KINH", "NOI_KHOA_THAN_KINH_PL", "CKDT_NOI_KHOA_THAN_KINH"),
        "INTERNAL_PSYCHIATRY": ("NOI_KHOA_TAM_THAN", "NOI_KHOA_TAM_THAN_PL", "CKDT_NOI_KHOA_TAM_THAN"),
        "SURGERY": ("KET_QUA_KHAM_NGOAI_KHOA", "KHAM_NGOAI_KHOA_PL", "CKDT_KHAM_NGOAI_KHOA"),
        "DERMATOLOGY": ("KET_QUA_KHAM_DA_LIEU", "KHAM_DA_LIEU_PL", "CKDT_KHAM_DA_LIEU"),
        "OBSTETRICS": ("KET_QUA_KHAM_SAN_PHU_KHOA", "KHAM_SAN_PHU_KHOA_PL", "CKDT_KHAM_SAN_PHU_KHOA"),
    }
    for group_name, codes in group_codes.items():
        group = ET.SubElement(clinical_root, group_name)
        for code in codes:
            ET.SubElement(group, code).text = values.get(code) or ""
    for examination_code, item in clinical_by_code.items():
        mapping = clinical_field_map.get(examination_code)
        if not mapping:
            continue
        result_code, classification_code, _signature_code = mapping
        target = root.find(f".//{result_code}")
        if target is not None and item.result_detail and not values.get(result_code):
            target.text = item.result_detail
        if item.classification and not values.get(classification_code):
            class_target = root.find(f".//{classification_code}")
            if class_target is not None:
                class_target.text = item.classification

    for code, labels in {
        "EYE": {"Thị lực không kính": ("KHONG_KINH_MAT_PHAI", "KHONG_KINH_MAT_TRAI"), "Thị lực có kính": ("CO_KINH_MAT_PHAI", "CO_KINH_MAT_TRAI"), "Bệnh mắt": ("BENH_KHAC_MAT",)},
        "ENT": {"Thính lực tai trái": ("TAI_TRAI_NOI_THUONG", "TAI_TRAI_NOI_THAM"), "Thính lực tai phải": ("TAI_PHAI_NOI_THUONG", "TAI_PHAI_NOI_THAM"), "Bệnh Tai-Mũi-Họng": ("BENH_TAI_MUI_HONG",)},
        "DENTAL": {"Hàm trên": ("HAM_TREN",), "Hàm dưới": ("HAM_DUOI",), "Bệnh Răng-Hàm-Mặt": ("BENH_RANG_HAM_MAT",)},
    }.items():
        item = clinical_by_code.get(code)
        if not item or not item.result_detail:
            continue
        for line in item.result_detail.splitlines():
            label, separator, text = line.partition(": ")
            targets = labels.get(label) if separator else None
            if not targets:
                continue
            parts = text.split(" / ") if len(targets) == 2 else [text]
            for target_code, target_value in zip(targets, parts):
                node = root.find(f".//{target_code}")
                if node is not None and not values.get(target_code):
                    node.text = target_value

    if exam.clinical_results:
        warnings.append("Chữ ký điện tử bác sĩ khám chuyên khoa (CKDT_*) chỉ được điền khi đã lưu chữ ký đúng định dạng trường tương ứng.")
    else:
        warnings.append("Hồ sơ chưa có kết quả khám lâm sàng.")

    for result in exam.paraclinical_results:
        paraclinical = ET.SubElement(root, "KHAM_CAN_LAM_SANG")
        for code in ("MA_DICH_VU", "MA_CHI_SO", "GIA_TRI", "DON_VI_DO", "MO_TA", "KET_LUAN", "CKDT_KET_QUA_CLS"):
            node = ET.SubElement(paraclinical, code)
            direct_value = values.get(code) if len(exam.paraclinical_results) == 1 else None
            if code in {"MA_DICH_VU", "MA_CHI_SO"}:
                # Internal application IDs/names are not automatically promoted to official codes.
                node.text = direct_value or ""
            elif code == "GIA_TRI":
                node.text = direct_value or result.result_value or ""
            elif code == "DON_VI_DO":
                node.text = direct_value or result.unit or ""
            elif code == "MO_TA":
                description = "; ".join(part for part in [result.test_name, result.reference_range] if part)
                node.text = direct_value or description
            elif code == "KET_LUAN":
                node.text = direct_value or ""
            else:
                node.text = direct_value or ""
    if not exam.paraclinical_results:
        warnings.append("Hồ sơ chưa có kết quả cận lâm sàng; nhóm KHAM_CAN_LAM_SANG không được tạo.")
    elif len(exam.paraclinical_results) > 1 or not (values.get("MA_DICH_VU") and values.get("MA_CHI_SO")):
        warnings.append("Các mục cận lâm sàng chưa có mã dịch vụ/mã chỉ số chuẩn theo Quyết định 3176/QĐ-BYT; mã nội bộ không được xuất thay cho mã chuẩn.")
    if exam.family_history and exam.family_history.detail and not values.get("TSGD_MA_BENH"):
        warnings.append("Chi tiết tiền sử gia đình là văn bản tự do nên không tự đưa vào TSGD_MA_BENH; trường chuẩn yêu cầu mã ICD-10.")
    if exam.additional_history and exam.additional_history.obstetric_history and not values.get("TSBT_MA_BENH_THAI_SAN"):
        warnings.append("Chi tiết tiền sử thai sản là văn bản tự do nên không tự đưa vào TSBT_MA_BENH_THAI_SAN; trường chuẩn yêu cầu mã ICD-10.")

    add_group(root, "KET_LUAN", (
        "PHAN_LOAI_SK", "KET_LUAN_BENH", "CAC_BENH_TAT_NEU_CO", "CKS_NGUOI_KET_LUAN", "CKS_BENH_VIEN",
    ))
    classification_fields = ("KHAM_THE_LUC_PL", "NOI_KHOA_TUAN_HOAN_PL", "NOI_KHOA_HO_HAP_PL", "NOI_KHOA_TIEU_HOA_PL", "NOI_KHOA_THAN_TN_SD_PL", "NOI_KHOA_NOI_TIET_PL", "NOI_KHOA_CO_XUONG_KHOP_PL", "NOI_KHOA_THAN_KINH_PL", "NOI_KHOA_TAM_THAN_PL", "KHAM_NGOAI_KHOA_PL", "KHAM_DA_LIEU_PL", "KHAM_SAN_PHU_KHOA_PL", "KHAM_MAT_PL", "KHAM_TAI_MUI_HONG_PL", "KHAM_RANG_HAM_MAT_PL", "PHAN_LOAI_SK")
    invalid_classifications = []
    for code in classification_fields:
        node = root.find(f".//{code}")
        if node is not None and node.text and node.text not in {"1", "2", "3", "4", "5"}:
            invalid_classifications.append(code)
    if invalid_classifications:
        warnings.append("Các trường phân loại phải gửi mã số 1–5; cần chuẩn hóa: " + ", ".join(invalid_classifications) + ".")
    if missing_fields:
        unique_missing = list(dict.fromkeys(missing_fields))
        warnings.append(f"{len(unique_missing)} trường chưa có dữ liệu và để trống trong XML; kiểm tra các tab hồ sơ trước khi ký/gửi.")
    ET.indent(root, space="  ")
    xml = '<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(root, encoding="unicode")
    return xml, warnings


def build_exam_json_preview(exam) -> tuple[dict, list[str]]:
    """Build the QD 2026 Appendix 02 JSON document for a periodic adult check-up.

    This is deliberately separate from the existing XML builder: the new
    Ministry gateway accepts ``json/base64`` and its nested JSON field names
    differ from the legacy XML integration.
    """
    values = _standard_values(exam)
    warnings = ["JSON theo Phụ lục 02 - ví dụ phiếu khám sức khỏe định kỳ cho người trên 18 tuổi; chưa ký số."]

    def value(code: str, fallback: object | None = None) -> str:
        candidate = values.get(code)
        if candidate is None or not str(candidate).strip():
            candidate = fallback
        return _as_text(candidate)

    exam_day = exam.exam_date.date() if isinstance(exam.exam_date, datetime) else date.today()
    age = ""
    if exam.patient.date_of_birth:
        birth = exam.patient.date_of_birth
        age = str(exam_day.year - birth.year - ((exam_day.month, exam_day.day) < (birth.month, birth.day)))

    clinical_by_code = {item.examination_code: item for item in exam.clinical_results}
    def clinical(code: str, field_code: str | None = None) -> str:
        item = clinical_by_code.get(code)
        return value(field_code or code, item.result_detail if item else None)

    tests = list(exam.paraclinical_results)
    test_codes = "; ".join(_as_text(item.test_code) for item in tests if _as_text(item.test_code))
    test_values = "; ".join(_as_text(item.result_value) for item in tests if _as_text(item.result_value))
    test_units = "; ".join(_as_text(item.unit) for item in tests if _as_text(item.unit))
    test_descriptions = "; ".join(_as_text(item.test_name) for item in tests if _as_text(item.test_name))

    payload = {
        "tren_18": {
            "thong_tin_hanh_chinh": {
                "ho_ten": value("HO_TEN"), "gioi_tinh": value("GIOI_TINH"), "ngay_sinh": value("NGAY_SINH"),
                "tuoi": age, "ma_dan_toc": value("MA_DAN_TOC"), "so_cccd": value("SO_CCCD"),
                "ngaycap_cccd": value("NGAYCAP_CCCD"), "noicap_cccd": value("NOICAP_CCCD"),
                "dia_chi": value("DIA_CHI"), "matinh_cu_tru": value("MATINH_CU_TRU"),
                "maxa_cu_tru": value("MAXA_CU_TRU"), "dien_thoai": value("DIEN_THOAI"),
                "ma_nghe_nghiep": value("MA_NGHE_NGHIEP"), "noi_cong_tac_hien_tai": value("NOI_LAM_VIEC_HOC_TAP"),
                "ngay_bat_dau_lam_viec_hien_tai": value("NGAY_BAT_DAU_LAM_VIEC_HIEN_TAI"),
                "nghe_cong_viec_truoc_day": value("NGHE_CONG_VIEC_TRUOC_DAY"),
                "thoi_gian_lam_viec_truoc_day_nam": value("THOI_GIAN_LAM_VIEC_TRUOC_DAY_NAM"),
                "thoi_gian_lam_viec_truoc_day_thang": value("THOI_GIAN_LAM_VIEC_TRUOC_DAY_THANG"),
                "tu_ngay_lam_viec_truoc_day": value("TU_NGAY_LAM_VIEC_TRUOC_DAY"),
                "den_ngay_lam_viec_truoc_day": value("DEN_NGAY_LAM_VIEC_TRUOC_DAY"),
                "nhom_mau": value("NHOM_MAU"), "doi_tuong": value("DOI_TUONG"),
                "nguon_kinh_phi": value("NGUON_CHI_TRA"),
            },
            "thong_tin_chung_ve_lan_kham": {
                "ma_lk": value("MA_LK", exam.exam_code), "ma_cskcb": value("MA_CSKCB"),
                "ma_gtin_cskcb": value("MA_GTIN_CSKCB"), "ngay_vao": value("NGAY_VAO"),
            },
            "tien_su_benh_tat": {
                "tien_su_gia_inh": {"tsgd_ma_benh": value("TSGD_MA_BENH")},
                "tien_su_ban_than": {
                    "tsbt_ma_benh": value("TSBT_MA_BENH"), "tsbt_nam_phat_hien_benh": value("TSBT_NAM_PHAT_HIEN_BENH"),
                    "tsbt_ma_benh_nghe_nghiep": value("TSBT_MA_BENH_NGHE_NGHIEP"),
                    "tsbt_nam_phat_hien_benh_nghe_nghiep": value("TSBT_NAM_PHAT_HIEN_BENH_NGHE_NGHIEP"),
                },
                "tien_su_san_phu_khoa_oi_voi_nu": {
                    "co_kinh_nguyet_nam_bao_nhieu_tuoi": value("CO_KINH_NGUYET_NAM_BAO_NHIEU_TUOI"),
                    "tinh_chat_kinh_nguyet": value("TINH_CHAT_KINH_NGUYET"), "chu_ky_kinh": value("CHU_KY_KINH"),
                    "luong_kinh": value("LUONG_KINH"), "dau_bung_kinh": value("DAU_BUNG_KINH"),
                    "da_lap_gia_dinh": value("DA_LAP_GIA_DINH"), "para": value("PARA"),
                    "da_tung_mo_san_phu_khoa_chua": value("DA_TUNG_MO_SAN_PHU_KHOA_CHUA"),
                    "so_lan_mo_san_phu_khoa": value("SO_LAN_MO_SAN_PHU_KHOA"),
                    "ghi_ro_mo_san_phu_khoa": value("GHI_RO_MO_SAN_PHU_KHOA"),
                    "dang_ap_dung_bptt_khong": value("DANG_AP_DUNG_BPTT_KHONG"),
                    "bien_phap_tranh_thai": value("BIEN_PHAP_TRANH_THAI"),
                },
            },
            "kham_the_luc": {
                "chieu_cao": value("CHIEU_CAO"), "can_nang": value("CAN_NANG"), "chi_so_bmi": value("CHI_SO_BMI"),
                "mach": value("MACH"), "huyet_ap": value("HUYET_AP"), "kham_the_luc_pl": value("KHAM_THE_LUC_PL"),
            },
            "kham_lam_sang": {
                "noi_khoa": {
                    "noi_khoa_tuan_hoan": clinical("INTERNAL_CIRCULATION", "NOI_KHOA_TUAN_HOAN"), "noi_khoa_tuan_hoan_pl": value("NOI_KHOA_TUAN_HOAN_PL"),
                    "noi_khoa_ho_hap": clinical("INTERNAL_RESPIRATORY", "NOI_KHOA_HO_HAP"), "noi_khoa_ho_hap_pl": value("NOI_KHOA_HO_HAP_PL"),
                    "noi_khoa_tieu_hoa": clinical("INTERNAL_DIGESTIVE", "NOI_KHOA_TIEU_HOA"), "noi_khoa_tieu_hoa_pl": value("NOI_KHOA_TIEU_HOA_PL"),
                    "noi_khoa_than_tietnieu": clinical("INTERNAL_UROGENITAL", "NOI_KHOA_THAN_TN_SD"), "noi_khoa_than_tietnieu_pl": value("NOI_KHOA_THAN_TN_SD_PL"),
                    "noi_khoa_noi_tiet": clinical("INTERNAL_ENDOCRINE", "NOI_KHOA_NOI_TIET"), "noi_khoa_noi_tiet_pl": value("NOI_KHOA_NOI_TIET_PL"),
                    "noi_khoa_co_xuong_khop": clinical("INTERNAL_MUSCULOSKELETAL", "NOI_KHOA_CO_XUONG_KHOP"), "noi_khoa_co_xuong_khop_pl": value("NOI_KHOA_CO_XUONG_KHOP_PL"),
                    "noi_khoa_than_kinh": clinical("INTERNAL_NEUROLOGY", "NOI_KHOA_THAN_KINH"), "noi_khoa_than_kinh_pl": value("NOI_KHOA_THAN_KINH_PL"),
                    "noi_khoa_tam_than": clinical("INTERNAL_PSYCHIATRY", "NOI_KHOA_TAM_THAN"), "noi_khoa_tam_than_pl": value("NOI_KHOA_TAM_THAN_PL"),
                },
                "ngoai_khoa_da_lieu": {
                    "ket_qua_kham_ngoai_khoa": clinical("SURGERY", "KET_QUA_KHAM_NGOAI_KHOA"), "kham_ngoai_khoa_pl": value("KHAM_NGOAI_KHOA_PL"),
                    "ket_qua_kham_da_lieu": clinical("DERMATOLOGY", "KET_QUA_KHAM_DA_LIEU"), "kham_da_lieu_pl": value("KHAM_DA_LIEU_PL"),
                },
                "san_phu_khoa": {"ket_qua_kham_san_phu_khoa": clinical("OBSTETRICS", "KET_QUA_KHAM_SAN_PHU_KHOA"), "kham_san_phu_khoa_pl": value("KHAM_SAN_PHU_KHOA_PL")},
                "mat": {"khong_kinh_mat_phai": value("KHONG_KINH_MAT_PHAI"), "khong_kinh_mat_trai": value("KHONG_KINH_MAT_TRAI"), "co_kinh_mat_phai": value("CO_KINH_MAT_PHAI"), "co_kinh_mat_trai": value("CO_KINH_MAT_TRAI"), "benh_khac_mat": clinical("EYE", "BENH_KHAC_MAT"), "kham_mat_pl": value("KHAM_MAT_PL")},
                "tai_mui_hong": {"tai_trai_noi_thuong": value("TAI_TRAI_NOI_THUONG"), "tai_trai_noi_tham": value("TAI_TRAI_NOI_THAM"), "tai_phai_noi_thuong": value("TAI_PHAI_NOI_THUONG"), "tai_phai_noi_tham": value("TAI_PHAI_NOI_THAM"), "benh_khac_tai_mui_hong": clinical("ENT", "BENH_TAI_MUI_HONG"), "kham_tai_mui_hong_pl": value("KHAM_TAI_MUI_HONG_PL")},
                "rang_ham_mat": {"ham_tren": value("HAM_TREN"), "ham_duoi": value("HAM_DUOI"), "benh_khac_rang_ham_mat": clinical("DENTAL", "BENH_RANG_HAM_MAT"), "kham_rang_ham_mat_pl": value("KHAM_RANG_HAM_MAT_PL")},
            },
            "kham_can_lam_sang": {"ma_dich_vu": value("MA_DICH_VU", test_codes), "ma_chi_so": value("MA_CHI_SO", test_codes), "gia_tri": value("GIA_TRI", test_values), "don_vi_do": value("DON_VI_DO", test_units), "mo_ta": value("MO_TA", test_descriptions), "ket_luan": value("KET_LUAN")},
            "ket_luan": {"phan_loai_sk": value("PHAN_LOAI_SK"), "ket_luan_benh": value("KET_LUAN_BENH"), "cac_benh_tat_neu_co": value("CAC_BENH_TAT_NEU_CO"), "cks_nguoi_ket_luan": value("CKS_NGUOI_KET_LUAN"), "cks_benh_vien": value("CKS_BENH_VIEN")},
        }
    }
    if not exam.clinical_results:
        warnings.append("Hồ sơ chưa có kết quả khám lâm sàng.")
    if not tests:
        warnings.append("Hồ sơ chưa có kết quả cận lâm sàng.")
    return payload, warnings



def preview(data, patient, values, tests):
    exam = make_exam(data, patient, values, tests)
    xml, warnings = build_exam_xml_preview(exam)
    root = ET.fromstring(xml)
    for node in list(root.findall('KHAM_CAN_LAM_SANG')):
        root.remove(node)
    for test in tests:
        group = ET.SubElement(root, 'KHAM_CAN_LAM_SANG')
        for code, value in test.items():
            ET.SubElement(group, code).text = value
    ET.indent(root, space='  ')
    xml = '<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(root, encoding='unicode')
    payload, json_warnings = build_exam_json_preview(exam)
    # Retain the original JSON layout's semicolon convention with consistent
    # positions in every column, including empty values. XML retains separate nodes.
    if tests:
        payload['tren_18']['kham_can_lam_sang'] = {
            k.lower(): '; '.join(t[k] for t in tests) for k in tests[0] if not k.startswith('CKDT_')}
    return xml, payload, warnings + json_warnings
