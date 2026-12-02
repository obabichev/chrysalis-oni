#!/usr/bin/env bash
# The game's icon (our own drawing, game/icon/chrysalis.svg is its source): renders the SVG at 16, 24, 32, 48, 64, 128 and
# 256 px with rsvg-convert and packs every size into game/icon/chrysalis.ico (Pillow) for the Windows .exe and its console
# wrapper; game/icon/icon-256.png is the project icon (window, taskbar, dock) and the macOS app's. Run it after editing the
# SVG and commit the three files. Needs rsvg-convert (Homebrew librsvg) and python3 with Pillow.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
RSVG="${RSVG:-$(command -v rsvg-convert || echo /opt/homebrew/bin/rsvg-convert)}"
svg="$root/game/icon/chrysalis.svg"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
sizes="16 24 32 48 64 128 256"
for size in $sizes; do
  "$RSVG" -w "$size" -h "$size" "$svg" -o "$work/icon-$size.png"
done
cp "$work/icon-256.png" "$root/game/icon/icon-256.png"
python3 - "$work" "$root/game/icon/chrysalis.ico" $sizes <<'PY'
import sys
from PIL import Image
work, out, sizes = sys.argv[1], sys.argv[2], [int(s) for s in sys.argv[3:]]
frames = [Image.open(f"{work}/icon-{s}.png").convert("RGBA") for s in sizes]
# Each size is its own rendering (not a downscale of the largest), so the small ones stay as rsvg-convert drew them.
frames[-1].save(out, format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
check = Image.open(out)
print(f"icon: {out} holds {sorted(check.info['sizes'])}")
PY
echo "icon: $root/game/icon/icon-256.png"
