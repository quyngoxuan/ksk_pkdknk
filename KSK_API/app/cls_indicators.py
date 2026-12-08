"""BYT code mappings and per-indicator CLS results for the PKNK JSON workflow."""

from __future__ import annotations

from datetime import datetime
import hmac
import re
from types import SimpleNamespace

from fastapi import APIRouter, Depends, Header, HTTPException, Query
from pydantic import BaseModel, Field
from sqlalchemy import text
from sqlalchemy.orm import Session

from .config import get_settings
from .database import get_db
from .models import ExamParaclinicalResult, HealthExam


router = APIRouter(prefix="/api/v1", tags=["Chỉ số cận lâm sàng"])
_CODE_PATTERN = re.compile(r"[A-Z0-9_]{1,50}")
_BIOCHEMISTRY_CODES = {"GLUCOSE", "UREA", "CREATININE", "AST", "ALT"}
PANEL_TEST_CODES = frozenset({"HEMATOLOGY", "URINALYSIS", "BLOOD_BIOCHEMISTRY"})


class MappingInput(BaseModel):
    ma_dich_vu: str = Field(min_length=1, max_length=32)
    ma_chi_so: str = Field(min_length=1, max_length=16)
    component_name: str | None = Field(default=None, max_length=200)
    method_note: str | None = Field(default=None, max_length=500)
    is_approved: bool = False


class IndicatorInput(BaseModel):
    component_name: str = Field(min_length=1, max_length=200)
    result_value: str | None = Field(default=None, max_length=1000)
    unit: str | None = Field(default=None, max_length=50)
    reference_range: str | None = Field(default=None, max_length=200)
    conclusion: str | None = Field(default=None, max_length=1000)
    source_record_key: str | None = Field(default=None, max_length=200)


class ImportItem(IndicatorInput):
    paraclinical_result_id: int = Field(gt=0)
    component_code: str = Field(min_length=1, max_length=50)


class ImportRequest(BaseModel):
    source_system: str = Field(min_length=1, max_length=100)
    overwrite_manual: bool = False
    items: list[ImportItem] = Field(min_length=1, max_length=500)


class HematologyValue(BaseModel):
    component_code: str = Field(min_length=1, max_length=50)
    component_name: str = Field(min_length=1, max_length=200)
    result_value: str | None = Field(default=None, max_length=1000)
    unit: str | None = Field(default=None, max_length=50)
    reference_range: str | None = Field(default=None, max_length=200)


class HematologyRequest(BaseModel):
    items: list[HematologyValue] = Field(min_length=1, max_length=100)


def _require_write_key(x_ksk_batch_key: str | None = Header(default=None)) -> None:
    expected = get_settings().lien_thong_batch_api_key
    if not expected:
        raise HTTPException(503, "KSK_BATCH_API_KEY chưa được cấu hình.")
    if not x_ksk_batch_key or not hmac.compare_digest(expected, x_ksk_batch_key):
        raise HTTPException(401, "API key không hợp lệ.")


def _code(value: str) -> str:
    normalized = value.strip().upper()
    if not _CODE_PATTERN.fullmatch(normalized):
        raise HTTPException(422, "Mã nội bộ chỉ được gồm A-Z, 0-9 và dấu gạch dưới (tối đa 50 ký tự).")
    return normalized


def _exam(db: Session, exam_id: int) -> HealthExam:
    exam = db.get(HealthExam, exam_id)
    if exam is None:
        raise HTTPException(404, "Không tìm thấy hồ sơ khám.")
    return exam


def _parent(db: Session, exam_id: int, result_id: int) -> ExamParaclinicalResult:
    parent = db.get(ExamParaclinicalResult, result_id)
    if parent is None or parent.exam_id != exam_id:
        raise HTTPException(404, "Không tìm thấy kết quả CLS trong hồ sơ này.")
    return parent


def _mark_exam_changed(exam: HealthExam) -> None:
    if exam.lien_thong_status == "Linked":
        exam.lien_thong_status = "NeedResend"
        exam.lien_thong_at = None
        exam.lien_thong_last_error = "Kết quả chỉ số CLS đã thay đổi; cần ký gửi lại."
    exam.updated_at = datetime.now()


