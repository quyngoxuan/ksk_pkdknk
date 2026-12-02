from typing import Annotated, Literal
from pydantic import BaseModel, ConfigDict, Field

FieldCode = Annotated[str, Field(pattern=r'^[A-Z][A-Z0-9_]{0,79}$')]


class MappingRule(BaseModel):
    model_config = ConfigDict(extra='forbid', populate_by_name=True)
    source: str = Field(pattern=r'^(record|patient|content)(\.[A-Za-z0-9_]+)+$')
    value_map: dict[str, str] | None = Field(None, alias='map')
    date_format: Literal['%Y%m%d','%Y%m%d%H%M','%Y%m%d%H%M%S'] | None = None


class LabMapping(BaseModel):
    model_config = ConfigDict(extra='forbid')
    service_code: str = Field(min_length=1,max_length=100)
    indicator_code: str = Field(min_length=1,max_length=100)


class MappingConfig(BaseModel):
    model_config = ConfigDict(extra='forbid')
    facility: dict[FieldCode, str]
    fields: dict[FieldCode, MappingRule]
    required_fields: list[FieldCode] = Field(min_length=1,max_length=250)
    allowed_values: dict[FieldCode, list[str]]
    tests: dict[str, LabMapping]
