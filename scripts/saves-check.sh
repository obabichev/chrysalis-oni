#!/usr/bin/env bash
# Saves check (mid-level saves spec §8.5–§8.8). For every level of both data sets, with real collision and so one physics
# space: the harness's player (--saves=K, ObjectiveDriver with FightSweep) plays from each save point; at seeded ticks, and
# whenever a coverage row is live with fewer than two saves behind it, the world is captured and a stretch of SAVES_WINDOW
# ticks runs on, its input and the harness's own actions taped. The snapshot is then restored in place, the tape replays,
# and hash by hash, then byte by byte, the replay must equal the first run; the harness then goes on from the restored world.
# Each run prints: "saves bad ..." (the first tick and section that differ), "saves cover ... row=R count=N" (what was live
# at save moments), "saves frame ..." (capture and restore cost, size) and "saves run ...: windows=W ticks=T mismatches=M errors=E".
# Scenes (ours): the AI scenarios of scripts/ai-check.sh (scripts/ai-scenarios/), which bring about what the sweep rarely
# does (the bosses' moves, a thrown character), each with the same check riding it (--saves-check); a scene must still pass.
# End to end (SAVES_E2E, default on): each level's --drive=first and --fights=0, plain and with --save-every=SAVES_EVERY; the
# final ticks= and hash= must be equal (spec §8.6). The plain run passes --reset-every=SAVES_EVERY: a new physics space at the same
# moments, as the restores have, since Godot's answers at ties depend on the space's history and no snapshot holds it (AE level 9's
# fights parted by 0.002 units in a knockdown's slide, 2026-11-08).
# Judged: an exception, a script error, a mismatch, an end-to-end difference, a level's start run with no "saves points" line
# (its later save points would silently not run), or a coverage row at zero for a set without a "gap SET ROW reason" line in
# scripts/saves/expected.txt fails. Tick and frame costs are shown; capturemax is judged only windowed (it proves nothing on a
# loaded machine: see uptime first).
# Pass: exit 0. SAVES_HEADLESS=1 runs headless; otherwise windowed. SAVES_LEVELS="3 8", SAVES_SETS="VANILLA" narrow the runs;
# SAVES_JOBS (default 4) runs that many at once; SAVES_OUT=DIR keeps every log; SAVES_WINDOW (default 900, spec: 600–1800);
# SAVES_EVERY (default 3600); SAVES_SEED (default 1); SAVES_SCENES (the scenes, FILE:LEVEL:SAVE; empty: none). A run Godot aborts (exit 134) is retried once, and says so.
# Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
root="$(cd "$(dirname "$0")/.." && pwd)"

# One run (through xargs): NAME SET LEVEL ARG...; writes $SAVES_RUN_DIR/NAME.log and .code.
if [ "${1:-}" = "--one" ]; then
  name="$2" set_name="$3" level="$4"
  shift 4
  var="ONI_DATA_$set_name"
  folder="${!var}"
  display=()
  [ "${SAVES_HEADLESS:-0}" = "1" ] && display=(--headless)
  log="$SAVES_RUN_DIR/$name.log"
  for try in 1 2; do
    code=0
    # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
    ONI_DATA="$folder" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --log-file "$log.godot" --path "$root/game" -- --level="$level" "$@" --no-intro > "$log" 2>&1 || code=$?
    if [ "$code" -eq 134 ] && [ "$try" = 1 ]; then
      echo "aborted (exit 134), retried once" > "$SAVES_RUN_DIR/$name.note"
      continue
    fi
    break
  done
  echo "$code" > "$SAVES_RUN_DIR/$name.code"
  exit 0
fi

: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
expected="$root/scripts/saves/expected.txt"
levels="${SAVES_LEVELS:-1 2 3 4 6 8 9 10 11 12 13 14 18 19}"
sets="${SAVES_SETS:-VANILLA AE}"
jobs="${SAVES_JOBS:-4}"
window="${SAVES_WINDOW:-900}"
every="${SAVES_EVERY:-3600}"
seed="${SAVES_SEED:-1}"
# Spec §8.7's rows, then ours (SaveCheck.ExtraRows: a player conversation, a console's hold, a turret aiming, a laser on, an AI
# fighting her), judged alike.
rows="throw film console-use neutral-talk alarm-run gun-run boss-move door-moving stalled-task modal cutscene countdown particle-with-shooter removed-fighter player-talk console-hold turret-aiming laser-on ai-fighting"
if [ -n "${SAVES_OUT:-}" ]; then
  out="$SAVES_OUT"
  mkdir -p "$out"
