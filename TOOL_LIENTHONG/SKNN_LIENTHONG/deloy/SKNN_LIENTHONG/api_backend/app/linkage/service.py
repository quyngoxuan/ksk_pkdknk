"""Orchestrate source mapping and payload previews independently of HTTP routes."""
import hashlib
import json
from app.linkage import audit, source
from app.linkage.payloads import preview


def source_hash(bundle):
    return hashlib.sha256(json.dumps(bundle, sort_keys=True, default=str, ensure_ascii=False).encode('utf-8')).hexdigest()


def resolve_values(bundle, config):
    data, patient, tests = bundle
    values, mapped_tests = source.mapped_values(data, patient, tests, config)
    overrides, stale = audit.get_fields(data['phr_id'], source_hash(bundle))
    if not stale:
        values.update(overrides)
    return values, mapped_tests, stale


def get_preview(db, phr_id, campaign_id, channel, bundle=None):
    data, patient, tests = bundle or source.record(db, phr_id, campaign_id)
    config = source.mapping_config()
    values, mapped_tests, stale = resolve_values((data,patient,tests), config)
    errors = source.readiness(data, values, mapped_tests, config, channel)
    if stale:
        errors.append({'field_name':'SOURCE_CHANGED','message':'Dữ liệu nguồn đã thay đổi; cần kiểm tra và lưu lại trường bổ sung.'})
    xml, payload, warnings = preview(data, patient, values, mapped_tests)
    fingerprint = source_hash((data, patient, tests, values, mapped_tests, config))
    return {'exam_id':phr_id, 'phr_id':phr_id, 'campaign_id':data['exam_id'], 'ready':not errors,
            'xml':xml, 'payload':payload, 'readiness_errors':errors, 'warnings':warnings, 'source_hash':fingerprint}


