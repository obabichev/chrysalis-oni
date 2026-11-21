#!/usr/bin/env bash
# AI check (milestone 5b-1 spec §4, Task 13). In each data set, Play runs the stealth, hearing, pursuit and alarm
# scenarios (since 5b-2 also navigation, since 5b-3 melee: three thugs on Konoko, a striker's throw) of levels 1 and 2
# (scripts/ai-scenarios/levelN.txt: our own step files in the playthrough language, naming
# only the levels' identifiers; console lines set each scenario up, `wait aware` and `hold` check what the AIs perceive)
# with the levels' scripts and every AI running. Level 1 starts at save point 4 (past the training, nobody spawned
# yet), level 2 at its start. One line per level and set: "ai level N SET: stages S/S finished at tick T errors=E
# stubs=… missing=…" (with a window also "fps=N"), then every path point a scripted character skipped as stuck,
# de-duplicated ("[SET]   unstick <character> <path> #<point>"), and every navigation path error and wall run the same way
# ("[SET]   nopath <character> <path> #<point>", "[SET]   wallrun <character> <activity>"). Pass: exit 0 (every stage of every run done, no script
# error, only allow-listed stubs, 60+ FPS with a window), no exception or ERROR line, and no unstick, nopath or wallrun
# line outside the allow-list below (milestone 5b-2, Task 11). AI_HEADLESS=1 runs headless;
# otherwise windowed, both at a fixed 60 ticks per frame. A run that Godot aborts (exit 134) after printing its line is
# retried once (as playthrough-check.sh does). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0
# The navigation lines the levels' own flow causes, as in the original (milestone 5b-2, Task 11; ai.md §5 "As built
# (5b-2): the checks"), one per line. Level 1: the alarm cutscene (alarm_trig) spawns Alarm_Bay4_Striker_2 while door 73
# is still locked (the level unlocks it in unlock5 / unlock_alarm, later); its job's first point lies beyond the door, so
# that point has no route and is skipped after four path errors before the level sends it at Konoko (ai2_attack).
allowed="nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1"
display=()
[ "${AI_HEADLESS:-0}" = "1" ] && display=(--headless)

# attempt FOLDER LEVEL SAVE FILE: one Godot run; sets out, code and line (the run's line, if any).
attempt() {
  local glog
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  glog="$(mktemp -d "${TMPDIR:-/tmp}/oni-godot.XXXXXX")"
  code=0
  out="$(ONI_DATA="$1" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --log-file "$glog/godot.log" --path "$root/game" -- --level="$2" \
    --from-save="$3" --playthrough="$root/scripts/ai-scenarios/$4.txt" --settle=300 2>&1)" || code=$?
  rm -rf "$glog"
  line="$(echo "$out" | grep -E '^playthrough level ' | tail -1 || true)"
}

# The runs: scenario file, level, save point. The boss files (demo D5, ai.md §4.6): each boss engages her, uses its
# attacks and falls to her blows, and the level's end still fires.
for run in level1:1:4 level2:2:0 level3:3:2 boss3:3:1 boss8:8:4 boss8jet:8:4 boss12:12:4 boss19muro:19:4 boss19mutant:19:4; do
  file="${run%%:*}"; rest="${run#*:}"; level="${rest%%:*}"; save="${rest#*:}"
  for set in AE VANILLA; do
    # AE's level 12 is a bundled mod (level-completion.md) whose scripts take over during this fight: the story's is vanilla's.
    [ "$file$set" = "boss12AE" ] && continue
    var="ONI_DATA_$set"
    folder="${!var}"
    note=""
    attempt "$folder" "$level" "$save" "$file"
    if [ "$code" -eq 134 ] && [ -n "$line" ]; then
      echo "[$set] Godot aborted (exit 134) after the ai line, retrying once"
      note=" (after a retry)"
      attempt "$folder" "$level" "$save" "$file"
    fi
    # The runner's line, in the check's words: "ai level N SET: stages S/S finished at tick T errors=…".
    shown="$(echo "$line" | sed -E 's/^playthrough level/ai level/; s/ level [0-9]+ opening reached at tick / finished at tick /')"
    errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^playthrough check failed' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
    if [ "$code" -eq 0 ] && [ -n "$line" ] && [ -z "$errors" ]; then
      echo "[$set] $shown$note"
      nav="$(echo "$out" | grep -E '^(unstick|nopath|wallrun|friendlyfire|gunstat) ' | sort -u || true)"
      [ -n "$nav" ] && echo "$nav" | sed "s/^/[$set]   /"
      # The boss files are judged by their stages: their console lines move her and the boss about the level, so routes asked for then may fail; the lines are shown.
      case "$file" in boss*) nav="" ;; esac
      stray="$(echo "$nav" | grep -vE '^(friendlyfire|gunstat) ' | grep -vxF "$allowed" | grep . || true)"   # friendlyfire is shown; a splash may reach a friend
      if [ -n "$stray" ]; then
        echo "[$set] ai level $level FAILED: navigation lines outside the allow-list"
        echo "$stray" | sed "s/^/[$set]   /"
        status=1
      fi
    else
      echo "[$set] ai level $level FAILED (exit $code)$note $shown"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$line" ] && echo "$out" | tail -20
      status=1
    fi
  done
done
exit $status
