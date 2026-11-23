#!/usr/bin/env bash
# Fight sweep (demo D8; docs/formats/level-completion.md §4). For every level of both data sets the harness's player
# (--fights=K, ObjectiveDriver with FightSweep) plays from each save point; before she kills a hostile character nobody has
# fought yet she stands in its sight for ten seconds (invincible, then tapping a pistol), so every AI of the level gets a real
# fight. Each run prints "fights ..." lines: stop (where she stood, hits on her), char (shots, hits on her, on friends and
# neutrals, alarm and gun runs, falls, how long it saw her and did nothing), death (killed by an AI, a fall or a script),
# fall, teams (who is hostile to whom, shots between teams), anomaly (one stable fact per line) and run (the totals, with
# the median and worst tick in ms). A second pass replays each level's save point 0 up to its hottest stop (most hits on
# her) and has her stand there at Normal, hurtable: "fights stand ... seconds=S died=yes|no"; the table is printed.
# Judged against scripts/fights/expected.txt: a kind of anomaly in a level over its "limit" (distinct facts over the level's
# runs; none listed: 0), a death that loses the level by anything but the scripts unless listed, a level's shots under its
# "shots" floor, a stand under its "stand" floor, a script error or an exception fails. A small change to the simulation
# reshuffles who falls or is blocked, so kinds get budgets rather than names. Tick costs are shown, not judged (they
# prove nothing on a loaded machine).
# Pass: exit 0. FIGHTS_HEADLESS=1 runs headless; otherwise windowed (no FPS judgement). FIGHTS_LEVELS="3 8",
# FIGHTS_SETS="VANILLA" narrow the runs; FIGHTS_JOBS (default 4) runs that many at once; FIGHTS_OUT=DIR keeps every log.
# FIGHTS_STAND=0 skips the second pass. FIGHTS_SAVE_EVERY=N captures and restores the world in place every N ticks
# (--save-every; mid-level saves spec §8.6). FIGHTS_DIFFICULTY=easy|normal|hard plays every run at that difficulty
# (--difficulty; default Normal; the expectations are Normal's). A run that Godot aborts (exit 134) is retried once, and says so; a stand run that
# exits badly fails (it has no stand line, which alone would read as the level ending first). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
root="$(cd "$(dirname "$0")/.." && pwd)"

# One run (through xargs): SET LEVEL POINT [STOP]; writes $FIGHTS_RUN_DIR/SET-LEVEL-POINT[-standSTOP].log and .code.
if [ "${1:-}" = "--one" ]; then
  set_name="$2" level="$3" point="$4" stop="${5:-}" dir="$FIGHTS_RUN_DIR"
  var="ONI_DATA_$set_name"
  folder="${!var}"
  every=(); [ -n "${FIGHTS_SAVE_EVERY:-}" ] && every=(--save-every="$FIGHTS_SAVE_EVERY")
  [ -n "${FIGHTS_DIFFICULTY:-}" ] && every+=(--difficulty="$FIGHTS_DIFFICULTY")
  display=()
  [ "${FIGHTS_HEADLESS:-0}" = "1" ] && display=(--headless)
  stand=()
  name="$set_name-$level-$point"
  if [ -n "$stop" ]; then
    stand=(--fights-stand="$stop")
    name="$name-stand"
  fi
  log="$dir/$name.log"
  for try in 1 2; do
    code=0
    # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
    ONI_DATA="$folder" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --log-file "$log.godot" --path "$root/game" -- --level="$level" \
      --fights="$point" ${stand[@]+"${stand[@]}"} ${every[@]+"${every[@]}"} --no-intro > "$log" 2>&1 || code=$?
    if [ "$code" -eq 134 ] && [ "$try" = 1 ]; then
      echo "aborted (exit 134), retried once" > "$dir/$name.note"
      continue
    fi
    break
  done
  echo "$code" > "$dir/$name.code"
  exit 0
fi

: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
expected="$root/scripts/fights/expected.txt"
levels="${FIGHTS_LEVELS:-1 2 3 4 6 8 9 10 11 12 13 14 18 19}"
sets="${FIGHTS_SETS:-VANILLA AE}"
jobs="${FIGHTS_JOBS:-4}"
if [ -n "${FIGHTS_OUT:-}" ]; then
  out="$FIGHTS_OUT"
  mkdir -p "$out"
else
  out="$(mktemp -d)"
  trap 'rm -rf "$out"' EXIT
fi
run_all() { [ -z "$1" ] || printf '%s' "$1" | FIGHTS_RUN_DIR="$out" xargs -P "$jobs" -L 1 "$0" --one; }

# The start of every level, then the other save points those runs name, then the stand at each level's hottest stop.
runs=""
for set in $sets; do for n in $levels; do runs="$runs$set $n 0
"; done; done
run_all "$runs"
later=""
stands=""
for set in $sets; do
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  for n in $levels; do
    log="$out/$set-$n-0.log"
    for k in $(grep -E "^fights saves $lower $n " "$log" 2>/dev/null | sed -E 's/.*points=//' | tr ',' ' '); do later="$later$set $n $k
"; done
    stop="$(grep -E "^fights stop $lower $n save=0 " "$log" 2>/dev/null \
      | awk '{ n=$6; h=$0; sub(/.* hits=/, "", h); sub(/ .*/, "", h); if (best=="" || h+0 > max) { max=h+0; best=n } } END { print best }' || true)"
    [ -n "$stop" ] && stands="$stands$set $n 0 $stop
