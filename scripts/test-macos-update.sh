#!/bin/bash
# CI 用：以打包好的 dmg 實際走一次自動更新，再測換不成時會保留舊版。會關閉執行中的小條。
set -euo pipefail
[ "${CI:-}" = true ] || { echo "只在 CI 執行" >&2; exit 1; }
cd "$(dirname "$0")/.."

pass() { echo "通過：$1"; }
fail() { echo "失敗：$1" >&2; exit 1; }
running() { pgrep -f "$1/Contents/MacOS/AiUsageBar" > /dev/null; }

pkill -f AiUsageBar.app/Contents/MacOS/AiUsageBar || true
work=$(cd "$(mktemp -d)" && pwd -P)
app="$work/AiUsageBar.app"
mkdir -p "$app/Contents/MacOS" "$work/update"
touch "$app/old"
cp artifacts/*.dmg "$work/update/"

# 由 launchd 執行，和「開機時啟動」一樣：主程式結束後，launchd 會收掉同群組的程序
label=local.ai-usage-bar.update-test
cat > "$work/job.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
  <key>Label</key><string>$label</string>
  <key>ProgramArguments</key><array>
    <string>$PWD/tests/AiUsageBar.Tests/bin/Debug/net10.0/AiUsageBar.Tests</string>
    <string>--filter-method</string><string>*以真實安裝檔開始更新</string>
  </array>
  <key>EnvironmentVariables</key><dict>
    <key>DOTNET_ROOT</key><string>${DOTNET_ROOT:-}</string>
    <key>AIUSAGEBAR_UPDATE_FILE</key><string>$(ls "$work"/update/*.dmg)</string>
    <key>AIUSAGEBAR_UPDATE_APP</key><string>$app/Contents/MacOS</string>
  </dict>
  <key>StandardOutPath</key><string>$work/job.log</string>
  <key>StandardErrorPath</key><string>$work/job.log</string>
  <key>RunAtLoad</key><true/>
</dict></plist>
PLIST
launchctl bootstrap "gui/$(id -u)" "$work/job.plist"
trap 'cat "$work/job.log"; launchctl bootout "gui/$(id -u)/$label" 2> /dev/null || true' EXIT
for _ in $(seq 60); do running "$app" && break; sleep 1; done
running "$app" || fail '更新後自動重開'
pass '更新後自動重開'
[ ! -e "$app/old" ] || fail '已換成新版'
codesign --verify --deep --strict "$app"
pass '已換成新版且簽章有效'
sleep 2
[ ! -e "$app.old" ] || fail '舊版已清除'
[ ! -e "$work/.AiUsageBar.app.new" ] || fail '暫存的新版已清除'
! mount | grep -q "$work" || fail 'dmg 已卸載'
pass '沒有留下暫存檔'
pkill -f "$app/Contents/MacOS/AiUsageBar"
sleep 2

if bash src/AiUsageBar.App/macOS/replace-app.sh 999999 "$work/不存在.app" "$app"; then fail '沒有新版時要回報失敗'; fi
sleep 5
running "$app" || fail '換不成時重開舊版'
pass '換不成時保留並重開舊版'
pkill -f "$app/Contents/MacOS/AiUsageBar"
