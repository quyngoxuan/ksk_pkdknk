param([int]$Port = 8012, [string]$ListenAddress = '127.0.0.1')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$pythonPath = Join-Path $PSScriptRoot '.venv_sknn\Scripts\python.exe'
if (!(Test-Path -LiteralPath $pythonPath)) { throw 'Chạy setup.ps1 trước để cài môi trường API.' }
if (!(Test-Path -LiteralPath '.env')) { throw 'Sao chép .env.example thành .env và nhập thông tin kết nối.' }
& $pythonPath -m uvicorn app.main:app --host $ListenAddress --port $Port --no-access-log
