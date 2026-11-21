#!/usr/bin/env bash
# Automated range checks (milestone 4b spec §4). In levels 1, 3, 8, 9, 11 and 19 of both data sets, Play gives Konoko a
# weapon (one shot short of full, 3 spare clips or cells) and spawns an armed sparring partner of a class the level
# places 40 units ahead (500 health), holding the same weapon; Konoko aims at it, reloads (R), then pulls the trigger
# twelve times (20 ticks held, 10 released) while the partner, holding its fire until she has reloaded and fired, shoots
# back. Each of the ten real weapons runs once per data set, plus one heavy-fire run per set (Konoko's w4_psm against
# three partners with w2_sap). One line per run (22). Pass: no exception or ERROR line, she fired, ammo
# used = shots × UsedAmmo, at least one reload (w11_ba1 cannot reload), both sides took shot damage, no particle crossed
# a wall without a hit, none dropped by the cap, the heavy-fire run reached 200 live particles, and (windowed) 60+ FPS
# while 200+ particles lived and after --settle=300 frames. Windowed by default (FPS is measured); RANGE_HEADLESS=1 runs
# headless at a fixed 60 ticks per frame (fast, no FPS judgement). A run that Godot aborts (exit 134) after printing its
# line is retried once. The level scripts are off (--no-scripts). Then the gun-AI partners (milestone 5b-4), per set: levels
# 1 (CMBT 0), 2 (CMBT 6 Pursuit: charges), 3 (CMBT 2 Shoot_and_Fight) with striker_easy_1 and 2 with comguy_1 (ShootDodge), all
# w2_sap, Konoko firing w1_tap: the same rules plus at least 3 pulls and a dodge. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
pull="fire:20t,wait:10t"
script="${RANGE_INPUT:-wait:10t,reload:1t,wait:150t,$pull,$pull,$pull,$pull,$pull,$pull,$pull,$pull,$pull,$pull,$pull,$pull}"
# level:class:weapon[:partner weapon:partners]; every class is placed in that level in both data sets.
runs="${RANGE_RUNS:-1:striker_easy_1:w1_tap 3:comguy_1:w2_sap 8:tanker_easy_1:w3_phr 9:red_easy_1:w4_psm \
11:ninja_easy_1:w5_sbg 19:elite_med_1:w6_vdg 1:striker_easy_1:w7_scc 3:comguy_1:w8_mbo 8:tanker_easy_1:w9_scr \
9:red_easy_1:w11_ba1 19:elite_med_1:w4_psm:w2_sap:3}"
mode=()
[ "${RANGE_HEADLESS:-0}" = "1" ] && mode=(--headless --fixed-fps 60)
status=0

# attempt FOLDER ARGS…: one Godot run; sets OUT, CODE and LINE (the range line, if any).
attempt() {
  local folder="$1"
  shift
  local glog
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  glog="$(mktemp -d "${TMPDIR:-/tmp}/oni-godot.XXXXXX")"
  CODE=0
  OUT="$(ONI_DATA="$folder" "$GODOT" ${mode[@]+"${mode[@]}"} --log-file "$glog/godot.log" --path "$root/game" -- --no-scripts "$@" 2>&1)" || CODE=$?
  rm -rf "$glog"
  LINE="$(echo "$OUT" | grep -E "$PATTERN" | tail -1 || true)"
}

# run_one SET FOLDER PATTERN LABEL ARGS…: a run with its retry; prints its line or the failure, sets status=1 on failure.
run_one() {
  local set="$1" folder="$2" label="$4" note=""
  PATTERN="$3"
  shift 4
  attempt "$folder" "$@"
  if [ "$CODE" -eq 134 ] && [ -n "$LINE" ]; then
    echo "[$set] $label: Godot aborted (exit 134) after the range line, retrying once"
    note=" (after a retry)"
    attempt "$folder" "$@"
  fi
  errors="$(echo "$OUT" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -3 || true)"
  if [ "$CODE" -eq 0 ] && [ -n "$LINE" ] && [ -z "$errors" ]; then
    echo "[$set] $LINE$note"
  else
    echo "[$set] $label FAILED (exit $CODE)$note $LINE"
    [ -n "$errors" ] && echo "$errors"
    [ -z "$LINE" ] && echo "$OUT" | tail -20
    status=1
  fi
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for run in $runs; do
    IFS=: read -r n class weapon partner count <<EOF
$run
EOF
    args=(--level="$n" --range="$class" --weapon="$weapon" --input="$script" --settle=300)
    [ -n "${partner:-}" ] && args+=(--partner-weapon="$partner")
    [ -n "${count:-}" ] && args+=(--partners="$count")
    run_one "$set" "$folder" '^range level ' "level $n $weapon vs $class" "${args[@]}"
  done
  # The gun-AI partners (milestone 5b-4): level:class:cmbt:partner weapon; Konoko fires w1_tap.
  for run in ${RANGE_AI_RUNS:-1:striker_easy_1:0:w2_sap 2:striker_easy_1:6:w2_sap 3:striker_easy_1:2:w2_sap 2:comguy_1:0:w2_sap}; do
    IFS=: read -r n class cmbt pweapon <<EOF
$run
EOF
    run_one "$set" "$folder" '^range-ai level ' "range-ai level $n $class:$cmbt" \
      --level="$n" --range-ai="$class:$cmbt" --weapon=w1_tap --partner-weapon="$pweapon" --input="$script" --settle=300
  done
done
exit $status
