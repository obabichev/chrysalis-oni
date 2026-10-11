# `.dat` instance files (PC, version VR31)

Sources: the oni.bungie.org wiki (OBD pages), OniSplit exports, and our own survey of the PC retail
(Buka) and AE data on 2026-10-12. Written in our own words. All integers are little-endian.

## Header (0x40 bytes)

| Offset | Type   | Meaning |
|--------|--------|---------|
| 0x00   | uint64 | template checksum; PC retail and AE = `0x0003BCDF33DC271F` |
| 0x08   | uint32 | version `VR31` = `0x56523331` |
| 0x0C   | uint64 | signature `0x0008001000140040` |
| 0x14   | int32  | instance count |
| 0x18   | int32  | name descriptor count |
| 0x1C   | int32  | template descriptor count |
| 0x20   | int32  | data table offset |
| 0x24   | int32  | data table size |
| 0x28   | int32  | name table offset |
| 0x2C   | int32  | name table size |
| 0x30   | 16 B   | unused by us (non-zero in vanilla, zero in AE) |

After the header come the instance descriptors (20 bytes each), then the name descriptors (8 bytes each;
first int32 is an instance index), then the template descriptors (16 bytes: uint64 checksum, uint32 tag,
int32 instance count). Only the instance descriptors are needed. The data table starts at the next
32-byte boundary.

## Instance descriptor (20 bytes)

| Offset | Type   | Meaning |
|--------|--------|---------|
| +0x00  | uint32 | tag. A little-endian read gives `'T'<<24 | 'X'<<16 | 'M'<<8 | 'P'`; bytes on disk are reversed |
| +0x04  | int32  | data offset relative to the data table, pointing **8 bytes past** the instance start |
| +0x08  | int32  | name offset relative to the name table (unused when Unnamed) |
| +0x0C  | int32  | size in bytes **including** the 8-byte instance header; 0 for placeholders |
| +0x10  | uint32 | flags: `0x1` Unnamed, `0x2` Placeholder. Vanilla also sets `0x8` and `0x100000`/`0x200000` (unknown, ignored) |

## Instance data

An instance starts at `dataTableOffset + dataOffset - 8`. Its first 8 bytes are int32 (own link value)
and int32 (file id, `0x02000001` in the PC data). **Every field offset in these notes counts from the
instance start including those 8 bytes**, so the first real field is at `0x08`.

## Names

Null-terminated Latin-1 strings that begin with the tag, for example `TXMPwh_1` or `TXMP_DOOR _WH_1DBL`
(spaces occur).

## Links

int32 value: `0` means no link. Otherwise it is `(index << 8) | 1`, where `index` points into the
**same file's** instance descriptors.

## Placeholders and level0

A placeholder (flag `0x2`, size 0) stands for an instance stored elsewhere. It is resolved by **full name**,
first in the level file and then in `level0_Final`. Placeholders inside level0 resolve against the level
being loaded. Some placeholders exist in no file, for example `ONCCstriker_generic`, `TXMPCOLLISION` and
door textures. The original engine treats these as missing, and so do we: they are not errors.

## Observed numbers

| File | Instances | Placeholders |
|------|-----------|--------------|
| vanilla `level1_Final.dat` | 9,361 | 39 |
| AE `level1_Final.dat` | 1,528 | 10 |
| AE `level0_Final.dat` | 30,369 | 44 |
