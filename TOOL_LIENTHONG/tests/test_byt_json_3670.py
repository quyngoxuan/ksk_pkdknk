import sys
import unittest
from datetime import date
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "KSK_API"))

from app.byt_json_3670 import build_byt_json


class MinistryJsonPreviewTests(unittest.TestCase):
    def test_envelope_keeps_each_lab_result_and_does_not_invent_standard_codes(self):
        values = {
            "HO_TEN": "Nguoi thu nghiem",
            "MA_LK": "LK-001",
            "SO_KSK": "G-001",
            "MA_GTIN_CSKCB": "1234567890123",
            "PHAN_LOAI_SK": "99",
            "CKS_NGUOI_KET_LUAN": "signature-a",
            "CKS_BENH_VIEN": "signature-b",
        }
        old = {"tren_18": {
            "thong_tin_hanh_chinh": {"tuoi": "52", "noi_cong_tac_hien_tai": "Co quan A"},
            "thong_tin_chung_ve_lan_kham": {"ma_lk": "FROM-EXAM-CODE"},
            "tien_su_benh_tat": {"tien_su_gia_inh": {"tsgd_ma_benh": ""}},
            "kham_the_luc": {"mach": "80"},
            "kham_lam_sang": {"noi_khoa": {"noi_khoa_tuan_hoan": "Binh thuong"}},
            "ket_luan": {"phan_loai_sk": "99", "cks_benh_vien": "old-position"},
        }}
        tests = [
            SimpleNamespace(test_code="LOCAL-A", test_name="Chi so A", result_value="5.7", unit="mmol/l"),
            SimpleNamespace(test_code="LOCAL-B", test_name="Chi so B", result_value="25", unit="U/l"),
        ]

        payload, warnings = build_byt_json(values, old, date(2026, 12, 4), tests)
        root = payload["khamsuckhoe"]
        files = root["thongtinhoso"]["danhsachhoso"]["hoso"]["filehoso"]
        by_type = {item["loaihoso"]: item["noidungfile"] for item in files}
        self.assertEqual(root["thongtinhoso"]["soluonghoso"], "1")
        self.assertEqual(by_type["XML2"]["thong_tin_chung_ve_lan_kham"]["so_ksk"], "G-001")
        self.assertEqual(by_type["XML1"]["thong_tin_hanh_chinh"]["tuoi"], "52")
        self.assertEqual(by_type["XML1"]["thong_tin_hanh_chinh"]["noi_cong_tac_hien_tai"], "Co quan A")
        self.assertEqual(by_type["XML7"]["kham_lam_sang"]["noi_khoa_tuan_hoan"], "Binh thuong")
        self.assertEqual(by_type["XML9"]["tien_su_benh_tat"]["tsgd_ma_benh"], "")
        self.assertEqual(by_type["XML12"]["ket_luan_va_tu_van"]["phan_loai_sk"], "99")
        self.assertNotIn("cks_benh_vien", by_type["XML12"]["ket_luan_va_tu_van"])
        self.assertEqual(root["chukydonvi"]["cks_benh_vien"], "signature-b")
        labs = by_type["XML11"]["kham_can_lam_sang"]
        self.assertEqual(labs, [])
        self.assertTrue(all(item["ma_dich_vu"] == item["ma_chi_so"] == "" for item in labs))
        self.assertTrue(any("chưa gửi chỉ số" in warning for warning in warnings))

    def test_unapproved_scoped_codes_are_not_used(self):
        values = {
            "MA_DICH_VU_11": "23.0075.1494", "MA_CHI_SO_11": "H01",
            "MA_DICH_VU_12": "23.0019.1493", "MA_CHI_SO_12": "H02",
        }
        tests = [
            SimpleNamespace(paraclinical_result_id=11, test_code="LOCAL-A", result_value="5.7"),
            SimpleNamespace(paraclinical_result_id=12, test_code="LOCAL-B", result_value="25"),
        ]
        payload, warnings = build_byt_json(values, {}, None, tests)
        files = payload["khamsuckhoe"]["thongtinhoso"]["danhsachhoso"]["hoso"]["filehoso"]
        labs = files[5]["noidungfile"]["kham_can_lam_sang"]
        self.assertEqual(labs, [])
        self.assertTrue(any("chưa gửi chỉ số" in warning for warning in warnings))

    def test_only_textual_conclusions_are_sent(self):
        tests = [SimpleNamespace(test_name="Huyet hoc", result_value="Bình thường"),
                 SimpleNamespace(test_name="Nuoc tieu", result_value="HC 10 Ery/uL"),
                 SimpleNamespace(test_name="Glucose", result_value="5.7")]
        payload, warnings = build_byt_json({}, {}, None, tests)
        files = payload["khamsuckhoe"]["thongtinhoso"]["danhsachhoso"]["hoso"]["filehoso"]
        labs = files[5]["noidungfile"]["kham_can_lam_sang"]
        self.assertEqual(len(labs), 1)
        self.assertEqual(labs[0]["ket_luan"], "Bình thường")
        self.assertEqual(labs[0]["gia_tri"], "")
        self.assertTrue(any("2 kết quả" in warning for warning in warnings))

    def test_visit_code_uses_existing_exam_code_when_visit_code_is_missing(self):
        old = {"tren_18": {"thong_tin_chung_ve_lan_kham": {"ma_lk": "EXAM-42"}}}
        payload, _ = build_byt_json({}, old, None, [])
        visit = payload["khamsuckhoe"]["thongtinhoso"]["danhsachhoso"]["hoso"]["filehoso"][1]
        self.assertEqual(visit["noidungfile"]["thong_tin_chung_ve_lan_kham"]["ma_lk"], "EXAM-42")


if __name__ == "__main__":
    unittest.main()
