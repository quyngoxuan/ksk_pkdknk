"""Durable SQLite audit, separate from the read-only OHC connection."""
import json
import sqlite3
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
from pathlib import Path

from fastapi import HTTPException
from app.core.config import get_settings


def now():
    return datetime.now(timezone.utc).isoformat()


@contextmanager
def connection():
    path = Path(get_settings().linkage_audit_path)
    path.parent.mkdir(parents=True, exist_ok=True)
    db = sqlite3.connect(path, timeout=30)
    db.row_factory = sqlite3.Row
    db.execute('PRAGMA foreign_keys=ON')
    db.executescript('''
        CREATE TABLE IF NOT EXISTS batches (
            batch_id INTEGER PRIMARY KEY, company_id INTEGER NOT NULL, campaign_id INTEGER NOT NULL,
            channel TEXT NOT NULL, status TEXT NOT NULL, created_at TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS items (
            batch_item_id INTEGER PRIMARY KEY, batch_id INTEGER NOT NULL REFERENCES batches(batch_id) ON DELETE CASCADE,
            exam_id INTEGER NOT NULL, status TEXT NOT NULL, xml_sha256 TEXT, message_id TEXT,
            transaction_code TEXT, last_error TEXT, response_payload TEXT, signed_at TEXT, sent_at TEXT, source_hash TEXT,
            UNIQUE(batch_id, exam_id));
        CREATE INDEX IF NOT EXISTS ix_items_exam ON items(exam_id);
        CREATE TABLE IF NOT EXISTS claims (
            exam_id INTEGER NOT NULL, channel TEXT NOT NULL, batch_item_id INTEGER NOT NULL,
            PRIMARY KEY(exam_id,channel));
        CREATE TABLE IF NOT EXISTS dispatches (
            message_id TEXT PRIMARY KEY, digest TEXT NOT NULL, state TEXT NOT NULL,
            result TEXT, updated_at TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS field_overrides (
            phr_id INTEGER PRIMARY KEY, source_hash TEXT NOT NULL, fields TEXT NOT NULL, updated_at TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS reconciliations (
            id INTEGER PRIMARY KEY, batch_item_id INTEGER NOT NULL, previous_status TEXT NOT NULL,
            outcome TEXT NOT NULL, evidence TEXT NOT NULL, created_at TEXT NOT NULL);
    ''')
    if 'source_hash' not in {r[1] for r in db.execute('PRAGMA table_info(items)')}:
        db.execute('ALTER TABLE items ADD COLUMN source_hash TEXT')
    try:
        yield db
        db.commit()
    except BaseException:
        db.rollback()
        raise
    finally:
        db.close()


def batch_dict(db, batch_id):
    row = db.execute('SELECT * FROM batches WHERE batch_id=?', (batch_id,)).fetchone()
    if row is None:
        raise HTTPException(404, 'Không tìm thấy batch.')
    return {**dict(row), 'items': [dict(x) for x in db.execute('SELECT * FROM items WHERE batch_id=? ORDER BY batch_item_id', (batch_id,))]}


def history(phr_id, channel=None):
    with connection() as db:
        sql = 'SELECT i.* FROM items i JOIN batches b ON b.batch_id=i.batch_id WHERE i.exam_id=?'
        params = [phr_id]
        if channel:
            sql += ' AND b.channel=?'
            params.append(channel)
        return [dict(x) for x in db.execute(sql + ' ORDER BY i.batch_item_id DESC', params)]


def active_delivery_status(phr_id, channel):
    with connection() as db:
        row = db.execute('''SELECT i.status FROM claims c JOIN items i ON i.batch_item_id=c.batch_item_id
            WHERE c.exam_id=? AND c.channel=?''',(phr_id,channel)).fetchone()
        return row['status'] if row else 'NotSent'


def create(company_id, campaign_id, channel, records):
    with connection() as db:
        db.execute('BEGIN IMMEDIATE')
        batch_id = db.execute('INSERT INTO batches(company_id,campaign_id,channel,status,created_at) VALUES(?,?,?,?,?)',
                              (company_id, campaign_id, channel, 'Pending', now())).lastrowid
        for phr_id, errors, fingerprint in records:
            existing = db.execute('SELECT 1 FROM claims WHERE exam_id=? AND channel=?', (phr_id, channel)).fetchone()
            if existing:
                raise HTTPException(409, f'Hồ sơ {phr_id} đã gửi hoặc đang xử lý/chưa rõ kết quả; cần đối soát.')
            state = 'NotReady' if errors else 'Pending'
            item_id = db.execute('INSERT INTO items(batch_id,exam_id,status,last_error,source_hash) VALUES(?,?,?,?,?)',
                (batch_id, phr_id, state, json.dumps(errors, ensure_ascii=False) if errors else None, fingerprint)).lastrowid
            if not errors:
                db.execute('INSERT INTO claims VALUES(?,?,?)', (phr_id, channel, item_id))
        return batch_dict(db, batch_id)


