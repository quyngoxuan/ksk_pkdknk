import fs from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { FileBlob, SpreadsheetFile } from "@oai/artifact-tool";

const sourcePath = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\DS_UDIC.xls";
const outputPath = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\Mau_Excel_ThongTinHanhChinh_KSK_UDIC.xlsx";
const extractorPath = "C:\\PKNK_KSK\\.tmp_artifact_udic\\extract_udic.py";
const pythonPath = "C:\\PKNK_KSK\\KSK_API\\.venv\\Scripts\\python.exe";
const records = JSON.parse(execFileSync(pythonPath, ["-X", "utf8", extractorPath, sourcePath], { encoding: "utf8" }));

const clean = (value) => value === null || value === undefined ? "" : String(value).trim();
const toDate = (value) => {
  const match = clean(value).match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
  return match ? new Date(Date.UTC(Number(match[3]), Number(match[2]) - 1, Number(match[1]))) : null;
};
const gender = (value) => {
  const normalized = clean(value).toLocaleLowerCase("vi-VN");
  return !normalized ? null : normalized.startsWith("nam") ? 1 : 2;
};

const workbook = await SpreadsheetFile.importXlsx(await FileBlob.load(outputPath));
const sheet = workbook.worksheets.getItem("ThongTinHanhChinh");
sheet.getRange("A2:S1000").clear({ applyTo: "contents" });
const values = records.map((record) => [
  record.shs || null, record.full_name || null, gender(record.gender), toDate(record.date_of_birth),
  record.phone || null, record.identity_number || null, toDate(record.identity_issue_date), record.identity_issue_place || null,
  clean(record.ethnicity).toLocaleLowerCase("vi-VN") === "kinh" ? "01" : null, record.ethnicity || null,
  null, null, null, null, null, record.address_detail || null, null, record.occupation || null, record.workplace || null,
]);
sheet.getRange(`A2:S${values.length + 1}`).values = values;
sheet.getRange(`D2:D${values.length + 1}`).format.numberFormat = "dd/mm/yyyy";
sheet.getRange(`G2:G${values.length + 1}`).format.numberFormat = "dd/mm/yyyy";
await workbook.recalculate();
const check = await workbook.inspect({ kind: "table", range: `ThongTinHanhChinh!A1:S${values.length + 1}`, include: "values,formulas", tableMaxRows: values.length + 1, tableMaxCols: 19 });
await fs.writeFile("verification_udic.ndjson", check.ndjson, "utf8");
const errors = await workbook.inspect({ kind: "match", searchTerm: "#REF!|#DIV/0!|#VALUE!|#NAME\\?|#N/A|#NUM!|#NULL!|#SPILL!|#CALC!", options: { useRegex: true, maxResults: 50 }, summary: "Formula error scan" });
await fs.writeFile("formula_errors_udic.ndjson", errors.ndjson, "utf8");
const preview = await workbook.render({ sheetName: "ThongTinHanhChinh", range: `A1:S${values.length + 1}`, scale: 1, format: "png" });
await fs.writeFile("preview_udic.png", new Uint8Array(await preview.arrayBuffer()));
const output = await SpreadsheetFile.exportXlsx(workbook);
await output.save(outputPath);
console.log(JSON.stringify({ records: values.length, output: outputPath }));
