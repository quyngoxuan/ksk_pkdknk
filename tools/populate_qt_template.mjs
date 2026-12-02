import { execFileSync } from "node:child_process";
import fs from "node:fs/promises";
import path from "node:path";
import { FileBlob, SpreadsheetFile } from "@oai/artifact-tool";

const root = "C:\\PKNK_KSK";
const folder = path.join(root, "DaiHocLamNghiep");
const sourcePath = path.join(folder, "DS KSK Cty TNHH Đại Việt.xlsx");
const templatePath = path.join(folder, "Mau_Excel_ThongTinHanhChinh_KSK_DaiViet.xlsx");
const pythonPath = path.join(root, "KSK_API", ".venv", "Scripts", "python.exe");

const reader = String.raw`
import json
from datetime import datetime
from pathlib import Path
from openpyxl import load_workbook

source = Path(r'''${sourcePath}''')
book = load_workbook(source, read_only=True, data_only=True)
sheet = book.worksheets[0]

def text(value):
    if value is None:
        return ""
    return str(value).strip()

def date(value):
    if isinstance(value, datetime):
        return value.strftime("%Y-%m-%d")
    value = text(value)
    if not value:
        return None
    for pattern in ("%d/%m/%Y", "%d/%m/%y"):
        try:
            return datetime.strptime(value, pattern).strftime("%Y-%m-%d")
        except ValueError:
            pass
    return None

def identifier(value):
    if isinstance(value, (int, float)):
        return str(int(value)).zfill(12)
    return text(value)

records = []
for row in sheet.iter_rows(min_row=2, values_only=True):
    if not row[0] or not text(row[1]):
        continue
    gender = text(row[2]).lower()
    records.append({
        "shs": str(row[0]),
        "full_name": text(row[1]).upper(),
        "gender": 1 if gender == "nam" else 2 if gender == "nữ" else None,
        "date_of_birth": date(row[5]),
        "phone": text(row[6]),
        "identity_number": identifier(row[7]),
        "ethnicity": text(row[8]),
        "occupation": text(row[9]),
        "workplace": text(row[10]),
    })

book.close()
print(json.dumps(records, ensure_ascii=False))
`;

const records = JSON.parse(execFileSync(pythonPath, ["-c", reader], {
  encoding: "utf8",
  env: { ...process.env, PYTHONIOENCODING: "utf-8" },
}));
if (records.length !== 34) throw new Error(`Expected 34 source records, found ${records.length}.`);

const workbook = await SpreadsheetFile.importXlsx(await FileBlob.load(templatePath));
const sheet = workbook.worksheets.getItem("ThongTinHanhChinh");
sheet.getRange("A2:S1000").clear({ applyTo: "contents" });
sheet.getRange("A2:A1000").format.numberFormat = "@";
sheet.getRange("E2:F1000").format.numberFormat = "@";

const values = records.map((record) => [
  record.shs,
  record.full_name,
  record.gender,
  record.date_of_birth ? new Date(`${record.date_of_birth}T00:00:00`) : null,
  record.phone,
  record.identity_number,
  null,
  null,
  null,
  record.ethnicity,
  null,
  null,
  null,
  null,
  null,
  record.address_detail,
  null,
  record.occupation,
  record.workplace,
]);
sheet.getRangeByIndexes(1, 0, values.length, 19).values = values;
sheet.getRange(`A2:A${values.length + 1}`).format.numberFormat = "@";
sheet.getRange(`E2:F${values.length + 1}`).format.numberFormat = "@";
sheet.getRange(`D2:D${values.length + 1}`).format.numberFormat = "dd/mm/yyyy";
sheet.getRange(`G2:G${values.length + 1}`).format.numberFormat = "dd/mm/yyyy";

await workbook.recalculate();
const check = await workbook.inspect({
  kind: "table",
  range: "ThongTinHanhChinh!A1:S35",
  include: "values,formulas",
  tableMaxRows: 35,
  tableMaxCols: 19,
});
console.log(check.ndjson);
const preview = await workbook.render({ sheetName: "ThongTinHanhChinh", range: "A1:S18", scale: 1.2 });
await fs.mkdir(path.join(root, ".artifact-work"), { recursive: true });
await fs.writeFile(path.join(root, ".artifact-work", "Mau_DaiViet_preview.png"), new Uint8Array(await preview.arrayBuffer()));
const output = await SpreadsheetFile.exportXlsx(workbook);
await output.save(templatePath);
await fs.access(templatePath);
console.log(JSON.stringify({ output: templatePath, records: values.length }));
