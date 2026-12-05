#!/usr/bin/env bash
# Demo builds (demo D1; the Windows test build D8): exports the Windows x86_64 build and (unless --windows-only) the
# macOS universal app (ad-hoc signed, not notarized) with the presets in game/export_presets.cfg, audits them, and zips
# each with the tester README (docs/TESTERS.md, docs/TESTERS.ru.md).
#   scripts/export-demo.sh [--windows-only] [--with-data]
# Output, outside the repo: ${ONI_BUILDS:-~/dev/oni-builds}/<version>/chrysalis-<version>-<commit>-{windows,macos}
# (a folder and its .zip; logs/ beside them). The version is project.godot's application/config/version; the commit
# (short hash, "-dirty" when tracked files have uncommitted changes) is baked into the build as res://build_stamp.txt
# (gitignored, removed again afterwards) and shown in the main menu and at the top of the log.
#
# Windows (the player-facing name is Chrysalis): the zip holds one folder, Chrysalis/, that the player unzips INTO the Oni install (beside GameDataFolder;
# the game finds the data there, DataFolderLookup): Chrysalis.exe (the whole game: Godot, the pack and the .NET
# assemblies in one file), Chrysalis.console.exe (the same game with a console window, for crash reports) and the
# READMEs. The .exe carries its pack (binary_format/embed_pck) and the pack carries the .NET publish output under
# res://.godot/mono/publish/x86_64/ with Godot's .dotnet-publish-manifest, which is what Godot's own
# dotnet/embed_build_outputs produces: on its first start the game copies those files to Godot's cache folder
# (%LOCALAPPDATA% on Windows) and runs .NET from there (modules/mono/godotsharp_dirs.cpp). Godot's own option stays off
# because its publish step cannot run here (below): the script publishes and game/addons/oni_export adds the files.
#
# Only the latest build is kept: after a successful export everything else in the version's folder (older commits'
# folders and zips, their logs) is deleted, and the unpacked Windows folder goes once it is zipped, so the folder holds
# the zip(s) to hand out and logs/ and nothing to mix them up with.
#
# --with-data also writes <name>-windows-WITH-DATA-private.zip: one folder, Oni/, holding Chrysalis/ and a copy of the
# original GameDataFolder (ONI_DATA_VANILLA, default ~/dev/oni-legal-data/Oni/GameDataFolder), to try the build on a
# machine with no Oni install, and (with the macOS build) <name>-macos-WITH-DATA-private.zip: Chrysalis.app with the
# same data inside the bundle (Contents/Resources/GameDataFolder, where DataFolderLookup looks first), signed again, so
# the app runs by itself wherever it is put. They hold Bungie's data: for the owner's own machines only, never shared.
#
# Every build is audited (scripts/build-audit.py, the listing in logs/audit-*.log): the export fails if it holds Bungie
# data (level files, OniSplit output, sound samples, videos, level scripts, subtitles) or a file over its size limit.
#
# Needs the Godot .NET export templates of the installed Godot (Editor > Manage Export Templates, or the official
# Godot_v<version>_mono_export_templates.tpz unpacked into ~/Library/Application Support/Godot/export_templates/<version>/),
# the .NET 8 SDK (dotnet on PATH, or DOTNET_ROOT) and python3.
#
# The .NET part is published here rather than trusted to Godot's exporter: on macOS Godot always runs
# /usr/local/share/dotnet/dotnet when that file exists (GodotTools DotNetFinder), which on this machine is an old .NET 6
# SDK that cannot build the project, so its own publish step fails. The script publishes the project for each runtime
# exactly as Godot does (dotnet publish -c ExportRelease -r RID --self-contained -p:GodotTargetPlatform=PLATFORM): for
# Windows into the pack as above, for macOS where an exported Godot .NET game looks for it
# (Contents/Resources/data_OniNextgen.Game_macos_<arch>), then signs the app again (ad-hoc). Works with macOS's bash 3.2.
#
# Our own flags reach an exported build only after "--" (Main reads OS.GetCmdlineUserArgs), as with godot-mono:
#   "Chrysalis.app/Contents/MacOS/Chrysalis" --log-file /tmp/x.log -- --settings=/tmp/s.cfg --save-root=/tmp/saves
#   open "Chrysalis.app" --args -- --unlock-all          Chrysalis.exe -- --unlock-all
# (Godot's own options, e.g. --headless, --log-file, --fixed-fps, go before the "--".)
set -euo pipefail
windows_only=0
with_data=0
for arg in "$@"; do
  case "$arg" in
    --windows-only) windows_only=1 ;;
    --with-data) with_data=1 ;;
    -h|--help) sed -n '2,9p' "$0"; exit 0 ;;
    *) echo "unknown option $arg (use --windows-only and/or --with-data, or nothing for both builds)"; exit 2 ;;
  esac
