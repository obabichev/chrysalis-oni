#!/usr/bin/env bash
# Script check (milestone 5a spec §1 Done-when 2, §4). Every level of both data sets plays with its scripts running for
# SCRIPT_SECONDS (default 180) seconds of game time, headless at a fixed 60 ticks per frame; one line per run:
# "script level N SET: ticks=… tasks=… errors=… unknown=… stubs=… missing=… lone=… hash=…". Pass: exit 0 (no
# interpreter error in any level; in levels 1 and 2 no unknown command and no stub outside the frozen allow-list,
# ScriptCheck.AllowedStubs, measured by the level 1 playthrough; an AE installer mod's levels 12 and 14 are reported
# only) and no exception or ERROR line. Without SCRIPT_HEADLESS=1 a windowed level 1 run per set follows,
# 10 s of game time then --settle=300 frames, which must show 60+ FPS with the scripts running. SCRIPT_LEVELS="1 2"
# limits the levels. Every path point a scripted character skipped as stuck follows its level's line as
# "[SET]   unstick <character> <path> #<point>", once each (5b's path-finding test set; looping paths repeat them), and so
# do its navigation path errors and wall runs ("[SET]   nopath <character> <path> #<point>", "[SET]   wallrun <character>
# <activity>"). A run that Godot aborts (exit 134)
# after printing its line is retried once. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
seconds="${SCRIPT_SECONDS:-180}"
status=0

# attempt FOLDER ARGS…: one Godot run; sets OUT, CODE and LINE (the script line, if any).
attempt() {
  local folder="$1" glog
  shift
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  glog="$(mktemp -d "${TMPDIR:-/tmp}/oni-godot.XXXXXX")"
  CODE=0
  OUT="$(ONI_DATA="$folder" "$GODOT" --log-file "$glog/godot.log" "$@" 2>&1)" || CODE=$?
  rm -rf "$glog"
  LINE="$(echo "$OUT" | grep -E '^script level ' | tail -1 || true)"
}

# run SET FOLDER LABEL ARGS…: one run; prints its line and returns non-zero when it failed.
run() {
  local set="$1" folder="$2" label="$3" note=""
  shift 3
  attempt "$folder" "$@"
  if [ "$CODE" -eq 134 ] && [ -n "$LINE" ]; then
    echo "[$set] $label: Godot aborted (exit 134) after the script line, retrying once"
    note=" (after a retry)"
    attempt "$folder" "$@"
  fi
  local errors
  errors="$(echo "$OUT" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^script check failed' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
  if [ "$CODE" -eq 0 ] && [ -n "$LINE" ] && [ -z "$errors" ]; then
    echo "[$set] $LINE$note"
    echo "$OUT" | grep -E '^(unstick|nopath|wallrun) ' | sort -u | sed "s/^/[$set]   /" || true
    return 0
  fi
  echo "[$set] $label FAILED (exit $CODE)$note $LINE"
  [ -n "$errors" ] && echo "$errors"
  [ -z "$LINE" ] && echo "$OUT" | tail -20
  return 1
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for dat in "$folder"/level*_Final.dat; do
    n="$(basename "$dat" | sed -E 's/^level([0-9]+)_Final\.dat$/\1/')"
    [ "$n" = "0" ] && continue
    if [ -n "${SCRIPT_LEVELS:-}" ] && ! echo " $SCRIPT_LEVELS " | grep -q " $n "; then continue; fi
    run "$set" "$folder" "level $n" --headless --fixed-fps 60 --path "$root/game" -- --play --level="$n" \
      --script-check="$seconds" || status=1
  done
  if [ "${SCRIPT_HEADLESS:-0}" != "1" ]; then
    run "$set" "$folder" "level 1 (window)" --path "$root/game" -- --play --level=1 --script-check=10 --settle=300 || status=1
  fi
done
exit $status
