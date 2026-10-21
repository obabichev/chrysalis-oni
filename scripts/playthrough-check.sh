#!/usr/bin/env bash
# Playthrough check (milestone 5a spec Done-when 3, Task 31). In each data set, Play runs level 1 from the start of the
# training to the warehouse's end with its scripts, driven by our own step file (scripts/playthroughs/level1.txt: the
# lessons played with the keys, cheats for fights and travel, cutscenes skipped), then follows the level's win into
# level 2 and runs its opening for 600 ticks. One line per set: "playthrough level 1 SET: stages S/S level 2 opening
# reached at tick T errors=E stubs=… missing=…" (with a window also "fps=N"); then the skips, and every path point a
# scripted character skipped as stuck, de-duplicated ("[SET]   unstick <character> <path> #<point>"). Pass: exit 0 (every
# stage done, no script error, only allow-listed stubs, 60+ FPS with a window) and no exception or ERROR line.
# PLAYTHROUGH_HEADLESS=1 runs headless (about 70 s per set); otherwise windowed (about 4½ min per set), both at a fixed
# 60 ticks per frame. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
route="$root/scripts/playthroughs/level1.txt"
status=0
display=()
[ "${PLAYTHROUGH_HEADLESS:-0}" = "1" ] && display=(--headless)

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  code=0
  out="$(ONI_DATA="$folder" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --path "$root/game" -- --level=1 \
    --playthrough="$route" --settle=300 2>&1)" || code=$?
  line="$(echo "$out" | grep -E '^playthrough level ' | tail -1 || true)"
  errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^playthrough check failed' | head -5 || true)"
  if [ "$code" -eq 0 ] && [ -n "$line" ] && [ -z "$errors" ]; then
    echo "[$set] $line"
    echo "$out" | grep -E '^playthrough skip ' | sed "s/^/[$set]   /" || true
    echo "$out" | grep -E '^unstick ' | sort -u | sed "s/^/[$set]   /" || true
  else
    echo "[$set] playthrough FAILED (exit $code) $line"
    [ -n "$errors" ] && echo "$errors"
    [ -z "$line" ] && echo "$out" | tail -20
    status=1
  fi
done
exit $status
