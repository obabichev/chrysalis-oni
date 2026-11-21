#!/usr/bin/env bash
# Playthrough check (milestone 5a spec Done-when 3, Task 31). In each data set, Play runs level 1 from the start of the
# training to the warehouse's end with its scripts, driven by our own step file (scripts/playthroughs/level1.txt: the
# lessons played with the keys, cheats for fights and travel, cutscenes skipped), then follows the level's win into
# level 2 and runs its opening for 600 ticks. One line per set: "playthrough level 1 SET: stages S/S level 2 opening
# reached at tick T errors=E stubs=… missing=…" (with a window also "fps=N"); then the skips, and every path point a
# scripted character skipped as stuck, de-duplicated ("[SET]   unstick <character> <path> #<point>"), and its navigation path
# errors and wall runs the same way ("[SET]   nopath <character> <path> #<point>", "[SET]   wallrun <character> <activity>"). Pass: exit 0 (every
# stage done, no script error, only allow-listed stubs, 60+ FPS with a window), no exception or ERROR line, and no
# unstick, nopath or wallrun line outside the allow-list below (milestone 5b-2, Task 11).
# PLAYTHROUGH_HEADLESS=1 runs headless (about 70 s per set); otherwise windowed (about 4½ min per set), both at a fixed
# 60 ticks per frame. A run that Godot aborts (exit 134) after printing its line is retried once (as script-check.sh
# does). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
route="$root/scripts/playthroughs/level1.txt"
status=0
# The navigation lines the level's own flow causes, as in the original (milestone 5b-2, Task 11; ai.md §5 "As built
# (5b-2): the checks"), one per line: the alarm cutscene (alarm_trig) spawns Alarm_Bay4_Striker_2 while door 73 is
# still locked (unlock5 / unlock_alarm open it later); its job's first point lies beyond the door, so that point has no route
# and is skipped after four path errors before the level sends it at Konoko (ai2_attack).
allowed="nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1"
display=()
[ "${PLAYTHROUGH_HEADLESS:-0}" = "1" ] && display=(--headless)

# attempt FOLDER: one Godot run; sets out, code and line (the playthrough line, if any).
attempt() {
  local glog
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  glog="$(mktemp -d "${TMPDIR:-/tmp}/oni-godot.XXXXXX")"
  code=0
  out="$(ONI_DATA="$1" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --log-file "$glog/godot.log" --path "$root/game" -- --level=1 \
    --playthrough="$route" --settle=300 2>&1)" || code=$?
  rm -rf "$glog"
  line="$(echo "$out" | grep -E '^playthrough level ' | tail -1 || true)"
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  note=""
  attempt "$folder"
  if [ "$code" -eq 134 ] && [ -n "$line" ]; then
    echo "[$set] Godot aborted (exit 134) after the playthrough line, retrying once"
    note=" (after a retry)"
    attempt "$folder"
  fi
  errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^playthrough check failed' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
  if [ "$code" -eq 0 ] && [ -n "$line" ] && [ -z "$errors" ]; then
    echo "[$set] $line$note"
    echo "$out" | grep -E '^playthrough skip ' | sed "s/^/[$set]   /" || true
    nav="$(echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u || true)"
    [ -n "$nav" ] && echo "$nav" | sed "s/^/[$set]   /"
    stray="$(echo "$nav" | grep -vxF "$allowed" | grep . || true)"
    if [ -n "$stray" ]; then
      echo "[$set] playthrough FAILED: navigation lines outside the allow-list"
      echo "$stray" | sed "s/^/[$set]   /"
      status=1
    fi
  else
    echo "[$set] playthrough FAILED (exit $code)$note $line"
    [ -n "$errors" ] && echo "$errors"
    [ -z "$line" ] && echo "$out" | tail -20
    status=1
  fi
done
exit $status
