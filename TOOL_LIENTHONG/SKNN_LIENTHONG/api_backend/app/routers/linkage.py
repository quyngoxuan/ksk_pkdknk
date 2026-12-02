from datetime import date
import hashlib
import json
import os
import tempfile
from pathlib import Path
from typing import Annotated, Literal

from fastapi import APIRouter, Depends, HTTPException, Query
from sqlalchemy import text
from sqlalchemy.orm import Session

from app.core.security import require_api_key
from app.db.session import get_db
from app.linkage import audit, gateway, source
from app.linkage.payloads import preview

router = APIRouter(tags=['SKNN liên thông'], dependencies=[Depends(require_api_key)])
DB = Annotated[Session, Depends(get_db)]
from app.schemas.linkage import FieldsUpdate, BatchCreate, ItemUpdate, Reconcile, Prepare, EnvelopeHeader, Envelope, MappingUpdate, Channel
from app.schemas.linkage import AuditItem, BatchResponse


from app.linkage.service import source_hash, resolve_values, get_preview


@router.get('/health-records/{phr_id}/linkage-fields')
def linkage_fields(phr_id: int, db: DB):
    bundle = source.record(db, phr_id)
    config = source.mapping_config()
    values, _, stale = resolve_values(bundle, config)
    previous, _ = audit.get_fields(phr_id, source_hash(bundle))
    return {'phr_id':phr_id,'fields':values,'saved_fields':previous,'required_fields':config.get('required_fields',[]),
            'source_changed':stale,'source_hash':source_hash(bundle)}




@router.put('/health-records/{phr_id}/linkage-fields')
def update_fields(phr_id: int, body: FieldsUpdate, db: DB):
    bundle = source.record(db, phr_id)
    digest = source_hash(bundle)
    if digest != body.source_hash:
        raise HTTPException(409, 'Dữ liệu nguồn đã đổi trong lúc chỉnh sửa. Tải lại hồ sơ.')
    audit.save_fields(phr_id, digest, body.fields)
    return {'saved':True,'phr_id':phr_id}


@router.get('/linkage/companies')
def companies(db: DB):
    rows = db.execute(text('SELECT company_id,company_name,company_code FROM companies_list WHERE deleted=0 ORDER BY company_name')).mappings()
    return [{'company_id':r['company_id'], 'name':r['company_name'], 'mst':r['company_code'] or ''} for r in rows]


@router.get('/exam-campaigns')
def campaigns(db: DB, company_id: int = Query(gt=0), limit: int = Query(1000, ge=1, le=10000)):
    rows = db.execute(text('''SELECT healthcare_id,name FROM healthcare_session
        WHERE deleted=0 AND company_id=:company_id ORDER BY healthcare_id DESC LIMIT :limit'''),
        {'company_id':company_id, 'limit':limit}).mappings()
    return [{'campaign_id':r['healthcare_id'], 'campaign_name':r['name']} for r in rows]


@router.get('/exam-campaigns/{campaign_id}/exams')
def exams(campaign_id: int, db: DB, company_id: int = Query(gt=0), exam_date: date | None = None, channel: Channel = 'hssk',
          page: int = Query(1, ge=1), page_size: int = Query(200, ge=1, le=200)):
    session = db.execute(text('SELECT company_id FROM healthcare_session WHERE healthcare_id=:id AND deleted=0'), {'id':campaign_id}).scalar_one_or_none()
    if session is None or session != company_id:
        raise HTTPException(422, 'Đợt khám không thuộc đơn vị đã chọn.')
    query = 'SELECT phr_id,code,patient_id FROM phr_records WHERE deleted=0 AND company_id=:company AND exam_id=:campaign'
    params = {'company':company_id,'campaign':campaign_id}
    if exam_date:
        query += " AND (DATE(STR_TO_DATE(exam_date,'%d/%m/%Y'))=:day OR DATE(exam_date)=:day)"
        params['day'] = exam_date
    params.update({'limit':page_size,'offset':(page-1)*page_size})
    records = db.execute(text(query + ' ORDER BY phr_id LIMIT :limit OFFSET :offset'), params).mappings().all()
    result = []
    for r in records:
        data, patient, tests = source.record(db, r['phr_id'], campaign_id)
        p = get_preview(db, r['phr_id'], campaign_id, channel, (data, patient, tests))
        history = audit.history(r['phr_id'], channel)
        linked = any(x['status'] == 'Success' for x in history)
        blocked = any(x['status'] in {'Pending','Signing','Signed','Sending','Uncertain'} for x in history)
        errors = p['readiness_errors'] + ([{'field_name':'BATCH', 'message':'Đang xử lý hoặc cần đối soát batch trước.'}] if blocked else [])
        result.append({'exam_id':r['phr_id'], 'phr_id':r['phr_id'], 'patient_id':r['patient_id'],
            'exam_code':r['code'] or str(r['phr_id']), 'patient_name':patient.get('fullname') or '',
            'shs':patient.get('employeeID') or str(r['phr_id']), 'ready':not errors,
            'readiness_errors':errors, 'lien_thong_status':'Linked' if linked else 'NotSent',
            'lien_thong_successful':linked})
    return result


@router.get('/exams/{phr_id}/lien-thong/xml-preview')
def xml_preview(phr_id: int, db: DB, campaign_id: int = Query(gt=0)):
    return get_preview(db, phr_id, campaign_id, 'hssk')


@router.get('/exams/{phr_id}/lien-thong/json-preview')
def json_preview(phr_id: int, db: DB, campaign_id: int = Query(gt=0)):
    return get_preview(db, phr_id, campaign_id, 'byt')


