import fs from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { FileBlob, SpreadsheetFile } from "@oai/artifact-tool";

const sourcePath = "C:\\PKNK_KSK\\NhapKetQua\\Bang tong hop kham584 (1).xls";
const templatePath = "C:\\PKNK_KSK\\NhapKetQua\\TemplateImport_584.xlsx";

const sourceReader = String.raw`
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$source = '${sourcePath.replace(/'/g, "''")}';
$connection = [System.Data.OleDb.OleDbConnection]::new("Provider=Microsoft.ACE.OLEDB.12.0;Data Source=$source;Extended Properties='Excel 8.0;HDR=NO;IMEX=1';")
$connection.Open()
$command = $connection.CreateCommand(); $command.CommandText = 'SELECT * FROM [BANGTONGHOPKHAM$]'
$adapter = [System.Data.OleDb.OleDbDataAdapter]::new($command); $table = [System.Data.DataTable]::new(); [void]$adapter.Fill($table)
$connection.Close()
$records = @()
foreach ($row in ($table.Rows | Select-Object -Skip 6)) {
  $shs = ([string]$row.ItemArray[1]).Trim()
  if ($shs -match '^\d+$') {
    $records += [PSCustomObject]@{ shs = $shs; name = ([string]$row.ItemArray[2]).Trim(); cells = @($row.ItemArray) }
  }
}
$records | ConvertTo-Json -Depth 4 -Compress
`;

const sourceRecords = JSON.parse(execFileSync(
  "powershell.exe",
  ["-NoProfile", "-Command", sourceReader],
  { encoding: "utf8", maxBuffer: 8 * 1024 * 1024 },
));
const records = Array.isArray(sourceRecords) ? sourceRecords : [sourceRecords];
const sourceByShs = new Map(records.map(item => [String(item.shs).trim(), item]));

function clean(value) {
  if (value === null || value === undefined) return "";
  return String(value).trim();
}

function setIf(sheet, rowIndex, colIndex, value) {
  const cleaned = clean(value);
  if (cleaned) sheet.getCell(rowIndex, colIndex).values = [[cleaned]];
}

function romanClassification(value) {
  const text = clean(value).toUpperCase();
  const match = text.match(/LOẠI\s*(I{1,3}|IV|V|[1-5])/u);
  if (!match) return "";
  return ({ I: "1", II: "2", III: "3", IV: "4", V: "5" })[match[1]] || match[1];
}

function combine(parts) {
  return parts
    .map(([label, value]) => [label, clean(value)])
    .filter(([, value]) => value && value.toUpperCase() !== "BT")
    .map(([label, value]) => `${label}: ${value}`)
    .join("; ");
}

const input = await FileBlob.load(templatePath);
const workbook = await SpreadsheetFile.importXlsx(input);
const sheet = workbook.worksheets.getItem("ImportSKS");
const dataRows = sheet.getRange("A5:DI22").values;
let matched = 0;
const missing = [];

for (let offset = 0; offset < dataRows.length; offset += 1) {
  const row = dataRows[offset];
  const rowIndex = 4 + offset;
  const shs = clean(row[3]);
  const fullName = clean(row[4]);
  if (!shs || !fullName) continue;
  const source = sourceByShs.get(shs);
  if (!source) {
    missing.push(`SHS ${shs} — ${fullName}`);
    continue;
  }
  if (clean(source.name).toLocaleUpperCase("vi-VN") !== fullName.toLocaleUpperCase("vi-VN")) {
    throw new Error(`Họ tên không khớp ở SHS ${shs}: template=${fullName}; nguồn=${source.name}`);
  }

  const c = source.cells;
  // Source columns: height, weight, BMI, blood pressure.
  setIf(sheet, rowIndex, 52, c[5]);
  setIf(sheet, rowIndex, 53, c[6]);
  setIf(sheet, rowIndex, 54, c[7]);
  setIf(sheet, rowIndex, 56, c[8]);

  // Clinical examination and the corresponding detailed fields.
  setIf(sheet, rowIndex, 58, c[9]);
  setIf(sheet, rowIndex, 68, c[32]);
  setIf(sheet, rowIndex, 69, c[12]);
  setIf(sheet, rowIndex, 70, c[13]);
  setIf(sheet, rowIndex, 71, c[14]);
  setIf(sheet, rowIndex, 86, `${clean(c[10])}${clean(c[10]) && clean(c[11]) ? " / " : ""}${clean(c[11])}`);
  setIf(sheet, rowIndex, 88, c[12]);
  setIf(sheet, rowIndex, 91, c[13]);
  setIf(sheet, rowIndex, 94, c[14]);

  // Paraclinical results. The source does not provide a confirmed date, so
  // ExamDate and ConclusionDate are deliberately preserved/left blank.
  setIf(sheet, rowIndex, 95, c[19]);
  setIf(sheet, rowIndex, 97, c[21]);
  setIf(sheet, rowIndex, 98, c[30]);
  setIf(sheet, rowIndex, 99, c[29]);
  setIf(sheet, rowIndex, 100, c[26]);
  setIf(sheet, rowIndex, 101, c[27]);
  setIf(sheet, rowIndex, 102, c[20]);
  setIf(sheet, rowIndex, 104, c[18]);
  setIf(sheet, rowIndex, 105, combine([
    ["Siêu âm ổ bụng", c[15]],
    ["Siêu âm tuyến giáp", c[16]],
    ["Siêu âm tuyến vú", c[17]],
  ]));
  setIf(sheet, rowIndex, 96, combine([
    ["Cholesterol", c[22]], ["Triglycerid", c[23]], ["HDL", c[24]],
    ["LDL", c[25]], ["GGT", c[28]], ["Acid uric", c[31]],
  ]));

  // Conclusion from the source's recommendation and health classification.
  setIf(sheet, rowIndex, 107, c[36]);
  setIf(sheet, rowIndex, 108, romanClassification(c[35]));
  matched += 1;
}

if (matched !== records.length || missing.length) {
  throw new Error(`Không khớp đầy đủ hồ sơ. Khớp=${matched}; nguồn=${records.length}; thiếu=${missing.join(" | ")}`);
}

await workbook.recalculate();
const verification = await workbook.inspect({
  kind: "table",
  range: "ImportSKS!A4:DI7",
  include: "values,formulas",
  tableMaxRows: 4,
  tableMaxCols: 113,
});
await fs.writeFile("verification_584.ndjson", verification.ndjson, "utf8");
const preview = await workbook.render({ sheetName: "ImportSKS", range: "AZ3:DI7", scale: 1, format: "png" });
await fs.writeFile("preview_584.png", new Uint8Array(await preview.arrayBuffer()));
const output = await SpreadsheetFile.exportXlsx(workbook);
await output.save(templatePath);
console.log(JSON.stringify({ matched, output: templatePath }));
