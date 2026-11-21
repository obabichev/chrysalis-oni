#!/usr/bin/env bash
# Level completion check (demo roadmap D2). For every level of both data sets (vanilla first), the harness's player
# (--drive, ObjectiveDriver: kills hostile characters with her shots, uses ready consoles, enters the trigger volumes
# that would set something off, skips cutscenes; moving her stands in for walking) plays the level from its start
# (first) and from its highest save_game point (last) until the scripts call win, then runs the next level's opening
# (after level 19 the game ends: next=menu). One line per run:
# "[SET] levels level N SET start=K: end=yes|no ticks=T next=N|menu|no errors=E known=D nexterrors=F stubs=… kills=…
# volumes=… consoles=… skips=… noroute=… cutscenefalls=F hash=H stall=…" (the stall reason last: the script error that broke the end
# chain, the tasks the scripts wait in, the end chain's ways in that never fired), then for a stall its details.
# Judged against scripts/levels/expected.txt ("set level start end|stall", one per run): a run expected to end that
# stalls or does not load the next level, a script error (not a known data error) or an exception fails; a run that
# ends but was expected to stall passes and asks for the file to be updated. A fall that would have killed her while a
# cutscene held her ("cutscenefalls=", the harness's player is invincible) fails too. Pass: exit 0.
# LEVELS_HEADLESS=1 runs headless (several minutes per set); otherwise windowed (no FPS judgement). LEVELS_LEVELS="3 8",
# LEVELS_STARTS="last", LEVELS_SETS="VANILLA" narrow the runs; LEVELS_JOBS (default 4) runs that many at once;
# LEVELS_OUT=DIR keeps every run's log there (default: a temporary folder, removed at the end). A run that Godot aborts
# (exit 134) after printing its line is retried once (as script-check.sh does). LEVELS_SAVE_EVERY=N captures and restores
# the world in place every N ticks (--save-every; mid-level saves spec §8.6). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
root="$(cd "$(dirname "$0")/.." && pwd)"

# One run (called through xargs): SET LEVEL START; writes $LEVELS_RUN_DIR/SET-LEVEL-START.log and .code.
if [ "${1:-}" = "--one" ]; then
  set_name="$2" level="$3" start="$4" dir="$LEVELS_RUN_DIR"
  var="ONI_DATA_$set_name"
  folder="${!var}"
  every=(); [ -n "${LEVELS_SAVE_EVERY:-}" ] && every=(--save-every="$LEVELS_SAVE_EVERY")
  display=()
  [ "${LEVELS_HEADLESS:-0}" = "1" ] && display=(--headless)
  log="$dir/$set_name-$level-$start.log"
  for try in 1 2; do
    code=0
    # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
    ONI_DATA="$folder" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --log-file "$log.godot" --path "$root/game" -- --level="$level" \
      --drive="$start" ${every[@]+"${every[@]}"} --no-intro > "$log" 2>&1 || code=$?
    if [ "$code" -eq 134 ] && grep -q '^levels level ' "$log" && [ "$try" = 1 ]; then
      echo "aborted (exit 134) after the line, retried once" > "$dir/$set_name-$level-$start.note"
      continue
    fi
    break
  done
  echo "$code" > "$dir/$set_name-$level-$start.code"
  exit 0
fi

: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
expected="$root/scripts/levels/expected.txt"
levels="${LEVELS_LEVELS:-1 2 3 4 6 8 9 10 11 12 13 14 18 19}"
starts="${LEVELS_STARTS:-first last}"
sets="${LEVELS_SETS:-VANILLA AE}"
jobs="${LEVELS_JOBS:-4}"
if [ -n "${LEVELS_OUT:-}" ]; then
  out="$LEVELS_OUT"
  mkdir -p "$out"
else
  out="$(mktemp -d)"
  trap 'rm -rf "$out"' EXIT
fi

runs=""
for set in $sets; do
  for n in $levels; do
    for start in $starts; do runs="$runs$set $n $start
"; done
  done
done
printf '%s' "$runs" | LEVELS_RUN_DIR="$out" xargs -P "$jobs" -L 1 "$0" --one
status=0
ended=0
total=0
improved=""
while read -r set n start; do
  [ -z "$set" ] && continue
  total=$((total + 1))
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  log="$out/$set-$n-$start.log"
  code="$(cat "$out/$set-$n-$start.code" 2>/dev/null || echo missing)"
  line="$(grep -E '^levels level ' "$log" 2>/dev/null | tail -1 || true)"
  note="$( [ -f "$out/$set-$n-$start.note" ] && echo " ($(cat "$out/$set-$n-$start.note"))" || true)"
  want="$(grep -E "^$lower $n $start " "$expected" 2>/dev/null | awk '{print $4}' | head -1 || true)"
  errors="$(grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' "$log" 2>/dev/null | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
  if [ "$code" != "0" ] || [ -z "$line" ] || [ -n "$errors" ]; then
    echo "[$set] level $n $start FAILED (exit $code)$note $line"
    [ -n "$errors" ] && echo "$errors" | sed "s/^/[$set]   /"
    [ -z "$line" ] && tail -20 "$log" 2>/dev/null | sed "s/^/[$set]   /"
    status=1
    continue
  fi
  echo "[$set] $line$note"
  got=stall
  if echo "$line" | grep -q ' end=yes ' && ! echo "$line" | grep -q ' next=no '; then got=end; ended=$((ended + 1)); fi
  if [ "$got" = stall ]; then
    grep -E '^levels detail ' "$log" | grep -v 'no walking route' | sed 's/^levels detail /    /' | head -20 | sed "s/^/[$set]/"
  fi
  script_errors="$(echo "$line" | sed -E 's/.* errors=([0-9]+) .*/\1/')"
  next_errors="$(echo "$line" | sed -E 's/.* nexterrors=([0-9]+) .*/\1/')"
  if [ "$script_errors" != "0" ] || [ "$next_errors" != "0" ]; then
    echo "[$set] level $n $start FAILED: script errors (errors=$script_errors nexterrors=$next_errors)"
    status=1
  fi
  falls="$(echo "$line" | sed -nE 's/.* cutscenefalls=([0-9]+) .*/\1/p')"
  if [ -n "$falls" ] && [ "$falls" != "0" ]; then
    echo "[$set] level $n $start FAILED: $falls lethal fall(s) while a cutscene held her"
    grep -E '^levels detail she fell ' "$log" | sed 's/^levels detail /    /' | head -5 | sed "s/^/[$set]/"
    status=1
  fi
  case "$want/$got" in
    end/end|stall/stall) ;;
    stall/end) improved="$improved $lower:$n:$start" ;;
    end/stall)
      echo "[$set] level $n $start FAILED: expected to end (regression)"
      status=1 ;;
    *)
      echo "[$set] level $n $start FAILED: no expectation in scripts/levels/expected.txt (got $got)"
      status=1 ;;
  esac
done <<EOF
$runs
EOF
echo "levels check: $ended/$total runs reached their end and the next level"
[ -n "$improved" ] && echo "levels check: now ending, update scripts/levels/expected.txt:$improved"
exit $status
