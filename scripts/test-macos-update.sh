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

AIUSAGEBAR_UPDATE_DMG=$(ls "$work"/update/*.dmg) AIUSAGEBAR_UPDATE_APP=$app \
  dotnet run --project tests/AiUsageBar.Tests -- --filter-method '*在_macOS_由_dmg_換成新版'
for _ in $(seq 40); do running "$app" && break; sleep 1; done
running "$app" || fail '更新後自動重開'
pass '更新後自動重開'
[ ! -e "$app/old" ] || fail '已換成新版'
codesign --verify --deep --strict "$app"
pass '已換成新版且簽章有效'
sleep 2
[ ! -e "$app.old" ] || fail '舊版已清除'
[ ! -e "$work/.AiUsageBar.app.new" ] || fail '暫存的新版已清除'
[ -z "$(ls "$work/update/mount" 2> /dev/null)" ] || fail 'dmg 已卸載'
pass '沒有留下暫存檔'
pkill -f "$app/Contents/MacOS/AiUsageBar"
sleep 2

if bash src/AiUsageBar.App/macOS/replace-app.sh 999999 "$work/不存在.app" "$app"; then fail '沒有新版時要回報失敗'; fi
sleep 5
running "$app" || fail '換不成時重開舊版'
pass '換不成時保留並重開舊版'
pkill -f "$app/Contents/MacOS/AiUsageBar"