"
  done
done
run_all "$later"
[ "${FIGHTS_STAND:-1}" = "1" ] && run_all "$stands"

status=0
seen="$(mktemp)"
trap 'rm -f "$seen"; [ -n "${FIGHTS_OUT:-}" ] || rm -rf "$out"' EXIT
want() { grep -E "^$1 " "$expected" 2>/dev/null | head -1 | awk '{print $NF}' || true; }
while read -r set n point; do
  [ -z "$set" ] && continue
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  log="$out/$set-$n-$point.log"
  code="$(cat "$out/$set-$n-$point.code" 2>/dev/null || echo missing)"
  line="$(grep -E '^fights run ' "$log" 2>/dev/null | tail -1 || true)"
  errors="$(grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' "$log" 2>/dev/null | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
  if [ "$code" != "0" ] || [ -z "$line" ] || [ -n "$errors" ]; then
    echo "[$set] level $n save $point FAILED (exit $code) $line"
    [ -n "$errors" ] && echo "$errors" | sed "s/^/[$set]   /"
    [ -z "$line" ] && tail -20 "$log" 2>/dev/null | sed "s/^/[$set]   /"
    status=1
    continue
  fi
  echo "$line$( [ -f "$out/$set-$n-$point.note" ] && echo " ($(cat "$out/$set-$n-$point.note"))" )"
  grep -E '^fights teams ' "$log" | sed 's/^fights //'
  grep -E '^fights anomaly ' "$log" | sed -E "s/^fights anomaly [a-z]+ [0-9]+ save=[0-9]+ //; s/^/$lower $n /" >> "$seen" || true
  if [ "$point" = "0" ] && [ -n "$(want "shots $lower $n")" ]; then
    shots="$(echo "$line" | sed -E 's/.* shots=([0-9]+) .*/\1/')"
    floor="$(want "shots $lower $n")"
    if [ "$shots" -lt "$floor" ]; then echo "[$set] level $n FAILED: $shots shots, the floor is $floor"; status=1; fi
  fi
done <<EOF_RUNS
$runs$later
EOF_RUNS
# Every level's distinct facts of each kind against its limit; a losing death must be listed by name.
for key in $(sort -u "$seen" | awk '{print $1":"$2":"$3}' | sort -u); do
  lower="${key%%:*}"; rest="${key#*:}"; n="${rest%%:*}"; kind="${rest#*:}"
  count="$(sort -u "$seen" | awk -v s="$lower" -v l="$n" -v k="$kind" '$1==s && $2==l && $3==k' | wc -l | tr -d ' ')"
  if [ "$kind" = "losing-death" ]; then
    while read -r fact; do
      grep -qxF "anomaly $fact" "$expected" || { echo "[$lower] level $n FAILED: $fact"; status=1; }
    done <<FACTS
$(sort -u "$seen" | awk -v s="$lower" -v l="$n" '$1==s && $2==l && $3=="losing-death"')
FACTS
    continue
  fi
  limit="$(want "limit $lower $n $kind")"
  if [ "$count" -gt "${limit:-0}" ]; then
    echo "[$lower] level $n FAILED: $count $kind facts, the limit is ${limit:-0}:"
    sort -u "$seen" | awk -v s="$lower" -v l="$n" -v k="$kind" '$1==s && $2==l && $3==k {print "   " $0}' | head -8
    status=1
  fi
done
echo "stand: set level stop seconds died hits focus by"
while read -r set n point stop; do
  [ -z "$set" ] && continue
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  log="$out/$set-$n-0-stand.log"
  line="$(grep -E '^fights stand ' "$log" 2>/dev/null | tail -1 || true)"
  field() { echo "$line" | sed -E "s/.* $1=([^ ]*).*/\1/"; }
  code="$(cat "$out/$set-$n-0-stand.code" 2>/dev/null || echo missing)"
  # A crashed stand run has no stand line either; it is a failure, not "the level ended first" (AE level 4, 2026-11-23:
  # a Bus error read as an early end).
  if [ "$code" != "0" ]; then
    echo "stand: $lower $n stop $stop FAILED (exit $code)"
    echo "[$set] level $n stand FAILED (exit $code)"
    tail -20 "$log" 2>/dev/null | sed "s/^/[$set]   /"
    status=1
    continue
  fi
  if [ -z "$line" ]; then
    echo "stand: $lower $n stop $stop did not stand (the level ended first)"
    [ -n "$(want "stand $lower $n")" ] && { echo "[$set] level $n FAILED: no stand"; status=1; }
    continue
  fi
  echo "stand: $lower $n $stop $(field seconds) $(field died) $(field hits) $(field focus) $(field by)"
  floor="$(want "stand $lower $n")"
  if [ -n "$floor" ] && [ "$(awk -v a="$(field seconds)" -v b="$floor" 'BEGIN { print (a + 0 < b + 0) ? 1 : 0 }')" = 1 ]; then
    echo "[$set] level $n FAILED: she stood $(field seconds) s, the floor is $floor"
    status=1
  fi
done <<EOF_STANDS
$( [ "${FIGHTS_STAND:-1}" = "1" ] && printf '%s' "$stands" )
EOF_STANDS
echo "fights check: $([ "$status" = 0 ] && echo passed || echo FAILED)"
exit $status
