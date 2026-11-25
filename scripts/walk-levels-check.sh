#!/usr/bin/env bash
# Level walk check (demo item D8; docs/formats/level-completion.md §5). The level completion harness (levels-check.sh,
# ObjectiveDriver) in walk mode (--drive=first|last --walk): she walks to every target the drive picks with the player's
# own controls (move keys along the AI navigation's route, its door rules, the use key at Manual doors, jumps when stuck)
# instead of being moved there; enemies still die to one shot of hers. A target she does not walk to is a gap (no route,
# stuck, door, fell, unreachable), after which she is moved there as before so the rest of the level is played. Each
# level's start is checked once she has control (on a floor, not inside geometry nor in a deadly volume, the camera's view
# clear), as a new game and as the previous level's win enters it. Per run:
# "[SET] walk level N SET start=K: walked=W recovered=R gaps=G kinds=… turned=T", then "walk start …" (one or two), "walk gap …"
# (one per gap) and the levels line ("levels level N SET start=K: end=yes|no … next=M").
# Pass: every run ends and loads the next level as scripts/levels/expected.txt says for levels-check (walking may take
# a different way, but the level must still end), every start checked is ok (for a last run only the next level's: its own
# is the harness's made-up continue), no script error, no exception, and every "stuck" gap (she stands against geometry
# on her route: level 13's invisible wall after the intro, play-through 4) is listed; the findings in
# scripts/walk-levels/known.txt (a run that does not end walking, a blocked camera at a start, a stuck gap) pass as known.
# Other gaps do not
# fail the check (they are the findings: docs/formats/level-completion.md §5.4 lists them); WALK_LEVELS_MAX_GAPS=N fails a
# run with more than N gaps. WALK_LEVELS_LEVELS="3 8", WALK_LEVELS_STARTS="first last" (default first), WALK_LEVELS_EXTRA
# (default "1:1": level 1 from save point 1, the warehouse after the training; "" for none),
# WALK_LEVELS_SETS="VANILLA" narrow the runs; WALK_LEVELS_JOBS (default 4) runs that many at once; WALK_LEVELS_OUT=DIR keeps
# every run's log; WALK_LEVELS_TRACE=1 adds "walk trace" lines to the logs; WALK_LEVELS_START_ONLY=1 checks each run's start and
# ends it (about a minute a level; the level is not played, so there is no next level's start). Headless always (LEVELS_HEADLESS is not read:
# the check has no frame-rate judgement). A run that Godot aborts (exit 134) after printing its line is retried once.
# Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
root="$(cd "$(dirname "$0")/.." && pwd)"

# One run (called through xargs): SET LEVEL START; writes $WALK_RUN_DIR/SET-LEVEL-START.log and .code.
if [ "${1:-}" = "--one" ]; then
  set_name="$2" level="$3" start="$4" dir="$WALK_RUN_DIR"
  var="ONI_DATA_$set_name"
  folder="${!var}"
  trace=()
  [ "${WALK_LEVELS_TRACE:-0}" = "1" ] && trace=(--walk-trace)
  [ "${WALK_LEVELS_START_ONLY:-0}" = "1" ] && trace+=(--walk-start)
  log="$dir/$set_name-$level-$start.log"
  for try in 1 2; do
    code=0
    # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
    ONI_DATA="$folder" "$GODOT" --headless --fixed-fps 60 --log-file "$log.godot" --path "$root/game" -- --level="$level" \
      --drive="$start" --walk ${trace[@]+"${trace[@]}"} --no-intro > "$log" 2>&1 || code=$?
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
known="$root/scripts/walk-levels/known.txt"
levels="${WALK_LEVELS_LEVELS:-1 2 3 4 6 8 9 10 11 12 13 14 18 19}"
starts="${WALK_LEVELS_STARTS:-first}"
sets="${WALK_LEVELS_SETS:-VANILLA AE}"
jobs="${WALK_LEVELS_JOBS:-4}"
max_gaps="${WALK_LEVELS_MAX_GAPS:-}"
if [ -n "${WALK_LEVELS_OUT:-}" ]; then
  out="$WALK_LEVELS_OUT"
  mkdir -p "$out"
else
  out="$(mktemp -d)"
  trap 'rm -rf "$out"' EXIT
fi

# Extra runs "LEVEL:POINT" (a save point as the start): level 1's 1 is the warehouse after the training (the first run walks
# the training, whose lessons wait for moves the harness does not make, so it seldom reaches the warehouse).
extra="${WALK_LEVELS_EXTRA-1:1}"
runs=""
for set in $sets; do
  for n in $levels; do
    for start in $starts; do runs="$runs$set $n $start
"; done
    for e in $extra; do
      [ "${e%%:*}" = "$n" ] && runs="$runs$set $n ${e#*:}
"
    done
  done
