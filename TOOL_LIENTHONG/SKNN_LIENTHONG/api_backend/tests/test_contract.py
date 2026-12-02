import json
from datetime import datetime, timezone, timedelta
from pathlib import Path

from sqlalchemy.exc import OperationalError

from test_linkage import setup
from app.core.config import get_settings, Settings, BASE_DIR
from app.db.session import get_db
from app.main import app
from app.routers.health_records import _record_filters
from app.schemas.data import Page, Company, HealthRecord


def test_openapi_has_security_and_real_response_schemas(setup):
    schema = app.openapi()
    assert schema['components']['securitySchemes']['OHC_API_Key'] == {'type':'apiKey','in':'header','name':'X-API-Key'}
    operation = schema['paths']['/api/v1/companies']['get']
    assert {'OHC_API_Key':[]} in operation['security']
    assert '$ref' in operation['responses']['200']['content']['application/json']['schema']
    assert 'HealthRecord' in schema['components']['schemas']


def test_canonical_preview_distinguishes_record_and_session(setup):
    c,h,*_ = setup
    r = c.get('/api/v1/health-records/101/xml-preview',headers=h)
    assert r.status_code == 200,r.text
    data=r.json()['data']
    assert data['phr_id']==101 and data['examination_session_id']==10
    assert 'exam_id' not in data and 'payload' not in data
    assert data['xml'].startswith('<?xml')
    r=c.get('/api/v1/health-records/101/json-preview',headers=h)
    assert r.status_code==200 and 'tren_18' in r.json()['data']['payload']
    assert 'xml' not in r.json()['data']


def test_canonical_readiness_has_no_large_payload(setup):
    c,h,*_=setup
    r=c.get('/api/v1/health-records/101/linkage-readiness?channel=byt',headers=h)
    assert r.status_code==200,r.text
    data=r.json()['data']
    assert data['ready'] is True and data['channel']=='byt'
    assert 'xml' not in data and 'payload' not in data


def test_error_shape_request_id_and_no_validation_input_echo(setup):
    c,h,*_=setup
    r=c.get('/api/v1/health-records/-1/json-preview',headers=h)
    assert r.status_code==422
    assert r.json()['error']['code']=='VALIDATION_ERROR'
    assert r.headers['X-Request-ID']==r.json()['error']['request_id']
    assert all('input' not in item for item in r.json()['detail'])
    r=c.get('/api/v1/health-records/999/xml-preview',headers=h)
    assert r.status_code==404 and r.json()['error']['code']=='NOT_FOUND'
    r=c.get('/api/v1/companies')
    assert r.status_code==401 and r.json()['error']['code']=='UNAUTHORIZED'


def test_pagination_invalid_query_is_422(setup):
    c,h,*_=setup
    for query in ['page=0','page_size=201','page_size=0','page=not-a-number']:
        r=c.get('/api/v1/companies?'+query,headers=h)
        assert r.status_code==422
    result=Page[Company](data=[],pagination={'page':1,'page_size':200,'total':0,'total_pages':0})
    assert result.model_dump()['pagination']['total_pages']==0


def test_database_failure_does_not_disclose_query_or_credentials(setup):
    c,h,*_=setup
    class BrokenDB:
        def execute(self,*args,**kwargs):
            raise OperationalError('SELECT password FROM secret_table',{'key':'DO-NOT-DISCLOSE'},Exception('password-secret'))
    previous=app.dependency_overrides[get_db]
    def broken_db(): yield BrokenDB()
    app.dependency_overrides[get_db]=broken_db
    try:
        r=c.get('/api/v1/companies',headers=h)
        assert r.status_code==503
        assert r.json()['error']['code']=='DATABASE_UNAVAILABLE'
        assert all(secret not in r.text for secret in ['secret_table','DO-NOT-DISCLOSE','password-secret'])
    finally:
        app.dependency_overrides[get_db]=previous


def test_mapping_update_rejects_malformed_field_rules(setup):
    c,h,*_=setup
    from app.linkage import source
    from app.linkage.service import source_hash
    config=source.mapping_config()
    old_hash=source_hash(config)
    config['fields']['HO_TEN']={'source':'sql:arbitrary-query'}
    r=c.put('/api/v1/linkage/configuration',headers=h,json={'version_hash':old_hash,'configuration':config})
    assert r.status_code==422
    assert source_hash(source.mapping_config())==old_hash


def test_bad_mapping_file_is_controlled_503(setup):
    c,h,*_=setup
    Path(get_settings().linkage_mapping_path).write_text('{invalid',encoding='utf-8')
    r=c.get('/api/v1/health-records/101/json-preview',headers=h)
    assert r.status_code==503
    assert r.json()['error']['code']=='SERVICE_UNAVAILABLE'


def test_change_feed_converts_offsets_to_database_utc():
    stamp=datetime(2026,11,3,7,0,tzinfo=timezone(timedelta(hours=7)))
    _,params=_record_filters(None,None,None,stamp,True)
    assert params['updated_from']==datetime(2026,11,3,0,0)


def test_config_paths_are_independent_of_working_directory():
    settings=Settings(db_name='test',db_user='test',db_password='SECRET',ohc_link_api_key='SECRETKEY',
        linkage_mapping_path='mapping.json',linkage_audit_path='data/audit.sqlite3',_env_file=None)
    assert Path(settings.linkage_mapping_path)==BASE_DIR/'mapping.json'
    assert Path(settings.linkage_audit_path)==BASE_DIR/'data/audit.sqlite3'
    assert 'SECRET' not in repr(settings)


def test_ready_checks_database_and_requires_key(setup):
    c,h,*_=setup
    assert c.get('/api/v1/health/ready').status_code==401
    assert c.get('/api/v1/health/ready',headers=h).json()['status']=='ready'


def test_legacy_zero_birthdate_is_unknown_not_a_valid_date():
    record=HealthRecord(phr_id=1,patient_birthdate='0000-00-00')
    assert record.patient_birthdate is None


def test_delivery_claim_blocks_push_for_only_its_channel(setup):
    c,h,*_=setup
    url='/api/v1/health-records/101/linkage-readiness'
    assert c.get(url,headers=h).json()['data']['can_push'] is True
    r=c.post('/api/v1/lien-thong/batches',headers=h,json={'company_id':1,'campaign_id':10,'exam_ids':[101],'channel':'hssk'})
    assert r.status_code==200
    check=c.get(url,headers=h).json()['data']
    assert check['ready'] is True and check['can_push'] is False and check['delivery_status']=='Pending'
    assert c.get(url+'?channel=byt',headers=h).json()['data']['can_push'] is True
