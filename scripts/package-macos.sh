#!/bin/bash
# 在 Mac（Apple 晶片）上建置 artifacts/AiUsageBar-<版本>-macos-arm64.dmg。需要 .NET 10 以上的 SDK。
set -euo pipefail
cd "$(dirname "$0")/.."

bash scripts/create-macos-app.sh
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
dmg="artifacts/AiUsageBar-$version-macos-arm64.dmg"

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
cp -R artifacts/AiUsageBar.app "$stage/"
ln -s /Applications "$stage/Applications" # 開啟後直接把程式拖過去
hdiutil create -volname "AI 用量小條" -srcfolder "$stage" -ov -format UDZO "$dmg"
echo "完成：$dmg"
