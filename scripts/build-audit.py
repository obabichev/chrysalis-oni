#!/usr/bin/env python3
"""Export audit for scripts/export-demo.sh: lists every file of an exported build (and every file inside its Godot
packs, a separate .pck or one embedded in the .exe) with its size, and fails (exit 1) when the build holds anything
of Bungie's or anything larger than expected.

    build-audit.py FOLDER [FOLDER...]

Refused (by name or by content, wherever it is): Oni's level files and OniSplit output (.dat .raw .sep .oni, or an
instance file's header), sound samples (.wav .aif .aiff .aifc, or their RIFF/FORM headers), Bink videos (.bik),
IGMD/BSL level scripts (.bsl, any path with IGMD), subtitles, GameDataFolder or OniSplit folders, .tga/.dae textures
and models. Sizes: a file on disk at most 64 MiB except the game's .exe (300 MiB) and macOS binary (200 MiB); a file
inside a pack at most 64 MiB; the whole build at most 450 MiB. The limits are well above today's build (about 110 MiB
of Godot template, 80 MiB of .NET) and well below a level file set; raise them here deliberately.
"""
import os
import struct
import sys

MIB = 1024 * 1024
MAX_FILE = 64 * MIB
MAX_EXE = 300 * MIB
MAX_MAC_BINARY = 200 * MIB
MAX_PACKED = 64 * MIB
MAX_TOTAL = 450 * MIB

BAD_EXTENSIONS = {".dat", ".raw", ".sep", ".oni", ".wav", ".aif", ".aiff", ".aifc", ".bik", ".bsl", ".tga", ".dae"}
BAD_PATH_PARTS = ("igmd", "gamedatafolder", "onisplit")
TEXT_EXTENSIONS = {".txt", ".tsv", ".csv", ".srt", ".xml", ".json", ".cfg"}
ONI_INSTANCE_HEADER = struct.pack("<Q", 0x0003BCDF33DC271F)
PCK_MAGIC = b"GDPC"


def bad_name(path):
    lower = path.lower().replace("\\", "/")
    ext = os.path.splitext(lower)[1]
    if ext in BAD_EXTENSIONS:
        return f"forbidden file type {ext}"
    for part in BAD_PATH_PARTS:
        if part in lower:
            return f"forbidden path part '{part}'"
    if "subtitle" in lower and ext in TEXT_EXTENSIONS:
        return "subtitle text"
    return None


def bad_content(head):
    if head.startswith(ONI_INSTANCE_HEADER):
        return "an Oni instance file (level data or OniSplit output)"
    if head[:4] == b"RIFF" and head[8:12] == b"WAVE":
        return "a WAV sound sample"
    if head[:4] == b"FORM" and head[8:12] in (b"AIFF", b"AIFC"):
        return "an AIFF sound sample"
    if head[:3] in (b"BIK", b"KB2"):
        return "a Bink video"
    return None


def pe_section(f, name):
    """(offset, size) of a PE section (Godot embeds the pack in a section named "pck"), or None."""
    f.seek(0)
    if f.read(2) != b"MZ":
        return None
    f.seek(0x3C)
    pe = struct.unpack("<I", f.read(4))[0]
    f.seek(pe)
    if f.read(4) != b"PE\0\0":
        return None
    _machine, sections, _t, _p, _n, optional_size, _c = struct.unpack("<HHIIIHH", f.read(20))
    f.seek(pe + 24 + optional_size)
    for _ in range(sections):
        raw = f.read(40)
        sec_name = raw[:8].rstrip(b"\0").decode("ascii", "replace")
        raw_size, raw_offset = struct.unpack("<II", raw[16:24])
        if sec_name == name:
            return raw_offset, raw_size
    return None


