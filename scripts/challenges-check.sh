#!/usr/bin/env bash
# Challenge levels check (challenge spec §5). For each challenge (arena, range) of both data sets, Play loads it from
# game/challenges/ and the wave director runs its first CHALLENGES_WAVES (default 3; a level with fewer counts as passed once won,
# so CHALLENGES_WAVES=10 runs every wave of both) waves while the check driver keeps
# Konoko invincible at her start (--challenge-check). Every enemy must spawn, reach her (within 4 m, or hit her with a
# shot) and die; the driver kills it 30 ticks after it reached her. One line per run:
# "challenge NAME SET: waves=W/W spawned=S reached=R killed=K respawned=X ticks=T hash=H".
# Pass: exit 0, the line without FAILED, no exception or ERROR line, and no file under the run's save root (a challenge
# writes no slot, autosave or suspend save). Always headless, at a fixed 60 ticks per frame.
# CHALLENGES_FPS=1 (only when nobody is at the machine: it opens a window) also measures each challenge's frame rate with
# --frame-stats=10 after --settle=300 frames: at least 60 fps. A run that Godot aborts (exit 134) after printing its line
# is retried once. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
waves="${CHALLENGES_WAVES:-3}"
status=0

# attempt FOLDER NAME: one headless check run with a fresh save root and settings file; sets out, code, line and written.
attempt() {
  local tmp
  tmp="$(mktemp -d "${TMPDIR:-/tmp}/oni-challenge.XXXXXX")"
  code=0
  out="$(ONI_DATA="$1" "$GODOT" --headless --fixed-fps 60 --log-file "$tmp/godot.log" --path "$root/game" -- --challenge="$2" \
    --challenge-check="$waves" --settings="$tmp/settings.cfg" --save-root="$tmp/saves" 2>&1)" || code=$?
  written="$(find "$tmp/saves" -type f 2>/dev/null | wc -l | tr -d ' ' || true)"
  rm -rf "$tmp"
  line="$(echo "$out" | grep -E '^challenge [a-z]+ (ae|vanilla): ' | tail -1 || true)"
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for name in arena range; do
    note=""
    attempt "$folder" "$name"
    if [ "$code" -eq 134 ] && [ -n "$line" ]; then
      echo "[$set] Godot aborted (exit 134) after the challenge line, retrying once"
      note=" (after a retry)"
      attempt "$folder" "$name"
    fi
    errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
    if [ "$code" -eq 0 ] && [ -n "$line" ] && ! echo "$line" | grep -qw FAILED && [ -z "$errors" ] && [ "$written" = "0" ]; then
      echo "[$set] $line$note"
    else
      echo "[$set] challenge $name FAILED (exit $code, $written files written)$note $line"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$line" ] && echo "$out" | tail -20
      status=1
    fi
    if [ "${CHALLENGES_FPS:-0}" = "1" ]; then
      tmp="$(mktemp -d "${TMPDIR:-/tmp}/oni-challenge-fps.XXXXXX")"
      fps_out="$(ONI_DATA="$folder" "$GODOT" --log-file "$tmp/godot.log" --path "$root/game" -- --challenge="$name" --frame-stats=10 --settle=300 \
        --settings="$tmp/settings.cfg" --save-root="$tmp/saves" 2>&1 || true)"
      rm -rf "$tmp"
      fps="$(echo "$fps_out" | grep -E '^frame-stats ' | tail -1 | sed -nE 's/.* fps=([0-9.]+) .*/\1/p' || true)"
      if [ -n "$fps" ] && awk -v f="$fps" 'BEGIN { exit !(f >= 60) }'; then
        echo "[$set] challenge $name fps=$fps"
      else
        echo "[$set] challenge $name FAILED: fps=${fps:-none} (at least 60 after --settle=300)"
        status=1
      fi
    fi
  done
done
exit $status
