import fs from "node:fs/promises";
import { FileBlob, SpreadsheetFile } from "@oai/artifact-tool";

const path = "C:\\PKNK_KSK\\DaiHocLamNghiep\\1710\\Mau_Excel_ThongTinHanhChinh_KSK_UDIC.xlsx";
const workbook = await SpreadsheetFile.importXlsx(await FileBlob.load(path));
const preview = await workbook.render({ sheetName: "ThongTinHanhChinh", range: "A1:S5", scale: 1, format: "png" });
await fs.writeFile("template_before.png", new Uint8Array(await preview.arrayBuffer()));
const check = await workbook.inspect({ kind: "table", range: "ThongTinHanhChinh!A1:S5", include: "values,formulas", tableMaxRows: 5, tableMaxCols: 19 });
await fs.writeFile("template_before.ndjson", check.ndjson, "utf8");
