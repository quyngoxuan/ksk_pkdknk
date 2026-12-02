import fs from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { FileBlob, SpreadsheetFile } from "@oai/artifact-tool";

const sourcePath = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\DANH SÁCH KHÁM SỨC KHỎE MESH PHARMA.xls";
const templatePath = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\Mau_Excel_ThongTinHanhChinh_KSK_MESH.xlsx";
const extractorPath = "C:\\PKNK_KSK\\.tmp_artifact_mesh\\extract_mesh.py";
const pythonPath = "C:\\PKNK_KSK\\KSK_API\\.venv\\Scripts\\python.exe";

const records = JSON.parse(execFileSync(pythonPath, ["-X", "utf8", extractorPath, sourcePath], {
  encoding: "utf8",
}));

function clean(value) {
  return value === null || value === undefined ? "" : String(value).trim();
}

function parseDate(value) {
  const match = clean(value).match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
  if (!match) return null;
  return new Date(Date.UTC(Number(match[3]), Number(match[2]) - 1, Number(match[1])));
}

function gender(value) {
  const normalized = clean(value).toLocaleLowerCase("vi-VN");
  return normalized === "nam" ? 1 : normalized === "nữ" || normalized === "nu" ? 2 : null;
}

const workbook = await SpreadsheetFile.importXlsx(await FileBlob.load(templatePath));
const target = workbook.worksheets.getItem("ThongTinHanhChinh");
target.getRange("A2:S1000").clear({ applyTo: "contents" });

const values = records.map((record) => [
  record.shs || null,
  record.full_name || null,
  gender(record.gender),
  parseDate(record.date_of_birth),
  record.phone || null,
  record.identity_number || null,
  parseDate(record.identity_issue_date),
  record.identity_issue_place || null,
  clean(record.ethnicity).toLocaleLowerCase("vi-VN") === "kinh" ? "01" : null,
  record.ethnicity || null,
  null,
  null, null, null, null,
  record.address_detail || null,
  null,
  record.occupation || null,
  record.workplace || null,
]);
target.getRange(`A2:S${values.length + 1}`).values = values;
target.getRange(`D2:D${values.length + 1}`).format.numberFormat = "dd/mm/yyyy";
target.getRange(`G2:G${values.length + 1}`).format.numberFormat = "dd/mm/yyyy";

await workbook.recalculate();
const check = await workbook.inspect({
  kind: "table",
  range: `ThongTinHanhChinh!A1:S${values.length + 1}`,
  include: "values,formulas",
  tableMaxRows: values.length + 1,
  tableMaxCols: 19,
});
await fs.writeFile("verification_mesh.ndjson", check.ndjson, "utf8");
const preview = await workbook.render({
  sheetName: "ThongTinHanhChinh",
  range: `A1:S${values.length + 1}`,
  scale: 1,
  format: "png",
});
await fs.writeFile("preview_mesh.png", new Uint8Array(await preview.arrayBuffer()));
const output = await SpreadsheetFile.exportXlsx(workbook);
await output.save(templatePath);
console.log(JSON.stringify({ records: values.length, output: templatePath }));
