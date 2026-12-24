#!/bin/bash
# 等舊程式結束後換成新版並重開；換不成就還原。用法：replace-app.sh <pid> <新 app> <目標 app>
trap '' HUP
pid=$1 new=$2 target=$3 old="$3.old"

for _ in $(seq 60); do
  kill -0 "$pid" 2> /dev/null || break
  sleep 0.5
done
if kill -0 "$pid" 2> /dev/null; then rm -rf "$new"; exit 1; fi # 舊程式沒結束，不動它

result=1
if [ -d "$new" ]; then
  rm -rf "$old"
  [ -e "$old" ] && old="$old.$$" # 刪不掉時換名字，否則 mv 會搬進那個目錄裡
  if mv "$target" "$old"; then
    if mv "$new" "$target"; then
      result=0
    else
      rm -rf "$target"
      mv "$old" "$target"
    fi
  fi
fi
open -g "$target"
[ $result = 0 ] && rm -rf "$old"
exit $result