else
  out="$(mktemp -d)"
  trap 'rm -rf "$out"' EXIT
fi
run_all() { [ -z "$1" ] || printf '%s' "$1" | SAVES_RUN_DIR="$out" xargs -P "$jobs" -L 1 "$0" --one; }
saves_args="--saves-seed=$seed --saves-window=$window"

# The start of every level and the scenes, then the other save points the start runs name.
first=""
for set in $sets; do for n in $levels; do first="$first$set-$n-0 $set $n --saves=0 $saves_args
"; done; done
scenes=""
for run in ${SAVES_SCENES-level1:1:4 level2:2:0 level3:3:2 boss3:3:1 boss8:8:4 boss8jet:8:4 boss12:12:4 boss19muro:19:4 boss19mutant:19:4}; do
  file="${run%%:*}"; rest="${run#*:}"; n="${rest%%:*}"; save="${rest#*:}"
  case " $levels " in *" $n "*) ;; *) continue ;; esac
  for set in $sets; do
    # As in ai-check.sh: AE's level 12 runs vanilla's story scripts; the vanilla run covers the fight.
    [ "$file$set" = "boss12AE" ] && continue
    scenes="$scenes$set-$n-scene-$file $set $n --from-save=$save --playthrough=$root/scripts/ai-scenarios/$file.txt --saves-check $saves_args
"
  done
done
run_all "$first$scenes"
status=0
later=""
for set in $sets; do
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  for n in $levels; do
    points="$(grep -E "^saves points $lower $n " "$out/$set-$n-0.log" 2>/dev/null | tail -1 || true)"
    if [ -z "$points" ]; then
      echo "[$set-$n-0] FAILED: no \"saves points\" line, so its later save points cannot run"
      status=1
      continue
    fi
    for k in $(echo "$points" | sed -E 's/.*points=//' | tr ',' ' '); do
      later="$later$set-$n-$k $set $n --saves=$k $saves_args
"
    done
  done
done
run_all "$later"

cover="$(mktemp)"
trap 'rm -f "$cover"; [ -n "${SAVES_OUT:-}" ] || rm -rf "$out"' EXIT
while read -r name set n rest; do
  [ -z "$name" ] && continue
  log="$out/$name.log"
  code="$(cat "$out/$name.code" 2>/dev/null || echo missing)"
  line="$(grep -E '^saves run ' "$log" 2>/dev/null | tail -1 || true)"
  errors="$(grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' "$log" 2>/dev/null | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
  if [ "$code" != "0" ] || [ -z "$line" ] || [ -n "$errors" ]; then
    echo "[$name] FAILED (exit $code) $line"
    [ -n "$errors" ] && echo "$errors" | sed "s/^/[$name]   /"
    [ -z "$line" ] && tail -20 "$log" 2>/dev/null | sed "s/^/[$name]   /"
    status=1
    continue
  fi
  echo "$line$( [ -f "$out/$name.note" ] && echo " ($(cat "$out/$name.note"))" )"
  grep -E '^saves frame ' "$log" | sed 's/^saves //' || true
  mismatches="$(echo "$line" | sed -E 's/.* mismatches=([0-9]+).*/\1/')"
  if [ "$mismatches" != "0" ]; then
    echo "[$name] FAILED: $mismatches mismatches"
    grep -E '^saves bad ' "$log" | head -5 | sed "s/^/[$name]   /" || true
    status=1
  fi
  grep -E '^saves cover ' "$log" >> "$cover" || true
done <<EOF_RUNS
$first$scenes$later
EOF_RUNS

# The coverage table (spec §8.7): a row at zero for a set is a gap to close, or to explain in expected.txt.
printf 'coverage: %-24s' row
for set in $sets; do printf ' %8s' "$(echo "$set" | tr '[:upper:]' '[:lower:]')"; done
echo
for row in $rows; do
  printf 'coverage: %-24s' "$row"
  for set in $sets; do
    lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
    count="$(awk -v s="$lower" -v r="row=$row" '$3==s && $6==r { split($7,c,"="); n+=c[2] } END { print n+0 }' "$cover")"
    printf ' %8s' "$count"
    if [ "$count" = 0 ]; then
      if grep -qE "^gap $lower $row " "$expected" 2>/dev/null; then
        reasons="${reasons:-}coverage:   $lower $row: $(grep -E "^gap $lower $row " "$expected" | head -1 | cut -d' ' -f4-)
