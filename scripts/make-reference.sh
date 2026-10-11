#!/usr/bin/env bash
# Exports OniSplit reference data used by the real-data tests:
#   $ONI_REFERENCE/<ae|vanilla>/<levelN_Final>/tga/*.tga   every named texture of every file
#   $ONI_REFERENCE/<ae|vanilla>/level1_Final/xml/*.xml      all instances of level 1 (AKEV geometry etc.)
# Output must stay OUTSIDE the repository. Needs mono and OniSplit.exe (ships with AE in AE/Tools).
set -euo pipefail
: "${ONI_DATA_AE:?set ONI_DATA_AE to the AE GameDataFolder}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA to the vanilla GameDataFolder}"
: "${ONI_REFERENCE:?set ONI_REFERENCE to an output folder outside the repo}"
: "${ONISPLIT:?set ONISPLIT to the path of OniSplit.exe}"

export_set() {
  local set="$1" src="$2"
  for dat in "$src"/level*_Final.dat; do
    local name out
    name="$(basename "$dat" .dat)"
    out="$ONI_REFERENCE/$set/$name/tga"
    rm -rf "$out" && mkdir -p "$out"
    echo "[$set] $name: textures"
    mono "$ONISPLIT" -extract:tga "$out" "$dat" > /dev/null
  done
  local xml="$ONI_REFERENCE/$set/level1_Final/xml"
  rm -rf "$xml" && mkdir -p "$xml"
  echo "[$set] level1_Final: xml"
  mono "$ONISPLIT" -extract:xml "$xml" "$src/level1_Final.dat" > /dev/null
}

export_set ae "$ONI_DATA_AE"
export_set vanilla "$ONI_DATA_VANILLA"
echo "done: $ONI_REFERENCE"
