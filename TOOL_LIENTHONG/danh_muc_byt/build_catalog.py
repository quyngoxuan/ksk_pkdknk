"""Extract the common service and test/indicator codes from BYT decisions.

Run: python build_catalog.py
Requires: PyMuPDF (pip install pymupdf).
The PDFs in this directory are the source of truth. No local HIS codes are inferred.
"""

from __future__ import annotations

import csv
import re
import sqlite3
from collections import Counter
from pathlib import Path

import fitz


HERE = Path(__file__).resolve().parent
SERVICE_PDF = HERE / "QD_2010_2025.pdf"
INDICATOR_PDF = HERE / "QD_1227_2025.pdf"
SERVICE_RE = re.compile(r"\b(\d{2}\.\d{4}\.\d{4})(?:\s*_?\s*GT)?\b")
INDICATOR_RE = re.compile(r"1\d{6}")


def clean(value: object) -> str:
    return " ".join(str(value or "").replace("\xad", "").replace("\xa0", " ").split())


def service_rows() -> tuple[list[dict[str, str | int]], list[str]]:
    doc = fitz.open(SERVICE_PDF)
    output: dict[str, dict[str, str | int]] = {}
    conflicts: list[str] = []
    for page_no in range(3, len(doc)):
        page = doc[page_no]
        # The decision's other appendices also contain tables, but only the
        # service appendix has 9 columns, and its supplementary GT list 10.
        for table in page.find_tables().tables:
            if table.col_count not in (9, 10):
                continue
            cells = table.extract()
            for row in cells:
                code_col = 0 if table.col_count == 9 else 1
                raw_code = clean(row[code_col])
                match = SERVICE_RE.search(raw_code)
                if not match:
                    continue
                suffix = "_GT" if "GT" in raw_code.upper() else ""
                code = match.group(1) + suffix
                name_col = 3 if table.col_count == 9 else 4
                name = clean(row[name_col])
                if not name:
                    continue
                item: dict[str, str | int] = {
                    "ma_dich_vu": code,
                    "ten_dich_vu": name,
                    "chuong": clean(row[1 if table.col_count == 9 else 2]),
                    "ma_ky_thuat_tt23": clean(row[2 if table.col_count == 9 else 3]),
                    "phu_luc": "01" if table.col_count == 9 else "01_GT",
                    "trang_pdf": page_no + 1,
                }
                previous = output.get(code)
                if previous and previous["ten_dich_vu"] != name:
                    conflicts.append(f"{code}: {previous['ten_dich_vu']} <> {name}")
                else:
                    output.setdefault(code, item)
    return list(output.values()), conflicts


def indicator_name(words: list[tuple], start: float, stop: float, x_min: float, x_max: float) -> str:
    selected = [
        w for w in words
        if x_min <= w[0] < x_max and start - 1 <= w[1] < stop - 1
    ]
    # PyMuPDF's block/line order is more reliable than plain PDF text for
    # these tables, especially where the name wraps across several lines.
    selected.sort(key=lambda w: (w[5], w[6], w[7]))
    return clean(" ".join(w[4] for w in selected))


def indicator_rows() -> tuple[list[dict[str, str | int]], list[str]]:
    doc = fitz.open(INDICATOR_PDF)
    output: dict[str, dict[str, str | int]] = {}
    conflicts: list[str] = []
    sections = (
        (2, 223, 290, "01", "Huyết học - Truyền máu"),
        (224, 300, 240, "02", "Hóa sinh"),
        (301, 317, 270, "03", "Vi sinh"),
        (318, 335, 235, "04", "Giải phẫu bệnh"),
        (336, 506, 280, "05", "Điện quang"),
    )
    for first, last, name_end, appendix, group in sections:
        for page_no in range(first, last + 1):
            page = doc[page_no]
            words = page.get_text("words")
            codes = [w for w in words if INDICATOR_RE.fullmatch(w[4]) and w[0] < 130]
            codes.sort(key=lambda w: w[1])
            for index, word in enumerate(codes):
                code = word[4]
                y_end = codes[index + 1][1] if index + 1 < len(codes) else page.rect.height - 12
                name = indicator_name(words, word[1], y_end, word[2] + 1, name_end)
                # A narrow gap on some PDF pages causes the first word of the
                # adjacent TT23 column to enter the name clip.
                name = re.sub(r"\s+(?:BS_)?\d{1,2}\.\d+$", "", name)
                if not name:
                    name = "[Tên trống trong phụ lục; xem trang PDF]"
                item: dict[str, str | int] = {
                    "ma_chi_so": code,
                    "ten_chi_so": name,
                    "nhom": group,
                    "phu_luc": appendix,
                    "trang_pdf": page_no + 1,
                }
                previous = output.get(code)
                if previous and previous["ten_chi_so"] != name:
                    conflicts.append(f"{code}: {previous['ten_chi_so']} <> {name}")
                else:
                    output.setdefault(code, item)
    return list(output.values()), conflicts


def write_csv(name: str, records: list[dict[str, str | int]]) -> None:
    with (HERE / name).open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(records[0]))
        writer.writeheader()
        writer.writerows(records)


def main() -> None:
    services, service_conflicts = service_rows()
    indicators, indicator_conflicts = indicator_rows()
    if not services or not indicators:
        raise RuntimeError("No catalog records extracted")
    services.sort(key=lambda row: str(row["ma_dich_vu"]))
    indicators.sort(key=lambda row: str(row["ma_chi_so"]))
    write_csv("ma_dich_vu_byt.csv", services)
    write_csv("ma_chi_so_byt.csv", indicators)
    db = HERE / "danh_muc_byt.sqlite"
    db.unlink(missing_ok=True)
    with sqlite3.connect(db) as connection:
        connection.execute("""CREATE TABLE ma_dich_vu_byt (
            ma_dich_vu TEXT PRIMARY KEY,
            ten_dich_vu TEXT NOT NULL,
            chuong TEXT,
            ma_ky_thuat_tt23 TEXT,
            phu_luc TEXT NOT NULL,
            trang_pdf INTEGER NOT NULL
        )""")
        connection.execute("""CREATE TABLE ma_chi_so_byt (
            ma_chi_so TEXT PRIMARY KEY,
            ten_chi_so TEXT NOT NULL,
            nhom TEXT NOT NULL,
            phu_luc TEXT NOT NULL,
            trang_pdf INTEGER NOT NULL
        )""")
        connection.executemany("INSERT INTO ma_dich_vu_byt VALUES (:ma_dich_vu,:ten_dich_vu,:chuong,:ma_ky_thuat_tt23,:phu_luc,:trang_pdf)", services)
        connection.executemany("INSERT INTO ma_chi_so_byt VALUES (:ma_chi_so,:ten_chi_so,:nhom,:phu_luc,:trang_pdf)", indicators)
    report = [
        f"Service rows: {len(services)}",
        f"Service appendices: {dict(Counter(row['phu_luc'] for row in services))}",
        f"Indicator rows: {len(indicators)}",
        f"Indicator appendices: {dict(Counter(row['phu_luc'] for row in indicators))}",
        f"Indicator codes with a blank official name: {sum(str(row['ten_chi_so']).startswith('[Tên trống') for row in indicators)}",
        f"Service conflicts: {len(service_conflicts)}",
        f"Indicator conflicts: {len(indicator_conflicts)}",
        "",
        *service_conflicts[:100],
        *indicator_conflicts[:100],
    ]
    (HERE / "extraction_report.txt").write_text("\n".join(report) + "\n", encoding="utf-8")
    print("\n".join(report[:7]))


if __name__ == "__main__":
    main()
