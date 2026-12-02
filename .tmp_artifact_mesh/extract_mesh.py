import json
import sys
from datetime import datetime, timezone

import xlrd


def clean(value):
    return "" if value is None else str(value).strip()


def date_text(book, cell):
    if cell.ctype == xlrd.XL_CELL_DATE:
        value = xlrd.xldate_as_datetime(cell.value, book.datemode)
        return value.strftime("%d/%m/%Y")
    if isinstance(cell.value, float) and cell.value.is_integer():
        return str(int(cell.value))
    return clean(cell.value)


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: extract_mesh.py <source.xls>")
    book = xlrd.open_workbook(sys.argv[1])
    sheet = book.sheet_by_name("DS KHÁM")
    rows = []
    for index in range(2, sheet.nrows):
        values = [sheet.cell(index, column) for column in range(sheet.ncols)]
        if not clean(values[0].value) or not clean(values[1].value):
            continue
        rows.append({
            "shs": clean(values[0].value).removesuffix(".0"),
            "full_name": clean(values[1].value),
            "gender": clean(values[2].value),
            "date_of_birth": date_text(book, values[3]),
            "phone": clean(values[4].value),
            "identity_number": clean(values[5].value),
            "identity_issue_date": date_text(book, values[6]),
            "identity_issue_place": clean(values[7].value),
            "ethnicity": clean(values[8].value),
            "occupation": clean(values[11].value),
            "workplace": clean(values[12].value),
            "address_detail": clean(values[13].value),
        })
    print(json.dumps(rows, ensure_ascii=False))


if __name__ == "__main__":
    main()