done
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
if [ ! -f "$templates/windows_release_x86_64.exe" ] || { [ "$windows_only" != 1 ] && [ ! -f "$templates/macos.zip" ]; }; then
  echo "export templates for $godot_version missing in $templates (install them first, see the header of this script)"
  exit 1
fi

out="${ONI_BUILDS:-$HOME/dev/oni-builds}/$version"
name="chrysalis-$version-${commit%+}$([ "${commit%+}" != "$commit" ] && echo -dirty || true)"
mac="$out/$name-macos"
win="$out/$name-windows"
winapp="$win/Chrysalis"   # the folder the player unzips into the Oni install
logs="$out/logs"
data_zip="$win-WITH-DATA-private.zip"
data_src="${ONI_DATA_VANILLA:-$HOME/dev/oni-legal-data/Oni/GameDataFolder}"
if [ "$with_data" = 1 ] && [ ! -f "$data_src/level0_Final.dat" ]; then
  echo "--with-data: no Oni data in $data_src (set ONI_DATA_VANILLA to a GameDataFolder)"
  exit 1
fi
mkdir -p "$out"
mac_data_zip="$mac-WITH-DATA-private.zip"
rm -rf "$mac" "$win" "$mac.zip" "$win.zip" "$data_zip" "$mac_data_zip" "$logs"
mkdir -p "$logs"
mkdir -p "$winapp"
[ "$windows_only" = 1 ] || mkdir -p "$mac"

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

# export PRESET PATH LOG: a Godot release export; fails on any error except Godot's own .NET publish step (done here).
export_preset() {
  local code=0
  "$GODOT" --headless --path "$game" --export-release "$1" "$2" > "$3" 2>&1 || code=$?
  local errors
  errors="$(sed 's/\x1b\[[0-9;]*m//g' "$3" | grep -E '^(ERROR|SCRIPT ERROR)' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | grep -v 'Export .NET Project: Failed to build project' |
    grep -v 'editor_settings-' || true)"   # a sandboxed run cannot save the editor's own settings at exit: harmless
  if [ "$code" -ne 0 ] || [ -n "$errors" ] || [ ! -e "$2" ]; then
    echo "export $1 FAILED (exit $code), log: $3"
    [ -n "$errors" ] && echo "$errors"
    exit 1
  fi
}

# publish RID PLATFORM: the game's assemblies and the .NET runtime, as Godot's exporter publishes them, into
# $publish_tmp/RID.
publish() {
  local dir="$publish_tmp/$1"
  dotnet publish "$game/$assembly.csproj" -c ExportRelease -r "$1" --self-contained true -p:GodotTargetPlatform="$2" \
    -o "$dir" > "$logs/publish-$1.log" 2>&1 || { echo "dotnet publish $1 FAILED, log: $logs/publish-$1.log"; exit 1; }
  [ -f "$dir/$assembly.dll" ] || { echo "dotnet publish $1: no $assembly.dll"; exit 1; }
}

# publish_into RID PLATFORM DEST: publish, then copy the output to DEST (the macOS app's data folders).
publish_into() {
  publish "$1" "$2"
  rm -rf "$3"
  mkdir -p "$(dirname "$3")"
  cp -R "$publish_tmp/$1" "$3"
}

