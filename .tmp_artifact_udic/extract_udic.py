import json
import sys

import xlrd


def clean(value):
    return "" if value is None else str(value).strip()


def as_date(book, cell):
    if cell.ctype == xlrd.XL_CELL_DATE or isinstance(cell.value, float):
        return xlrd.xldate_as_datetime(cell.value, book.datemode).strftime("%d/%m/%Y")
    return clean(cell.value)


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: extract_udic.py <source.xls>")
    book = xlrd.open_workbook(sys.argv[1])
    sheet = book.sheet_by_index(0)
    records = []
    for row in range(2, sheet.nrows):
        cells = [sheet.cell(row, col) for col in range(sheet.ncols)]
        if not clean(cells[0].value) or not clean(cells[1].value):
            continue
        records.append({
            "shs": clean(cells[0].value).removesuffix(".0"),
            "full_name": clean(cells[1].value),
            "gender": clean(cells[2].value),
            "date_of_birth": as_date(book, cells[3]),
            "phone": clean(cells[4].value),
            "identity_number": clean(cells[5].value),
            "identity_issue_date": as_date(book, cells[6]),
            "identity_issue_place": clean(cells[7].value),
            "ethnicity": clean(cells[8].value),
            "occupation": clean(cells[11].value),
            "workplace": clean(cells[12].value),
            "address_detail": clean(cells[13].value),
        })
    print(json.dumps(records, ensure_ascii=False))


if __name__ == "__main__":
    main()
