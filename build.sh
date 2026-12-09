#!/usr/bin/env bash
# Builds JohnnyBravo-IASViewer.exe (AnyCPU, .NET Framework 4.5+) against the .NET Framework 4.5 reference
# assemblies. Runs natively on x64 and ARM64 Windows Server 2012 … 2025.
set -euo pipefail
cd "$(dirname "$0")"
REF=${REF:-/usr/lib/mono/4.5-api}
mkdir -p out
refs=""
for a in mscorlib System System.Core System.Drawing System.Windows.Forms System.Runtime.Serialization System.Xml System.IO.Compression System.IO.Compression.FileSystem; do refs="$refs -r:$REF/$a.dll"; done
if [ -n "${CSC:-}" ] || ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll >/dev/null 2>&1; then
  CSC=${CSC:-$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | tail -1)}
  dotnet "$CSC" -nologo -noconfig -nostdlib+ -langversion:latest -optimize+ -deterministic \
    -target:winexe -platform:anycpu -out:out/JohnnyBravo-IASViewer.exe \
    -win32manifest:src/App/app.manifest -win32icon:assets/app.ico \
    -nowarn:CS1701,CS1702 $refs src/Core/*.cs src/App/*.cs
else
  mcs -nologo -nostdlib -optimize+ -target:winexe -platform:anycpu -out:out/JohnnyBravo-IASViewer.exe \
    -win32icon:assets/app.ico -resource:src/App/app.manifest,app.manifest $refs src/Core/*.cs src/App/*.cs
fi
ls -la out/JohnnyBravo-IASViewer.exe
