from datetime import datetime, timezone
from typing import Annotated

from fastapi import APIRouter, Depends, HTTPException, Query, Path, status
from sqlalchemy import text
from sqlalchemy.orm import Session

from app.core.security import require_api_key
from app.db.session import get_db
from app.routers._pagination import paginated_response
from app.schemas.data import HealthRecord, TestResult, Page, Result


router = APIRouter(
    prefix="/health-records",
    tags=["Hồ sơ sức khỏe"],
    dependencies=[Depends(require_api_key)],
)

RECORD_COLUMNS = """
    r.phr_id, r.code AS record_code, r.company_id, r.exam_id, r.patient_id,
    r.exam_content, r.exam_date, r.status, r.deleted, r.create_date,
    r.modify_date AS updated_at,
    p.fullname AS patient_fullname, p.birthdate AS patient_birthdate,
    p.gender AS patient_gender, p.employeeID AS patient_employee_id,
    c.company_code, c.company_name, h.name AS examination_session_name
"""


def _record_filters(
    company_id: int | None,
    exam_id: int | None,
    record_status: int | None,
    updated_from: datetime | None,
    include_deleted: bool,
) -> tuple[list[str], dict[str, object]]:
    filters: list[str] = [] if include_deleted else ["r.deleted = 0"]
    params: dict[str, object] = {}
    for column, value in (
        ("company_id", company_id),
        ("exam_id", exam_id),
        ("status", record_status),
    ):
        if value is not None:
            filters.append(f"r.{column} = :{column}")
            params[column] = value
    if updated_from is not None:
        if updated_from.tzinfo is not None:
            updated_from = updated_from.astimezone(timezone.utc).replace(tzinfo=None)
        filters.append("r.modify_date >= :updated_from")
        params["updated_from"] = updated_from
    return filters, params


def _query_records(
    db: Session,
    company_id: int | None,
    exam_id: int | None,
    record_status: int | None,
    updated_from: datetime | None,
    include_deleted: bool,
    page: int,
    page_size: int,
) -> dict:
    filters, params = _record_filters(
        company_id,
        exam_id,
        record_status,
        updated_from,
        include_deleted,
    )
    where_clause = " AND ".join(filters) if filters else "1 = 1"
    joins = """
        FROM phr_records r
        LEFT JOIN patient p ON p.patient_id = r.patient_id
        LEFT JOIN companies_list c ON c.company_id = r.company_id
        LEFT JOIN healthcare_session h ON h.healthcare_id = r.exam_id
    """
    total = db.execute(
        text(f"SELECT COUNT(*) {joins} WHERE {where_clause}"), params
    ).scalar_one()
    params.update({"limit": page_size, "offset": (page - 1) * page_size})
    rows = db.execute(
        text(
            f"""
            SELECT {RECORD_COLUMNS}
            {joins}
            WHERE {where_clause}
            ORDER BY r.modify_date ASC, r.phr_id ASC
            LIMIT :limit OFFSET :offset
            """
        ),
        params,
    ).mappings().all()
    return paginated_response([dict(row) for row in rows], total, page, page_size)


@router.get("", response_model=Page[HealthRecord])
def list_health_records(
    db: Annotated[Session, Depends(get_db)],
    company_id: int | None = Query(default=None, ge=1),
    exam_id: int | None = Query(default=None, ge=1, description="Mã đợt khám, không phải phr_id."),
    record_status: int | None = Query(default=None, alias="status"),
    page: int = Query(default=1, ge=1),
    page_size: int = Query(default=100, ge=1, le=200),
) -> dict:
    return _query_records(
        db,
        company_id,
        exam_id,
        record_status,
        None,
        False,
        page,
        page_size,
    )


@router.get("/changes", response_model=Page[HealthRecord])
def list_health_record_changes(
    db: Annotated[Session, Depends(get_db)],
    updated_from: datetime = Query(description="ISO-8601, bao gồm mốc bắt đầu. Có múi giờ sẽ đổi sang UTC; không có múi giờ được hiểu là UTC, theo MariaDB hiện tại."),
    company_id: int | None = Query(default=None, ge=1),
    exam_id: int | None = Query(default=None, ge=1),
    page: int = Query(default=1, ge=1),
    page_size: int = Query(default=100, ge=1, le=200),
) -> dict:
    # Soft-deleted records are included so the remote system can remove them too.
    return _query_records(
        db,
        company_id,
        exam_id,
        None,
        updated_from,
        True,
        page,
        page_size,
    )


@router.get("/{phr_id}", response_model=Result[HealthRecord])
def get_health_record(
    phr_id: Annotated[int, Path(gt=0)],
    db: Annotated[Session, Depends(get_db)],
) -> dict:
    row = db.execute(
        text(
            f"""
            SELECT {RECORD_COLUMNS}
            FROM phr_records r
            LEFT JOIN patient p ON p.patient_id = r.patient_id
            LEFT JOIN companies_list c ON c.company_id = r.company_id
            LEFT JOIN healthcare_session h ON h.healthcare_id = r.exam_id
            WHERE r.phr_id = :phr_id AND r.deleted = 0
            """
        ),
        {"phr_id": phr_id},
    ).mappings().first()
    if row is None:
        raise HTTPException(
            status_code=status.HTTP_404_NOT_FOUND,
            detail="Health record not found.",
        )
    return {"data": dict(row)}


@router.get("/{phr_id}/test-results", response_model=Result[list[TestResult]])
def get_test_results(
    phr_id: Annotated[int, Path(gt=0)],
    db: Annotated[Session, Depends(get_db)],
) -> dict:
    exists = db.execute(
        text("SELECT 1 FROM phr_records WHERE phr_id = :phr_id AND deleted = 0"),
        {"phr_id": phr_id},
    ).first()
    if exists is None:
        raise HTTPException(
            status_code=status.HTTP_404_NOT_FOUND,
            detail="Health record not found.",
        )

    rows = db.execute(
        text(
            """
            SELECT r.phr_id, r.test_code, r.test_id,
                   i.code AS indicator_code, i.name AS indicator_name, i.unit,
                   r.result, r.types AS result_type,
                   r.created AS created_at, r.modified AS updated_at
            FROM test_indicators_phr_result r
            LEFT JOIN test_indicators i ON i.test_id = r.test_id
            WHERE r.phr_id = :phr_id
            ORDER BY r.test_code, i.ord, r.test_id
            """
        ),
        {"phr_id": phr_id},
    ).mappings().all()
    return {"data": [dict(row) for row in rows]}

