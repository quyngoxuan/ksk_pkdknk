from typing import Annotated

from fastapi import APIRouter, Depends, Query
from sqlalchemy import text
from sqlalchemy.orm import Session

from app.core.security import require_api_key
from app.db.session import get_db
from app.routers._pagination import paginated_response
from app.schemas.data import ExaminationSession, Page


router = APIRouter(
    prefix="/examination-sessions",
    tags=["Đợt khám"],
    dependencies=[Depends(require_api_key)],
)


@router.get("", response_model=Page[ExaminationSession])
def list_examination_sessions(
    db: Annotated[Session, Depends(get_db)],
    company_id: int | None = Query(default=None, ge=1),
    page: int = Query(default=1, ge=1),
    page_size: int = Query(default=100, ge=1, le=200),
) -> dict:
    filters = ["h.deleted = 0"]
    params: dict[str, object] = {}
    if company_id is not None:
        filters.append("h.company_id = :company_id")
        params["company_id"] = company_id

    where_clause = " AND ".join(filters)
    total = db.execute(
        text(f"SELECT COUNT(*) FROM healthcare_session h WHERE {where_clause}"), params
    ).scalar_one()
    params.update({"limit": page_size, "offset": (page - 1) * page_size})
    rows = db.execute(
        text(
            f"""
            SELECT h.healthcare_id AS exam_id, h.company_id, h.name,
                   h.start_date, h.end_date, h.quantity, h.total_days,
                   h.modified AS updated_at
            FROM healthcare_session h
            WHERE {where_clause}
            ORDER BY h.healthcare_id DESC
            LIMIT :limit OFFSET :offset
            """
        ),
        params,
    ).mappings().all()
    return paginated_response([dict(row) for row in rows], total, page, page_size)

