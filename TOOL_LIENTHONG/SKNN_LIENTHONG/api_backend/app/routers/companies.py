from typing import Annotated

from fastapi import APIRouter, Depends, Query
from sqlalchemy import text
from sqlalchemy.orm import Session

from app.core.security import require_api_key
from app.db.session import get_db
from app.routers._pagination import paginated_response
from app.schemas.data import Company, Page


router = APIRouter(prefix="/companies", tags=["Đơn vị"], dependencies=[Depends(require_api_key)])


@router.get("", response_model=Page[Company])
def list_companies(
    db: Annotated[Session, Depends(get_db)],
    page: int = Query(default=1, ge=1),
    page_size: int = Query(default=100, ge=1, le=200),
    query: str | None = Query(default=None, min_length=1, max_length=100),
) -> dict:
    filters = ["c.deleted = 0"]
    params: dict[str, object] = {}
    if query:
        filters.append("(c.company_code LIKE :query OR c.company_name LIKE :query)")
        params["query"] = f"%{query}%"

    where_clause = " AND ".join(filters)
    total = db.execute(
        text(f"SELECT COUNT(*) FROM companies_list c WHERE {where_clause}"), params
    ).scalar_one()
    params.update({"limit": page_size, "offset": (page - 1) * page_size})
    rows = db.execute(
        text(
            f"""
            SELECT c.company_id, c.company_code, c.company_name,
                   c.company_address, c.modify_date AS updated_at
            FROM companies_list c
            WHERE {where_clause}
            ORDER BY c.company_id DESC
            LIMIT :limit OFFSET :offset
            """
        ),
        params,
    ).mappings().all()
    return paginated_response([dict(row) for row in rows], total, page, page_size)

