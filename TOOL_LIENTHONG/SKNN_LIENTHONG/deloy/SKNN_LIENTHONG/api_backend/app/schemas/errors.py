from typing import Any
from pydantic import BaseModel


class ErrorInfo(BaseModel):
    code: str
    request_id: str


class APIError(BaseModel):
    detail: Any
    error: ErrorInfo
