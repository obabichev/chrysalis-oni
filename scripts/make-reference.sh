#!/usr/bin/env bash
# Exports OniSplit reference data used by the real-data tests:
#   $ONI_REFERENCE/<ae|vanilla>/<levelN_Final>/tga/*.tga   every named texture of every file
#   $ONI_REFERENCE/<ae|vanilla>/level1_Final/xml/*.xml      all instances of level 1 (AKEV geometry etc.)
#   $ONI_REFERENCE/<ae|vanilla>/level0_Final/xml/*.xml      all instances of level0 (TRAM, TRAC, ONCC, TRMA, ...)
#   $ONI_REFERENCE/ae/level0_Final/dae/*.dae                every AE body and class as Collada (konoko_body_high.dae)
#   $ONI_REFERENCE/<ae|vanilla>/level0_Final/animdae/       five Konoko animations sampled per frame (Collada + XML)
#   $ONI_REFERENCE/<ae|vanilla>/levelN_Final/xml-chars/     BINACJBOCharacter.xml plus the level's ONCC/TRMA XML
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

# Milestone 2: characters and animations (commands from docs/formats/bodies.md, animations.md, characters.md).
# $3 is the file holding TRBSkonoko_body_high, the body the per-frame samples are posed on (vanilla level0 has none).
export_characters() {
  local set="$1" src="$2" bodyfile="$3"
  local base="$ONI_REFERENCE/$set/level0_Final"
  rm -rf "$base/xml" && mkdir -p "$base/xml"
  echo "[$set] level0_Final: xml"
  mono "$ONISPLIT" -extract:xml "$base/xml" "$src/level0_Final.dat" > /dev/null
  if [ "$set" = ae ]; then
    rm -rf "$base/dae" && mkdir -p "$base/dae"
    echo "[$set] level0_Final: dae"
    mono "$ONISPLIT" -extract:dae "$base/dae" "$src/level0_Final.dat" > /dev/null
  fi

  local oni="$base/oni" animdae="$base/animdae"
  rm -rf "$oni" "$animdae" && mkdir -p "$oni" "$animdae"
  echo "[$set] level0_Final: per-frame animation samples"
  mono "$ONISPLIT" -export:TRBSkonoko_body_high "$oni" "$bodyfile" > /dev/null
  for anim in KONOKOidle1 KONOKOrun_lt KONCOMpunch_heavy KONCOMthrow_fw_p KONCOMdraw_rif; do
    mono "$ONISPLIT" -export:"TRAM$anim" "$oni" "$src/level0_Final.dat" > /dev/null
    mono "$ONISPLIT" -extract:xml "$animdae" -anim-body:"$oni/TRBSkonoko_body_high.oni" "$oni/TRAM$anim.oni" > /dev/null
  done

  local tmp="$ONI_REFERENCE/$set/.xml-tmp"
  for dat in "$src"/level*_Final.dat; do
    local name out
    name="$(basename "$dat" .dat)"
    [ "$name" = level0_Final ] && continue
    out="$ONI_REFERENCE/$set/$name/xml-chars"
    rm -rf "$out" "$tmp" && mkdir -p "$out" "$tmp"
    echo "[$set] $name: characters"
    mono "$ONISPLIT" -extract:xml "$tmp" "$dat" > /dev/null
    find "$tmp" -maxdepth 1 \( -name 'BINACJBOCharacter.xml' -o -name 'ONCC*.xml' -o -name 'TRMA*.xml' \) -exec cp {} "$out" \;
  done
  rm -rf "$tmp"
}

export_set ae "$ONI_DATA_AE"
export_set vanilla "$ONI_DATA_VANILLA"
export_characters ae "$ONI_DATA_AE" "$ONI_DATA_AE/level0_Final.dat"
export_characters vanilla "$ONI_DATA_VANILLA" "$ONI_DATA_VANILLA/level1_Final.dat"
echo "done: $ONI_REFERENCE"
