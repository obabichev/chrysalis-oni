#!/usr/bin/env bash
# Milestone 6: every menu screen photographed at the four window shapes of the spec (1280x720, 1920x1080, 1024x768 4:3,
# 2560x1080 21:9) in English and Russian, with the game's own --screenshot flag (never a desktop capture) into
# $SHOTS/<screen>-<w>x<h>-<lang>.png (default ~/dev/oni-legal-data/screenshots/m6; never the repository). The screens
# are every --menu name (MenuScreenIds; each settings tab), the pause menu over level 1, the loading screen, the
# death screen (level 1 lost at once) and a challenge's results (the Arena lost at once). Each run gets a throw-away settings file and a prepared save root (slot 1 a
# game at level 4 on Hard, slot 2 damaged, slot 3 empty), so the player's own settings and saves are never read or
# written. Each PNG's size is checked against its shape; if the OS clamps the 21:9 window (a display smaller than
# 2560x1080), that shape is redone at 2240x960 (still 21:9) and reported. Needs a display (windows open and close;
# the mouse is never captured). MENU_SHOTS_SET=AE|VANILLA picks the data set (default VANILLA: it has the intro, so the
# Movies list is longest); SCREENS, SHAPES and LANGS (space-separated) narrow the run. Exit 0 when every picture exists
# with its size. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
set_name="${MENU_SHOTS_SET:-VANILLA}"
var="ONI_DATA_$set_name"
: "${!var:?set $var}"
folder="${!var}"
root="$(cd "$(dirname "$0")/.." && pwd)"
SHOTS="${SHOTS:-$HOME/dev/oni-legal-data/screenshots/m6}"
mkdir -p "$SHOTS"

# Every screen this script photographs (MenuScreenIdTests reads this line: every screen id must be in it).
ALL_SCREENS="main new-game slots earlier chapter movies training settings-controls settings-audio settings-gameplay settings-video pause pause-items pause-weapons pause-diary pause-moves help confirm-delete test loading challenges challenge-results death"
screens="${SCREENS:-$ALL_SCREENS}"
shapes="${SHAPES:-1280x720 1920x1080 1024x768 2560x1080}"
langs="${LANGS:-en ru}"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
for sub in saves-ae saves-vanilla; do
  mkdir -p "$work/saves/$sub"
  cat > "$work/saves/$sub/slot-1.json" <<'JSON'
{"version":2,"difficulty":"hard","created":"2026-10-24T03:00:00Z","written":"2026-10-24T05:30:00Z","playSeconds":5025,
 "last":4,"reached":[1,2,3,4]}
JSON
  printf '{"version":2,"difficulty":"normal","created":"2026-10-2' > "$work/saves/$sub/slot-2.json"
done

# args SCREEN: the game's arguments for that screen.
args() {
  case "$1" in
    pause) echo "--level=1 --play --menu=pause --no-overlay --settle=120" ;;
    earlier) echo "--level=1 --play --menu=earlier --no-overlay --settle=120" ;;
    pause-items|pause-weapons|pause-diary|pause-moves) echo "--level=2 --from-save=1 --play --menu=$1 --no-overlay --settle=120" ;;
    death) echo "--level=1 --play --exec=0:lose --no-overlay --settle=200" ;;
    challenge-results) echo "--challenge=arena --exec=0:lose --no-overlay --settle=200" ;;
    *) echo "--menu=$1" ;;
  esac
}

# shoot SCREEN SHAPE LANG: one run; prints the PNG's size ("WxH") or "missing".
shoot() {
  local png="$SHOTS/$1-$2-$3.png"
  rm -f "$png"
  # shellcheck disable=SC2046
  # Godot's file log goes to a temp folder, not the user's own log folder (a check round would rotate their play logs away).
  ONI_DATA="$folder" "$GODOT" --log-file "$work/godot.log" --resolution "$2" --path "$root/game" -- $(args "$1") --language="$3" \
    --settings="$work/settings.cfg" --save-root="$work/saves" --screenshot="$png" > "$work/run.log" 2>&1 || true
  if [ -f "$png" ]; then
    file "$png" | sed -E 's/.*PNG image data, ([0-9]+) x ([0-9]+).*/\1x\2/'
  else
    echo missing
  fi
}

status=0
count=0
for shape in $shapes; do
  for screen in $screens; do
    for lang in $langs; do
      size="$(shoot "$screen" "$shape" "$lang")"
      taken="$shape"
      if [ "$size" != "$shape" ] && [ "$shape" = "2560x1080" ] && [ "$size" != "missing" ]; then
        echo "clamped: $screen $shape $lang came out $size; redone at 2240x960"
        rm -f "$SHOTS/$screen-$shape-$lang.png"
        taken="2240x960"
        size="$(shoot "$screen" "$taken" "$lang")"
      fi
      if [ "$size" = "$taken" ]; then
        count=$((count + 1))
      else
        echo "FAILED: $screen $taken $lang: $size"
        grep -E '^(ERROR|SCRIPT ERROR)|Exception' "$work/run.log" | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true
        status=1
      fi
    done
  done
done
echo "menu-shots $(echo "$set_name" | tr 'A-Z' 'a-z'): $count pictures in $SHOTS"
exit $status