# manifest DIR: writes Godot's DIR/.dotnet-publish-manifest (one "relative/path<TAB>base64 SHA-512" line per file, as
# GodotTools' ExportPlugin writes it; the game compares it with its cached copy to know whether to extract again) and
# prints the number of files it lists.
manifest() {
  python3 - "$1" <<'PY'
import base64, hashlib, os, sys
root = sys.argv[1]
lines = []
for folder, dirs, files in os.walk(root):
    dirs.sort()
    for name in sorted(files):
        path = os.path.join(folder, name)
        with open(path, "rb") as f:
            digest = base64.b64encode(hashlib.sha512(f.read()).digest()).decode()
        lines.append(os.path.relpath(path, root).replace(os.sep, "/") + "\t" + digest + "\n")
with open(os.path.join(root, ".dotnet-publish-manifest"), "w", newline="") as f:
    f.write("".join(lines))
print(len(lines))
PY
}

echo "exporting $name (Godot $godot_version) to $out$([ "$windows_only" = 1 ] && echo ', Windows only' || true)"
if [ "$windows_only" != 1 ]; then
  app="$mac/Chrysalis.app"
  export_preset "macOS" "$app" "$logs/export-macos.log"
  publish_into osx-x64 macos "$app/Contents/Resources/data_${assembly}_macos_x86_64"
  publish_into osx-arm64 macos "$app/Contents/Resources/data_${assembly}_macos_arm64"
  # Ad-hoc signatures (Apple Silicon runs nothing unsigned): every native library first, then the bundle.
  find "$app/Contents/Resources" -type f -name '*.dylib' -print0 | xargs -0 codesign --force --sign - > /dev/null 2>&1 || true
  codesign --force --sign - "$app"
  codesign --verify --strict "$app"
fi

# Windows: one .exe holding the pack, which holds the .NET publish output (see the header).
publish win-x64 windows
files="$(manifest "$publish_tmp/win-x64")"
export ONI_EMBED_DOTNET="x86_64=$publish_tmp/win-x64"   # read by game/addons/oni_export/embed_dotnet.gd
export_preset "Windows" "$winapp/Chrysalis.exe" "$logs/export-windows.log"
unset ONI_EMBED_DOTNET
grep -q "^oni_export: embedded $((files + 1)) files for x86_64" "$logs/export-windows.log" || {
  echo "export Windows: the .NET assemblies were not embedded ($files files and the manifest expected), log: $logs/export-windows.log"
  exit 1
}
# Nothing beside the .exe but its console twin: no separate pack, no data folder (Godot's own publish, if it ran).
rm -rf "$winapp/data_${assembly}_windows_x86_64"
[ ! -e "$winapp/Chrysalis.pck" ] || { echo "export Windows: Chrysalis.pck beside the .exe (binary_format/embed_pck off?)"; exit 1; }
[ -f "$winapp/Chrysalis.console.exe" ] || { echo "export Windows: no Chrysalis.console.exe"; exit 1; }

for dir in "$winapp" $([ "$windows_only" = 1 ] || echo "$mac"); do
  cp "$root/docs/TESTERS.md" "$dir/README.txt"
  cp "$root/docs/TESTERS.ru.md" "$dir/README-ru.txt"
done

# audit DIR NAME: every file and every packed file with its size into logs/audit-NAME.log; fails on Bungie data or an
# oversized file.
audit() {
  python3 "$root/scripts/build-audit.py" "$1" > "$logs/audit-$2.log" 2>&1 || {
    echo "AUDIT of the $2 build FAILED, log: $logs/audit-$2.log"
    sed -n '/^AUDIT FAILED/,$p' "$logs/audit-$2.log" | head -40
    exit 1
  }
  echo "audit $2 passed: $(grep 'total on disk' "$logs/audit-$2.log" | sed 's/^ *//'), listing in $logs/audit-$2.log"
}
audit "$win" windows
[ "$windows_only" = 1 ] || audit "$mac" macos

# The Windows zip holds the folder Chrysalis/ alone; ditto keeps the app's signature and executable bits.
(cd "$win" && zip -qr "$win.zip" Chrysalis)
[ "$windows_only" = 1 ] || ditto -c -k --keepParent "$mac" "$mac.zip"

