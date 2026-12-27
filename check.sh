#!/bin/sh
# Developer check: build once, then run the tests and take pictures of the app at the same time.
# Usage: sh check.sh <folder for pictures> [--quiet]   (--quiet: never press keys or show windows)
cd "$(dirname "$0")" || exit 1
out=${1:?folder}
dotnet build NotifPanel.sln -v q -nologo -clp:NoSummary || exit 1
mkdir -p "$out"; rm -f "$out"/*.png "$out"/log.txt "$out"/data/hidden.dat "$out"/*/data/hidden.dat "$out"/data/*.json "$out"/chat?/data/*.json "$out"/data/errors.log "$out"/*/data/errors.log
dotnet test tests/NotifPanel.Tests --no-build --nologo -v q & t=$!
app=src/NotifPanel/bin/Debug/net10.0-windows10.0.19041.0/NotifPanel.exe
for i in 0 1 2; do
  mkdir -p "$out/chat$i"; rm -f "$out/chat$i/log.txt"
  timeout 90 $app --data "$(cygpath -w "$out")\\chat$i\\data" --snapshots "$(cygpath -w "$out")\\chat$i" --instagram $i $2 &
done
timeout 90 $app --data "$(cygpath -w "$out")\\data" --snapshots "$(cygpath -w "$out")" $2 &
mkdir -p "$out/themes"; rm -f "$out"/themes/*.png "$out"/themes/log.txt "$out"/themes/data/*.json
timeout 200 $app --data "$(cygpath -w "$out")\\themes\\data" --snapshots "$(cygpath -w "$out")\\themes" --themes $2 &
mkdir -p "$out/popups"; rm -f "$out"/popups/*.png "$out"/popups/log.txt "$out"/popups/data/*.json
timeout 90 $app --data "$(cygpath -w "$out")\\popups\\data" --snapshots "$(cygpath -w "$out")\\popups" --popups $2 &
mkdir -p "$out/memory"; rm -f "$out"/memory/log.txt "$out"/memory/data/*.json
timeout 90 $app --data "$(cygpath -w "$out")\\memory\\data" --snapshots "$(cygpath -w "$out")\\memory" --memory 170 $2 &
wait $t; r=$?
wait
cat "$out/log.txt" "$out"/chat?/log.txt "$out"/themes/log.txt "$out"/popups/log.txt "$out"/memory/log.txt
if find "$out" -name errors.log | grep .; then echo "error: the app logged a problem"; r=1; fi
exit $r
