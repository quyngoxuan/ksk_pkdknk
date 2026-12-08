"""Build a BYT JSON preview from fields already managed by the PKNK API.

This module only builds the data document. It does not sign or send it.
"""

from datetime import date, datetime
import re


ADMIN_CODES = (
    "HO_TEN", "GIOI_TINH", "NGAY_SINH", "MA_DAN_TOC", "SO_CCCD",
    "NGAYCAP_CCCD", "NOICAP_CCCD", "DIA_CHI", "MATINH_CU_TRU",
    "MAXA_CU_TRU", "MA_NGHE_NGHIEP", "NOI_LAM_VIEC_HOC_TAP",
    "DIEN_THOAI", "NHOM_MAU", "LY_DO_VV",
)
VISIT_CODES = (
    "MA_LK", "SO_KSK", "MA_CSKCB", "MA_GTIN_CSKCB", "DOI_TUONG",
    "NGUON_CHI_TRA", "MA_LOAI_KCB", "NGAY_VAO",
)


def build_byt_json(values: dict, legacy: dict, exam_date: date | datetime | None,
                   tests: list) -> tuple[dict, list[str]]:
    """Return the documented filehoso envelope and non-clinical mapping warnings."""
    def field(code: str) -> str:
        value = values.get(code)
        return "" if value is None else str(value).strip()

    def file(kind: str, group: str, content: object) -> dict:
        return {"loaihoso": kind, "noidungfile": {group: content}}

    def flatten_groups(source: dict) -> dict:
        result = {}
        for key, value in source.items():
            if isinstance(value, dict):
                result.update(flatten_groups(value))
            else:
                result[key] = value
        return result

    old = legacy.get("tren_18", {})
    admin = dict(old.get("thong_tin_hanh_chinh", {}))
    admin.update({code.lower(): field(code) for code in ADMIN_CODES})
    visit = {code.lower(): field(code) for code in VISIT_CODES}
    visit["ma_lk"] = visit["ma_lk"] or str(old.get("thong_tin_chung_ve_lan_kham", {}).get("ma_lk", ""))
    history = flatten_groups(old.get("tien_su_benh_tat", {}))
    physical = old.get("kham_the_luc", {})
    clinical = flatten_groups(old.get("kham_lam_sang", {}))
    conclusion = dict(old.get("ket_luan", {}))
    conclusion.pop("cks_nguoi_ket_luan", None)
    conclusion.pop("cks_benh_vien", None)

    lab_items = []
    warnings = []
    omitted = 0
    for item in tests:
        result = str(getattr(item, "result_value", "") or "").strip()
        # A numeric measurement is not a clinical conclusion. Only use the
        # explicit stored conclusion or a textual parent summary without digits.
        summary = str(getattr(item, "conclusion", "") or "").strip()
        if not summary and result and not re.search(r"\d", result):
            summary = result
        if not summary:
            omitted += 1
            continue
        lab_items.append({"ma_dich_vu": "", "ma_chi_so": "", "gia_tri": "",
                          "don_vi_do": "", "mo_ta": str(getattr(item, "test_name", "") or ""),
                          "ket_luan": summary, "ckdt_ket_qua_cls": ""})
    warnings.append("JSON chỉ gửi kết luận CLS dạng tổng hợp; chưa gửi chỉ số chi tiết. Cần kiểm tra tiếp nhận trên sandbox BYT.")
    if omitted:
        warnings.append(f"Có {omitted} kết quả CLS không có kết luận tổng hợp rõ ràng nên chưa đưa vào JSON.")
    if any(len(field(code)) == 8 for code in ("NGAY_SINH", "NGAY_VAO") if field(code)):
        warnings.append("Ngày sinh/ngày khám hiện có 8 chữ số; cần đối chiếu định dạng QĐ 3176 trước khi gửi.")

    day = exam_date.date() if isinstance(exam_date, datetime) else exam_date
    document = {
        "khamsuckhoe": {
            "thongtindonvi": {"macskcb": field("MA_GTIN_CSKCB")},
            "thongtinhoso": {
                "ngaylap": day.strftime("%Y%m%d") if day else "",
                "soluonghoso": "1",
                "danhsachhoso": {"hoso": {"filehoso": [
                    file("XML1", "thong_tin_hanh_chinh", admin),
                    file("XML2", "thong_tin_chung_ve_lan_kham", visit),
                    file("XML7", "kham_lam_sang", clinical),
                    file("XML9", "tien_su_benh_tat", history),
                    file("XML10", "kham_the_luc", physical),
                    file("XML11", "kham_can_lam_sang", lab_items),
                    file("XML12", "ket_luan_va_tu_van", conclusion),
                ]}},
            },
            "chukydonvi": {
                "cks_nguoi_ket_luan": field("CKS_NGUOI_KET_LUAN"),
                "cks_benh_vien": field("CKS_BENH_VIEN"),
            },
        }
    }
    return document, warnings
