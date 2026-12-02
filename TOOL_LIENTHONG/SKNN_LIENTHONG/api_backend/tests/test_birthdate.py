from datetime import date
import pytest

from app.linkage.source import mapped_values, patient_birthdate
from test_linkage import setup


def test_full_ohc_components_are_used_when_date_column_is_null():
    patient = {'birthdate':None,'birthdate_day':4,'birthdate_month':5,'birthdate_year':1974}
    config = {'fields':{'NGAY_SINH':{'source':'patient.birthdate','date_format':'%Y%m%d'}}}
    values, _ = mapped_values({},patient,[],config)
    assert values['NGAY_SINH'] == '19740504'
    assert patient['birthdate'] is None


def test_valid_primary_date_takes_precedence():
    patient={'birthdate':date(1980,1,2),'birthdate_day':4,'birthdate_month':5,'birthdate_year':1974}
    assert patient_birthdate(patient)==date(1980,1,2)


@pytest.mark.parametrize('primary',[None,'','0000-00-00','invalid'])
def test_invalid_or_empty_primary_uses_complete_components(primary):
    assert patient_birthdate({'birthdate':primary,'birthdate_day':'29','birthdate_month':'2','birthdate_year':'2000'})==date(2000,2,29)


@pytest.mark.parametrize('components',[
    {'birthdate_year':1974},
    {'birthdate_day':0,'birthdate_month':5,'birthdate_year':1974},
    {'birthdate_day':31,'birthdate_month':2,'birthdate_year':1974},
    {'birthdate_day':29,'birthdate_month':2,'birthdate_year':2001},
    {'birthdate_day':4,'birthdate_month':5,'birthdate_year':0},
])
def test_partial_or_impossible_dates_stay_unknown(components):
    assert patient_birthdate(components) is None


def test_readiness_endpoint_accepts_birth_components(setup):
    client,headers,_,patient,_,_=setup
    patient.update(birthdate=None,birthdate_day=4,birthdate_month=5,birthdate_year=1974)
    response=client.get('/api/v1/health-records/101/xml-preview',headers=headers)
    assert response.status_code==200
    result=response.json()['data']
    assert '<NGAY_SINH>19740504</NGAY_SINH>' in result['xml']
    assert all(issue['field_name'] not in {'NGAY_SINH','NGAY_SINH/NGAY_VAO'} for issue in result['errors'])
