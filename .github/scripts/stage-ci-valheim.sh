#!/usr/bin/env bash
# Builds a fake "Valheim install" from the Pfhoenix stub package, for CI and the local pre-release check:
#   <out>/valheim_Data/Managed/                     CorlibPath
#   <out>/valheim_Data/Managed/publicized_assemblies PublicizedAssembliesPath
#   <out>/BepInEx/core/                              BepInExPath
# usage: stage-ci-valheim.sh <packages dir> <out dir>
set -euo pipefail
PACKAGES="$1"
OUT="$2"
LIB=$(ls -d "$PACKAGES"/Pfhoenix.Valheim.ModProjectReferences.*/lib/net46 2>/dev/null | head -1)
if [ -z "$LIB" ]; then
  echo "Pfhoenix package not found in $PACKAGES" >&2
  exit 1
fi
MANAGED="$OUT/valheim_Data/Managed"
PUBLICIZED="$MANAGED/publicized_assemblies"
BEPINEX="$OUT/BepInEx/core"
mkdir -p "$MANAGED" "$PUBLICIZED" "$BEPINEX"
cp "$LIB/"*.dll "$MANAGED/"
cp "$LIB/assembly_valheim.dll" "$PUBLICIZED/assembly_valheim_publicized.dll"
cp "$LIB/assembly_utils.dll"   "$PUBLICIZED/assembly_utils_publicized.dll"
cp "$LIB/gui_framework.dll"    "$PUBLICIZED/gui_framework_publicized.dll"
# JotunnLib's props (imported by the grafted Libs module build) reference these publicized copies too.
for src in assembly_googleanalytics assembly_guiutils assembly_lux assembly_postprocessing \
           assembly_simplemeshcombine assembly_sunshafts SoftReferenceableAssets; do
  if [ -f "$LIB/$src.dll" ]; then cp "$LIB/$src.dll" "$PUBLICIZED/${src}_publicized.dll"; fi
done
cp "$LIB/0Harmony.dll" "$BEPINEX/"
cp "$LIB/bepinex.dll"  "$BEPINEX/BepInEx.dll"
echo "Staged stub Valheim at $OUT (from $LIB)"
