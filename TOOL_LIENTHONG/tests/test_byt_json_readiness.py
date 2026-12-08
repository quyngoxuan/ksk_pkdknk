import sys
import base64
from datetime import datetime
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "KSK_API"))

from app import main
from app.schemas import LinkageReadiness


class JsonReadinessTests(unittest.TestCase):
    def test_each_lab_result_needs_its_own_standard_codes(self):
        exam = SimpleNamespace(exam_id=42, exam_code="EX-42", paraclinical_results=[
            SimpleNamespace(paraclinical_result_id=11), SimpleNamespace(paraclinical_result_id=12)
        ])
        base = LinkageReadiness(exam_id=42, form_code="ADULT", ready=True, errors=[], warnings=[])
        values = {"MA_DICH_VU_11": "23.0075.1494", "MA_CHI_SO_11": "H01",
                  "CKS_NGUOI_KET_LUAN": "YWJj", "CKS_BENH_VIEN": "YWJj",
                  "NGAY_SINH": "198306150000", "NGAY_VAO": "202612050830"}
        with patch.object(main, "get_linkage_readiness", return_value=base), patch.object(main, "_json_standard_values", return_value=values):
            result = main.get_json_linkage_readiness(exam, None)
        self.assertTrue(result.ready)
        self.assertTrue(any(issue.field_code == "CLS_SUMMARY_ONLY" for issue in result.warnings))

    def test_byt_batch_remains_pending_until_audit_success(self):
        item = SimpleNamespace(status="Accepted")
        batch = SimpleNamespace(status="BYTPrepared", items=[item], started_at=None, completed_at=None)
        main.refresh_batch_status(batch)
        self.assertEqual(batch.status, "BYTInProgress")
        self.assertIsNone(batch.completed_at)
        item.status = "Success"
        main.refresh_batch_status(batch)
        self.assertEqual(batch.status, "BYTCompleted")
        self.assertIsNotNone(batch.completed_at)

    def test_grouped_lab_requires_component_results_before_mapping(self):
        exam = SimpleNamespace(exam_id=42, exam_code="EX-42", paraclinical_results=[])
        base = LinkageReadiness(exam_id=42, form_code="ADULT", ready=True, errors=[], warnings=[])
        grouped = SimpleNamespace(paraclinical_result_id=11, indicator_result_id=None,
                                  test_code="HEMATOLOGY", component_code="RESULT",
                                  ma_dich_vu="", ma_chi_so="")
        with patch.object(main, "get_linkage_readiness", return_value=base), \
             patch.object(main, "_json_standard_values", return_value={"CKS_NGUOI_KET_LUAN": "YWJj", "CKS_BENH_VIEN": "YWJj", "NGAY_SINH": "198306150000", "NGAY_VAO": "202612050830"}), \
             patch.object(main, "resolved_json_tests", return_value=[grouped]):
            result = main.get_json_linkage_readiness(exam, None)
        self.assertTrue(result.ready)
        self.assertTrue(any(issue.field_code == "CLS_SUMMARY_ONLY" for issue in result.warnings))

    def test_invalid_base64_signature_blocks_json_send(self):
        exam = SimpleNamespace(exam_id=42, exam_code="EX-42", paraclinical_results=[])
        base = LinkageReadiness(exam_id=42, form_code="ADULT", ready=True, errors=[], warnings=[])
        with patch.object(main, "get_linkage_readiness", return_value=base), patch.object(main, "_json_standard_values", return_value={"CKS_NGUOI_KET_LUAN": "YWJj", "CKS_BENH_VIEN": "invalid!", "NGAY_SINH": "198306150000", "NGAY_VAO": "202612050830"}):
            result = main.get_json_linkage_readiness(exam, None)
        self.assertFalse(result.ready)
        self.assertEqual(result.errors[0].field_code, "CKS_BENH_VIEN")

    def test_base64_encoded_signature_image_blocks_json_send(self):
        exam = SimpleNamespace(exam_id=42, exam_code="EX-42", paraclinical_results=[])
        base = LinkageReadiness(exam_id=42, form_code="ADULT", ready=True, errors=[], warnings=[])
        image = base64.b64encode(b"\x89PNG\r\n\x1a\n" + b"image-data").decode("ascii")
        with patch.object(main, "get_linkage_readiness", return_value=base), \
             patch.object(main, "_json_standard_values", return_value={"CKS_NGUOI_KET_LUAN": image, "CKS_BENH_VIEN": "YWJj", "NGAY_SINH": "198306150000", "NGAY_VAO": "202612050830"}):
            result = main.get_json_linkage_readiness(exam, None)
        self.assertFalse(result.ready)
        self.assertEqual(result.errors[0].field_code, "CKS_NGUOI_KET_LUAN")
        self.assertIn("ảnh", result.errors[0].message)

    def test_json_does_not_reuse_configured_signature_across_exams(self):
        exam = SimpleNamespace(exam_date=datetime(2026, 12, 5), ksk_field_values=[
            SimpleNamespace(field_code="CKS_NGUOI_KET_LUAN", field_value="per-exam-signature")
        ])
        with patch.object(main, "_standard_values", return_value={
            "CKS_NGUOI_KET_LUAN": "configured-signature",
            "CKS_BENH_VIEN": "configured-facility-signature",
        }):
            values = main._json_standard_values(exam)
        self.assertEqual(values["CKS_NGUOI_KET_LUAN"], "per-exam-signature")
        self.assertEqual(values["CKS_BENH_VIEN"], "")

    def test_birth_and_date_only_arrival_use_midnight(self):
        exam = SimpleNamespace(exam_date=datetime(2026, 12, 5), ksk_field_values=[])
        with patch.object(main, "_standard_values", return_value={
            "NGAY_SINH": "19830615", "NGAY_VAO": "20261205",
        }):
            values = main._json_standard_values(exam)
        self.assertEqual(values["NGAY_SINH"], "198306150000")
        self.assertEqual(values["NGAY_VAO"], "202612050000")

    def test_arrival_time_uses_real_exam_timestamp_or_explicit_field(self):
        exam = SimpleNamespace(exam_date=datetime(2026, 12, 5, 8, 30), ksk_field_values=[])
        with patch.object(main, "_standard_values", return_value={"NGAY_VAO": "20261205"}):
            self.assertEqual(main._json_standard_values(exam)["NGAY_VAO"], "202612050830")
        exam.ksk_field_values = [SimpleNamespace(field_code="NGAY_VAO", field_value="202612050915")]
        with patch.object(main, "_standard_values", return_value={"NGAY_VAO": "202612050915"}):
            self.assertEqual(main._json_standard_values(exam)["NGAY_VAO"], "202612050915")


if __name__ == "__main__":
    unittest.main()
