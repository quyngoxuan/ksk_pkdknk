import json
import sys

import xlrd


def clean(value):
    return "" if value is None else str(value).strip()


def date_text(book, cell):
    if cell.ctype == xlrd.XL_CELL_DATE or isinstance(cell.value, float):
        value = xlrd.xldate_as_datetime(cell.value, book.datemode)
        return value.strftime("%d/%m/%Y")
    return clean(cell.value)


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: extract_hdc.py <source.xls>")
    book = xlrd.open_workbook(sys.argv[1])
    sheet = book.sheet_by_index(0)
    rows = []
    for index in range(2, sheet.nrows):
        cells = [sheet.cell(index, column) for column in range(sheet.ncols)]
        if not clean(cells[0].value) or not clean(cells[1].value):
            continue
        rows.append({
            "shs": clean(cells[0].value).removesuffix(".0"),
            "full_name": clean(cells[1].value),
            "gender": clean(cells[2].value),
            "date_of_birth": date_text(book, cells[3]),
            "phone": clean(cells[4].value),
            "identity_number": clean(cells[5].value),
            "identity_issue_date": date_text(book, cells[6]),
            "identity_issue_place": clean(cells[7].value),
            "ethnicity": clean(cells[8].value),
            "occupation": clean(cells[11].value),
            "workplace": clean(cells[12].value),
            "address_detail": clean(cells[13].value),
        })
    print(json.dumps(rows, ensure_ascii=False))


if __name__ == "__main__":
    main()
