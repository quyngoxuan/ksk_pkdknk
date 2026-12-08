"""Import the two BYT code catalogs into an existing SQL Server database.

Set BYT_SQLSERVER_CONNECTION_STRING to a pyodbc connection string, then run
`python import_sqlserver.py`. This script does not log the connection string.
It creates exactly two dbo tables and updates/inserts catalog rows atomically.
"""

from __future__ import annotations

import csv
import os
from pathlib import Path

import pyodbc


HERE = Path(__file__).resolve().parent


def read_csv(name: str, fields: tuple[str, ...]) -> list[tuple]:
    with (HERE / name).open(encoding="utf-8-sig", newline="") as stream:
        return [tuple(row[field] for field in fields) for row in csv.DictReader(stream)]


def main(connection_string: str | None = None) -> None:
    connection_string = connection_string or os.environ.get("BYT_SQLSERVER_CONNECTION_STRING")
    if not connection_string:
        raise SystemExit("Set BYT_SQLSERVER_CONNECTION_STRING before importing")
    services = read_csv(
        "ma_dich_vu_byt.csv",
        ("ma_dich_vu", "ten_dich_vu", "chuong", "ma_ky_thuat_tt23", "phu_luc", "trang_pdf"),
    )
    indicators = read_csv(
        "ma_chi_so_byt.csv",
        ("ma_chi_so", "ten_chi_so", "nhom", "phu_luc", "trang_pdf"),
    )
    with pyodbc.connect(connection_string, autocommit=False, timeout=8) as db:
        cur = db.cursor()
        cur.execute("""
            IF OBJECT_ID(N'dbo.ma_dich_vu_byt', N'U') IS NULL
            CREATE TABLE dbo.ma_dich_vu_byt (
                ma_dich_vu NVARCHAR(32) NOT NULL PRIMARY KEY,
                ten_dich_vu NVARCHAR(MAX) NOT NULL,
                chuong NVARCHAR(200) NULL,
                ma_ky_thuat_tt23 NVARCHAR(50) NULL,
                phu_luc NVARCHAR(10) NOT NULL,
                trang_pdf INT NOT NULL
            )
        """)
        cur.execute("""
            IF OBJECT_ID(N'dbo.ma_chi_so_byt', N'U') IS NULL
            CREATE TABLE dbo.ma_chi_so_byt (
                ma_chi_so NVARCHAR(16) NOT NULL PRIMARY KEY,
                ten_chi_so NVARCHAR(MAX) NOT NULL,
                nhom NVARCHAR(100) NOT NULL,
                phu_luc NVARCHAR(10) NOT NULL,
                trang_pdf INT NOT NULL
            )
        """)
        cur.execute("""
            CREATE TABLE #services (
                ma_dich_vu NVARCHAR(32) PRIMARY KEY, ten_dich_vu NVARCHAR(MAX),
                chuong NVARCHAR(200), ma_ky_thuat_tt23 NVARCHAR(50),
                phu_luc NVARCHAR(10), trang_pdf INT
            )
        """)
        cur.execute("""
            CREATE TABLE #indicators (
                ma_chi_so NVARCHAR(16) PRIMARY KEY, ten_chi_so NVARCHAR(MAX),
                nhom NVARCHAR(100), phu_luc NVARCHAR(10), trang_pdf INT
            )
        """)
        cur.executemany("INSERT INTO #services VALUES (?,?,?,?,?,?)", services)
        cur.executemany("INSERT INTO #indicators VALUES (?,?,?,?,?)", indicators)
        cur.execute("""
            UPDATE target SET ten_dich_vu=source.ten_dich_vu, chuong=source.chuong,
                ma_ky_thuat_tt23=source.ma_ky_thuat_tt23,
                phu_luc=source.phu_luc, trang_pdf=source.trang_pdf
            FROM dbo.ma_dich_vu_byt AS target
            JOIN #services AS source ON source.ma_dich_vu=target.ma_dich_vu
        """)
        cur.execute("""
            INSERT INTO dbo.ma_dich_vu_byt
                (ma_dich_vu,ten_dich_vu,chuong,ma_ky_thuat_tt23,phu_luc,trang_pdf)
            SELECT source.ma_dich_vu,source.ten_dich_vu,source.chuong,
                source.ma_ky_thuat_tt23,source.phu_luc,source.trang_pdf
            FROM #services AS source
            WHERE NOT EXISTS (SELECT 1 FROM dbo.ma_dich_vu_byt AS target
                              WHERE target.ma_dich_vu=source.ma_dich_vu)
        """)
        cur.execute("""
            UPDATE target SET ten_chi_so=source.ten_chi_so, nhom=source.nhom,
                phu_luc=source.phu_luc, trang_pdf=source.trang_pdf
            FROM dbo.ma_chi_so_byt AS target
            JOIN #indicators AS source ON source.ma_chi_so=target.ma_chi_so
        """)
        cur.execute("""
            INSERT INTO dbo.ma_chi_so_byt (ma_chi_so,ten_chi_so,nhom,phu_luc,trang_pdf)
            SELECT source.ma_chi_so,source.ten_chi_so,source.nhom,
                source.phu_luc,source.trang_pdf
            FROM #indicators AS source
            WHERE NOT EXISTS (SELECT 1 FROM dbo.ma_chi_so_byt AS target
                              WHERE target.ma_chi_so=source.ma_chi_so)
        """)
        db.commit()
    print(f"Imported {len(services)} service codes and {len(indicators)} indicator codes")


if __name__ == "__main__":
    main()
