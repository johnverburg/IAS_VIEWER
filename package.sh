#!/usr/bin/env bash
# Builds every deliverable into release/
set -euo pipefail
cd "$(dirname "$0")"
V=1.0.0
./build.sh >/dev/null
rm -rf release && mkdir -p release
( cd installer && makensis -V2 setup.nsi )
mv out/stack42-IASViewer-Setup-$V.exe release/
( cd installer && wixl -a x64 -D Platform=x64 -D PFDir=ProgramFiles64Folder -D Win64=yes -o ../release/stack42-IASViewer-$V-x64.msi msi.wxs \
               && wixl -a x86 -D Platform=x86 -D PFDir=ProgramFilesFolder -D Win64=no -o ../release/stack42-IASViewer-$V-x86.msi msi.wxs )
P=release/stack42-IASViewer-$V-portable
mkdir -p $P
cp out/stack42-IASViewer.exe README.md $P/
echo "Settings are kept next to the exe while this file exists." > $P/portable.txt
( cd release && zip -qr stack42-IASViewer-$V-portable.zip stack42-IASViewer-$V-portable && rm -rf stack42-IASViewer-$V-portable )
S=release/stack42-IASViewer-$V-source
mkdir -p $S
cp -r src tests assets installer docs build.sh package.sh shot.sh README.md $S/
( cd release && zip -qr stack42-IASViewer-$V-source.zip stack42-IASViewer-$V-source && rm -rf stack42-IASViewer-$V-source )
( cd release && sha256sum * > SHA256SUMS.txt )
ls -la release
