#!/bin/bash
# Builds Nemoviz Robocopy UI.   bash gradi.sh
#   bin\Nemoviz Robocopy UI.exe   the program
#   bin\rctest.exe             the same with a console, for -SelfTest (not shipped)
set -e
D="$(cd "$(dirname "$0")" && pwd)"
CSC="C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/Roslyn/csc.exe"
R="C:/Program Files (x86)/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8"
REF=(-noconfig -r:"$R/System.dll" -r:"$R/System.Core.dll" -r:"$R/System.Drawing.dll" -r:"$R/System.Windows.Forms.dll")
OPT=(-nologo -platform:x64 -optimize -codepage:65001 -win32icon:"$D/nemoviz.ico" -win32manifest:"$D/app.manifest")
mkdir -p "$D/bin"
"$CSC" "${OPT[@]}" -target:winexe -out:"$D/bin/Nemoviz Robocopy UI.exe" "$D/src/"*.cs "${REF[@]}"
"$CSC" "${OPT[@]}" -target:exe -out:"$D/bin/rctest.exe" "$D/src/"*.cs "${REF[@]}"
ls -l "$D/bin/"*.exe
