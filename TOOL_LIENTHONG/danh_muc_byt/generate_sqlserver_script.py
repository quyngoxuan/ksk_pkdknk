"""Create a standalone, rerunnable T-SQL import from the two verified CSVs.

Run `python generate_sqlserver_script.py` after changing either CSV. The
generated .sql file is for SQL Server Management Studio or sqlcmd (GO batches).
"""

from __future__ import annotations

import csv
from pathlib import Path


HERE = Path(__file__).resolve().parent
OUTPUT = HERE / "tao_bang_va_nap_ma_byt_PKNK_KSK.sql"
BATCH_SIZE = 500  # SQL Server supports at most 1,000 VALUES rows per INSERT.


def read_rows(filename: str, columns: tuple[str, ...]) -> list[dict[str, str]]:
    with (HERE / filename).open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    if not rows or any(any(not row.get(column) for column in columns[:2]) for row in rows):
        raise ValueError(f"Missing code/name in {filename}")
    codes = [row[columns[0]] for row in rows]
    if len(codes) != len(set(codes)):
        raise ValueError(f"Duplicate codes in {filename}")
    return rows


def sql_text(value: str) -> str:
    return "N'" + value.replace("'", "''") + "'"


def insert_batches(table: str, rows: list[dict[str, str]], columns: tuple[str, ...]) -> list[str]:
    output: list[str] = []
    for offset in range(0, len(rows), BATCH_SIZE):
        output.append(f"INSERT INTO {table} ({', '.join(columns)}) VALUES")
        batch = rows[offset : offset + BATCH_SIZE]
        values = []
        for row in batch:
            cells = [str(int(row[col])) if col == "trang_pdf" else sql_text(row[col]) for col in columns]
            values.append("    (" + ", ".join(cells) + ")")
        output.append(",\n".join(values) + ";")
    return output


