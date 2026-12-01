#!/bin/bash
# Runs the whole check round headless: build, unit tests, then every check script (challenges last), each logged to LOGDIR.
# Usage: bash scripts/all-checks.sh LOGDIR   (needs ONI_DATA_AE, ONI_DATA_VANILLA, ONI_REFERENCE set)
# Prints one "NAME exit=N" line per step and the levels summary. Takes about 3 hours.
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet" DOTNET_SYSTEM_NET_DISABLEIPV6=1 NuGetAudit=false
export AI_HEADLESS=1 MENU_HEADLESS=1 PLAYTHROUGH_HEADLESS=1 SCRIPT_HEADLESS=1 WALK_HEADLESS=1 DUEL_HEADLESS=1 \
  RANGE_HEADLESS=1 LEVELS_HEADLESS=1 FIGHTS_HEADLESS=1 SAVES_HEADLESS=1
: "${ONI_DATA_AE:?set ONI_DATA_AE}" "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
L="${1:?usage: all-checks.sh LOGDIR}"
mkdir -p "$L"
cd "$(dirname "$0")/.." || exit 1
git rev-parse --short HEAD
dotnet build game/OniNextgen.Game.csproj > "$L/build.log" 2>&1; echo "build exit=$?"
dotnet test tests/OniNextgen.Formats.Tests > "$L/tests.log" 2>&1; echo "tests exit=$?"
grep -E 'Passed!|Failed!' "$L/tests.log" | cut -c1-120
failed=0
for c in walk duel range script playthrough ai menu levels fights saves walk-levels challenges; do
  bash "scripts/$c-check.sh" > "$L/$c.log" 2>&1; code=$?
  echo "$c exit=$code"
  [ "$code" -ne 0 ] && failed=1
done
grep -h 'levels check:' "$L/levels.log" | tail -1
grep -h 'walk levels check:' "$L/walk-levels.log" | tail -1
exit $failed
