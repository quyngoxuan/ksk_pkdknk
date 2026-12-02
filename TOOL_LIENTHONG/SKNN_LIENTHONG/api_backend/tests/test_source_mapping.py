from datetime import date
import pytest
from app.linkage.source import mapped_values, readiness
from test_linkage import setup


def address_mapping():
    return {'fields': {'DIA_CHI': {'source':'record.identity.current_accommodation'}}}


def test_residence_address_precedes_patient_address():
    values,_=mapped_values({'identity':{'current_accommodation':'Residence'}},{'address':'Patient address'},[],address_mapping())
    assert values['DIA_CHI']=='Residence'


@pytest.mark.parametrize('missing',[None,'','   '])
def test_actual_patient_address_is_fallback(missing):
    patient={'address':'Existing patient address'}
    data={'identity':{'current_accommodation':missing}}
    values,_=mapped_values(data,patient,[],address_mapping())
    assert values['DIA_CHI']=='Existing patient address'
    assert data['identity']['current_accommodation']==missing


def test_household_and_employer_not_automatically_treated_as_residence():
    values,_=mapped_values({'identity':{'household':'Registered household'},'company_address':'Employer'}, {}, [],address_mapping())
    assert 'DIA_CHI' not in values


def test_custom_address_mapping_is_respected():
    cfg={'fields':{'DIA_CHI':{'source':'record.identity.household'}}}
    values,_=mapped_values({'identity':{'household':'Explicitly configured household'}},{'address':'Other'},[],cfg)
    assert values['DIA_CHI']=='Explicitly configured household'


def test_draft_classification_not_automatically_used():
    cfg={'fields':{'PHAN_LOAI_SK':{'source':'record.final.heath_classification'}}}
    values,_=mapped_values({'physical':{'heath_classification_tmp':'2'},'final':{}},{},[],cfg)
    assert 'PHAN_LOAI_SK' not in values


def test_error_distinguishes_missing_source_from_missing_value(setup):
    _,_,data,patient,tests,config=setup
    config['facility'].pop('MA_DAN_TOC',None)
    patient['fullname']=None
    config['facility'].pop('HO_TEN',None)
    values,mapped=mapped_values(data,patient,tests,config)
    errors={e['field_code']:e['message'] for e in readiness(data,values,mapped,config)}
    assert 'Chưa cấu hình nguồn' in errors['MA_DAN_TOC']
    assert 'patient.fullname' in errors['HO_TEN']


def test_wrong_status_is_not_reported_as_missing_configuration(setup):
    _,_,data,patient,tests,config=setup
    data['status']=5
    values,mapped=mapped_values(data,patient,tests,config)
    message=next(e['message'] for e in readiness(data,values,mapped,config) if e['field_code']=='STATUS')
    assert 'hiện tại: 5' in message and '7' in message


def test_missing_date_is_not_duplicated_as_combined_date_error(setup):
    _,_,data,patient,tests,config=setup
    patient['birthdate']=None
    config['facility'].pop('NGAY_SINH',None)
    values,mapped=mapped_values(data,patient,tests,config)
    codes=[e['field_code'] for e in readiness(data,values,mapped,config)]
    assert codes.count('NGAY_SINH')==1
    assert 'NGAY_SINH/NGAY_VAO' not in codes
