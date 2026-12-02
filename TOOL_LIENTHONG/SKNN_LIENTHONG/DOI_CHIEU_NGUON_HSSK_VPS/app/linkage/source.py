"""Read OHC without modifying its clinical tables. phr_id identifies a person record."""
import json
from datetime import date, datetime
from pathlib import Path

from fastapi import HTTPException
from sqlalchemy import text

from app.core.config import get_settings
from app.schemas.mapping import MappingConfig
from pydantic import ValidationError


def record(db, phr_id: int, campaign_id: int | None = None):
    row = db.execute(text('SELECT * FROM phr_records WHERE phr_id=:id AND deleted=0'), {"id": phr_id}).mappings().first()
    if row is None:
        raise HTTPException(404, "Không tìm thấy hồ sơ.")
    data = dict(row)
    if campaign_id is not None and data['exam_id'] != campaign_id:
        raise HTTPException(422, "Hồ sơ không thuộc đợt khám đã chọn.")
    patient = db.execute(text('SELECT * FROM patient WHERE patient_id=:id'), {"id": data['patient_id']}).mappings().first()
    physical = db.execute(text('SELECT * FROM heathcare_result WHERE phr_id=:id ORDER BY result_id DESC LIMIT 1'), {'id':phr_id}).mappings().first()
    identity = db.execute(text('SELECT * FROM id_infomation_table WHERE patient_id=:id ORDER BY id DESC LIMIT 1'), {'id':data['patient_id']}).mappings().first()
    final = None
    if physical:
        final = db.execute(text('SELECT * FROM final_conclusion WHERE result_id=:id AND type=:type'),
            {'id':physical['result_id'], 'type':get_settings().linkage_final_conclusion_type}).mappings().first()
    data['physical'] = dict(physical or {})
    data['identity'] = dict(identity or {})
    data['final'] = dict(final or {})
    clinical = {}
    if physical:
        rows = db.execute(text('''
            SELECT parent.code AS group_code, child.name AS finding
            FROM illnesses_heathcare_result h JOIN illnesses parent ON parent.illness_id=h.illness_parent_id
            JOIN ihr_extra e ON e.ill_hr_id=h.ill_hr_id JOIN illnesses child ON child.illness_id=e.illness_child_id
            WHERE h.result_id=:id
            UNION ALL
            SELECT parent.code, s.name FROM illnesses_heathcare_result h
            JOIN illnesses parent ON parent.illness_id=h.illness_parent_id
            JOIN ihr_extra2 e ON e.ill_hr_id=h.ill_hr_id JOIN symptom s ON s.symptom_id=e.symptom_id
            WHERE h.result_id=:id
            UNION ALL
            SELECT parent.code, e.other FROM illnesses_heathcare_result h
            JOIN illnesses parent ON parent.illness_id=h.illness_parent_id
            JOIN ihr_extra3 e ON e.ill_hr_id=h.ill_hr_id WHERE h.result_id=:id
            UNION ALL
            SELECT parent.code, p.name FROM illnesses_heathcare_result h
            JOIN illnesses parent ON parent.illness_id=h.illness_parent_id
            JOIN ihr_extra4 e ON e.ill_hr_id=h.ill_hr_id JOIN physical_exa p ON p.physical_exa_id=e.physical_exa_id
            WHERE h.result_id=:id ORDER BY group_code, finding
        '''), {'id':physical['result_id']}).mappings().all()
        for row in rows:
            if row['finding']:
                clinical.setdefault(row['group_code'], []).append(row['finding'])
    data['clinical'] = {k:'; '.join(dict.fromkeys(v)) for k,v in clinical.items()}
    tests = db.execute(text('''SELECT r.test_code, r.test_id, r.result, i.code AS indicator_code,
        i.name AS indicator_name, i.unit FROM test_indicators_phr_result r
        LEFT JOIN test_indicators i ON i.test_id=r.test_id WHERE r.phr_id=:id
        ORDER BY r.test_code, i.ord, r.test_id'''), {"id": phr_id}).mappings().all()
    return data, dict(patient or {}), [dict(x) for x in tests]


def mapping_config():
    path = Path(get_settings().linkage_mapping_path)
    if not path.is_file():
        raise HTTPException(503, "Chưa có linkage_mapping.json.")
    try:
        return MappingConfig.model_validate_json(path.read_text(encoding='utf-8-sig')).model_dump(by_alias=True,exclude_none=True)
    except (OSError, ValueError, ValidationError):
        raise HTTPException(503, 'Không đọc được cấu hình ánh xạ hợp lệ. Kiểm tra linkage_mapping.json.')


def _lookup(data, path):
    for key in path.split('.'):
        if not isinstance(data, dict):
            return None
        data = data.get(key)
    return data


def _text(value):
    return '' if value is None else str(value).strip()


def parse_date(value):
    if isinstance(value, (date, datetime)):
        return value
    value = str(value).strip()
    try:
        return datetime.fromisoformat(value.replace('Z', '+00:00'))
    except ValueError:
        for fmt in ('%d/%m/%Y', '%d/%m/%Y %H:%M:%S', '%d/%m/%Y %H:%M', '%Y%m%d', '%d-%m-%Y'):
            try:
                return datetime.strptime(value, fmt)
            except ValueError:
                pass
    raise ValueError('Invalid date')


