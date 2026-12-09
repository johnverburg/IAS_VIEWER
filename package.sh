#!/usr/bin/env bash
# Builds every deliverable into release/
set -euo pipefail
cd "$(dirname "$0")"
V=1.0.1
./build.sh >/dev/null
rm -rf release && mkdir -p release
( cd installer && makensis -V2 setup.nsi )
mv out/JohnnyBravo-IASViewer-Setup-$V.exe release/
( cd installer && wixl -a x64 -D Platform=x64 -D PFDir=ProgramFiles64Folder -D Win64=yes -o ../release/JohnnyBravo-IASViewer-$V-x64.msi msi.wxs \
               && wixl -a x86 -D Platform=x86 -D PFDir=ProgramFilesFolder -D Win64=no -o ../release/JohnnyBravo-IASViewer-$V-x86.msi msi.wxs )
P=release/JohnnyBravo-IASViewer-$V-portable
mkdir -p $P
cp out/JohnnyBravo-IASViewer.exe README.md $P/
echo "Settings are kept next to the exe while this file exists." > $P/portable.txt
( cd release && zip -qr JohnnyBravo-IASViewer-$V-portable.zip JohnnyBravo-IASViewer-$V-portable && rm -rf JohnnyBravo-IASViewer-$V-portable )
S=release/JohnnyBravo-IASViewer-$V-source
mkdir -p $S
cp -r src tests assets installer docs .github build.sh package.sh shot.sh README.md $S/
( cd release && zip -qr JohnnyBravo-IASViewer-$V-source.zip JohnnyBravo-IASViewer-$V-source && rm -rf JohnnyBravo-IASViewer-$V-source )
( cd release && sha256sum * > SHA256SUMS.txt )
ls -la release
