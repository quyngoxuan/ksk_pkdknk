from fastapi import APIRouter, Depends
from sqlalchemy import text
from sqlalchemy.orm import Session
from app.core.config import get_settings
from app.core.security import require_api_key
from app.db.session import get_db


router = APIRouter(tags=["health"])


@router.get("/health")
def health() -> dict[str, str]:
    """Unauthenticated liveness check; it intentionally does not reveal DB details."""
    return {"status": "ok", "service": "ohc-interoperability-api"}


@router.get(get_settings().api_prefix + '/health/ready',dependencies=[Depends(require_api_key)])
def ready(db: Session = Depends(get_db)) -> dict[str, str]:
    """Authenticated readiness: checks the actual database connection."""
    db.execute(text('SELECT 1'))
    return {'status':'ready','database':'reachable'}

