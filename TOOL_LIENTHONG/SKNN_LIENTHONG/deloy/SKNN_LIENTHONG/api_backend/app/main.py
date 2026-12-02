import logging

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware

from app.core.config import get_settings
from app.core.errors import install_error_handlers
from app.schemas.errors import APIError
from app.routers import companies, health, health_records, sessions, linkage, record_linkage, reference_data


settings = get_settings()
logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s %(message)s")

app = FastAPI(
    title=settings.app_name,
    version="2.1.0",
    description="API dữ liệu OHC và liên thông. phr_id là mã hồ sơ cá nhân; exam_id là mã đợt khám. API dữ liệu dùng data/pagination và xác thực X-API-Key.",
    responses={code:{'model':APIError} for code in [401,403,404,409,422,500,503,504]},
    docs_url=f"{settings.api_prefix}/docs" if settings.app_env != "production" else None,
    redoc_url=None,
    openapi_url=f"{settings.api_prefix}/openapi.json" if settings.app_env != "production" else None,
)
install_error_handlers(app)

if settings.cors_origin_list:
    app.add_middleware(
        CORSMiddleware,
        allow_origins=settings.cors_origin_list,
        allow_credentials=False,
        allow_methods=["GET", "POST", "PATCH", "PUT"],
        allow_headers=["X-API-Key", "Content-Type"],
    )

app.include_router(health.router)
app.include_router(companies.router, prefix=settings.api_prefix)
app.include_router(sessions.router, prefix=settings.api_prefix)
app.include_router(health_records.router, prefix=settings.api_prefix)
app.include_router(linkage.router, prefix=settings.api_prefix)
app.include_router(record_linkage.router, prefix=settings.api_prefix)
app.include_router(reference_data.router, prefix=settings.api_prefix)

