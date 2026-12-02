import fs from "node:fs/promises";
import { FileBlob, SpreadsheetFile } from "@oai/artifact-tool";

const sourcePath = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\DS KHÁM SỨC KHỎE AUROPHARM.xlsx";
const templatePath = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\Mau_Excel_ThongTinHanhChinh_KSK_auro.xlsx";

function clean(value) {
  return value === null || value === undefined ? "" : String(value).trim();
}

function dateValue(value) {
  if (value instanceof Date && !Number.isNaN(value.getTime())) return value;
  if (typeof value === "number" && Number.isFinite(value)) {
    return new Date(Date.UTC(1899, 11, 30) + Math.round(value * 86400000));
  }
  const isoMatch = clean(value).match(/^(\d{4})-(\d{1,2})-(\d{1,2})(?:T.*)?$/);
  if (isoMatch) {
    return new Date(Date.UTC(Number(isoMatch[1]), Number(isoMatch[2]) - 1, Number(isoMatch[3])));
  }
  const match = clean(value).match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
  if (!match) return null;
  return new Date(Date.UTC(Number(match[3]), Number(match[2]) - 1, Number(match[1])));
}

function gender(value) {
  const normalized = clean(value).toLocaleLowerCase("vi-VN");
  if (normalized === "nam") return 1;
  if (normalized === "nữ" || normalized === "nu") return 2;
  return null;
}

function ethnicityCode(value) {
  return clean(value).toLocaleLowerCase("vi-VN") === "kinh" ? "01" : null;
}

const sourceBook = await SpreadsheetFile.importXlsx(await FileBlob.load(sourcePath));
const sourceSheet = sourceBook.worksheets.getItem("DS KHÁM");
const sourceRows = sourceSheet.getRange("A3:P42").values
  .filter((row) => clean(row[0]) && clean(row[1]));

const workbook = await SpreadsheetFile.importXlsx(await FileBlob.load(templatePath));
const target = workbook.worksheets.getItem("ThongTinHanhChinh");
target.getRange("A2:S1000").clear({ applyTo: "contents" });

const records = sourceRows.map((row) => [
  clean(row[0]) || null,             // SHS / STT
  clean(row[1]) || null,             // Họ và tên
  gender(row[2]),                    // Giới tính
  dateValue(row[3]),                 // Ngày sinh
  clean(row[4]) || null,             // Điện thoại
  clean(row[5]) || null,             // CCCD
  dateValue(row[6]),                 // Ngày cấp CCCD
  clean(row[7]) || null,             // Nơi cấp
  ethnicityCode(row[8]),             // Mã dân tộc
  clean(row[8]) || null,             // Dân tộc
  clean(row[10]) || null,            // Nhóm máu
  null, null, null, null,            // Tỉnh/Phường và mã hành chính không có trong nguồn
  clean(row[13]) || null,            // Số nhà/Thôn/Xóm (địa chỉ nguồn)
  null,                              // Mã nghề nghiệp không có trong nguồn
  clean(row[11]) || null,            // Nghề nghiệp
  clean(row[12]) || null,            // Nơi làm việc, học tập
]);

target.getRange(`A2:S${records.length + 1}`).values = records;
target.getRange(`D2:D${records.length + 1}`).format.numberFormat = "dd/mm/yyyy";
target.getRange(`G2:G${records.length + 1}`).format.numberFormat = "dd/mm/yyyy";

await workbook.recalculate();
const check = await workbook.inspect({
  kind: "table",
  range: `ThongTinHanhChinh!A1:S${records.length + 1}`,
  include: "values,formulas",
  tableMaxRows: records.length + 1,
  tableMaxCols: 19,
});
await fs.writeFile("verification_auro.ndjson", check.ndjson, "utf8");
const preview = await workbook.render({
  sheetName: "ThongTinHanhChinh",
  range: `A1:S${Math.min(records.length + 1, 12)}`,
  scale: 1,
  format: "png",
});
await fs.writeFile("preview_auro.png", new Uint8Array(await preview.arrayBuffer()));
const output = await SpreadsheetFile.exportXlsx(workbook);
await output.save(templatePath);
console.log(JSON.stringify({ records: records.length, output: templatePath }));