def _indicator_rows(db: Session, exam_id: int) -> list[dict]:
    rows = db.execute(text("""
        SELECT d.IndicatorResultId AS indicator_result_id,
               d.ParaclinicalResultId AS paraclinical_result_id,
               d.ComponentCode AS component_code,
               d.ComponentName AS component_name,
               d.ResultValue AS result_value,
               d.Unit AS unit, d.ReferenceRange AS reference_range,
               d.Conclusion AS conclusion, d.SourceType AS source_type,
               d.SourceSystem AS source_system, d.SourceRecordKey AS source_record_key,
               d.UpdatedAt AS updated_at
        FROM dbo.ExamParaclinicalIndicators AS d
        JOIN dbo.ExamParaclinicalResults AS p
          ON p.ParaclinicalResultId=d.ParaclinicalResultId
        WHERE p.ExamId=:exam_id
        ORDER BY d.ParaclinicalResultId,d.ComponentCode
    """), {"exam_id": exam_id}).mappings().all()
    return [dict(row) for row in rows]


def resolved_json_tests(db: Session | None, exam: HealthExam) -> list[SimpleNamespace]:
    """Expand panel details; a standalone parent remains one JSON item."""
    details: dict[int, list[dict]] = {}
    if db is not None:
        for row in _indicator_rows(db, exam.exam_id):
            details.setdefault(row["paraclinical_result_id"], []).append(row)
        mappings = db.execute(text("""
            SELECT m.TestCode, m.ComponentCode, m.MaDichVu, m.MaChiSo
            FROM dbo.ClsBytMappings AS m
            JOIN dbo.ma_dich_vu_byt AS s ON s.ma_dich_vu=m.MaDichVu
            JOIN dbo.ma_chi_so_byt AS i ON i.ma_chi_so=m.MaChiSo
            WHERE m.IsApproved=1
        """)).mappings().all()
    else:
        mappings = []
    by_key = {(row["TestCode"], row["ComponentCode"]): row for row in mappings}
    output: list[SimpleNamespace] = []
    for parent in exam.paraclinical_results:
        children = details.get(parent.paraclinical_result_id) or [None]
        for child in children:
            component = child["component_code"] if child else "RESULT"
            mapping = by_key.get((getattr(parent, "test_code", ""), component))
            if child is None and getattr(parent, "test_code", "") in PANEL_TEST_CODES:
                mapping = None
            output.append(SimpleNamespace(
                paraclinical_result_id=parent.paraclinical_result_id,
                test_code=getattr(parent, "test_code", ""),
                indicator_result_id=child["indicator_result_id"] if child else None,
                component_code=component,
                ma_dich_vu=mapping["MaDichVu"] if mapping else "",
                ma_chi_so=mapping["MaChiSo"] if mapping else "",
                result_value=child["result_value"] if child else getattr(parent, "result_value", None),
                unit=child["unit"] if child else getattr(parent, "unit", None),
                test_name=child["component_name"] if child else getattr(parent, "test_name", ""),
                conclusion=child["conclusion"] if child else "",
            ))
    return output


@router.get("/cls/catalog/{kind}")
def search_catalog(kind: str, q: str = Query(min_length=2, max_length=100), db: Session = Depends(get_db)):
    options = {
        "services": ("ma_dich_vu_byt", "ma_dich_vu", "ten_dich_vu"),
        "indicators": ("ma_chi_so_byt", "ma_chi_so", "ten_chi_so"),
    }
    if kind not in options:
        raise HTTPException(404, "Danh mục không tồn tại.")
    table, code, name = options[kind]
    rows = db.execute(text(f"""
        SELECT TOP 30 {code} AS code, {name} AS name
        FROM dbo.{table}
        WHERE {code} LIKE :term OR {name} LIKE :term
        ORDER BY {name}, {code}
    """), {"term": f"%{q.strip()}%"}).mappings().all()
    return [dict(row) for row in rows]


