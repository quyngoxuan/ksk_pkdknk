from typing import Annotated
from fastapi import APIRouter, Depends
from pydantic import BaseModel
from sqlalchemy import text
from sqlalchemy.orm import Session
from app.core.security import require_api_key
from app.db.session import get_db
from app.schemas.data import Result

router=APIRouter(prefix='/reference-data',tags=['Danh mục nguồn'],dependencies=[Depends(require_api_key)])
DB=Annotated[Session,Depends(get_db)]


class ReferenceItem(BaseModel):
    id: int
    name: str
    code: str | None = None


@router.get('/record-statuses',response_model=Result[list[ReferenceItem]])
def statuses(db: DB):
    rows=db.execute(text('SELECT phr_status_id AS id,phr_status_name AS name FROM phr_status ORDER BY phr_status_id')).mappings()
    return {'data':[dict(row) for row in rows]}


@router.get('/genders',response_model=Result[list[ReferenceItem]])
def genders(db: DB):
    rows=db.execute(text('SELECT gender_id AS id,name,code FROM gender WHERE deleted=0 ORDER BY gender_id')).mappings()
    return {'data':[dict(row) for row in rows]}