def main() -> None:
    services = read_rows(
        "ma_dich_vu_byt.csv",
        ("ma_dich_vu", "ten_dich_vu", "chuong", "ma_ky_thuat_tt23", "phu_luc", "trang_pdf"),
    )
    indicators = read_rows(
        "ma_chi_so_byt.csv",
        ("ma_chi_so", "ten_chi_so", "nhom", "phu_luc", "trang_pdf"),
    )
    parts = [
        "-- Danh muc ma dung chung BYT: QD 2010/QD-BYT va QD 1227/QD-BYT (dot 1).",
        "-- Chay trong SSMS/sqlcmd tren SQL Server cua KSK_API. Co the chay lai.",
        "-- Trich xuat tu PDF; khong chua tai khoan, mat khau hay du lieu benh nhan.",
        "USE [PKNK_KSK];",
        "GO",
        "SET NOCOUNT ON;",
        "SET XACT_ABORT ON;",
        "GO",
        "IF OBJECT_ID(N'dbo.ma_dich_vu_byt', N'U') IS NULL",
        "BEGIN",
        "  CREATE TABLE dbo.ma_dich_vu_byt (",
        "    ma_dich_vu NVARCHAR(32) NOT NULL PRIMARY KEY,",
        "    ten_dich_vu NVARCHAR(400) NOT NULL,",
        "    chuong NVARCHAR(200) NULL,",
        "    ma_ky_thuat_tt23 NVARCHAR(50) NULL,",
        "    phu_luc NVARCHAR(10) NOT NULL,",
        "    trang_pdf INT NOT NULL",
        "  );",
        "END;",
        "IF OBJECT_ID(N'dbo.ma_chi_so_byt', N'U') IS NULL",
        "BEGIN",
        "  CREATE TABLE dbo.ma_chi_so_byt (",
        "    ma_chi_so NVARCHAR(16) NOT NULL PRIMARY KEY,",
        "    ten_chi_so NVARCHAR(400) NOT NULL,",
        "    nhom NVARCHAR(100) NOT NULL,",
        "    phu_luc NVARCHAR(10) NOT NULL,",
        "    trang_pdf INT NOT NULL",
        "  );",
        "END;",
        "GO",
        "BEGIN TRY",
        "  BEGIN TRANSACTION;",
        "  CREATE TABLE #services (",
        "    ma_dich_vu NVARCHAR(32) NOT NULL PRIMARY KEY,",
        "    ten_dich_vu NVARCHAR(400) NOT NULL,",
        "    chuong NVARCHAR(200) NULL,",
        "    ma_ky_thuat_tt23 NVARCHAR(50) NULL,",
        "    phu_luc NVARCHAR(10) NOT NULL,",
        "    trang_pdf INT NOT NULL",
        "  );",
        "  CREATE TABLE #indicators (",
        "    ma_chi_so NVARCHAR(16) NOT NULL PRIMARY KEY,",
        "    ten_chi_so NVARCHAR(400) NOT NULL,",
        "    nhom NVARCHAR(100) NOT NULL,",
        "    phu_luc NVARCHAR(10) NOT NULL,",
        "    trang_pdf INT NOT NULL",
        "  );",
    ]
    parts += insert_batches(
        "#services", services,
        ("ma_dich_vu", "ten_dich_vu", "chuong", "ma_ky_thuat_tt23", "phu_luc", "trang_pdf"),
    )
    parts += insert_batches(
        "#indicators", indicators,
        ("ma_chi_so", "ten_chi_so", "nhom", "phu_luc", "trang_pdf"),
    )
    parts += [
        "  UPDATE target SET ten_dich_vu=source.ten_dich_vu, chuong=source.chuong,",
        "    ma_ky_thuat_tt23=source.ma_ky_thuat_tt23, phu_luc=source.phu_luc,",
        "    trang_pdf=source.trang_pdf",
        "  FROM dbo.ma_dich_vu_byt AS target",
        "  JOIN #services AS source ON source.ma_dich_vu=target.ma_dich_vu;",
        "  INSERT INTO dbo.ma_dich_vu_byt",
        "    (ma_dich_vu, ten_dich_vu, chuong, ma_ky_thuat_tt23, phu_luc, trang_pdf)",
        "  SELECT source.ma_dich_vu, source.ten_dich_vu, source.chuong,",
        "    source.ma_ky_thuat_tt23, source.phu_luc, source.trang_pdf",
        "  FROM #services AS source",
        "  WHERE NOT EXISTS (SELECT 1 FROM dbo.ma_dich_vu_byt AS target",
        "                    WHERE target.ma_dich_vu=source.ma_dich_vu);",
        "  UPDATE target SET ten_chi_so=source.ten_chi_so, nhom=source.nhom,",
        "    phu_luc=source.phu_luc, trang_pdf=source.trang_pdf",
        "  FROM dbo.ma_chi_so_byt AS target",
        "  JOIN #indicators AS source ON source.ma_chi_so=target.ma_chi_so;",
        "  INSERT INTO dbo.ma_chi_so_byt",
        "    (ma_chi_so, ten_chi_so, nhom, phu_luc, trang_pdf)",
        "  SELECT source.ma_chi_so, source.ten_chi_so, source.nhom,",
        "    source.phu_luc, source.trang_pdf",
        "  FROM #indicators AS source",
        "  WHERE NOT EXISTS (SELECT 1 FROM dbo.ma_chi_so_byt AS target",
        "                    WHERE target.ma_chi_so=source.ma_chi_so);",
        "  COMMIT TRANSACTION;",
        "END TRY",
        "BEGIN CATCH",
        "  IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;",
        "  THROW;",
        "END CATCH;",
        "SELECT N'ma_dich_vu_byt' AS bang, COUNT(*) AS so_dong FROM dbo.ma_dich_vu_byt",
        "UNION ALL",
        "SELECT N'ma_chi_so_byt', COUNT(*) FROM dbo.ma_chi_so_byt;",
        "GO",
    ]
    OUTPUT.write_text("\n".join(parts) + "\n", encoding="utf-8-sig")
    print(f"Created {OUTPUT.name}: {len(services)} services, {len(indicators)} indicators")


if __name__ == "__main__":
    main()
