"""Public contracts for OHC data. exam_id always identifies a session here."""
from datetime import date, datetime
from typing import Generic, TypeVar

from pydantic import BaseModel, Field, field_validator

T = TypeVar('T')


class Pagination(BaseModel):
    page: int = Field(ge=1)
    page_size: int = Field(ge=1, le=200)
    total: int = Field(ge=0)
    total_pages: int = Field(ge=0)


class Page(BaseModel, Generic[T]):
    data: list[T]
    pagination: Pagination


class Result(BaseModel, Generic[T]):
    data: T


class Company(BaseModel):
    company_id: int
    company_code: str | None = None
    company_name: str | None = None
    company_address: str | None = None
    updated_at: datetime | None = None


class ExaminationSession(BaseModel):
    exam_id: int = Field(description='Mã đợt khám: healthcare_session.healthcare_id; không phải mã hồ sơ cá nhân.')
    company_id: int | None = None
    name: str | None = None
    start_date: datetime | None = None
    end_date: datetime | None = None
    quantity: int | None = None
    total_days: int | None = None
    updated_at: datetime | None = None


class HealthRecord(BaseModel):
    phr_id: int = Field(description='Mã hồ sơ cá nhân: phr_records.phr_id.')
    record_code: str | None = None
    company_id: int | None = None
    exam_id: int | None = Field(None, description='Mã đợt khám chứa hồ sơ.')
    patient_id: int | None = None
    exam_content: int | None = None
    exam_date: str | None = Field(None, description='Giá trị ngày khám gốc của OHC; có thể là dd/MM/yyyy hoặc ISO.')
    status: int | None = None
    deleted: int | None = None
    create_date: datetime | None = None
    updated_at: datetime | None = None
    patient_fullname: str | None = None
    patient_birthdate: date | None = None
    patient_gender: int | None = None
    patient_employee_id: str | None = None
    company_code: str | None = None
    company_name: str | None = None
    examination_session_name: str | None = None

    @field_validator('patient_birthdate',mode='before')
    @classmethod
    def missing_legacy_birthdate(cls,value):
        # MariaDB permits a legacy zero date; it is unknown, not a real birthday.
        return None if value == '0000-00-00' else value


class TestResult(BaseModel):
    phr_id: int
    test_code: str | None = None
    test_id: int
    indicator_code: str | None = None
    indicator_name: str | None = None
    unit: str | None = None
    result: str | None = None
    result_type: int | None = None
    created_at: datetime | None = None
    updated_at: datetime | None = None


class ValidationIssue(BaseModel):
    field_name: str
    field_code: str | None = None
    message: str


class Readiness(BaseModel):
    phr_id: int
    examination_session_id: int
    channel: str
    ready: bool
    errors: list[ValidationIssue]
    warnings: list[str]
    source_hash: str
    delivery_status: str = Field(description='Trạng thái khóa/gửi của hồ sơ trong đúng luồng đang kiểm tra.')
    can_push: bool = Field(description='Đủ dữ liệu và không có khóa batch/đã gửi/chờ đối soát. Chưa xác minh Token hoặc cổng nhận.')


class PayloadPreview(Readiness):
    xml: str | None = None
    payload: dict | None = None