TRANSITIONS = {
    'Pending': {'Signing', 'Failed'}, 'Signing': {'Signed', 'Failed'},
    'Signed': {'Sending', 'Failed'}, 'Sending': {'Success', 'Rejected', 'Uncertain'},
    'Success': set(), 'Rejected': set(), 'Uncertain': set(), 'NotReady': set(), 'Failed': set(),
}


def update(batch_id, item_id, values):
    with connection() as db:
        db.execute('BEGIN IMMEDIATE')
        row = db.execute('SELECT * FROM items WHERE batch_id=? AND batch_item_id=?', (batch_id, item_id)).fetchone()
        if row is None:
            raise HTTPException(404, 'Không tìm thấy mục batch.')
        state = values['status']
        if state != row['status'] and state not in TRANSITIONS.get(row['status'], set()):
            raise HTTPException(409, 'Chuyển trạng thái không hợp lệ.')
        if state in {'Signed', 'Sending', 'Success'} and not (values.get('xml_sha256') or row['xml_sha256']):
            raise HTTPException(422, 'Thiếu SHA256 dữ liệu.')
        if state in {'Sending', 'Success'} and not (values.get('message_id') or row['message_id']):
            raise HTTPException(422, 'Thiếu message_id.')
        if state == 'Signed':
            values['signed_at'] = now()
        if state in {'Success', 'Rejected', 'Uncertain'}:
            values['sent_at'] = now()
        fields = list(values)
        db.execute('UPDATE items SET ' + ','.join(f'{key}=?' for key in fields) + ' WHERE batch_item_id=?',
                   [values[k] for k in fields] + [item_id])
        # Only an unambiguously pre-send failure can be retried automatically.
        if state == 'Failed':
            db.execute('DELETE FROM claims WHERE batch_item_id=?', (item_id,))
        states = {x[0] for x in db.execute('SELECT status FROM items WHERE batch_id=?', (batch_id,))}
        status = ('Completed' if states == {'Success'} else 'CompletedWithErrors') if states <= {'Success','Rejected','Failed','Uncertain','NotReady'} else 'InProgress'
        db.execute('UPDATE batches SET status=? WHERE batch_id=?', (status, batch_id))
        return batch_dict(db, batch_id)


def purge():
    cutoff = (datetime.now(timezone.utc) - timedelta(days=max(1, get_settings().linkage_retention_days))).isoformat()
    with connection() as db:
        # Keep claims, hashes and transaction identifiers to prevent accidental resends.
        db.execute('UPDATE items SET response_payload=NULL, last_error=NULL WHERE batch_id IN (SELECT batch_id FROM batches WHERE created_at<?)', (cutoff,))
        db.execute('UPDATE dispatches SET result=NULL WHERE updated_at<?', (cutoff,))


def get_fields(phr_id, source_hash):
    with connection() as db:
        row = db.execute('SELECT fields,source_hash FROM field_overrides WHERE phr_id=?', (phr_id,)).fetchone()
        return (json.loads(row['fields']), row['source_hash'] != source_hash) if row else ({}, False)


def save_fields(phr_id, source_hash, fields):
    with connection() as db:
        db.execute('INSERT OR REPLACE INTO field_overrides VALUES(?,?,?,?)',
                   (phr_id, source_hash, json.dumps(fields, ensure_ascii=False), now()))


def reconcile(batch_id, item_id, outcome, evidence, transaction_code):
    with connection() as db:
        db.execute('BEGIN IMMEDIATE')
        row = db.execute('SELECT * FROM items WHERE batch_id=? AND batch_item_id=?', (batch_id,item_id)).fetchone()
        if row is None:
            raise HTTPException(404,'Không tìm thấy mục batch.')
        if row['status'] not in {'Uncertain','Sending','Pending','Signing','Signed'}:
            raise HTTPException(409,'Chỉ đối soát hồ sơ chưa rõ kết quả hoặc bị gián đoạn.')
        if outcome == 'Success' and not transaction_code:
            raise HTTPException(422,'Cần mã giao dịch đã được cổng xác nhận.')
        db.execute('INSERT INTO reconciliations(batch_item_id,previous_status,outcome,evidence,created_at) VALUES(?,?,?,?,?)',
                   (item_id,row['status'],outcome,evidence,now()))
        db.execute('UPDATE items SET status=?,last_error=?,transaction_code=? WHERE batch_item_id=?',
                   (outcome,'Đối soát thủ công: '+evidence,transaction_code,item_id))
        if outcome == 'Failed':
            db.execute('DELETE FROM claims WHERE batch_item_id=?',(item_id,))
        states = {r[0] for r in db.execute('SELECT status FROM items WHERE batch_id=?',(batch_id,))}
        state = ('Completed' if states == {'Success'} else 'CompletedWithErrors') if states <= {'Success','Rejected','Failed','Uncertain','NotReady'} else 'InProgress'
        db.execute('UPDATE batches SET status=? WHERE batch_id=?',(state,batch_id))
        return batch_dict(db,batch_id)