@router.get("/cls/mappings")
def list_mappings(test_code: str | None = None, db: Session = Depends(get_db)):
    rows = db.execute(text("""
        SELECT MappingId AS mapping_id, TestCode AS test_code,
               ComponentCode AS component_code, ComponentName AS component_name,
               MaDichVu AS ma_dich_vu, MaChiSo AS ma_chi_so,
               MethodNote AS method_note, IsApproved AS is_approved,
               ApprovedAt AS approved_at, UpdatedAt AS updated_at
        FROM dbo.ClsBytMappings
        WHERE :test_code IS NULL OR TestCode=:test_code
        ORDER BY TestCode,ComponentCode
    """), {"test_code": _code(test_code) if test_code else None}).mappings().all()
    return [dict(row) for row in rows]


@router.put("/cls/mappings/{test_code}/{component_code}")
def upsert_mapping(test_code: str, component_code: str, payload: MappingInput,
                   _: None = Depends(_require_write_key), db: Session = Depends(get_db)):
    test_code, component_code = _code(test_code), _code(component_code)
    service, indicator = payload.ma_dich_vu.strip(), payload.ma_chi_so.strip()
    for table, column, value in (("ma_dich_vu_byt", "ma_dich_vu", service),
                                 ("ma_chi_so_byt", "ma_chi_so", indicator)):
        if db.execute(text(f"SELECT 1 FROM dbo.{table} WHERE {column}=:code"), {"code": value}).first() is None:
            raise HTTPException(422, f"Mã {value} không có trong danh mục BYT đã nạp.")
    if test_code not in _BIOCHEMISTRY_CODES and db.execute(text("SELECT 1 FROM dbo.ExamParaclinicalResults WHERE TestCode=:code"),
                  {"code": test_code}).first() is None:
        raise HTTPException(422, "TestCode nội bộ chưa có trong dữ liệu CLS.")
    params = {"test_code": test_code, "component_code": component_code,
              "component_name": payload.component_name, "service": service,
              "indicator": indicator, "note": payload.method_note,
              "approved": payload.is_approved}
    existing = db.execute(text("""
        SELECT MappingId FROM dbo.ClsBytMappings
        WHERE TestCode=:test_code AND ComponentCode=:component_code
    """), params).first()
    if existing:
        params["id"] = existing[0]
        db.execute(text("""
            UPDATE dbo.ClsBytMappings SET ComponentName=:component_name,
                MaDichVu=:service, MaChiSo=:indicator, MethodNote=:note,
                IsApproved=:approved,
                ApprovedAt=CASE WHEN :approved=1 THEN SYSDATETIME() ELSE NULL END,
                UpdatedAt=SYSDATETIME() WHERE MappingId=:id
        """), params)
    else:
        db.execute(text("""
            INSERT INTO dbo.ClsBytMappings
                (TestCode,ComponentCode,ComponentName,MaDichVu,MaChiSo,
                 MethodNote,IsApproved,ApprovedAt)
            VALUES (:test_code,:component_code,:component_name,:service,:indicator,
                    :note,:approved,CASE WHEN :approved=1 THEN SYSDATETIME() ELSE NULL END)
        """), params)
    db.commit()
    return list_mappings(test_code, db)


@router.get("/exams/{exam_id}/cls-indicators")
def list_exam_indicators(exam_id: int, db: Session = Depends(get_db)):
    _exam(db, exam_id)
    parents = db.query(ExamParaclinicalResult).filter(
        ExamParaclinicalResult.exam_id == exam_id).order_by(
        ExamParaclinicalResult.paraclinical_result_id).all()
    children: dict[int, list[dict]] = {}
    for row in _indicator_rows(db, exam_id):
        children.setdefault(row["paraclinical_result_id"], []).append(row)
    return {"exam_id": exam_id, "results": [{
        "paraclinical_result_id": item.paraclinical_result_id,
        "test_code": item.test_code, "test_name": item.test_name,
        "result_value": item.result_value, "unit": item.unit,
        "indicators": children.get(item.paraclinical_result_id, []),
    } for item in parents]}


