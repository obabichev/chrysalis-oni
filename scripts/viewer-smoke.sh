#!/usr/bin/env bash
# Loads every level of both data sets in the headless viewer (geometry, textures and placed characters), then builds
# every character class in the Characters mode; prints one result line per level and one per data set.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0

run() {
  local set="$1" folder="$2" label="$3" pattern="$4"
  shift 4
  local out code
  if out="$(ONI_DATA="$folder" "$GODOT" --headless --path "$root/game" -- "$@" 2>&1)"; then
    echo "[$set] $(echo "$out" | grep -E "$pattern" | tail -1)"
  else
    code=$?
    echo "[$set] $label FAILED (exit $code)"
    echo "$out" | tail -20
    status=1
  fi
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for dat in "$folder"/level*_Final.dat; do
    n="$(basename "$dat" | sed -E 's/^level([0-9]+)_Final\.dat$/\1/')"
    [ "$n" = "0" ] && continue
    run "$set" "$folder" "level $n" '^level [0-9]+ ' --level="$n" --exit-after-load
  done
  run "$set" "$folder" "characters" '^characters: ' --character=all --exit-after-load
done
exit $status
