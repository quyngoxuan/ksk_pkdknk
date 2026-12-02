"""Import the healthcare-content CSV into dbo.HealthcareContentGroups.

Usage: python import_healthcare_content_groups.py ..\\THAMKHAO\\healthcare_content_202610141046.csv
Run deploy_healthcare_content_groups.sql first.
"""
from __future__ import annotations

import csv
import sys
from datetime import datetime
from pathlib import Path

from app.database import SessionLocal, engine
from app.models import HealthcareContentGroup


def number(value: str | None) -> int | None:
    return int(value) if value and value.strip().isdigit() else None


def main() -> None:
    if len(sys.argv) != 2:
        raise SystemExit("Usage: python import_healthcare_content_groups.py <healthcare_content.csv>")
    path = Path(sys.argv[1]).resolve()
    if not path.is_file():
        raise SystemExit(f"CSV not found: {path}")

    with path.open("r", encoding="utf-8-sig", newline="") as source:
        rows = list(csv.DictReader(source))
    if not rows:
        raise SystemExit("CSV has no data rows.")

    records = []
    for row in rows:
        code, name = (row.get("code") or "").strip(), (row.get("name") or "").strip()
        if not code or not name:
            raise SystemExit(f"Invalid row content_id={row.get('content_id')}: code and name are required.")
        records.append({
            "legacy_content_id": number(row.get("content_id")), "code": code, "name": name,
            "note": (row.get("note") or "").strip() or None,
            "is_active": (row.get("status") or "1").strip() == "1",
            "is_deleted": (row.get("deleted") or "0").strip() == "1",
            "sort_order": number(row.get("order_number")) or 0,
            "illnesses_id": number(row.get("illnesses_id")), "illness_id": number(row.get("illness_id")),
            "test_id": number(row.get("test_id")), "created_at": datetime.now(),
            "parent_legacy_id": number(row.get("parent_id")),
        })

    HealthcareContentGroup.__table__.create(engine, checkfirst=True)
    db = SessionLocal()
    try:
        db.query(HealthcareContentGroup).delete(synchronize_session=False)
        imported = []
        for record in records:
            item = HealthcareContentGroup(**{
                key: value for key, value in record.items() if key != "parent_legacy_id"
            })
            db.add(item)
            imported.append((item, record["parent_legacy_id"]))
        db.flush()
        ids = {item.legacy_content_id: item.content_group_id for item, _ in imported}
        for item, parent_legacy_id in imported:
            item.parent_id = ids.get(parent_legacy_id)
        db.commit()
    except Exception:
        db.rollback()
        raise
    finally:
        db.close()
    print(f"Imported {len(records)} healthcare content groups from {path.name}")


if __name__ == "__main__":
    main()
