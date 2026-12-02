from functools import lru_cache
from pathlib import Path
from urllib.parse import quote_plus

from pydantic_settings import BaseSettings, SettingsConfigDict
from pydantic import Field, field_validator


BASE_DIR = Path(__file__).resolve().parents[2]


class Settings(BaseSettings):
    """Runtime settings loaded from api_backend/.env or process variables."""

    model_config = SettingsConfigDict(
        env_file=BASE_DIR / ".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )

    app_name: str = "OHC Interoperability API"
    app_env: str = "production"
    api_prefix: str = "/api/v1"

    db_host: str = "127.0.0.1"
    db_port: int = Field(3306, ge=1, le=65535)
    db_name: str
    db_user: str
    db_password: str = Field(repr=False)
    db_connect_timeout: int = Field(5, ge=1, le=60)
    db_read_timeout: int = Field(60, ge=1, le=300)

    ohc_link_api_key: str = Field(repr=False)
    cors_origins: str = ""
    linkage_audit_path: str = str(BASE_DIR / "data" / "linkage.sqlite3")
    linkage_mapping_path: str = str(BASE_DIR / "linkage_mapping.json")
    linkage_completed_statuses: str = "7,9"
    linkage_final_conclusion_type: int = 1
    linkage_retention_days: int = Field(90, ge=1, le=3650)
    lien_thong_base_url: str = ""
    lien_thong_username: str = ""
    lien_thong_password: str = Field("", repr=False)
    lien_thong_sender_id: str = ""
    lien_thong_receiver_id: str = ""
    lien_thong_version: str = "1.0"
    lien_thong_timeout_seconds: int = Field(60, ge=1, le=300)

    @field_validator('linkage_audit_path', 'linkage_mapping_path')
    @classmethod
    def absolute_storage_path(cls, value):
        path = Path(value).expanduser()
        return str(path if path.is_absolute() else BASE_DIR / path)

    @field_validator('api_prefix')
    @classmethod
    def valid_api_prefix(cls, value):
        if not value.startswith('/') or '?' in value or '#' in value:
            raise ValueError('API_PREFIX phải là đường dẫn bắt đầu bằng /.')
        return value.rstrip('/')

    @property
    def database_url(self) -> str:
        user = quote_plus(self.db_user)
        password = quote_plus(self.db_password)
        database = quote_plus(self.db_name)
        return f"mysql+pymysql://{user}:{password}@{self.db_host}:{self.db_port}/{database}?charset=utf8mb4"

    @property
    def cors_origin_list(self) -> list[str]:
        return [origin.strip() for origin in self.cors_origins.split(",") if origin.strip()]


@lru_cache
def get_settings() -> Settings:
    return Settings()

