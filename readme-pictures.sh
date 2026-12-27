#!/bin/sh
# Makes the README's pictures again, off-screen, with made-up messages. Usage: sh readme-pictures.sh <empty folder for test data>
cd "$(dirname "$0")" || exit 1
work=${1:?folder}; mkdir -p "$work" docs
dotnet build NotifPanel.sln -v q -nologo -clp:NoSummary || exit 1
timeout 90 src/NotifPanel/bin/Debug/net10.0-windows10.0.19041.0/NotifPanel.exe --data "$(cygpath -w "$work")\\data" --snapshots "$(cygpath -w "$PWD/docs")" --readme --quiet
cat docs/log.txt; rm -f docs/log.txt
if [ -f "$work/data/errors.log" ]; then cat "$work/data/errors.log"; exit 1; fi
