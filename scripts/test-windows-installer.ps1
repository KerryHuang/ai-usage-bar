# CI 用：實際安裝、執行中覆蓋安裝、解除安裝。會動到目前使用者的安裝與開機啟動設定，不要在自己的電腦上跑。
$ErrorActionPreference = 'Stop'
if ($env:CI -ne 'true') { throw '只在 CI 執行' }
$setup = (Get-ChildItem (Join-Path $PSScriptRoot '..\artifacts\AiUsageBar-*-setup.exe')).FullName
$app = "$env:LOCALAPPDATA\Programs\AiUsageBar"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Assert($ok, $what) { if (-not $ok) { throw "失敗：$what" }; Write-Output "通過：$what" }
function Invoke-Quiet($file) {
    $p = Start-Process $file '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
    Assert ($p.ExitCode -eq 0) "$(Split-Path -Leaf $file) 結束碼 0"
}

Invoke-Quiet $setup
Assert (Test-Path "$app\AiUsageBar.exe") '已安裝'
Assert (-not (Get-ItemProperty $run).PSObject.Properties['AiUsageBar']) '安裝不會自行設定開機啟動'

$first = Start-Process "$app\AiUsageBar.exe" -PassThru
Start-Sleep 8
Assert (-not $first.HasExited) '安裝後的程式能執行'

Invoke-Quiet $setup
Assert $first.WaitForExit(5000) '覆蓋安裝時關閉舊的程式'
Start-Sleep 3
Assert (-not (Get-Process AiUsageBar -ErrorAction SilentlyContinue)) '一般靜默安裝不會自行開啟程式'

# 自動更新：由執行中的程式啟動安裝，裝完要自己開回來
$old = Start-Process "$app\AiUsageBar.exe" -PassThru
Start-Sleep 5
$p = Start-Process $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1' -PassThru
Assert $p.WaitForExit(120000) '更新安裝完成'
Assert ($p.ExitCode -eq 0) '更新安裝結束碼 0'
Assert $old.WaitForExit(5000) '更新時關閉舊的程式'
Start-Sleep 8
$new = @(Get-Process AiUsageBar -ErrorAction SilentlyContinue)
Assert ($new.Count -eq 1 -and $new[0].Id -ne $old.Id) '更新後自動重開'
Stop-Process -Id $new[0].Id
Start-Sleep 1

$second = Start-Process "$app\AiUsageBar.exe" -PassThru
Set-ItemProperty $run AiUsageBar "`"$app\AiUsageBar.exe`""
Start-Sleep 5
Invoke-Quiet "$app\unins000.exe"
Assert $second.WaitForExit(5000) '解除安裝時關閉程式'
for ($i = 0; $i -lt 20 -and (Test-Path "$app\AiUsageBar.exe"); $i++) { Start-Sleep 1 }
Assert (-not (Test-Path "$app\AiUsageBar.exe")) '已解除安裝'
Assert (-not (Get-ItemProperty $run).PSObject.Properties['AiUsageBar']) '開機啟動設定已移除'