@router.put("/exams/{exam_id}/hematology-indicators")
def save_hematology_indicators(exam_id: int, payload: HematologyRequest,
                               _: None = Depends(_require_write_key), db: Session = Depends(get_db)):
    return _save_panel_indicators(db, exam_id, payload, "HEMATOLOGY", "Huyết học — Tổng phân tích tế bào máu ngoại vi")


@router.put("/exams/{exam_id}/urinalysis-indicators")
def save_urinalysis_indicators(exam_id: int, payload: HematologyRequest,
                              _: None = Depends(_require_write_key), db: Session = Depends(get_db)):
    return _save_panel_indicators(db, exam_id, payload, "URINALYSIS", "Tổng phân tích nước tiểu")


def _save_panel_indicators(db: Session, exam_id: int, payload: HematologyRequest, test_code: str, test_name: str):
    exam = _exam(db, exam_id)
    codes = [_code(item.component_code) for item in payload.items]
    if len(codes) != len(set(codes)):
        raise HTTPException(422, "Mã chỉ số bị trùng.")
    parents = db.query(ExamParaclinicalResult).filter_by(exam_id=exam_id, test_code=test_code).all()
    if len(parents) > 1:
        raise HTTPException(409, f"Có nhiều kết quả {test_name} gốc; cần kiểm tra dữ liệu trước khi lưu.")
    parent = parents[0] if parents else None
    if parent is None and not any((item.result_value or "").strip() for item in payload.items):
        return {"saved": 0, "deleted": 0}
    if parent is None:
        parent = ExamParaclinicalResult(exam_id=exam_id, test_code=test_code, test_name=test_name)
        db.add(parent)
        db.flush()
    existing = {r["component_code"]: r for r in _indicator_rows(db, exam_id)
                if r["paraclinical_result_id"] == parent.paraclinical_result_id}
    saved = deleted = 0
    for item, code in zip(payload.items, codes):
        value = (item.result_value or "").strip()
        old = existing.get(code)
        unit = item.unit if "unit" in item.model_fields_set else (old.get("unit") if old else None)
        ref_range = item.reference_range if "reference_range" in item.model_fields_set else (old.get("reference_range") if old else None)
        if not value:
            if old and not (old.get("conclusion") or "").strip():
                db.execute(text("DELETE FROM dbo.ExamParaclinicalIndicators WHERE IndicatorResultId=:id"), {"id": old["indicator_result_id"]})
                deleted += 1
            elif old:
                db.execute(text("UPDATE dbo.ExamParaclinicalIndicators SET ResultValue=NULL,UpdatedAt=SYSDATETIME() WHERE IndicatorResultId=:id"), {"id": old["indicator_result_id"]})
                saved += 1
        elif old and value == (old.get("result_value") or "") and unit == old.get("unit") and ref_range == old.get("reference_range"):
            continue
        else:
            _save_indicator(db, parent, code, IndicatorInput(component_name=item.component_name,
                result_value=value, unit=unit,
                reference_range=ref_range,
                conclusion=old.get("conclusion") if old else None), "Manual")
            saved += 1
    if saved or deleted:
        _mark_exam_changed(exam)
    db.commit()
    return {"saved": saved, "deleted": deleted}