@router.get('/lien-thong/exams/{phr_id}/history',response_model=list[AuditItem])
def exam_history(phr_id: int, channel: Channel = 'hssk'):
    return audit.history(phr_id, channel)




@router.post('/lien-thong/batches',response_model=BatchResponse)
def create_batch(body: BatchCreate, db: DB):
    entries = []
    for phr_id in dict.fromkeys(body.exam_ids):
        data, _, _ = source.record(db, phr_id, body.campaign_id)
        if data['company_id'] != body.company_id:
            raise HTTPException(422, 'Hồ sơ không thuộc đơn vị đã chọn.')
        p = get_preview(db, phr_id, body.campaign_id, body.channel)
        entries.append((phr_id, p['readiness_errors'], p['source_hash']))
    return audit.create(body.company_id, body.campaign_id, body.channel, entries)


@router.get('/lien-thong/batches',response_model=list[BatchResponse])
def batches(limit: int = Query(100, ge=1, le=500), channel: Channel | None = None):
    audit.purge()
    with audit.connection() as db:
        rows = db.execute('SELECT batch_id FROM batches ' + ('WHERE channel=? ' if channel else '') + 'ORDER BY batch_id DESC LIMIT ?',
                          (channel,limit) if channel else (limit,)).fetchall()
        return [audit.batch_dict(db, r[0]) for r in rows]




@router.patch('/lien-thong/batches/{batch_id}/items/{item_id}',response_model=BatchResponse)
def update_item(batch_id: int, item_id: int, body: ItemUpdate, db: DB):
    if body.status in {'Signing','Signed','Sending'}:
        with audit.connection() as log:
            batch = audit.batch_dict(log, batch_id)
        item = next((i for i in batch['items'] if i['batch_item_id'] == item_id), None)
        if not item:
            raise HTTPException(404, 'Không tìm thấy mục batch.')
        p = get_preview(db, item['exam_id'], batch['campaign_id'], batch['channel'])
        if not p['ready'] or p['source_hash'] != item['source_hash']:
            raise HTTPException(409, 'Dữ liệu đã thay đổi hoặc không đủ điều kiện; cần tạo batch và ký lại.')
    return audit.update(batch_id, item_id, body.model_dump(exclude_unset=True))




@router.post('/lien-thong/batches/{batch_id}/items/{item_id}/reconcile',response_model=BatchResponse)
def reconcile(batch_id: int, item_id: int, body: Reconcile):
    return audit.reconcile(batch_id,item_id,body.outcome,body.evidence,body.transaction_code)




@router.post('/lien-thong/prepare')
def prepare(body: Prepare):
    return gateway.prepare(body.raw_data, body.signature)






@router.post('/lien-thong/push-envelope')
def push(envelope: Envelope, db: DB):
    body = envelope.model_dump()
    with audit.connection() as log:
        item = log.execute('''SELECT i.*,b.campaign_id FROM items i JOIN batches b ON b.batch_id=i.batch_id
            WHERE i.message_id=? AND b.channel='hssk' ''', (body.get('header',{}).get('msg_id'),)).fetchone()
    if not item:
        raise HTTPException(409, 'Gói không thuộc batch HSSK đã ký.')
    p = get_preview(db, item['exam_id'], item['campaign_id'], 'hssk')
    if not p['ready'] or p['source_hash'] != item['source_hash']:
        raise HTTPException(409, 'Dữ liệu đã thay đổi; dừng gửi và tạo/ký lại hồ sơ.')
    return gateway.push(body)


@router.get('/linkage/status')
def linkage_status():
    from app.core.config import get_settings
    s = get_settings()
    return {'service':'SKNN_LIENTHONG','version':'2.1.0', 'completed_statuses_configured':bool(s.linkage_completed_statuses),
            'hssk_configured':all([s.lien_thong_base_url,s.lien_thong_sender_id,s.lien_thong_receiver_id,s.lien_thong_username,s.lien_thong_password]),
            'mapping_fields':list(source.mapping_config().get('fields',{}))}


@router.get('/linkage/configuration')
def configuration(db: DB):
    config = source.mapping_config()
    tests = db.execute(text('SELECT code,name,unit FROM test_indicators WHERE deleted=0 ORDER BY name')).mappings().all()
    return {'configuration':config, 'version_hash':source_hash(config), 'test_catalog':[dict(t) for t in tests]}




@router.put('/linkage/configuration')
def update_configuration(body: MappingUpdate):
    from app.core.config import get_settings
    if body.version_hash != source_hash(source.mapping_config()):
        raise HTTPException(409, 'Cấu hình đã thay đổi. Đóng và mở lại màn hình danh mục.')
    config = body.configuration.model_dump(by_alias=True)
    if not all(isinstance(config.get(k), dict) for k in ['facility','fields','tests','allowed_values']) or not isinstance(config.get('required_fields'),list):
        raise HTTPException(422, 'Cấu trúc ánh xạ không hợp lệ.')
    path = Path(get_settings().linkage_mapping_path)
    data = json.dumps(config, ensure_ascii=False, indent=2)
    if len(data.encode()) > 2000000:
        raise HTTPException(422, 'Cấu hình quá lớn.')
    with tempfile.NamedTemporaryFile(mode='w',encoding='utf-8',dir=path.parent,delete=False) as f:
        f.write(data)
        name = f.name
    os.replace(name,path)
    return {'saved':True}


# Compatibility adapters retain their old payloads. New integrations use health-records/{phr_id}.
for route in router.routes:
    if route.path.startswith(('/exam-campaigns', '/exams/', '/linkage/companies')):
        route.deprecated = True
        route.tags = ['Tương thích tool cũ']