# --with-data: Oni/{GameDataFolder,Chrysalis} and a note, zipped from a staging folder (cp -c: no extra disk on APFS).
if [ "$with_data" = 1 ]; then
  stage="$publish_tmp/with-data/Oni"
  mkdir -p "$stage"
  cp -cR "$data_src" "$stage/GameDataFolder" 2>/dev/null || cp -R "$data_src" "$stage/GameDataFolder"
  cp -R "$winapp" "$stage/Chrysalis"
  find "$stage" -name .DS_Store -delete
  cat > "$stage/READ-ME-FIRST.txt" <<NOTE
Chrysalis $version (build ${commit%+}) with the Oni game data included.

PRIVATE TEST ARCHIVE. GameDataFolder here is Bungie's game data from the
owner's own copy of Oni. Do not share, upload or publish this archive.
The build to hand out is the one WITHOUT data.

How to run (Windows 10/11, 64-bit):
  1. Unzip anywhere, keeping the Oni folder whole.
  2. Run Oni\Chrysalis\Chrysalis.exe
     (SmartScreen: "More info", then "Run anyway").
  3. The game finds Oni\GameDataFolder by itself.

It starts in borderless full screen; Alt+Enter switches to a window.
If it fails at start, run Chrysalis.console.exe and keep the text it prints.
Logs: %APPDATA%\Godot\app_userdata\oni-nextgen\logs
More: Oni\Chrysalis\README.txt (README-ru.txt in Russian).
NOTE
  (cd "$publish_tmp/with-data" && zip -qr -1 "$data_zip" Oni)
  if [ "$windows_only" != 1 ]; then
    # macOS: the data goes inside the bundle (a downloaded app runs from a copy of the bundle alone), then the bundle
    # is signed again, as its contents changed.
    macstage="$publish_tmp/with-data-mac/Chrysalis"
    mkdir -p "$macstage"
    cp -cR "$mac/Chrysalis.app" "$macstage/Chrysalis.app" 2>/dev/null || cp -R "$mac/Chrysalis.app" "$macstage/Chrysalis.app"
    cp -cR "$data_src" "$macstage/Chrysalis.app/Contents/Resources/GameDataFolder" 2>/dev/null ||
      cp -R "$data_src" "$macstage/Chrysalis.app/Contents/Resources/GameDataFolder"
    find "$macstage" -name .DS_Store -delete
    codesign --force --sign - "$macstage/Chrysalis.app"
    codesign --verify --strict "$macstage/Chrysalis.app"
    cat > "$macstage/READ-ME-FIRST.txt" <<NOTE
Chrysalis $version (build ${commit%+}) for macOS, with the Oni game data inside the app.

PRIVATE TEST ARCHIVE. The app holds Bungie's game data from the owner's own
copy of Oni. Do not share, upload or publish it.

How to run:
  1. Double-click Chrysalis.app. Nothing else is needed.
  2. The first time macOS refuses ("Apple could not verify..."): press Done,
     open System Settings > Privacy & Security, scroll down and press
     "Open Anyway" beside Chrysalis, then confirm. Once is enough.
     (Or, in Terminal: xattr -dr com.apple.quarantine /path/to/Chrysalis.app)

It starts full screen; Option+Enter switches to a window and back.
Logs: ~/Library/Application Support/Godot/app_userdata/oni-nextgen/logs
NOTE
    ditto -c -k --keepParent "$macstage" "$mac_data_zip"
  fi
fi

# Only the latest build stays (see the header): the unpacked Windows folder, and whatever older builds left here.
rm -rf "$win"
find "$out" -mindepth 1 -maxdepth 1 ! -name "$name-*" ! -name logs -exec rm -rf {} +
echo "built $commit:"
ls -lh "$win.zip" $([ "$windows_only" = 1 ] || echo "$mac.zip") $([ "$with_data" != 1 ] || echo "$data_zip") \
  $([ "$with_data" != 1 ] || [ "$windows_only" = 1 ] || echo "$mac_data_zip") | awk '{print "  " $5 "  " $NF}'