def patient_birthdate(patient):
    """Prefer the date column; otherwise use all three real OHC components.

    Do not invent a day or month when the source contains only a birth year.
    This normalizes output only and never modifies the source patient record.
    """
    try:
        return parse_date(patient.get('birthdate'))
    except (ValueError, TypeError):
        try:
            return date(int(_text(patient.get('birthdate_year'))),
                        int(_text(patient.get('birthdate_month'))),
                        int(_text(patient.get('birthdate_day'))))
        except (ValueError, TypeError, OverflowError):
            return None


def mapped_values(data, patient, tests, config):
    try:
        content = json.loads(data.get('exam_content') or '{}')
    except (ValueError, TypeError):
        content = {}
    sources = {'record': data, 'patient': patient, 'content': content}
    values = {key: _text(value) for key, value in config.get('facility', {}).items()}
    for code, rule in config.get('fields', {}).items():
        value = _lookup(sources, rule['source'])
        if code == 'NGAY_SINH' and rule['source'] == 'patient.birthdate':
            value = patient_birthdate(patient)
        if code == 'DIA_CHI' and rule['source'] == 'record.identity.current_accommodation' and not _text(value):
            # Patient address is an actual source value. Do not substitute the
            # employer address or presume registered household is residence.
            value = patient.get('address')
        if rule.get('map') is not None:
            value = rule['map'].get(_text(value))
        if value is not None and rule.get('date_format'):
            try:
                value = parse_date(value).strftime(rule['date_format'])
            except (ValueError, TypeError):
                value = None
        if _text(value):
            values[code] = _text(value)
    if data.get('physical', {}).get('max_ha') and data.get('physical', {}).get('min_ha'):
        values.setdefault('HUYET_AP', f"{data['physical']['max_ha']}/{data['physical']['min_ha']}")
    # A map is required: internal lab codes must never be presented as official codes.
    mapped_tests = []
    for test in tests:
        rule = config.get('tests', {}).get(str(test.get('indicator_code') or '').strip())
        mapped_tests.append({
            'MA_DICH_VU': _text((rule or {}).get('service_code')),
            'MA_CHI_SO': _text((rule or {}).get('indicator_code')),
            'GIA_TRI': _text(test.get('result')), 'DON_VI_DO': _text(test.get('unit')),
            'MO_TA': _text(test.get('indicator_name')), 'KET_LUAN': '', 'CKDT_KET_QUA_CLS': '',
        })
    return values, mapped_tests


def readiness(data, values, tests, config, channel='hssk'):
    errors = []
    def issue(code, message):
        errors.append({'field_name': code, 'field_code': code, 'message': message})
    required = config.get('required_fields', [])
    for code in required:
        if not values.get(code):
            rule = config.get('fields', {}).get(code)
            if rule is None:
                issue(code, 'Chưa cấu hình nguồn đọc trường này trong linkage_mapping.json; chưa thể kết luận database thiếu dữ liệu.')
            else:
                issue(code, 'Chưa lấy được giá trị hợp lệ từ nguồn ' + rule['source'] + '; cần đối chiếu dữ liệu/ánh xạ.')
    for code, allowed in config.get('allowed_values', {}).items():
        if values.get(code) and values[code] not in allowed:
            issue(code, 'Giá trị chưa được chuẩn hóa: ' + values[code])
    completed = [x.strip() for x in get_settings().linkage_completed_statuses.split(',') if x.strip()]
    if not completed:
        issue('STATUS', 'LINKAGE_COMPLETED_STATUSES chưa cấu hình mã trạng thái được phép liên thông.')
    elif str(data.get('status')) not in completed:
        issue('STATUS', 'Trạng thái hồ sơ hiện tại: ' + _text(data.get('status')) +
              '; các trạng thái được phép theo LINKAGE_COMPLETED_STATUSES: ' + ', '.join(completed) + '.')
    parsed_dates = {}
    for code, label in [('NGAY_SINH', 'Ngày sinh'), ('NGAY_VAO', 'Ngày khám')]:
        candidate = values.get(code, '')
        if not candidate:
            if not any(error['field_code'] == code for error in errors):
                issue(code, label + ' chưa có dữ liệu để xác định tuổi/ngày khám.')
            continue
        try:
            # Exact length/round-trip prevents permissive strptime from accepting short dates.
            day_text = candidate if code == 'NGAY_SINH' else candidate[:8]
            parsed = datetime.strptime(day_text, '%Y%m%d').date()
            if len(day_text) != 8 or parsed.strftime('%Y%m%d') != day_text:
                raise ValueError('Invalid date length')
            parsed_dates[code] = parsed
        except ValueError:
            issue(code, label + ' không hợp lệ sau ánh xạ; phần ngày phải có định dạng YYYYMMDD.')
    if 'NGAY_SINH' in parsed_dates and 'NGAY_VAO' in parsed_dates:
        birth, day = parsed_dates['NGAY_SINH'], parsed_dates['NGAY_VAO']
        if day.year - birth.year - ((day.month, day.day) < (birth.month, birth.day)) < 18:
            issue('FORM', 'Luồng hiện tại dành cho người từ đủ 18 tuổi.')
        if day > date.today() or day < birth:
            issue('NGAY_VAO', 'Ngày khám không hợp lệ.')
    for i, test in enumerate(tests, 1):
        if not test['MA_DICH_VU'] or not test['MA_CHI_SO']:
            issue(f'TEST_{i}', 'Chưa ánh xạ mã dịch vụ/mã chỉ số xét nghiệm chuẩn: ' + test.get('MO_TA',''))
    return errors
