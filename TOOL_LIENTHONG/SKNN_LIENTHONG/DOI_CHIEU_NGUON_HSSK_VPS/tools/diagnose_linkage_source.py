"""Inspect mapping presence for one record; never print patient values or secrets.

Run from api_backend: .venv_sknn/bin/python tools/diagnose_linkage_source.py PHR_ID
"""
import argparse
import json
import sqlite3
import sys
from datetime import date
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from sqlalchemy import text
from fastapi import HTTPException
from app.core.config import get_settings
from app.db.session import SessionLocal
from app.linkage import source
from app.linkage.service import source_hash


def present(value):
    return value is not None and str(value).strip() != ''


def date_state(value):
    if not present(value):
        return 'EMPTY'
    try:
        source.parse_date(value)
        return 'VALID'
    except (ValueError, TypeError):
        return 'INVALID'


def report(phr_id):
    settings = get_settings()
    with SessionLocal() as db:
        data, patient, tests = source.record(db, phr_id)
        config = source.mapping_config()
        values, mapped_tests = source.mapped_values(data, patient, tests, config)
        stored_fields, stale = {}, False
        path = Path(settings.linkage_audit_path)
        if path.is_file():
            with sqlite3.connect(path.resolve().as_uri() + '?mode=ro', uri=True) as audit:
                has_table = audit.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='field_overrides'").fetchone()
                row = audit.execute('SELECT source_hash,fields FROM field_overrides WHERE phr_id=?',(phr_id,)).fetchone() if has_table else None
                if row:
                    stored_fields = json.loads(row[1])
                    stale = row[0] != source_hash((data, patient, tests))
                    if not stale:
                        values.update(stored_fields)
        roots = {'record':data,'patient':patient,'content':{}}
        print('DIAGNOSTIC_VERSION: 2')
        print('PHR_ID:', phr_id)
        print('LINKED_PATIENT_ID:', data['patient_id'])
        print('EXAM_SESSION_ID:', data['exam_id'])
        print('SOURCE_DATABASE:', settings.db_name)
        print('FINAL_CONCLUSION_TYPE_CONFIG:', settings.linkage_final_conclusion_type)
        print('SOURCE_STATUS:', data.get('status'))
        label = db.execute(text('SELECT phr_status_name FROM phr_status WHERE phr_status_id=:id'),{'id':data.get('status')}).scalar_one_or_none()
        print('SOURCE_STATUS_LABEL:', label)
        print('COMPLETED_STATUSES_CONFIG:', settings.linkage_completed_statuses)
        print('OVERRIDES_STALE:', stale)
        print('\nREQUIRED_FIELD_MAPPING (only presence, no patient values):')
        for code in config['required_fields']:
            rule = config['fields'].get(code)
            origin = rule['source'] if rule else 'NO_SOURCE_MAPPING'
            raw = source._lookup(roots, origin) if rule else None
            reasons = []
            if not rule:
                reasons.append('NO_SOURCE_MAPPING')
            elif not present(raw):
                reasons.append('SOURCE_EMPTY_OR_COLUMN_NOT_READ')
            elif rule.get('date_format') and date_state(raw) != 'VALID':
                reasons.append('SOURCE_DATE_INVALID')
            elif rule.get('map') is not None and str(raw).strip() not in rule['map']:
                reasons.append('VALUE_NOT_IN_MAP')
            if present(config.get('facility',{}).get(code)):
                reasons.append('FACILITY_VALUE_PRESENT')
            if present(stored_fields.get(code)):
                reasons.append('SAVED_OVERRIDE_STALE' if stale else 'SAVED_OVERRIDE_PRESENT')
            if code == 'NGAY_SINH' and not present(raw) and present(values.get(code)):
                reasons.append('RESOLVED_BY_BIRTH_COMPONENTS_OR_OVERRIDE')
            if code == 'DIA_CHI' and not present(raw) and present(patient.get('address')):
                reasons.append('PATIENT_ADDRESS_AVAILABLE')
            print(json.dumps({'field':code,'source':origin,'raw_present':present(raw),
                'mapped_present':present(values.get(code)),'checks':reasons},ensure_ascii=False))
        print('\nALTERNATE_SOURCE_PRESENCE:')
        for key in ['birthdate','birthdate_day','birthdate_month','birthdate_year','address']:
            result = {'source':'patient.'+key,'present':present(patient.get(key))}
            if key == 'birthdate':
                result['date_state'] = date_state(patient.get(key))
            print(json.dumps(result))
        try:
            birth = date(int(patient.get('birthdate_year')), int(patient.get('birthdate_month')), int(patient.get('birthdate_day')))
            full_birth_valid = birth <= date.today()
        except (ValueError, TypeError):
            full_birth_valid = False
        print('FULL_BIRTH_COMPONENTS_VALID:', full_birth_valid)
        print('EXAM_DATE_STATE:', date_state(data.get('exam_date')))
        for key in ['info','exam_content']:
            raw = data.get(key)
            try:
                obj = json.loads(raw) if isinstance(raw,str) else None
                shape = 'JSON_OBJECT' if isinstance(obj,dict) else 'OTHER'
            except (ValueError,TypeError):
                shape = 'NON_JSON'
            print('RECORD_'+key.upper()+'_FORMAT:',shape,'PRESENT:',present(raw))
        for key in ['current_accommodation','household']:
            print('IDENTITY_'+key.upper()+'_PRESENT:', present(data['identity'].get(key)))
        if data['physical']:
            results = db.execute(text('''SELECT h.result_id, h.heath_classification_tmp,
                f.type, f.heath_classification FROM heathcare_result h
                LEFT JOIN final_conclusion f ON f.result_id=h.result_id
                WHERE h.phr_id=:id ORDER BY h.result_id DESC,f.type'''),{'id':phr_id}).mappings().all()
            print('ALL_RESULT_CLASSIFICATION_PRESENCE:',json.dumps([
                {'result_id':r['result_id'],'conclusion_type':str(r['type']),
                 'selected_result':r['result_id']==data['physical']['result_id'],
                 'draft_classification_present':present(r['heath_classification_tmp']),
                 'final_classification_present':present(r['heath_classification']),
                 'final_classification_valid':str(r['heath_classification']).strip() in {'1','2','3','4','5'}} for r in results]))
            rows = db.execute(text('''SELECT type,heath_classification FROM final_conclusion
                WHERE result_id=:id ORDER BY type'''),{'id':data['physical']['result_id']}).mappings().all()
            print('FINAL_CONCLUSION_TYPES:',json.dumps([{'type':str(r['type']),
                'classification_present':present(r['heath_classification']),
                'classification_is_1_to_5':str(r['heath_classification']).strip() in {'1','2','3','4','5'}} for r in rows]))
        else:
            print('PHYSICAL_RESULT: MISSING')
        print('\nREADINESS_ERROR_CODES:', [e['field_code'] for e in source.readiness(data,values,mapped_tests,config)])
        print('\nSCHEMA_CANDIDATES (column names only; confirm meaning before mapping):')
        columns = db.execute(text('''SELECT TABLE_NAME,COLUMN_NAME,DATA_TYPE FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA=DATABASE() AND (
                LOWER(COLUMN_NAME) REGEXP 'birth|dob|address|ethnic|nation|province|district|ward|commune|occupation|career|signature|sign_|reason|payment|payer|classification|conclusion|exam_type|doi_tuong|dan_toc|nghe|chu_ky|ly_do'
                OR TABLE_NAME IN ('patient','id_infomation_table','phr_records','heathcare_result','final_conclusion'))
            ORDER BY TABLE_NAME,ORDINAL_POSITION''')).mappings().all()
        for col in columns:
            print(json.dumps(dict(col),ensure_ascii=False))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('phr_id', type=int)
    args = parser.parse_args()
    if args.phr_id <= 0:
        parser.error('phr_id must be positive')
    try:
        report(args.phr_id)
    except HTTPException as error:
        print('DIAGNOSTIC_HTTP_STATUS:', error.status_code)
        print('DIAGNOSTIC_DETAIL:', error.detail)
        if error.status_code == 404:
            print('CHECK: use phr_records.phr_id, not record code or session exam_id; record must not be soft-deleted.')
        sys.exit(1)
    except Exception as error:
        # Do not dump SQL parameters, database credentials or patient payloads.
        print('DIAGNOSTIC_FAILED:',type(error).__name__)
        sys.exit(1)