def _save_indicator(db: Session, parent: ExamParaclinicalResult, component_code: str,
                    payload: IndicatorInput, source_type: str,
                    source_system: str | None = None, overwrite_manual: bool = True) -> str:
    component_code = _code(component_code)
    if not (payload.result_value or payload.conclusion):
        raise HTTPException(422, "Cần nhập giá trị hoặc kết luận chỉ số.")
    existing = db.execute(text("""
        SELECT IndicatorResultId,SourceType FROM dbo.ExamParaclinicalIndicators
        WHERE ParaclinicalResultId=:parent_id AND ComponentCode=:component_code
    """), {"parent_id": parent.paraclinical_result_id,
           "component_code": component_code}).first()
    if existing and existing[1] == "Manual" and source_type == "API" and not overwrite_manual:
        return "skipped_manual"
    params = {"parent_id": parent.paraclinical_result_id,
              "component_code": component_code, "name": payload.component_name.strip(),
              "value": payload.result_value, "unit": payload.unit,
              "range": payload.reference_range, "conclusion": payload.conclusion,
              "source_type": source_type, "source_system": source_system,
              "source_record_key": payload.source_record_key}
    if existing:
        params["id"] = existing[0]
        db.execute(text("""
            UPDATE dbo.ExamParaclinicalIndicators SET ComponentName=:name,
                ResultValue=:value,Unit=:unit,ReferenceRange=:range,
                Conclusion=:conclusion,SourceType=:source_type,
                SourceSystem=:source_system,SourceRecordKey=:source_record_key,
                UpdatedAt=SYSDATETIME() WHERE IndicatorResultId=:id
        """), params)
        return "updated"
    db.execute(text("""
        INSERT INTO dbo.ExamParaclinicalIndicators
            (ParaclinicalResultId,ComponentCode,ComponentName,ResultValue,Unit,
             ReferenceRange,Conclusion,SourceType,SourceSystem,SourceRecordKey)
        VALUES (:parent_id,:component_code,:name,:value,:unit,:range,:conclusion,
                :source_type,:source_system,:source_record_key)
    """), params)
    return "created"


@router.put("/exams/{exam_id}/cls-indicators/{result_id}/{component_code}")
def save_indicator(exam_id: int, result_id: int, component_code: str, payload: IndicatorInput,
                   _: None = Depends(_require_write_key), db: Session = Depends(get_db)):
    exam = _exam(db, exam_id)
    parent = _parent(db, exam_id, result_id)
    action = _save_indicator(db, parent, component_code, payload, "Manual")
    _mark_exam_changed(exam)
    db.commit()
    return {"action": action, "exam_id": exam_id,
            "paraclinical_result_id": result_id, "component_code": _code(component_code)}


@router.delete("/exams/{exam_id}/cls-indicators/{result_id}/{component_code}")
def delete_indicator(exam_id: int, result_id: int, component_code: str,
                     _: None = Depends(_require_write_key), db: Session = Depends(get_db)):
    exam = _exam(db, exam_id)
    _parent(db, exam_id, result_id)
    deleted = db.execute(text("""
        DELETE FROM dbo.ExamParaclinicalIndicators
        WHERE ParaclinicalResultId=:parent_id AND ComponentCode=:component_code
    """), {"parent_id": result_id, "component_code": _code(component_code)}).rowcount
    if deleted:
        _mark_exam_changed(exam)
    db.commit()
    return {"deleted": bool(deleted)}


@router.post("/exams/{exam_id}/cls-indicators/import")
def import_indicators(exam_id: int, payload: ImportRequest,
                      _: None = Depends(_require_write_key), db: Session = Depends(get_db)):
    """Normalized API intake. A source adapter can call this when configured later."""
    exam = _exam(db, exam_id)
    parents = {item.paraclinical_result_id: item for item in db.query(ExamParaclinicalResult).filter(
        ExamParaclinicalResult.exam_id == exam_id).all()}
    for item in payload.items:
        if item.paraclinical_result_id not in parents:
            raise HTTPException(422, f"Kết quả CLS {item.paraclinical_result_id} không thuộc hồ sơ.")
        _code(item.component_code)
    actions = {"created": 0, "updated": 0, "skipped_manual": 0}
    for item in payload.items:
        action = _save_indicator(db, parents[item.paraclinical_result_id], item.component_code,
                                 item, "API", payload.source_system, payload.overwrite_manual)
        actions[action] += 1
    if actions["created"] or actions["updated"]:
        _mark_exam_changed(exam)
    db.commit()
    return {"exam_id": exam_id, "source_system": payload.source_system, **actions}


@router.get("/cls/source-capabilities")
def source_capabilities():
    return {"manual_entry": True, "normalized_api_import": True,
            "automatic_fetch_configured": False,
            "message": "Chưa cấu hình API nguồn CLS; có thể nhập thủ công hoặc gửi dữ liệu chuẩn hóa vào endpoint import."}
