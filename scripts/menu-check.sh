#!/usr/bin/env bash
# Menu check (milestone 6 spec §4, Task 11). Each of our own step files in scripts/menu-runs/ (the step language is
# documented on OniNextgen.Game.Menus.MenuScript) drives the game from its main menu with --menu-input in each data set,
# with a fresh throw-away save root and settings file (the player's saves and settings are never read or written): New
# Game, a script save reached by the playthrough route, Quit to main menu and Continue; a quit during level 1's opening;
# autosaves, deaths, restores and damaged files; slots and their files; the objective page's keys (R-ObjectiveClose). One line
# per run and set: "menu RUN SET: steps S/S slot=N level=L difficulty=D" (the slot Continue would start at the end). Pass: exit 0 (every run's every step passed: Godot exits 0,
# never 10) and no exception or ERROR line. MENU_HEADLESS=1 runs headless (about 3 min); otherwise windowed (the mouse is
# never captured), both at a fixed 60 ticks per frame. A run that Godot aborts (exit 134) after printing its line is
# retried once (as playthrough-check.sh does). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0
display=()
[ "${MENU_HEADLESS:-0}" = "1" ] && display=(--headless)

# attempt FOLDER RUN: one Godot run with a fresh save root and settings file; sets out, code and line.
attempt() {
  local saves
  saves="$(mktemp -d)"
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  code=0
  out="$(ONI_DATA="$1" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --log-file "$saves/godot.log" --path "$root/game" -- --menu-input="$2" \
    --save-root="$saves" --settings="$saves/settings.cfg" 2>&1)" || code=$?
  rm -rf "$saves"
  line="$(echo "$out" | grep -E '^menu [a-z0-9-]+ (ae|vanilla): ' | tail -1 || true)"
}

for run in "$root"/scripts/menu-runs/*.txt; do
  name="$(basename "$run" .txt)"
  for set in AE VANILLA; do
    var="ONI_DATA_$set"
    folder="${!var}"
    note=""
    attempt "$folder" "$run"
    if [ "$code" -eq 134 ] && [ -n "$line" ]; then
      echo "[$set] Godot aborted (exit 134) after the menu line, retrying once"
      note=" (after a retry)"
      attempt "$folder" "$run"
    fi
    errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^menu run failed' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
    if [ "$code" -eq 0 ] && [ -n "$line" ] && [ -z "$errors" ]; then
      echo "[$set] $line$note"
    else
      echo "[$set] menu $name FAILED (exit $code)$note $line"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$line" ] && echo "$out" | tail -20
      status=1
    fi
  done
done
exit $status
