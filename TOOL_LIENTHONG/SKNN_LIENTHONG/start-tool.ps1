$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'publish\SKNN_LIENTHONG.exe'
if (!(Test-Path -LiteralPath $exe)) { throw 'Chưa có bản chạy. Chạy build.ps1 trước.' }
Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe)
