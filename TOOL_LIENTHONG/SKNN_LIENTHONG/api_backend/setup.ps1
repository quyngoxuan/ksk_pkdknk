$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
python -m venv .venv_sknn
if ($LASTEXITCODE -ne 0) { throw 'Không tạo được môi trường Python.' }
& '.\.venv_sknn\Scripts\python.exe' -m pip install -r requirements.txt
if ($LASTEXITCODE -ne 0) { throw 'Không cài được các thư viện API.' }
if (!(Test-Path -LiteralPath '.env')) { Copy-Item -LiteralPath '.env.example' -Destination '.env' }
Write-Host 'Đã cài xong. Kiểm tra .env, sau đó chạy start.ps1.'
