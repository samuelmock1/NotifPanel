#!/bin/sh
# Makes share/NotifPanel.exe: the whole app in one file, for people who have nothing else installed.
# Usage: sh make-app.sh [folder to build in] [--without-pictures]
# The pictures of the four picture themes are built into the app, so those themes work for everybody who gets it.
# --without-pictures leaves those themes out, for a version that may not contain the pictures.
cd "$(dirname "$0")" || exit 1
art=; for a; do case $a in --without-pictures) art=-p:WithoutArt=true;; *) dir=$a;; esac; done; set -- $dir
n=$(ls src/NotifPanel/Art/*.jpg 2>/dev/null | wc -l)
if [ -n "$art" ] || [ "$n" -eq 0 ]; then echo "Picture themes: LEFT OUT"; else echo "Picture themes: $n pictures BUILT IN"; fi
dotnet publish src/NotifPanel -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=none $art --artifacts-path "${1:-obj/single}" -o "${1:-obj/single}/out" -v q --nologo || exit 1
mkdir -p share && cp "${1:-obj/single}/out/NotifPanel.exe" share/ && ls -l share