"
      else
        gaps="${gaps:-}$lower $row
"
      fi
    fi
  done
  echo
done
[ -n "${reasons:-}" ] && printf 'coverage: rows at zero, with their reasons:\n%s' "$reasons"
if [ -n "${gaps:-}" ]; then
  printf '%s' "$gaps" | while read -r s r; do echo "[$s] FAILED: row $r is empty, with no reason in scripts/saves/expected.txt"; done
  status=1
fi

# End to end (spec §8.6): the same run, plain and with a save and restore every SAVES_EVERY ticks.
if [ "${SAVES_E2E:-1}" = "1" ]; then
  e2e=""
  for set in $sets; do for n in $levels; do
    e2e="$e2e$set-$n-drive $set $n --drive=first --reset-every=$every
$set-$n-drive-every $set $n --drive=first --save-every=$every
$set-$n-fights $set $n --fights=0 --reset-every=$every
$set-$n-fights-every $set $n --fights=0 --save-every=$every
"
  done; done
  run_all "$e2e"
  field() { echo "$1" | sed -E "s/.* $2=([^ ]*).*/\1/"; }
  # A run's exit and log, judged as the check runs are: nothing when clean, else its exit, its error and exception lines, its
  # "saves bad" lines (a restore's camera that came back otherwise).
  problems() {
    local code
    code="$(cat "$out/$1.code" 2>/dev/null || echo missing)"
    [ "$code" = 0 ] || echo "exit $code$( [ -f "$out/$1.note" ] && echo " ($(cat "$out/$1.note"))" )"
    grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^saves bad ' "$out/$1.log" 2>/dev/null | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true
  }
  for set in $sets; do for n in $levels; do for what in drive:levels\ level fights:fights\ run; do
    kind="${what%%:*}"; pattern="${what#*:}"
    plain="$(grep -E "^$pattern " "$out/$set-$n-$kind.log" 2>/dev/null | tail -1 || true)"
    cut="$(grep -E "^$pattern " "$out/$set-$n-$kind-every.log" 2>/dev/null | tail -1 || true)"
    bad=""
    for run in "$set-$n-$kind" "$set-$n-$kind-every"; do
      found="$(problems "$run")"
      [ -n "$found" ] && bad="$bad$(echo "$found" | sed "s/^/[$run]   /")
"
    done
    if [ -n "$bad" ]; then
      echo "[$set] level $n $kind FAILED: a run exited badly or logged an error"
      printf '%s' "$bad"
      status=1
    elif [ -z "$plain" ] || [ -z "$cut" ]; then
      echo "[$set] level $n $kind FAILED: a run printed no line"
      status=1
    elif [ "$(field "$plain" ticks)" != "$(field "$cut" ticks)" ] || [ "$(field "$plain" hash)" != "$(field "$cut" hash)" ]; then
      echo "[$set] level $n $kind FAILED: ticks=$(field "$plain" ticks) hash=$(field "$plain" hash), with saves ticks=$(field "$cut" ticks) hash=$(field "$cut" hash)"
      status=1
    else
      restores="$(grep -E '^saves every ' "$out/$set-$n-$kind-every.log" 2>/dev/null | sed -E 's/.*restores=//' | tail -1)"
      echo "e2e: $set $n $kind same ticks=$(field "$plain" ticks) hash=$(field "$plain" hash) restores=${restores:-?}"
    fi
  done; done; done
fi
# What a restore's sound resync started (carried item 11): heard once on the restored tick, never again on the ticks after (no
# resync cue left in the world after its first step, no sound the player holds itself started twice).
sounds="$(cat "$out"/*.log 2>/dev/null | grep -E '^saves sound ' || true)"
if [ -n "$sounds" ]; then
  echo "sound: $(echo "$sounds" | wc -l | tr -d ' ') restores read, $(echo "$sounds" | grep -vc ' resync=0 ' || true) with sounds to resync, $(echo "$sounds" | sed -E 's/.* resync=([0-9]+).*/\1/' | awk '{ n += $1 } END { print n+0 }') starts in all"
  if echo "$sounds" | grep -qE ' (again|stale)=[1-9]'; then
    echo "$sounds" | grep -E ' (again|stale)=[1-9]' | head -5 | sed 's/^/[sound] FAILED: heard twice: /'
    status=1
  fi
fi
echo "saves check: $([ "$status" = 0 ] && echo passed || echo FAILED)"
exit $status
