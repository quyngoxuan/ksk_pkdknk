import base64
import copy
import hashlib
import json
from datetime import date

import httpx
import pytest
from fastapi import HTTPException
from fastapi.testclient import TestClient
from sqlalchemy import create_engine, text
from sqlalchemy.orm import Session
from sqlalchemy.pool import StaticPool

from app.core.config import get_settings
from app.db.session import get_db
from app.linkage import audit, gateway, source
from app.linkage.payloads import preview
from app.main import app


@pytest.fixture
def setup(tmp_path, monkeypatch):
    s = get_settings()
    for name, value in {'ohc_link_api_key':'test-api-key', 'linkage_audit_path':str(tmp_path/'audit.sqlite3'),
        'linkage_mapping_path':str(tmp_path/'mapping.json'), 'linkage_completed_statuses':'7',
        'lien_thong_base_url':'https://gateway.example', 'lien_thong_username':'test-user',
        'lien_thong_password':'test-password','lien_thong_sender_id':'SENDER','lien_thong_receiver_id':'RECEIVER'}.items():
        monkeypatch.setattr(s,name,value)
    config = json.loads(open('linkage_mapping.json',encoding='utf-8-sig').read())
    values = {k:'X' for k in config['required_fields']}
    values.update({'GIOI_TINH':'1','NGAY_SINH':'19900102','NGAY_VAO':'202601020000','PHAN_LOAI_SK':'2','NGUON_CHI_TRA':'1'})
    config['facility'] = values
    config['tests'] = {'GLU':{'service_code':'SERVICE-1','indicator_code':'OFFICIAL-1'}}
    (tmp_path/'mapping.json').write_text(json.dumps(config),encoding='utf-8')
    data = {'phr_id':101,'code':'TEST-101','company_id':1,'exam_id':10,'patient_id':11,
            'exam_date':'02/01/2026','status':7,'exam_content':1,'physical':{},'identity':{},'final':{}}
    patient = {'fullname':'Test Patient','gender':1,'birthdate':date(1990,1,2),'employeeID':'001'}
    tests = [{'indicator_code':'GLU','result':'5.0','unit':'mmol/L','indicator_name':'Glucose'}]
    def record(db, phr_id, campaign_id=None):
        if phr_id != 101: raise HTTPException(404,'Not found')
        if campaign_id not in (None,10): raise HTTPException(422,'Wrong campaign')
        return copy.deepcopy(data), copy.deepcopy(patient), copy.deepcopy(tests)
    monkeypatch.setattr(source,'record',record)
    engine = create_engine('sqlite://',connect_args={'check_same_thread':False},poolclass=StaticPool)
    with engine.begin() as c:
        c.execute(text('CREATE TABLE companies_list(company_id INTEGER,company_name TEXT,company_code TEXT,deleted INTEGER)'))
        c.execute(text("INSERT INTO companies_list VALUES(1,'Test Company','TEST',0)"))
    def db():
        with Session(engine) as session: yield session
    app.dependency_overrides[get_db] = db
    with TestClient(app) as client:
        yield client, {'X-API-Key':'test-api-key'}, data, patient, tests, config
    app.dependency_overrides.clear()
    engine.dispose()


def create_batch(client, headers, channel='hssk'):
    response = client.post('/api/v1/lien-thong/batches',headers=headers,
        json={'company_id':1,'campaign_id':10,'exam_ids':[101],'channel':channel})
    assert response.status_code == 200, response.text
    return response.json()


def transition(client, headers, batch, state, **extra):
    return client.patch(f"/api/v1/lien-thong/batches/{batch['batch_id']}/items/{batch['items'][0]['batch_item_id']}",
        headers=headers,json={'status':state,**extra})


