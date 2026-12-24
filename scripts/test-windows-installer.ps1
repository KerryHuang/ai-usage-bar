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
$env:AIUSAGEBAR_UPDATE_FILE = $setup; $env:AIUSAGEBAR_UPDATE_APP = $app
dotnet run --project (Join-Path $PSScriptRoot '..\tests\AiUsageBar.Tests') -- --filter-method '*以真實安裝檔開始更新'
Assert ($LASTEXITCODE -eq 0) '以程式本身的方式開始更新'
Assert $old.WaitForExit(60000) '更新時關閉舊的程式'
function Wait-Relaunch($previous, $what) {
    for ($i = 0; $i -lt 60; $i++) {
        $now = @(Get-Process AiUsageBar -ErrorAction SilentlyContinue)
        if ($now.Count -eq 1 -and $now[0].Id -ne $previous.Id) { break }
        Start-Sleep 1
    }
    Assert ($now.Count -eq 1 -and $now[0].Id -ne $previous.Id) $what
    $now[0]
}
$new = Wait-Relaunch $old '更新後自動重開' | Select-Object -Last 1

# 裝到一半失敗：用同名資料夾擋住一個執行時用不到的檔案
$blocked = "$app\createdump.exe"
Assert (Test-Path $blocked -PathType Leaf) '有可以用來擋住安裝的檔案'
Remove-Item $blocked
New-Item -ItemType Directory "$blocked\x" | Out-Null
$p = Start-Process $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1' -PassThru
Assert $p.WaitForExit(120000) '失敗的更新會自己結束'
Assert ($p.ExitCode -ne 0) '更新確實失敗'
Assert $new.WaitForExit(5000) '檔案被占用時仍會關閉舊的程式'
$new = Wait-Relaunch $new '更新失敗後仍開回小條' | Select-Object -Last 1
Remove-Item $blocked -Recurse
Stop-Process -Id $new.Id
Start-Sleep 1
Invoke-Quiet $setup

$second = Start-Process "$app\AiUsageBar.exe" -PassThru
Set-ItemProperty $run AiUsageBar "`"$app\AiUsageBar.exe`""
Start-Sleep 5
Invoke-Quiet "$app\unins000.exe"
Assert $second.WaitForExit(5000) '解除安裝時關閉程式'
for ($i = 0; $i -lt 20 -and (Test-Path "$app\AiUsageBar.exe"); $i++) { Start-Sleep 1 }
Assert (-not (Test-Path "$app\AiUsageBar.exe")) '已解除安裝'
Assert (-not (Get-ItemProperty $run).PSObject.Properties['AiUsageBar']) '開機啟動設定已移除'
