#!/usr/bin/env bash
# Automated walk checks (milestone 3 spec §5). In every level of both data sets, Play spawns Konoko at the player start,
# stands 1 s, runs forward 3 s, jumps (jump held 20 ticks), lands running and stops, then stands 300 frames before the
# result is taken. Then, per data set, she runs up the level 1 warehouse stairs (32° ramp, 25 units high) from their
# foot, and runs into the corner between the level 1 laser-room crate and the wall behind it (a gap narrower than she
# is), jumps there and runs off (playtest 3: she hung on the crate's edge), and walks off a level 1 desk toward the
# wall behind it (the gap narrows down its sloped side) and back (playtest 3: she fell in, was stepped back onto the
# edge and walked off again for good). One line per run. Pass: never inside level
# geometry, a floor under the feet on every grounded tick, ends on a floor, no exception or ERROR line in the output,
# 60+ FPS, and the stairs climb at least 24 units. Windowed by default (FPS is measured); WALK_HEADLESS=1 runs
# headless at a fixed 60 ticks per frame (fast, no FPS judgement). Godot sometimes aborts (exit 134) while shutting
# down after the walk line was printed; such a run is retried once. The level scripts are off (--no-scripts): the
# check measures movement, not level progress.
# Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
walk="${WALK_INPUT:-wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s}"
mode=()
[ "${WALK_HEADLESS:-0}" = "1" ] && mode=(--headless --fixed-fps 60)
status=0

# attempt FOLDER ARGS…: one Godot run; sets OUT, CODE and LINE (the walk line, if any).
attempt() {
  local folder="$1"
  shift
  local glog
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  glog="$(mktemp -d "${TMPDIR:-/tmp}/oni-godot.XXXXXX")"
  CODE=0
  OUT="$(ONI_DATA="$folder" "$GODOT" ${mode[@]+"${mode[@]}"} --log-file "$glog/godot.log" --path "$root/game" -- --play --no-scripts "$@" 2>&1)" || CODE=$?
  rm -rf "$glog"
  LINE="$(echo "$OUT" | grep -E '^walk level ' | tail -1 || true)"
}

# run SET FOLDER PREFIX LABEL ARGS…: one Play run; prints its walk line and returns non-zero when it failed.
run() {
  local set="$1" folder="$2" prefix="$3" label="$4" note=""
  shift 4
  attempt "$folder" "$@"
  if [ "$CODE" -eq 134 ] && [ -n "$LINE" ]; then
    echo "[$set] $label: Godot aborted (exit 134) after the walk line, retrying once"
    note=" (after a retry)"
    attempt "$folder" "$@"
  fi
  local errors
  errors="$(echo "$OUT" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -3 || true)"
  if [ "$CODE" -eq 0 ] && [ -n "$LINE" ] && [ -z "$errors" ]; then
    echo "[$set] $prefix$LINE$note"
    LAST_LINE="$LINE"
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
    # Level 14 starts her in sight of InitialActive mercury bow turrets that target her team (ids 1 and 4). In play the
    # intro, a cutscene, holds them (R-TurretCutscene) until their timeout switches them off (R-TurretTimeout,
    # play-through 5); with the scripts off there is no intro, they see her at once and knock her down, so they are
    # switched off here, as the walk measures movement.
    extra=()
    [ "$n" = "14" ] && extra=("--exec=0:turret_deactivate 1" "--exec=0:turret_deactivate 4")
    run "$set" "$folder" "" "level $n" --level="$n" ${extra[@]+"${extra[@]}"} --input="$walk" --settle=300 || status=1
  done
  LAST_LINE=""
  if run "$set" "$folder" "stairs: " "stairs level 1" --level=1 --spawn=-521,0,-570,0 --input=wait:20t,forward:3s --settle=60; then
    climb="$(echo "$LAST_LINE" | sed -E 's/.*climbed (-?[0-9.]+).*/\1/')"
    if ! awk -v c="$climb" 'BEGIN { exit !(c >= 24) }'; then
      echo "[$set] stairs level 1 FAILED: climbed only $climb units (expected about 25)"
      status=1
    fi
  else
    status=1
  fi
  run "$set" "$folder" "corner: " "corner level 1" --level=1 --spawn=-1034.6,-310,-538,180 \
    --input=wait:20t,forward:40t,jump:20t,wait:1s,left:2s --settle=60 || status=1
  run "$set" "$folder" "desk: " "desk level 1" --level=1 --spawn=215.8,65.8,-603,0 \
    --input=wait:20t,forward:60t,wait:30t,back:90t --settle=60 || status=1
done
exit $status