def test_auth_required_for_read_and_write(setup):
    c,h,*_ = setup
    assert c.get('/health').status_code == 200
    assert c.get('/api/v1/linkage/companies').status_code == 401
    assert c.post('/api/v1/lien-thong/batches',json={}).status_code == 401
    assert c.get('/api/v1/linkage/companies',headers=h).json()[0]['name'] == 'Test Company'


def test_preview_uses_phr_id_and_valid_mapping(setup):
    c,h,*_ = setup
    p = c.get('/api/v1/exams/101/lien-thong/xml-preview?campaign_id=10',headers=h)
    assert p.status_code == 200, p.text
    assert p.json()['ready'] is True
    assert '<MA_CHI_SO>OFFICIAL-1</MA_CHI_SO>' in p.json()['xml']
    assert c.get('/api/v1/exams/101/lien-thong/xml-preview?campaign_id=11',headers=h).status_code == 422


def test_missing_mapping_and_nonfinal_status_are_blocked(setup):
    c,h,data,_,_,config = setup
    data['status'] = 5
    config['tests'] = {}
    from pathlib import Path
    Path(get_settings().linkage_mapping_path).write_text(json.dumps(config),encoding='utf-8')
    p = c.get('/api/v1/exams/101/lien-thong/xml-preview?campaign_id=10',headers=h).json()
    assert p['ready'] is False
    assert {'STATUS','TEST_1'} <= {x['field_name'] for x in p['readiness_errors']}


def test_duplicate_batch_and_cross_channel_independence(setup):
    c,h,*_ = setup
    create_batch(c,h)
    r = c.post('/api/v1/lien-thong/batches',headers=h,json={'company_id':1,'campaign_id':10,'exam_ids':[101]})
    assert r.status_code == 409
    assert create_batch(c,h,'byt')['channel'] == 'byt'


def test_invalid_company_and_transition_blocked(setup):
    c,h,*_ = setup
    assert c.post('/api/v1/lien-thong/batches',headers=h,json={'company_id':2,'campaign_id':10,'exam_ids':[101]}).status_code == 422
    batch = create_batch(c,h)
    assert transition(c,h,batch,'Success').status_code == 409
    assert transition(c,h,batch,'Sending',xml_sha256='invalid').status_code == 422


def test_failed_before_send_can_retry_but_uncertain_cannot(setup):
    c,h,*_ = setup
    batch = create_batch(c,h)
    assert transition(c,h,batch,'Failed',last_error='before signing').status_code == 200
    batch = create_batch(c,h)
    digest = 'a'*64
    for state in ['Signing','Signed','Sending']:
        assert transition(c,h,batch,state,xml_sha256=digest,message_id='MSG-1').status_code == 200
    assert transition(c,h,batch,'Uncertain').status_code == 200
    assert transition(c,h,batch,'Failed').status_code == 409
    assert c.post('/api/v1/lien-thong/batches',headers=h,json={'company_id':1,'campaign_id':10,'exam_ids':[101]}).status_code == 409


def test_changed_source_prevents_signing(setup):
    c,h,data,*_ = setup
    batch = create_batch(c,h)
    data['code'] = 'CHANGED'
    assert transition(c,h,batch,'Signing',xml_sha256='a'*64).status_code == 409


def test_fields_saved_separately_and_stale_override_blocked(setup):
    c,h,data,*_ = setup
    url = '/api/v1/health-records/101/linkage-fields'
    fields = c.get(url,headers=h).json()
    body = {'source_hash':fields['source_hash'],'fields':{'MA_DAN_TOC':'01'}}
    assert c.put(url,headers=h,json=body).status_code == 200
    assert c.get(url,headers=h).json()['fields']['MA_DAN_TOC'] == '01'
    data['code']='NEW'
    assert c.put(url,headers=h,json=body).status_code == 409
    assert c.get(url,headers=h).json()['source_changed'] is True
    assert c.get('/api/v1/exams/101/lien-thong/xml-preview?campaign_id=10',headers=h).json()['ready'] is False


