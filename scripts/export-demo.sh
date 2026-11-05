#!/usr/bin/env bash
# Demo builds (demo D1): exports the macOS universal app (ad-hoc signed, not notarized) and the Windows x86_64 build with
# the presets in game/export_presets.cfg, and zips each with the tester README (docs/TESTERS.md, docs/TESTERS.ru.md).
# Output, outside the repo: ${ONI_BUILDS:-~/dev/oni-builds}/<version>/oni-nextgen-<version>-<commit>-{macos,windows}
# (a folder and its .zip). The version is project.godot's application/config/version; the commit (short hash, "+" when
# tracked files have uncommitted changes) is baked into the build as res://build_stamp.txt (gitignored, removed again
# afterwards) and shown in the main menu and at the top of the log.
#
# Needs the Godot .NET export templates of the installed Godot (Editor > Manage Export Templates, or the official
# Godot_v<version>_mono_export_templates.tpz unpacked into ~/Library/Application Support/Godot/export_templates/<version>/)
# and the .NET 8 SDK (dotnet on PATH, or DOTNET_ROOT).
#
# The .NET part is published here rather than trusted to Godot's exporter: on macOS Godot always runs
# /usr/local/share/dotnet/dotnet when that file exists (GodotTools DotNetFinder), which on this machine is an old .NET 6
# SDK that cannot build the project, so its own publish step fails. The script publishes the project for each runtime
# exactly as Godot does (dotnet publish -c ExportRelease -r RID --self-contained -p:GodotTargetPlatform=PLATFORM), puts it
# where an exported Godot .NET game looks for it (data_OniNextgen.Game_<platform>_<arch>, in Contents/Resources on macOS,
# beside the .exe on Windows) and signs the app again (ad-hoc). Works with macOS's bash 3.2.
#
# Our own flags reach an exported build only after "--" (Main reads OS.GetCmdlineUserArgs), as with godot-mono:
#   "Oni Nextgen.app/Contents/MacOS/oni-nextgen" --log-file /tmp/x.log -- --settings=/tmp/s.cfg --save-root=/tmp/saves
#   open "Oni Nextgen.app" --args -- --unlock-all          OniNextgen.exe -- --unlock-all
# (Godot's own options, e.g. --headless, --log-file, --fixed-fps, go before the "--".)
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
root="$(cd "$(dirname "$0")/.." && pwd)"
game="$root/game"
assembly="OniNextgen.Game"

version="$(sed -n 's/^config\/version="\(.*\)"$/\1/p' "$game/project.godot")"
[ -n "$version" ] || { echo "no application/config/version in game/project.godot"; exit 1; }
commit="$(git -C "$root" rev-parse --short HEAD)"
[ -z "$(git -C "$root" status --porcelain --untracked-files=no)" ] || commit="$commit+"
godot_version="$("$GODOT" --version | sed 's/\.official.*//')"
templates="$HOME/Library/Application Support/Godot/export_templates/$godot_version"
[ -f "$templates/macos.zip" ] && [ -f "$templates/windows_release_x86_64.exe" ] || {
  echo "export templates for $godot_version missing in $templates (install them first, see the header of this script)"
  exit 1
}

out="${ONI_BUILDS:-$HOME/dev/oni-builds}/$version"
name="oni-nextgen-$version-${commit%+}$([ "${commit%+}" != "$commit" ] && echo -dirty || true)"
mac="$out/$name-macos"
win="$out/$name-windows"
logs="$out/logs"
mkdir -p "$out" "$logs"
rm -rf "$mac" "$win" "$mac.zip" "$win.zip"
mkdir -p "$mac" "$win"

echo "$commit" > "$game/build_stamp.txt"
publish_tmp="$(mktemp -d)"
# Godot's exporter writes a .uid beside every script that has none: the ones it adds (untracked) are removed again.
git -C "$root" ls-files --others --exclude-standard -- 'game/*.uid' > "$publish_tmp/uids-before"
cleanup() {
  rm -f "$game/build_stamp.txt"
  git -C "$root" ls-files --others --exclude-standard -- 'game/*.uid' | grep -vxF -f "$publish_tmp/uids-before" |
    while IFS= read -r f; do rm -f "$root/$f"; done || true
  rm -rf "$publish_tmp"
}
trap cleanup EXIT

# export PRESET PATH LOG: a Godot release export; fails on any error except Godot's own .NET publish step (done below).
export_preset() {
  local code=0
  "$GODOT" --headless --path "$game" --export-release "$1" "$2" > "$3" 2>&1 || code=$?
  local errors
  errors="$(sed 's/\x1b\[[0-9;]*m//g' "$3" | grep -E '^(ERROR|SCRIPT ERROR)' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | grep -v 'Export .NET Project: Failed to build project' || true)"
  if [ "$code" -ne 0 ] || [ -n "$errors" ] || [ ! -e "$2" ]; then
    echo "export $1 FAILED (exit $code), log: $3"
    [ -n "$errors" ] && echo "$errors"
    exit 1
  fi
}

# publish RID PLATFORM DEST: the game's assemblies and the .NET runtime, as Godot's exporter publishes them.
publish() {
  local dir="$publish_tmp/$1"
  dotnet publish "$game/$assembly.csproj" -c ExportRelease -r "$1" --self-contained true -p:GodotTargetPlatform="$2" \
    -o "$dir" > "$logs/publish-$1.log" 2>&1 || { echo "dotnet publish $1 FAILED, log: $logs/publish-$1.log"; exit 1; }
  [ -f "$dir/$assembly.dll" ] || { echo "dotnet publish $1: no $assembly.dll"; exit 1; }
  rm -rf "$3"
  mkdir -p "$(dirname "$3")"
  cp -R "$dir" "$3"
}

echo "exporting $name (Godot $godot_version) to $out"
app="$mac/Oni Nextgen.app"
export_preset "macOS" "$app" "$logs/export-macos.log"
publish osx-x64 macos "$app/Contents/Resources/data_${assembly}_macos_x86_64"
publish osx-arm64 macos "$app/Contents/Resources/data_${assembly}_macos_arm64"
# Ad-hoc signatures (Apple Silicon runs nothing unsigned): every native library first, then the bundle.
find "$app/Contents/Resources" -type f -name '*.dylib' -print0 | xargs -0 codesign --force --sign - > /dev/null 2>&1 || true
codesign --force --sign - "$app"
codesign --verify --strict "$app"

export_preset "Windows" "$win/OniNextgen.exe" "$logs/export-windows.log"
publish win-x64 windows "$win/data_${assembly}_windows_x86_64"

for dir in "$mac" "$win"; do
  cp "$root/docs/TESTERS.md" "$dir/README.txt"
  cp "$root/docs/TESTERS.ru.md" "$dir/README-ru.txt"
done
# ditto keeps the app's signature and executable bits; the Windows zip is a plain zip.
ditto -c -k --keepParent "$mac" "$mac.zip"
(cd "$out" && zip -qr "$(basename "$win").zip" "$(basename "$win")")
echo "built $commit:"
ls -lh "$mac.zip" "$win.zip" | awk '{print "  " $5 "  " $NF}'
