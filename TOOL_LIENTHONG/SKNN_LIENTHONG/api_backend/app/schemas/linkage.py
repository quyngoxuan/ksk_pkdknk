from typing import Annotated, Literal
from pydantic import BaseModel, ConfigDict, Field
from app.schemas.mapping import MappingConfig

Channel = Literal["hssk", "byt"]

class FieldsUpdate(BaseModel):
    model_config = ConfigDict(extra='forbid')
    source_hash: str = Field(pattern=r'^[a-f0-9]{64}$')
    fields: dict[Annotated[str, Field(pattern=r'^[A-Z][A-Z0-9_]{0,79}$')], Annotated[str, Field(max_length=100000)]] = Field(max_length=250)


class BatchCreate(BaseModel):
    model_config = ConfigDict(extra='forbid')
    company_id: int = Field(gt=0)
    campaign_id: int = Field(gt=0,description='Mã đợt khám healthcare_session.healthcare_id.')
    exam_ids: list[Annotated[int, Field(gt=0)]] = Field(min_length=1, max_length=1000,description='Tên trường tương thích: từng giá trị là phr_id của hồ sơ cá nhân, không phải mã đợt khám.')
    channel: Channel = 'hssk'


class ItemUpdate(BaseModel):
    model_config = ConfigDict(extra='forbid')
    status: Literal['Signing','Signed','Sending','Success','Rejected','Uncertain','Failed']
    xml_sha256: str | None = Field(None, pattern=r'^[a-fA-F0-9]{64}$')
    message_id: str | None = Field(None, max_length=150)
    transaction_code: str | None = Field(None, max_length=300)
    last_error: str | None = Field(None, max_length=4000)
    response_payload: str | None = Field(None, max_length=200000)


class Reconcile(BaseModel):
    outcome: Literal['Success','Rejected','Failed']
    evidence: str = Field(min_length=10,max_length=2000)
    transaction_code: str | None = Field(None,max_length=300)


class Prepare(BaseModel):
    raw_data: str = Field(min_length=1, max_length=5000000)
    data_type: Literal['xml/base64']
    signature: str = Field(min_length=1, max_length=20000)


class EnvelopeHeader(BaseModel):
    model_config = ConfigDict(extra='forbid')
    version: str = Field(max_length=20)
    sender_id: str = Field(min_length=1,max_length=100)
    receiver_id: str = Field(min_length=1,max_length=100)
    txn_type: Literal['sync_checkup']
    msg_type: Literal['101']
    data_type: Literal['xml/base64']
    send_datetime: int = Field(gt=0)
    msg_id: str = Field(min_length=1,max_length=150)


class Envelope(BaseModel):
    model_config = ConfigDict(extra='forbid')
    header: EnvelopeHeader
    data: str = Field(min_length=1,max_length=8000000)
    signature: str = Field(min_length=1,max_length=20000)


class MappingUpdate(BaseModel):
    version_hash: str = Field(pattern=r'^[a-f0-9]{64}$')
    configuration: MappingConfig


class AuditItem(BaseModel):
    batch_item_id: int
    batch_id: int
    exam_id: int = Field(description='Tên tương thích trong nhật ký: giá trị là phr_id.')
    status: str
    xml_sha256: str | None = None
    source_hash: str | None = None
    message_id: str | None = None
    transaction_code: str | None = None
    last_error: str | None = None
    response_payload: str | None = None
    signed_at: str | None = None
    sent_at: str | None = None


class BatchResponse(BaseModel):
    batch_id: int
    company_id: int
    campaign_id: int = Field(description='Mã đợt khám.')
    channel: Channel
    status: str
    created_at: str
    items: list[AuditItem]

