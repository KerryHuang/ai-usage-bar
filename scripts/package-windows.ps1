# 建置 Windows 安裝程式到 artifacts\AiUsageBar-<版本>-win-x64-setup.exe。需要 .NET 10 SDK 與 Inno Setup 6。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
if (-not $version) { throw '讀不到版本號' }

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw '找不到 Inno Setup 6：winget install JRSoftware.InnoSetup' }

& (Join-Path $PSScriptRoot 'publish-windows.ps1')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $iscc /Qp "/DVersion=$version" (Join-Path $root 'installer\ai-usage-bar.iss')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "完成：artifacts\AiUsageBar-$version-win-x64-setup.exe"
