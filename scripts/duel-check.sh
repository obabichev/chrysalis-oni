#!/usr/bin/env bash
# Automated duels (milestone 4 spec §4). In six levels of both data sets, Play spawns Konoko at the player start and a
# sparring partner of a class the level places in front of her; Konoko follows a fixed script (approach, punch combo,
# sweep, kicks, forward + punch, which throws when she is close enough) for about 21 s while the partner fights back with
# its own moves. One line per duel. Pass: no exception or ERROR line, no fighter inside level geometry, no two
# fighters inside each other, both lost health, and 60+ FPS after --settle=300 frames. Then the AI duels (milestone
# 5b-3, --duel-ai): the same script against a partner driven by its class's MELE profile in that level; their lines
# (duel-ai level …) must also show at least 3 distinct techniques of the profile and at least one block or dodge
# reaction. Windowed by default (FPS is measured); DUEL_HEADLESS=1 runs headless at a fixed 60 ticks per frame (fast,
# no FPS judgement). A run that Godot aborts (exit 134) after printing its line is retried once. The level scripts are
# off (--no-scripts). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
cycle="forward:40t,punch:1t,wait:8t,punch:1t,wait:20t,punch:1t,wait:40t,crouch+kick:1t,wait:50t,kick:1t,wait:10t,kick:1t,wait:60t,forward+punch:1t,wait:60t"
duel="${DUEL_INPUT:-wait:1s,$cycle,$cycle,$cycle,$cycle}"
# level:class pairs; every class is placed in that level in both data sets.
pairs="${DUEL_PAIRS:-1:striker_easy_1 3:comguy_1 8:tanker_easy_1 11:ninja_easy_1 13:red_med_1 19:elite_med_1}"
# level:class pairs for the AI partners (melee AI, 5b-3): thugs and strikers of levels 1-3, placed in both data sets.
ai_pairs="${DUEL_AI_PAIRS:-1:thug_wh_1 1:striker_easy_1 2:thug_mfg_1 3:comguy_1}"
mode=()
[ "${DUEL_HEADLESS:-0}" = "1" ] && mode=(--headless --fixed-fps 60)
status=0

# attempt FOLDER ARGS…: one Godot run; sets OUT, CODE and LINE (the duel line, if any).
attempt() {
  local folder="$1"
  shift
  local glog
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  glog="$(mktemp -d "${TMPDIR:-/tmp}/oni-godot.XXXXXX")"
  CODE=0
  OUT="$(ONI_DATA="$folder" "$GODOT" ${mode[@]+"${mode[@]}"} --log-file "$glog/godot.log" --path "$root/game" -- --play --no-scripts "$@" 2>&1)" || CODE=$?
  rm -rf "$glog"
  LINE="$(echo "$OUT" | grep -E '^duel(-ai)? level ' | tail -1 || true)"
}

# run_duel SET FOLDER LEVEL CLASS FLAG: one duel (FLAG --duel or --duel-ai), retried once after an abort; prints its line.
run_duel() {
  local set="$1" folder="$2" n="$3" class="$4" flag="$5" note=""
  attempt "$folder" --level="$n" "$flag=$class" --input="$duel" --settle=300
  if [ "$CODE" -eq 134 ] && [ -n "$LINE" ]; then
    echo "[$set] level $n: Godot aborted (exit 134) after the duel line, retrying once"
    note=" (after a retry)"
    attempt "$folder" --level="$n" "$flag=$class" --input="$duel" --settle=300
  fi
  errors="$(echo "$OUT" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -3 || true)"
  if [ "$CODE" -eq 0 ] && [ -n "$LINE" ] && [ -z "$errors" ]; then
    echo "[$set] $LINE$note"
  else
    echo "[$set] level $n vs $class ${flag#--} FAILED (exit $CODE)$note $LINE"
    [ -n "$errors" ] && echo "$errors"
    [ -z "$LINE" ] && echo "$OUT" | tail -20
    status=1
  fi
  return 0
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for pair in $pairs; do
    run_duel "$set" "$folder" "${pair%%:*}" "${pair#*:}" --duel
  done
  for pair in $ai_pairs; do
    run_duel "$set" "$folder" "${pair%%:*}" "${pair#*:}" --duel-ai
  done
done
exit $status