def find_pack(f, size):
    """Offset of a Godot pack in this file: at its start, in a PE "pck" section, or by the trailer at its end."""
    f.seek(0)
    if f.read(4) == PCK_MAGIC:
        return 0
    section = pe_section(f, "pck")
    if section:
        for pad in range(0, 32, 4):
            f.seek(section[0] + pad)
            if f.read(4) == PCK_MAGIC:
                return section[0] + pad
    if size >= 16:
        f.seek(size - 4)
        if f.read(4) == PCK_MAGIC:
            f.seek(size - 12)
            start = size - 12 - struct.unpack("<Q", f.read(8))[0]   # the trailer: pack, u64 pack size, magic
            if start >= 0:
                f.seek(start)
                if f.read(4) == PCK_MAGIC:
                    return start
    return None


def pack_entries(f, start):
    """[(path, offset, size)] of a Godot 4 pack (format 2-4, directory not encrypted)."""
    f.seek(start + 4)
    version, _major, _minor, _patch, flags = struct.unpack("<5I", f.read(20))
    file_base = struct.unpack("<Q", f.read(8))[0]
    if version not in (2, 3, 4):
        raise ValueError(f"pack format {version}")
    if flags & 1:
        raise ValueError("encrypted pack directory")
    if version >= 3 or flags & 2:
        file_base += start
    if version >= 3:
        dir_offset = struct.unpack("<Q", f.read(8))[0] + start
        f.seek(dir_offset)
    else:
        f.read(16 * 4)
    count = struct.unpack("<I", f.read(4))[0]
    entries = []
    for _ in range(count):
        length = struct.unpack("<I", f.read(4))[0]
        path = f.read(length).rstrip(b"\0").decode("utf-8", "replace")
        offset, size = struct.unpack("<QQ", f.read(16))
        f.read(16 + 4)  # md5, flags
        entries.append((path, file_base + offset, size))
    return entries


def audit(folders):
    problems = []
    listing = []
    total = 0
    for folder in folders:
        for root, _dirs, files in os.walk(folder):
            for name in sorted(files):
                path = os.path.join(root, name)
                if os.path.islink(path):
                    problems.append(f"{path}: a symbolic link")
                    continue
                rel = os.path.relpath(path, os.path.dirname(folder.rstrip("/")))
                size = os.path.getsize(path)
                total += size
                listing.append((size, rel))
                limit = MAX_EXE if name.lower().endswith(".exe") else MAX_MAC_BINARY if "/Contents/MacOS/" in path else MAX_FILE
                if size > limit:
                    problems.append(f"{rel}: {size / MIB:.1f} MiB, over the {limit // MIB} MiB limit")
                why = bad_name(rel)
                with open(path, "rb") as f:
                    why = why or bad_content(f.read(16))
                    if why:
                        problems.append(f"{rel}: {why}")
                    start = find_pack(f, size)
                    if start is None:
                        continue
                    try:
                        entries = pack_entries(f, start)
                    except (ValueError, struct.error) as ex:
                        problems.append(f"{rel}: unreadable Godot pack ({ex})")
                        continue
                    listing.append((0, f"{rel}: Godot pack at offset {start}, {len(entries)} files"))
                    for entry, offset, entry_size in entries:
                        shown = f"{rel} :: {entry}"
                        listing.append((entry_size, shown))
                        if entry_size > MAX_PACKED:
                            problems.append(f"{shown}: {entry_size / MIB:.1f} MiB, over the {MAX_PACKED // MIB} MiB limit")
                        f.seek(offset)
                        why = bad_name(entry) or bad_content(f.read(16))
                        if why:
                            problems.append(f"{shown}: {why}")
    for size, rel in listing:
        print(f"  {size:>11}  {rel}")
    print(f"  total on disk: {total / MIB:.1f} MiB ({len(listing)} lines)")
    if total > MAX_TOTAL:
        problems.append(f"total {total / MIB:.1f} MiB, over the {MAX_TOTAL // MIB} MiB limit")
    return problems


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    problems = audit(sys.argv[1:])
    if problems:
        print("AUDIT FAILED:")
        for problem in problems:
            print(f"  {problem}")
        return 1
    print("audit passed: no Bungie data, every size within its limit")
    return 0


if __name__ == "__main__":
    sys.exit(main())