def test_multiple_labs_preserve_order_and_xml_escaping(setup):
    _,_,data,patient,_,config = setup
    values,_ = source.mapped_values(data,patient,[],config)
    values['HO_TEN']='A < B & C'
    tests = [{'MA_DICH_VU':'S1','MA_CHI_SO':'I1','GIA_TRI':'1','DON_VI_DO':'','MO_TA':'One','KET_LUAN':'','CKDT_KET_QUA_CLS':''},
             {'MA_DICH_VU':'S2','MA_CHI_SO':'I2','GIA_TRI':'2','DON_VI_DO':'U2','MO_TA':'Two','KET_LUAN':'','CKDT_KET_QUA_CLS':''}]
    xml,payload,_ = preview(data,patient,values,tests)
    assert 'A &lt; B &amp; C' in xml
    assert xml.count('<KHAM_CAN_LAM_SANG>') == 2
    assert payload['tren_18']['kham_can_lam_sang']['don_vi_do'] == '; U2'


def test_gateway_no_duplicate_push_or_stored_signature(setup, monkeypatch):
    c,h,*_ = setup
    p=c.get('/api/v1/exams/101/lien-thong/xml-preview?campaign_id=10',headers=h).json()
    batch=create_batch(c,h)
    digest=hashlib.sha256(p['xml'].encode()).hexdigest()
    envelope=gateway.prepare(p['xml'],base64.b64encode(b'fake-signature').decode())
    for state in ['Signing','Signed','Sending']:
        assert transition(c,h,batch,state,xml_sha256=digest,message_id=envelope['header']['msg_id']).status_code == 200
    pushes=[]
    def respond(request):
        if request.url.path.endswith('/login'):
            return httpx.Response(200,json={'code':200,'data':{'access_token':'secret-token'}})
        pushes.append(request)
        return httpx.Response(200,json={'code':'200','transaction_id':'TX-1'})
    real_client=httpx.Client
    monkeypatch.setattr(gateway.httpx,'Client',lambda **kwargs:real_client(transport=httpx.MockTransport(respond),**kwargs))
    assert gateway.push(envelope)['push']['status_code'] == 200
    assert gateway.push(envelope)['push']['status_code'] == 200
    assert len(pushes) == 1
    with audit.connection() as log:
        saved=log.execute('SELECT result FROM dispatches').fetchone()[0]
        assert 'fake-signature' not in saved and 'secret-token' not in saved


def test_date_parser_and_child_block(setup):
    _,_,data,patient,tests,config=setup
    assert source.parse_date('03/11/2026').month == 11
    patient['birthdate']=date(2015,1,2)
    values,mapped=source.mapped_values(data,patient,tests,config)
    assert any(x['field_name']=='FORM' for x in source.readiness(data,values,mapped,config))


def test_mapping_config_and_optimistic_update(setup):
    c,h,*_=setup
    # The isolated fixture only provides company metadata, so inspect the writer directly.
    from app.routers.linkage import MappingUpdate,update_configuration,source_hash
    cfg=source.mapping_config()
    body=MappingUpdate(version_hash=source_hash(cfg),configuration=cfg)
    body.configuration.facility['MA_CSKCB']='12345'
    assert update_configuration(body)['saved'] is True
    with pytest.raises(HTTPException): update_configuration(body)


def test_manual_reconciliation_requires_evidence_and_releases_only_confirmed_failure(setup):
    c,h,*_=setup
    b=create_batch(c,h)
    path=f"/api/v1/lien-thong/batches/{b['batch_id']}/items/{b['items'][0]['batch_item_id']}/reconcile"
    assert c.post(path,headers=h,json={'outcome':'Success','evidence':'Confirmed by gateway'}).status_code==422
    assert c.post(path,headers=h,json={'outcome':'Failed','evidence':'Gateway operator confirmed this record was never received.'}).status_code==200
    assert create_batch(c,h)['items'][0]['status']=='Pending'