done
printf '%s' "$runs" | WALK_RUN_DIR="$out" xargs -P "$jobs" -L 1 "$0" --one
status=0
ended=0
total=0
gaps_total=0
starts_bad=0
while read -r set n start; do
  [ -z "$set" ] && continue
  total=$((total + 1))
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  log="$out/$set-$n-$start.log"
  code="$(cat "$out/$set-$n-$start.code" 2>/dev/null || echo missing)"
  line="$(grep -E '^levels level ' "$log" 2>/dev/null | tail -1 || true)"
  walk="$(grep -E '^walk level ' "$log" 2>/dev/null | tail -1 || true)"
  note="$( [ -f "$out/$set-$n-$start.note" ] && echo " ($(cat "$out/$set-$n-$start.note"))" || true)"
  want="$(grep -E "^$lower $n $start " "$expected" 2>/dev/null | awk '{print $4}' | head -1 || true)"
  case "$start" in first|last) ;; *) want=end ;; esac   # a save point start: the level must end
  errors="$(grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' "$log" 2>/dev/null | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
  if [ "$code" != "0" ] || [ -z "$line" ] || [ -z "$walk" ] || [ -n "$errors" ]; then
    echo "[$set] level $n $start FAILED (exit $code)$note $line"
    [ -n "$errors" ] && echo "$errors" | sed "s/^/[$set]   /"
    [ -z "$line" ] && tail -20 "$log" 2>/dev/null | sed "s/^/[$set]   /"
    status=1
    continue
  fi
  echo "[$set] $walk$note"
  grep -E '^walk (start|gap) ' "$log" | sed "s/^/[$set]   /"
  echo "[$set]   $(echo "$line" | sed -E 's/ stubs=[^ ]*//; s/ hash=[^ ]*//')" | cut -c1-400
  got=stall
  if echo "$line" | grep -q ' end=yes ' && ! echo "$line" | grep -q ' next=no '; then got=end; ended=$((ended + 1)); fi
  [ "${WALK_LEVELS_START_ONLY:-0}" = "1" ] && want=any   # the start check alone: the level is not played
  case "$want/$got" in
    end/end|stall/stall|stall/end|any/*) ;;
    end/stall)
      if grep -qE "^$lower $n $start stall( |$)" "$known"; then
        echo "[$set] level $n $start: does not end walking (known, scripts/walk-levels/known.txt)"
      else
        echo "[$set] level $n $start FAILED: the walk did not end the level (levels-check ends it)"
        status=1
      fi ;;
    *)
      echo "[$set] level $n $start FAILED: no expectation in scripts/levels/expected.txt (got $got)"
      status=1 ;;
  esac
  if [ "$got" = end ] && grep -qE "^$lower $n $start stall( |$)" "$known"; then
    echo "[$set] level $n $start: now ends walking, update scripts/walk-levels/known.txt"
  fi
  script_errors="$(echo "$line" | sed -E 's/.* errors=([0-9]+) .*/\1/')"
  next_errors="$(echo "$line" | sed -E 's/.* nexterrors=([0-9]+) .*/\1/')"
  if [ "$script_errors" != "0" ] || [ "$next_errors" != "0" ]; then
    echo "[$set] level $n $start FAILED: script errors (errors=$script_errors nexterrors=$next_errors)"
    status=1
  fi
  # A last run's own start is the harness's made-up continue (the floor of the volume that saves it: possibly over a pit), not
  # a place a player starts: only its next level's start (entry=win) counts.
  if [ "$start" = last ]; then
    bad_starts="$(grep -E '^walk start .* entry=win: ' "$log" | grep -c ' ok=no ' || true)"
  else
    bad_starts="$(grep -E '^walk start ' "$log" | grep -c ' ok=no ' || true)"
  fi
  if [ "$bad_starts" != "0" ]; then
    # Starts whose only fault is a blocked camera probe pass when the run is listed as a known camera finding.
    other="$(grep -E '^walk start ' "$log" | grep ' ok=no ' | grep -vc ' camera=blocked ' || true)"
    if [ "$other" = "0" ] && grep -qE "^$lower $n $start camera( |$)" "$known"; then
      echo "[$set] level $n $start: blocked camera at a start (known, scripts/walk-levels/known.txt)"
    else
      echo "[$set] level $n $start FAILED: $bad_starts start(s) not ok"
      starts_bad=$((starts_bad + bad_starts))
      status=1
    fi
  fi
  if [ "$bad_starts" = "0" ] && grep -qE "^$lower $n $start camera( |$)" "$known"; then
    echo "[$set] level $n $start: camera now clear at its starts, update scripts/walk-levels/known.txt"
  fi
  # Stuck gaps: each must be a known finding (scripts/walk-levels/known.txt "SET LEVEL START stuck TARGET").
  for target in $(grep -E '^walk gap .* kind=stuck ' "$log" | sed -E 's/.* target=([^ ]+).*/\1/' | sort -u); do
    if grep -qE "^$lower $n $start stuck $target( |$)" "$known"; then
      echo "[$set] level $n $start: stuck at $target (known, scripts/walk-levels/known.txt)"
    else
      echo "[$set] level $n $start FAILED: a new stuck gap at $target (geometry stops her on the route: see its walk gap line)"
      status=1
    fi
  done
  if [ "${WALK_LEVELS_START_ONLY:-0}" != "1" ]; then
    for target in $(grep -E "^$lower $n $start stuck " "$known" | awk '{print $5}'); do
      grep -qE "^walk gap .* kind=stuck target=$target " "$log" ||
        echo "[$set] level $n $start: no longer stuck at $target, update scripts/walk-levels/known.txt"
    done
  fi
  gaps="$(echo "$walk" | sed -E 's/.* gaps=([0-9]+) .*/\1/')"
  gaps_total=$((gaps_total + gaps))
  if [ -n "$max_gaps" ] && [ "$gaps" -gt "$max_gaps" ]; then
    echo "[$set] level $n $start FAILED: $gaps gaps (at most $max_gaps)"
    status=1
  fi
done <<EOF
$runs
EOF
echo "walk levels check: $ended/$total runs reached their end and the next level; $gaps_total gaps; $starts_bad starts not ok"
exit $status
