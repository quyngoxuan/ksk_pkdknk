import base64
import hashlib
import json
import time
import uuid
from urllib.parse import urlparse

import httpx
from fastapi import HTTPException
from app.core.config import get_settings
from app.linkage.audit import connection, now


def prepare(raw_data, signature):
    s = get_settings()
    if not s.lien_thong_sender_id or not s.lien_thong_receiver_id:
        raise HTTPException(503, 'Chưa cấu hình Sender ID/Receiver ID cho HSSK.')
    return {'header': {'version': s.lien_thong_version, 'sender_id': s.lien_thong_sender_id,
        'receiver_id': s.lien_thong_receiver_id, 'txn_type': 'sync_checkup', 'msg_type': '101',
        'data_type': 'xml/base64', 'send_datetime': int(time.time()*1000),
        'msg_id': s.lien_thong_sender_id + time.strftime('%y%m%d') + uuid.uuid4().hex},
        'data': base64.b64encode(raw_data.encode('utf-8')).decode('ascii'), 'signature': signature}


def push(envelope):
    s = get_settings()
    if not all([s.lien_thong_base_url, s.lien_thong_username, s.lien_thong_password]):
        raise HTTPException(503, 'Chưa cấu hình cổng HSSK trên máy chủ.')
    if urlparse(s.lien_thong_base_url).scheme != 'https':
        raise HTTPException(503, 'Cổng HSSK phải sử dụng HTTPS.')
    header = envelope.get('header', {})
    if any(header.get(k) != v for k, v in {'sender_id':s.lien_thong_sender_id,
        'receiver_id':s.lien_thong_receiver_id,'txn_type':'sync_checkup','msg_type':'101','data_type':'xml/base64'}.items()):
        raise HTTPException(422, 'Header không khớp cấu hình cổng HSSK.')
    message_id = header.get('msg_id')
    if not isinstance(message_id, str) or not 1 <= len(message_id) <= 150:
        raise HTTPException(422, 'Thiếu hoặc sai message_id.')
    try:
        raw = base64.b64decode(envelope['data'], validate=True)
        base64.b64decode(envelope['signature'], validate=True)
    except (ValueError, KeyError, TypeError):
        raise HTTPException(422, 'Dữ liệu/chữ ký phải là Base64 hợp lệ.')
    digest = hashlib.sha256(json.dumps(envelope, sort_keys=True).encode()).hexdigest()
    # Login happens before the irreversible network request; do not cache passwords/tokens in audit.
    with httpx.Client(timeout=s.lien_thong_timeout_seconds, follow_redirects=False) as client:
        try:
            login = client.post(s.lien_thong_base_url.rstrip('/') + '/api/v1/resource/authentication/login',
                json={'username':s.lien_thong_username, 'password':s.lien_thong_password})
            body = login.json()
            token = body.get('access_token') or (body.get('data') or {}).get('access_token')
            if not login.is_success or not token or str(body.get('code', 200)) != '200':
                raise HTTPException(502, 'Đăng nhập HSSK thất bại.')
        except (httpx.HTTPError, ValueError, AttributeError):
            raise HTTPException(502, 'Không thể đăng nhập cổng HSSK.')
        with connection() as db:
            db.execute('BEGIN IMMEDIATE')
            previous = db.execute('SELECT * FROM dispatches WHERE message_id=?', (message_id,)).fetchone()
            if previous:
                if previous['digest'] != digest:
                    raise HTTPException(409, 'Message ID đã được dùng cho dữ liệu khác.')
                if previous['result']:
                    return json.loads(previous['result'])
                raise HTTPException(409, 'Gói đã gửi hoặc đang gửi; cần đối soát, không gửi lại.')
            # A prepared package must correspond to a signed batch item.
            item = db.execute('''SELECT i.* FROM items i JOIN batches b ON b.batch_id=i.batch_id
                WHERE i.message_id=? AND b.channel='hssk' AND i.status='Sending' ''', (message_id,)).fetchone()
            if item is None or item['xml_sha256'].lower() != hashlib.sha256(raw).hexdigest():
                raise HTTPException(409, 'Gói gửi không khớp hồ sơ đã ký trong batch.')
            db.execute('INSERT INTO dispatches VALUES(?,?,?,?,?)', (message_id, digest, 'Sending', None, now()))
        try:
            response = client.post(s.lien_thong_base_url.rstrip('/') + '/api/v1/medical-record/ksk-lien-thong/kham-suc-khoe',
                json=envelope, headers={'Authorization': 'Bearer ' + token})
            try:
                remote_body = response.json()
            except ValueError:
                remote_body = {'raw': response.text[:200000]}
            result = {'push': {'status_code':response.status_code, 'body':remote_body}}
        except httpx.HTTPError:
            with connection() as db:
                db.execute('UPDATE dispatches SET state=?, updated_at=? WHERE message_id=?', ('Uncertain', now(), message_id))
            raise HTTPException(504, 'Không xác định cổng đã nhận hay chưa; cần đối soát trước khi gửi lại.')
        with connection() as db:
            # Only retain the response, never XML/envelope/signature/token.
            db.execute('UPDATE dispatches SET state=?,result=?,updated_at=? WHERE message_id=?',
                ('Responded', json.dumps(result, ensure_ascii=False), now(), message_id))
        return result
