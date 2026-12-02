$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
dotnet publish '.\desktop\SknnLienthong.csproj' -c Release --self-contained false -o '.\publish'
if ($LASTEXITCODE -ne 0) { throw 'Đóng gói desktop thất bại.' }
Write-Host 'Bản chạy: publish\SKNN_LIENTHONG.exe'
