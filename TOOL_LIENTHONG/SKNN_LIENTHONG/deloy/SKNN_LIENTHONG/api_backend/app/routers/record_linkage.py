"""Canonical record endpoints: URLs always use phr_id, never a session ID."""
from typing import Annotated
from fastapi import APIRouter, Depends, Path
from sqlalchemy.orm import Session

from app.core.security import require_api_key
from app.db.session import get_db
from app.linkage.service import get_preview
from app.linkage import audit
from app.schemas.data import PayloadPreview, Readiness, Result
from app.schemas.linkage import Channel

router = APIRouter(prefix='/health-records', tags=['Liên thông theo hồ sơ'],dependencies=[Depends(require_api_key)])
RecordId = Annotated[int, Path(gt=0,description='Mã hồ sơ cá nhân phr_records.phr_id.')]
DB = Annotated[Session, Depends(get_db)]


def canonical_preview(db, phr_id, channel):
    p = get_preview(db,phr_id,None,channel)
    delivery_status = audit.active_delivery_status(phr_id,channel)
    return {'phr_id':phr_id,'examination_session_id':p['campaign_id'],'channel':channel,
            'ready':p['ready'],'errors':p['readiness_errors'],'warnings':p['warnings'],'source_hash':p['source_hash'],
            'delivery_status':delivery_status,'can_push':p['ready'] and delivery_status == 'NotSent',
            'xml':p['xml'] if channel == 'hssk' else None,'payload':p['payload'] if channel == 'byt' else None}


@router.get('/{phr_id}/linkage-readiness',response_model=Result[Readiness])
def readiness(phr_id: RecordId, db: DB, channel: Channel = 'hssk'):
    return {'data':canonical_preview(db,phr_id,channel)}


@router.get('/{phr_id}/xml-preview',response_model=Result[PayloadPreview],response_model_exclude_none=True)
def xml_preview(phr_id: RecordId, db: DB):
    return {'data':canonical_preview(db,phr_id,'hssk')}


@router.get('/{phr_id}/json-preview',response_model=Result[PayloadPreview],response_model_exclude_none=True)
def json_preview(phr_id: RecordId, db: DB):
    return {'data':canonical_preview(db,phr_id,'byt')}
