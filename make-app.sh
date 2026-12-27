#!/bin/sh
# Makes share/NotifPanel.exe: the whole app in one file, for people who have nothing else installed.
cd "$(dirname "$0")" || exit 1
dotnet publish src/NotifPanel -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=none --artifacts-path "${1:-obj/single}" -o "${1:-obj/single}/out" -v q --nologo || exit 1
mkdir -p share && cp "${1:-obj/single}/out/NotifPanel.exe" share/ && ls -l share
