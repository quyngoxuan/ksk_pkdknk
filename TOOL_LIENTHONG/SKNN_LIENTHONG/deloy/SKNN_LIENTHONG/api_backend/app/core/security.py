import secrets
from typing import Annotated

from fastapi import Security, HTTPException, status
from fastapi.security import APIKeyHeader

from app.core.config import get_settings


api_key_header = APIKeyHeader(name="X-API-Key", auto_error=False, scheme_name="OHC_API_Key")


async def require_api_key(
    api_key: Annotated[str | None, Security(api_key_header)] = None,
) -> None:
    """Protect integration endpoints with a server-to-server API key."""
    configured_key = get_settings().ohc_link_api_key
    if not configured_key:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="API authentication is not configured.",
        )
    if api_key is None or not secrets.compare_digest(api_key.encode('utf-8'), configured_key.encode('utf-8')):
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Invalid API key.",
            headers={"WWW-Authenticate": "ApiKey"},
        )

