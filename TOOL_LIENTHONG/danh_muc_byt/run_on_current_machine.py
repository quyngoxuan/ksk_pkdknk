"""Load both code tables using the same SQL Server .env as KSK_API.

Run from this directory: `python run_on_current_machine.py`
No credentials are written to disk or printed.
"""

from __future__ import annotations

from pathlib import Path

import pyodbc
from dotenv import dotenv_values

from import_sqlserver import main as import_catalog


HERE = Path(__file__).resolve().parent
API_ENV = HERE.parents[1] / "KSK_API" / ".env"


def main() -> None:
    if not API_ENV.is_file():
        raise SystemExit(f"KSK_API configuration not found: {API_ENV}")
    settings = dotenv_values(API_ENV)
    server = settings.get("SQL_SERVER")
    database = settings.get("SQL_DATABASE") or "PKNK_KSK"
    driver = settings.get("SQL_DRIVER") or "ODBC Driver 17 for SQL Server"
    if not server or database != "PKNK_KSK":
        raise SystemExit("SQL_SERVER is missing or SQL_DATABASE is not PKNK_KSK")
    parts = [
        f"DRIVER={{{driver}}}",
        f"SERVER={server}",
        f"DATABASE={database}",
        f"TrustServerCertificate={settings.get('SQL_TRUST_SERVER_CERTIFICATE') or 'yes'}",
    ]
    user = settings.get("SQL_USERNAME")
    password = settings.get("SQL_PASSWORD")
    if user and password:
        parts.extend([f"UID={user}", f"PWD={password}"])
    else:
        parts.append("Trusted_Connection=yes")
    print(f"Target: {server} / {database}")
    try:
        import_catalog(";".join(parts))
    except pyodbc.Error as error:
        detail = str(error)
        for secret in (user, password):
            if secret:
                detail = detail.replace(secret, "***")
        raise SystemExit(f"SQL Server import failed: {detail}") from None


if __name__ == "__main__":
    main()
