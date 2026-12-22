# 建置 Windows 發布版到 artifacts\win-x64。需要 .NET 10 以上的 SDK。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'artifacts\win-x64'

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish (Join-Path $root 'src\AiUsageBar.App') -c Release -r win-x64 --self-contained -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "完成：$out\AiUsageBar.exe"
