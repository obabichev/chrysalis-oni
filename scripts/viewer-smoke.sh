#!/usr/bin/env bash
# Loads every level of both data sets in the headless viewer; prints one result line per level.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0
for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for dat in "$folder"/level*_Final.dat; do
    n="$(basename "$dat" | sed -E 's/^level([0-9]+)_Final\.dat$/\1/')"
    [ "$n" = "0" ] && continue
    if out="$(ONI_DATA="$folder" "$GODOT" --headless --path "$root/game" -- --level="$n" --exit-after-load 2>&1)"; then
      echo "[$set] $(echo "$out" | grep -E '^level [0-9]+ ' | tail -1)"
    else
      code=$?
      echo "[$set] level $n FAILED (exit $code)"
      echo "$out" | tail -20
      status=1
    fi
  done
done
exit $status
