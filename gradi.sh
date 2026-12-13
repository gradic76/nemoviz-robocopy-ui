#!/bin/bash
# Builds Nemoviz Robocopy UI.   bash gradi.sh
#   bin\Nemoviz Robocopy UI.exe   the program, one file: the jezici\*.lang are embedded
#   bin\rctest.exe                the same with a console, for -SelfTest and -UiCheck (not shipped)
# jezici\sr-Cyrl.lang is generated here from sr-Latn.lang and never edited by hand.
set -e
D="$(cd "$(dirname "$0")" && pwd)"
CSC="C:/Program Files/Microsoft Visual Studio/18/Community/MSBuild/Current/Bin/Roslyn/csc.exe"
R="C:/Program Files (x86)/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8"
REF=(-noconfig -r:"$R/System.dll" -r:"$R/System.Core.dll")
OPT=(-nologo -platform:x64 -optimize -codepage:65001 -win32icon:"$D/nemoviz.ico" -win32manifest:"$D/app.manifest")

perl "$D/tools/sr-cyrillic.pl" "$D/jezici/sr-Latn.lang" "$D/jezici/sr-Cyrl.lang"
sed -i -e '1s/.*/# Nemoviz Robocopy UI, srpski (ćirilica). GENERISANO iz sr-Latn.lang alatom tools\/sr-cyrillic.pl; ne menjati ručno./' \
       -e 's/^#culture=.*/#culture=sr-Cyrl/' -e '3d' "$D/jezici/sr-Cyrl.lang"
perl "$D/tools/check-scripts.pl" "$D/jezici/"*.lang
perl "$D/tools/provjeri-jezike.pl"

RES=()
for f in "$D/jezici/"*.lang; do RES+=(-resource:"$f",$(basename "$f")); done
mkdir -p "$D/bin"
rm -rf "$D/bin/jezici"
"$CSC" "${OPT[@]}" -target:winexe -out:"$D/bin/Nemoviz Robocopy UI.exe" "$D/src/"*.cs "${REF[@]}" "${RES[@]}"
"$CSC" "${OPT[@]}" -target:exe -out:"$D/bin/rctest.exe" "$D/src/"*.cs "${REF[@]}" "${RES[@]}"
ls -l "$D/bin/"
