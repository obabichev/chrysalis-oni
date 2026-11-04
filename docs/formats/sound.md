# Sound, dialogue, music, subtitles and script text

Survey for milestone 5a (spec `docs/superpowers/specs/2026-10-20-milestone5a-scripting-design.md` §3.5, §3.6, §5).
It covers the sample data (`SNDD`), the sound records (`OSBD`: ambient sounds, sound groups, impulse sounds), how
script names map to them, how the original plays them, the subtitle and message tables (`SUBT`), the in-game text
records the scripts open (`TxtC`, `OPge` → `IGPA`/`IGPG`/`IGSA`/`IGSt`), placed sound volumes, and every place the
data names a game sound (animations, character classes, impacts and footsteps, particles, doors, triggers, game
settings). Byte layouts of TRAM, ONCC, OBJC and the impact tables are in `animations.md`, `characters.md` and
`particles.md`; this page only adds the sound fields.

Evidence tags: **[W]** oni2.net wiki, **[O]** OniSplit's reader/writer (decompiled from the OniSplit.exe shipped
with AE, community tool), **[D]** measured on the data (our own Python decoders over every level file of both sets,
compared with OniSplit's `-extract:wav`, `-extract:txt` and `-extract:xml` output and with ffmpeg's MS-ADPCM
decoder), **[B]** a BSL command's documented signature, **[L]** behaviour read from the original engine (described
in our own words), **[R-…]** a rule we define. Units: 1 world unit ≈ 10 cm, 1 tick = 1/60 s. **Sound distances are
in feet: 1 sound unit = 3 world units** [L] (§6.2).

**Both data sets are PC-format** (template checksum `0x0003BCDF33DC271F` in every level file of both sets) [D]: no
Mac `SNDD` layout, no IMA4, no `.sep` file anywhere. **Every sample is MS-ADPCM** except one 16-bit PCM sample that
AE adds in level 14 [D]. **AE = vanilla for every sound record and every sample** (byte-identical where both have
them), but the samples are placed differently (§1.3). **The user's text data is a Russian localisation in
Windows-1251** in both sets (§5.1).

## 1. `SNDD`: sample data

### 1.1 Layout (instance 0x48 bytes used, offsets include the 8-byte instance header) [O + D]

| Offset | Type | OniSplit name | Values in the data |
|---|---|---|---|
| 0x08 | uint32 | `WaveHeaderSize` | always 8 |
| 0x0C | uint16 | `Format` | 2 = MS-ADPCM (all but one), 1 = PCM (AE `SNDDgears.aif` only) |
| 0x0E | uint16 | `ChannelCount` | 1 or 2 |
| 0x10 | uint32 | `SamplesPerSecond` | 22050 or 44100 |
| 0x14 | uint32 | `BytesPerSecond` | as a WAVE header (ADPCM mono 22.05 kHz: 11155) |
| 0x18 | uint16 | `BlockAlignment` | ADPCM: 512 (22.05 kHz mono), 1024 (22.05 kHz stereo, 44.1 kHz mono); PCM 2 |
| 0x1A | uint16 | `BitsPerSample` | 4 (ADPCM), 16 (PCM) |
| 0x1C | uint16 | `AdpcmHeaderSize` | 32 (ADPCM), 0 (PCM) |
| 0x1E | uint16 | `SamplesPerBlock` | 1012 (block 512 mono, block 1024 stereo), 2036 (block 1024 mono) |
| 0x20 | uint16 | `CoefficientCount` | 7 |
| 0x22 | int16[7][2] | `Coefficients` | the standard MS-ADPCM table (256,0 / 512,−256 / 0,0 / 192,64 / 240,0 / 460,−208 / 392,−232) in every sample |
| 0x3E | uint16 | `Duration` | **length in ticks** = ⌊frames × 60 / rate⌋ (all 9,823 instances; one is 0.0014 tick over: `c01_01_04griffin`, 163) |
| 0x40 | int32 | `DataSize` | bytes in the `.raw` |
| 0x44 | int32 | `DataOffset` | offset into the level's `.raw` |

Instance names are `SNDD` + file name with extension (`SNDDc00_01_18shinatama.aif`; one `.wav` name). Lookup by the
sound records is by that name without the `SNDD` prefix, extension included (`c00_01_18shinatama.aif`); all 2,683
resolved references match case-exactly [D].

Formats in use [D] (per instance, both sets together): mono 22.05 kHz ADPCM 86.8 %, stereo 22.05 kHz ADPCM 11.0 %
(ambience and music), mono 44.1 kHz ADPCM 2.2 % (some cutscene lines and effects), 1 PCM.

### 1.2 MS-ADPCM decoding [D + L]

Standard Microsoft ADPCM: per block and channel a 7-byte header (predictor index byte, int16 delta, int16 sample1,
int16 sample2; channel-interleaved field by field), output sample2 then sample1, then one 4-bit signed nibble per
sample, high nibble first, channels alternating per nibble. Predictor = (s1·c1 + s2·c2) / 256 **with division
truncating toward zero** (an arithmetic shift is off by one on negatives and drifts by several LSB); add
nibble × delta, clamp to int16; new delta = max(16, adapt[nibble] × delta / 256) with the standard 16-entry adapt
table. The original's Windows build decodes through the system codec, i.e. this reference algorithm [L].

**The last block is short** in almost every sample (`DataSize` is not a multiple of `BlockAlignment`): decode
2 + (remaining − 7·ch)·2/ch frames from it. Our decoder is **bit-exact with ffmpeg's `adpcm_ms`** on every sample we
compared (mono 22.05 kHz, stereo 22.05 kHz), including frame counts [D].

**OniSplit's `-extract:wav` is wrong for 44.1 kHz samples** [O + D]: it writes a fixed header with 22,050 Hz,
block 512/1024 and 1012 samples per block regardless of the instance, so 44.1 kHz mono samples come out at half
speed with garbage after each 512 bytes (ffmpeg reports predictor errors). Do not use its WAVs as an oracle for them.

### 1.3 Where samples live; counts [D]

| | vanilla | AE |
|---|---|---|
| `SNDD` instances | 7,429 in 15 files (level0 796, level1 567, level2 432, level3 418, level4 423, level6 413, level8 529, level9 503, level10 597, level11 531, level12 263, level13 352, level14 575, level18 501, level19 529) | 2,393 in level0 + 1 in level14 (`gears.aif`, PCM) |
| distinct names | 2,393 (per-level copies of shared sounds) | 2,393 + `gears.aif` |
| audio | ≈ 4.0 h (with duplicates), level1 22 MB ADPCM | ≈ 2.0 h, level0 111 MB ADPCM ≈ 460 MB as 16-bit PCM |

- Vanilla keeps each level's dialogue and the shared sounds it uses in the level file, plus 796 in level0; AE moves
  every sample to level0. The union of vanilla names equals AE's level0 set exactly.
- Copies with the same name are byte-identical, with one exception: vanilla `c00_01_29shinatama.aif` is 140 ticks in
  level0 and 129 ticks in level1; AE keeps the level0 one.
- One zero-length instance: vanilla level1 `SNDDc00_01_45shinatama.wav` (`DataSize` 0); the `.aif` of that line exists.
- AE level14 also adds an `OSBDgears.grp` (volume 2, one permutation `gears.aif`) that replaces level0's group whose
  sample is missing everywhere else [D].

## 2. `OSBD`: sound records

`OSBD` instance: 0x08 int32 size, 0x0C int32 `.raw` offset (PC; OniSplit marks the Mac variant as `.sep`) [O]. The
blob starts with a 4-byte class tag stored little-endian (bytes `mASO` = `OSAm`, `rGSO` = `OSGr`, `mISO` = `OSIm`),
int32 size of the rest, int32 version, then the body. All 2,718 records are in level0 in both sets and are
identical (plus the AE level14 fix): **1,005 ambient (`.amb`), 1,415 groups (`.grp`), 298 impulses (`.imp`)**.
Versions in use: ambient 1/4/5/6, group 1–6, impulse 3–6 [D]. Our parser consumes every blob exactly; OniSplit's XML
of a sample of records matches field by field [D].

**Record name** = instance name minus `OSBD` and minus the extension, spaces turned into underscores; the three
kinds have separate name spaces (`c00_01_18shinatama.amb` and `c00_01_18shinatama.grp` coexist) and **lookups are
case-insensitive** [L]. Level 2's scripts need that (`c00_01_106Shinatama` vs the record `c00_01_106shinatama`) [D].

### 2.1 `OSAm` ambient sound (body 188/192/196 bytes for v≤4/5/6)

| Body offset | Type | OniSplit XML | Meaning [L] |
|---|---|---|---|
| 0x00 | uint32 | `Priority` | 0 Low, 1 Normal, 2 High, 3 Highest (data: 3 ×787, 1 ×208, 0 ×10) |
| 0x04 | uint32 | `Flags` | bit 0 `InterruptTracksOnStop`, bit 1 `PlayOnce`, bit 2 `CanPan` (data: 3 ×788, 0 ×112, 4 ×44, 1 ×43, 5 ×15, 2 ×3) |
| 0x08 | float | `DetailTrackProperties/SphereRadius` | detail sounds play at a random x/z offset within ±radius (10 in all but one) |
| 0x0C / 0x10 | float | `ElapsedTime/Min, Max` | seconds between detail sounds, random in [min, max] |
| 0x14 | float | `Volume/Distance/Min` | **full-volume radius**, sound units (10 in 985 records) |
| 0x18 | float | `Volume/Distance/Max` | **silent radius**, sound units (50 in 985 records) |
| 0x1C | char[32] ×5 | `DetailTrack`, `BaseTrack1`, `BaseTrack2`, `InSound`, `OutSound` | group names; empty = none |
| 0xBC (v≥5) | uint32 | `Treshold` | max simultaneous instances of this ambient (default 3; 988 records 3) |
| 0xC0 (v≥6) | float | `MinOcclusion` | floor for occlusion attenuation (default 0) |

Usage [D]: detail tracks 31, base track 2 11, in sounds 91, out sounds 88, no base track 1: 2.
**733 ambients are dialogue lines** (`cLL_SS_NN…`): all flags 3 (interrupt on stop + play once), priority 3,
distances 10/50, one group as base track 1, which has one permutation (the `.aif` of the same name).
**54 `mus_*` ambients** (music): flags 0 (33) or 1 (20); typically in → base (several segments) → out.

### 2.2 `OSGr` sound group (body 8/12/16/20 + 52·n bytes)

| Field | Present | Meaning |
|---|---|---|
| float `Volume` | v≥2 (else 1) | group volume multiplier (data up to 2.0) |
| float `Pitch` | v≥3 (else 1) | group pitch multiplier |
| uint16 `Flags`, uint16 runtime | v≥6 | bit 0 `PreventRepeat`; **v<6: PreventRepeat is on when the group has ≥ 4 permutations** [O + L] |
| int32 `NumberOfChannels` | all | 1 or 2 (1,092 / 323); picks a mono or stereo voice |
| int32 count, then count × {int32 `Weight`, float `Volume` min/max, float `Pitch` min/max, char[32] `Sound`} | all | permutations |

Data [D]: 1,043 groups have one permutation, the largest 8+; weights 10 in 2,732 of 2,770; permutation volume
[1,1] in 2,686, pitch [1,1] in 2,720 (variants such as [0.8,1], [0.9,1.1], [2,2]). **87 permutation sounds have no
sample in either set** (e.g. `mus_fite1..9`, `mus_cool13_*`, `mus_om02*`, `timer_tick`, `door_success`,
`health_full`, a set of `atm_*` loops, `gears.aif` outside AE level14); none is reached by levels 1–2 (§9.3).

### 2.3 `OSIm` impulse sound (body 56/92/96/100 bytes for v3/4/5/6)

| Body offset | Type | OniSplit XML | Meaning |
|---|---|---|---|
| 0x00 | char[32] | `Group` | the group to play |
| 0x20 | uint32 | `Priority` | as ambient (data: 1 ×263, 0 ×25, 2 ×9, 3 ×1) |
| 0x24 / 0x28 | float | `Volume/Distance/Min, Max` | full-volume and silent radius, sound units (15/80 ×92, 10/50 ×73, 10/100 ×72, …) |
| 0x2C / 0x30 / 0x34 | float | `Volume/Angle/Min, Max, MinAttenuation` | 360/360/0 or 1 in all records; **not used at play time** [L] |
| 0x38 (v≥4) | uint32, char[32] | `AlternateImpulse/Treshold, Impulse` | if ≥ threshold voices already play this group, play the alternate impulse instead (or nothing if none) |
| 0x5C (v≥5) | float | `ImpactVelocity` | 25 in 4 records: impacts slower than this play quieter (§6.4) |
| 0x60 (v≥6) | float | `MinOcclusion` | occlusion floor |

## 3. Script names → records [B + L + D]

| Command (signature) | Looks up | Notes |
|---|---|---|
| `sound_dialog_play name` | ambient `name` | unpositioned; see §6.5 for blocking and dropping |
| `sound_dialog_play_block name` | ambient `name` | waits for the current line first |
| `sound_dialog_play_interrupt name` | ambient `name` | stops the current line first |
| `sound_music_start name [volume]` | ambient `name` | **same handler as `sound_ambient_start`**: music is an ambient |
| `sound_music_stop name` / `sound_music_volume name volume [seconds]` | the playing script ambient of that name | |
| `sound_ambient_start name [volume]` / `_stop` / `_volume` | ambient `name` | |
| `sound_impulse_play name [volume]` | impulse `name` | unpositioned |

`sound_dialog_play "c00_01_18shinatama"` → ambient `c00_01_18shinatama` (v6, flags 3, priority 3, base track 1
`c00_01_18shinatama`) → group `c00_01_18shinatama` (1 channel, one permutation weight 10) → sample
`c00_01_18shinatama.aif` (level0 in both sets) [D]. `sound_music_start mus_ambgrv1 0` → ambient `mus_ambgrv1` (in
`mus_ambgrv1_in`, base `mus_ambgrv1` with six stereo segments `mus_ambgrv1_1..6.aif`, out `mus_ambgrv1_out`).

Unknown names do nothing (no error) [L]. Commands seen in the scripts but **not registered by the shipping engine**
[L]: `sound_dialog_play_pause` (3 uses in level 1, no argument), `sound_dialog_pause` (in a `dprint` string only),
`sound_ambient_play` (commented out).

## 4. Placed sound volumes (OBJC `SNDG`, `BINACJBOSound`) [O + D]

Object list header as in `characters.md`; each record is 0x68 bytes after its size word (offsets below from the
tag): tag `SNDG`, id, flags, position, rotation, then the sound OSD: char[32] ambient name (0x24), a volume-type tag
(0x44: `VLME` box or `SPHR` sphere), then the shape, **immediately followed by volume and pitch**: a box is min xyz
(0x48) and max xyz (0x54), relative to the position, then float volume (0x60) and float pitch (0x64); a sphere is the
inner and outer radius (0x48, 0x4C; sound units), then float volume (0x50) and float pitch (0x54), then 16 zero bytes
to the end. (Corrected in milestone 5a Task 32: the survey had the sphere's volume and pitch after the zero bytes, at
the box's offsets; Task 7 measured them right after the radii, e.g. level 1's first sphere `TransBox` radii 10/25,
volume 1, pitch 0.6.)

Counts (AE = vanilla, identical records) [D]: level1 **117** (82 box, 35 sphere, 19 ambients), level2 **75** (23
box, 52 sphere, 19 ambients), level3 144, level4 63, level6 109, level8 213, level9 76, level10 108, level11 129,
level12 20, level13 1, level14 112, level18 219, level19 76. Every name resolves to an ambient. Volume is 1 except
26 zero-volume ones in level 11; pitch 1 (1,109), 0.8 (257), 0.6, 0.7, 0.5, 0.2, 0.3 and one 0.01 (level 13).

Behaviour [L]: a box plays its ambient while the listener is inside the box, fading in and out over 2 s on a
quadratic curve (fade-in volume 1 − ((t − 120)/120)², fade-out 1 − (t/120)², t in ticks since the change); when two
boxes share an ambient, the playing sound is handed over without restarting. A sphere plays while the listener is
within the outer radius, positioned at the object with the usual distance curve between the two radii, its volume
easing by at most 0.05 per update. Placed volumes always play at Low priority.

## 5. Text

### 5.1 `SUBT` subtitle and message tables (level0, 2 instances) [O + D + L]

Layout: 0x08 16 bytes padding (`DE AD` filler in vanilla, zeros in AE), 0x18 int32 `.raw` offset, 0x1C int32 count,
0x20 int32[count] offsets into that raw block; each entry is `key\0text\0`. Both sets have identical text:

- **`SUBTsubtitles`: 609 entries**, keys like `01_01_01` (dialogue) plus 49 keys that start with a letter
  (`c07_02_06civ1`, `brain07final`, …). Text includes the speaker: `01_01_01` = «Гриффин:  Проверить показатели!».
- **`SUBTmessages`: 147 entries**, keys like `xwelcome`, `goto_door1`, `c01_50_06`, `new_objective`, `autosave`,
  `w1_tap`, `autoprompt_*`. Text may contain colour spans `[c.text]` (§5.4).

**Encoding: Windows-1251 (Russian) in the user's data, both sets** [D]; one key text mixes a Cyrillic «С» into
`CTRL`. OniSplit's `-extract:txt` writes the raw bytes; our decoding matches it entry for entry [D].

**Dialogue → subtitle** [L]: only lines started by the dialogue commands (and AI in-game dialogue) look up a
subtitle; music and ambients do not. The lookup walks the table in file order and returns the first key that
matches the line name case-insensitively **as a prefix of the key's length**, after dropping the name's first
character when the key starts with a digit: `c01_01_01Griffin` → key `01_01_01`. File order matters: `00_01_113`
precedes `00_01_11`, so `c00_01_113shinatama` gets its own text [D]. A line without a key shows nothing:
level 1 has 15 non-blocking and 37 blocking dialogue lines without a subtitle (training lines whose text the
scripts show with `message`); every level-2 line has one [D].

### 5.2 `message` / `message_remove` [B + L]

`message name [ticks]`: look `name` up in `SUBTmessages` (exact, case-insensitive); if found, show it in the
message area; else look `name` minus its first character up in `SUBTsubtitles` (§5.1 rule) and show it in the
subtitle/console area; else print "failed to find message". `ticks` = display time, 0 or absent = until removed;
text fades over its last 64 ticks; `message_remove [name]` starts that 64-tick fade (for the named message, or all).
All 95 message names in level 1's scripts exist in `SUBTmessages` [D].

### 5.3 Subtitle display [L]

A dialogue line's subtitle stays for the line's duration + 60 ticks. During a letterbox (cutscene) it goes to the
console text area, otherwise to the in-game subtitle area. The original shows subtitles by default only on machines
without sound; the spec's "on by default" stands (R-SubtitlesOn).

### 5.4 Text formatting [L]

`[` starts a span, then zero or more colour letters, then `.`, then text, closed by `]`: `r` red, `y` yellow,
`b` light blue, `u` orange-brown, `g` light green, `l` lavender, `o` orange, `c` cyan. Used in the data: `[c.` 12×,
`[o.` 7× [D].

### 5.5 `text_console name` → `TxtC` [L + D]

`TxtC` (0x08 link → `IGPA`) is a **modal, paged reader** (the game pauses, Next/Close buttons; the page's picture is
the nearest earlier page's picture). `IGPA`: 0x1C uint32 count, 0x20 links to `IGPG`. `IGPG`: 0x08 font block
(TSFF link, style, colour, size, flags), 0x18 link to the picture (`PSpc`, e.g. `PSpclevel_1_part`), 0x1C link to
the text `IGSA`, 0x20 link to the hint `IGSA`. `IGSA`: 0x1C count, 0x20 links to `IGSt`. `IGSt` (0x198 bytes):
0x08 TSFF link, 0x0C style, 0x10 colour (ARGB), 0x14 int16 size, 0x16 flags, 0x18 char[384] text (one paragraph;
headings have size 7, style 1, flags 14 and an orange or light-blue colour; body lines zeros = defaults).
Counts (AE = vanilla): `TxtC` level1 **13** (`level_1a`…`level_1m`, all used), level2 **5** (`level_2a`…`e`),
then 4, 3, 6, 6, 4, 2, 1, 0, 0, 2, 5, 5 for levels 3…19.

`TXCA` in the level files is a texture-coordinate array, not text [O].

### 5.6 Objectives and diary [L + D]

`objective_set page [silent]` selects page `page` (clamped to the page count) of the level's `OPge` (0x0A int16
level, 0x0C link → `IGPA`); setting the same page again does nothing; unless `silent` (or within a short time after
a restore) the "new objective" prompt follows: the `SUBTmessages` text `new_objective` plus the `objective_new`
event sound. Each page has text paragraphs and a "hint" paragraph. Level 1: `OPgelevel_1`, **4 pages** (page 4 has
picture `TXMPwh_1` and two text paragraphs); level 2: 4 pages; level 3…19: 6, 3, 5, 5, 3, 5, 5, 3, 2, 4, 5, 7.
`objective_complete` only plays the `objective_complete` event sound. `diary_page_unlock` (DPge in level0, 32) is
not used by levels 1–2. AE level0 adds 27 `IGSt` with English text (e.g. a diary note, a disarm hint) that vanilla lacks; level files 1–19
have identical text in both sets [D].

### 5.7 As built (milestone 5a Task 22)

- Messages: the message area keeps the newest 10 texts (a full area drops its oldest) [L]; a text's alpha is 1 until
  its last 64 ticks, then falls linearly to 0; `message_remove` cuts a longer (or endless) display to 64 ticks from
  now. The subtitle fallback looks up the name without its first character with the §5.1 rule (which itself drops a
  character before digit keys) and shows it in the subtitle area. A name found nowhere is the missing object
  `message <name>`. `dmsg` shows its text for 600 ticks [L] and is still the debug line.
- Subtitles: a dialogue start (not silent) shows its subtitle from the line's tick until its end + 60 ticks, in the
  console area while the letterbox is up, else the subtitle area; a new line replaces the shown one (the original
  stacked them). Subtitles are not part of the world's state hash.
- Objectives [L]: a non-silent new page makes a prompt pending: at once (`objective_new`) and then every 1,800 ticks
  (`objective_prompt`) the `new_objective` message shows for 240 ticks (unless shown), no sound while the letterbox is
  up, nothing while `ui_suppress_prompt` is set, until the player looks at the objective (the O key). An objective
  set within **300 ticks** of `restore_game` is silent (the plan's ruling said 60; the engine's constant is 300).
  `target_set f 0` turns the compass off; a target within 10 units of the current one is ignored.
- Modal screens: `text_console` (missing console: `text console <name>`, nothing opens) and `splash_screen` open the
  modal and stall; a second one waits until the first is dismissed; after the dismissal the task continues at the
  game time of the tick that opened it. All 95 message names, the 13 + 5 text consoles and the `target_set` flags of
  levels 1–2 exist (both sets); level 1 names the splash screens `training_splash_screen` and `warehouse_splash_screen`.

## 6. Playback rules (original) [L]

### 6.1 Voices and priority

About 16 voices, split into mono and stereo pools; a sound takes a voice of its channel count. A new sound takes,
in order: a free voice; a voice playing something of lower priority (stopping it); a voice of lower-or-equal
priority whose volume is ≤ 0.1; the quietest voice of lower-or-equal priority. Otherwise it does not play. Dialogue,
music and script ambients are forced to Highest priority; placed volumes and ambient detail sounds to Low.

### 6.2 Volume and distance

Effective voice volume = master × call volume × distance factor × permutation volume (random in its range) × group
volume, each factor clamped to [0, 2]. Pitch = permutation pitch (random in range) × group pitch.
Distance factor (sound units = world units / 3): 1 inside the full-volume radius, then **linear** down to 0 at the
silent radius; impulses and positioned ambients beyond the silent radius are not started at all.
Occlusion (out of scope for 5a): a ray from listener to source; 1–3 hits give 0.8 − hits²/12, floored at
`MinOcclusion`, re-checked every 12 ticks.
**Volume to loudness (Windows build):** a volume v > 0.05 is attenuated by 33.3 dB × (1 − v); v ≤ 0.05 is silent.
So 0.5 is −16.7 dB, not −6 dB. (The leaked tree's later OpenAL port passes v as linear gain.)
Pan: positional sounds are panned left/right by the horizontal angle to the listener's facing; ambients without
`CanPan` are not panned.

### 6.3 Listener

The player's head while the camera follows the player; the camera position and facing otherwise (cutscenes).

### 6.4 Groups and impulses

A group picks a permutation by weight (uniform integer in [0, total weight], first cumulative weight ≥ it). With
`PreventRepeat` it re-rolls when it hits the previous pick, at most 10 rolls in total. Random numbers come from a
generator separate from the game's. An impulse plays its group once, positioned, at the impulse's priority; the
alternate-impulse rule of §2.3 applies first. Impacts with `ImpactVelocity` > 0 below that speed scale the volume
between a floor and 1 by (speed / threshold)².

### 6.5 Ambients (dialogue, music, loops)

Start: if `Treshold` instances of the ambient already play, refuse. Stages, each seamless (the next part is queued
to start exactly when the previous sample ends):
1. **in sound** (if any) on voice 1;
2. **body**: base track 1 on voice 1 and base track 2 on voice 2, **looping by picking a new permutation every time
   a segment ends** (music segments vary; `PreventRepeat` avoids immediate repeats); with `PlayOnce` each base track
   plays one permutation; detail sounds play meanwhile every [min, max] s at a random point within the sphere
   radius around the ambient (or the listener), Low priority;
3. **stop** (script stop, or end of a `PlayOnce` body): looping is switched off, the current segment finishes,
   then the **out sound** plays on voice 1; with `InterruptTracksOnStop` the body is cut immediately instead;
4. done.

Volume changes (`sound_*_volume name v seconds`) ramp linearly from the current to the target volume over the given
seconds (immediately when 0); a stop does not fade. Level 1's scripts therefore fade music out by calling
`sound_music_volume X 0.0 2.0` and `sound_music_stop X` in the same tick, and fade it in with
`sound_music_start X 0` followed by `sound_music_volume X 0.75 3.0` [D]. Script ambients and music share 16 slots;
stop and volume act on the first slot with that name. Dialogue and script ambients are unpositioned.

**Dialogue** (one line at a time):
- `_block`: if a line is playing, the task waits and retries every tick; then it starts the line.
- plain: if a line is playing, **the new line is silently dropped**; otherwise it starts.
- `_interrupt`: stops the current line (immediately, no out sound) and starts the new one.
- A line counts as playing until **start tick + its sample's duration in ticks** (the `Duration` field of the first
  permutation of base track 1; 120 ticks when that is unknown) or until its sound ends, whichever comes first.
  The script never waits on wall-clock audio.
- A name with no ambient does nothing — but `_block` still waits for the current line first. Level scripts use
  `sound_dialog_play_block pause` (there is no ambient `pause`) as "wait until the current line ends": **60 uses in
  level 1** (25 cutscene, 18 training, 15 train2, 2 level scripts) and 1 in level 2 [D].

## 7. Game sounds named by the data [D + L]

All of these name **impulses** (except where marked ambient) and live in level0.

| Source | Field | Examples / counts |
|---|---|---|
| TRAM sound list (`.raw`, `animations.md` 0x38/0x154: char[32] name + uint16 frame) | impulse played at that frame at the character | AE level0: 29 animations (11 names, e.g. `KONCOMthrow_bk_k` `big_crack` @76, `ELICOMrun_thw_bk_p` `bdy_hvy` @45 + `face_med` @65); vanilla: 8 in level0, 5 in level1 (`QuadKick`), 7 in level2 |
| `BINA` `SABD` (`BINADBAS<variant>`): sound-animation table per character variant | `SAFT` version, `SAVT` variant name, then `SASA` records {int32 frame, char[32] modifier, char[32] type, char[32] animation, char[32] impulse} | 54 variants, 30 records, AE = vanilla. `Konoko`: `idle_spec3` `kon_snz` @45, `idle_spec2` `kon_yawn`, Kick `kon_kik`, Jump `kon_flip`, Punch `kon_pnch_lt`, Slide `kon_roll`, Falling Flail `kon_flip`; `Any`: draw/holster `holster1`, kick heavy `heavy_leg` / medium+light `med_leg`, punch `med_arm` / heavy `heavy_arm`, the eight reload types (`autopis_rl`, `pr_rl`, `ps_rl`, `sb_rl`, `vdg_rl`, `scram_rl`, `mbo_rl`, `scc_rl`), Roll/Slide `kon_roll`, `KONOKOacid` `splash_bubbles` |
| ONCC pain block (0x07C–0x127) | 0x098 / 0x0B8 / 0x0D8 / 0x0F8 char[32]: hurt light / medium / heavy, death; 0x094 float minimum hurt volume; 11 uint16 hurt chances and timers at 0x07C | `konoko_hurt_light/medium/heavy`, `konoko_death` |
| ONCC AI vocalisations (5b) | 0x2B0 10 chance bytes + 2 pad, 0x2BC 10 × char[32] **ambient** names | `c17_99_*`, `c18_*` lines (86 distinct) |
| Footsteps and landings | TRAM footstep markers (`animations.md`) → the ONCC's 15 animation-impact names (`Footstep_Walk`, `Footstep_RunMain`, `Fall_Land`, …; modifier `Light` for Konoko) → impact effects table (`particles.md` §1.6/§7) with the floor texture's material → its sound | `EINO` sound table: 288 entries, 105 names (`kon_r_concrete`, `kon_w_glass`, `kon_r_metal`, …); 1 dangling (`id_run_hits`) |
| Particle actions (`3RAP`, `particles.md`) | Start/End ambient sound (ambient, follows the particle), Impulse sound; `FlyBySoundName` | 91 references to 66 names in level0 (weapon fire, explosions, `forcefield`, `glass_hit`, …); no `3RAP` outside level0 |
| Weapons (`weapons.md`) | `EmptyWeaponSound` | `weapon_empty` (w1, w2); firing sounds come from the particles |
| Door class `DOOR` | 0x14 float attenuation, 0x18 allowed sounds, 0x1C sound type, 0x20 volume, 0x24 char[32] open, 0x44 char[32] close | `door2_shrt`, `door3_shrt` |
| Trigger class `TRIG` | active (ambient), hit (impulse) | `trigger_active`, `trigger_hit` (laser triggers) |
| Game settings `ONGSgame_settings` | 0x7D8 18 × char[32] event impulses, 0xA18 5 × char[32] condition ambients | events: door action fail `door_fail`, door lock `door_lock`, `use_hypo`, `inventory_fail`, `receive_ammo/cell/hypo/lsi`, `compass`, `objective_new/prompt/complete`, `autosave`; empty: door success, door unlock, health full, timer tick/success; conditions: `health_low`, `health_over`, `shield`, `invis` (timer critical empty) |

Character sound rules [L]: on an animation's sound frame (its TRAM sound frame if it has one, else frame 0) the
character's variant table is searched for an impulse: first the animation's own name assignment, else the entry
for the animation's sound type with a matching modifier (exact modifier wins over `Any`), else the `Any` type; if
the variant has nothing, its parent variant is tried, up to `Any`. Animation types map to sound types by family:
punches and punch combos → Punch, kicks and kick combos → Kick, jumps → Jump, landings → Land, hits → Getting Hit,
walks → Walk, runs → Run, crouch rolls → Roll (modifier Crouch), draw/holster, the eight reloads, pickup, slide,
falling flail, startle, knockdown, block, stand, fly, powerup. For Punch/Kick with modifier Any, the modifier comes
from the animation's maximum damage (heavy / medium / light thresholds). Assignments of type Animation are attached
to the named TRAM at level load (replacing its sound name and frame).
Footsteps play only when the character is on the ground, at the foot (left/right) or the body (both) [L].

## 8. AE vs vanilla [D]

- Sample bytes, `OSBD`, `SUBT`, `SABD`, `EINO`, sound objects, `TxtC`/`OPge` text of levels 1–19: identical.
- Samples: per level in vanilla, all in level0 in AE (§1.3); one level0/level1 conflict in vanilla
  (`c00_01_29shinatama`); AE adds `gears.aif` + `OSBDgears.grp` in level14 and 27 `IGSt` in level0.
- `SUBT` padding differs (filler vs zeros).

## 9. Rules for implementation

- **R-SndIndex.** Index samples by name from level0 and the current level; on a duplicate, **level0 wins** (AE
  parity; affects only vanilla `c00_01_29shinatama`). Skip zero-length instances. Index `OSAm`/`OSGr`/`OSIm` from
  level0 then the current level (a later record with the same kind and name replaces the earlier one, as AE
  level14's `gears.grp`), by lower-cased name without extension, spaces → `_`.
- **R-SndDecode.** Decode MS-ADPCM with the reference algorithm (§1.2: truncating division, short last block) and
  PCM directly, into 16-bit PCM at the stored rate; never resample in the decoder. **Decode lazily** on first use and
  cache per level (AE level0 is ≈ 460 MB decoded); at level load pre-decode the level's closure: every sample
  reachable from the scripts' sound commands, placed volumes, the placed characters' pain/variant/footstep sounds
  and the weapons' particles (level 1: ≥ 289 samples from scripts and volumes alone). Nothing is written to disk.
- **R-SndMissing.** A missing ambient/impulse/group/sample: log once per name and play nothing; a group whose picked
  permutation has no sample plays nothing that time (as the original).
- **R-SndUnits.** Distances from the data × 3 = world units. Distance factor linear between the two radii
  (§6.2), applied by our own code (Godot `AudioStreamPlayer3D` attenuation set to disabled/logarithmic off, max
  distance = silent radius × 3), so it matches the original exactly.
- **R-SndVolume.** Convert the product volume v to dB as the Windows build did: v ≤ 0.05 → mute, else
  −33.3 × (1 − v) dB; values above 1 (group volume 2) → +dB clamped at +6 dB. Bus volumes from the settings file
  multiply before the conversion.
- **R-SndVoices.** Cap simultaneous voices at 32 (modern hardware) with the original's stealing order (§6.1) and
  priorities; dialogue/music/script ambients never stolen by lower priorities.
- **R-SndRng.** Permutation, volume, pitch and detail-timer randomness use a separate audio RNG, never the
  simulation RNG, so audio never changes the deterministic world (skip, replays, checks).
- **R-SndTicks.** Every audio timer (fades, detail intervals, box-volume fades, dialogue end) counts world ticks,
  not wall time (the original used a real-time clock for some). Audio output itself is not part of the deterministic
  state.
- **R-Ambient.** Implement the stage machine of §6.5 with gapless chaining (queue the next segment so it starts at
  the previous one's last sample: Godot `AudioStreamPlaybackPolyphonic`/`AudioStreamGenerator` or a custom
  `AudioStream` that concatenates); threshold, `PlayOnce`, `InterruptTracksOnStop`, detail sounds as described.
  Music = an ambient on the music bus; script ambients on the effects bus; dialogue ambients on the dialogue bus.
- **R-Dialogue.** One dialogue line at a time, exactly §6.5: plain plays drop while a line plays; `_block` waits
  first; `_interrupt` cuts; the line ends at start tick + `Duration` ticks of its sample (ticks are authoritative;
  the audio may be cut or keep playing to its end — keep playing, but unblock on the tick). During a cutscene skip,
  lines are not played but their ticks still elapse, so blocking resolves identically.
- **R-DialoguePause.** `sound_dialog_play_pause` is allow-listed as a no-op (unregistered in the original).
- **R-SubtitlesOn.** Subtitles on by default (settings file), found by the §5.1 prefix rule in file order; shown for
  duration + 60 ticks; in a letterbox in the lower bar, otherwise above the HUD.
- **R-TextEncoding.** Decode `SUBT` and `IGSt` text as Windows-1251 when the level0 `SUBT` text contains bytes
  0xC0–0xFF in more than half of its non-ASCII bytes (true for this data), else Windows-1252; a settings override
  `text_encoding` wins. The UI font must cover Cyrillic.
- **R-TextMarkup.** Parse `[` colour letters `.` text `]` spans (§5.4); unknown letters are ignored.
- **R-Message.** `message` / `message_remove` exactly as §5.2 (ticks, 0 = until removed, 64-tick fade).
- **R-TextConsole.** `text_console` opens a modal paged reader over `TxtC` pages (picture, headings, paragraphs,
  Next/Close); the world pauses while it is open; scripts calling it continue after it closes.
- **R-Objective.** `objective_set N [silent]` as §5.6; the re-show key shows page N's text and hint.
- **R-Listener.** Godot listener = the player's head in the follow camera, the camera otherwise (§6.3).
- **R-PlacedVolumes.** Load `SNDG` objects and run §4 (box fades in ticks, sphere distance volume).
- **R-SoundEvents.** Every started positional sound records (position, silent radius in world units, tick) for 5b's
  hearing; AI audibility fields of `EINO` sounds are kept unused.
- **R-NoOcclusion.** 5a ignores occlusion and `MinOcclusion` (spec scope); impulses beyond their silent radius are
  culled as in the original.

## 10. Test oracles

- `SNDDc00_01_01shinatama.aif` (vanilla level1, AE level0): format 2, mono, 22050 Hz, block 512, 1012 samples per
  block, `DataSize` 17489, `Duration` 94; decodes to **34,558 frames**, first samples −84 ×6, peak 17796, MD5 of the
  PCM bytes `18399a8fd402…` in both sets.
- `ac2lp1.aif` (vanilla level1): 54,122 frames, starts −921, −1995, −1870, −865, 78, 1133 (equal to ffmpeg).
- `atm_low1_lp.aif`: stereo 22050, block 1024, 76,252 frames, `Duration` 207, first L/R pairs (1626, 522),
  (1506, 318), (1464, 179).
- `c18_69_21comguy.aif`: mono 44100, block 1024, 2036 per block, `DataSize` 20280, 40,320 frames, `Duration` 54.
- AE level14 `gears.aif`: PCM 16-bit mono 44100, 397,312 bytes = 198,656 frames, `Duration` 270.
- For every `SNDD` of both sets: ⌊frames·60/rate⌋ = `Duration` (exception `c01_01_04griffin`: 162.9986 vs 163).
- `OSBD` counts 1,005 / 1,415 / 298 in level0 of both sets; every blob parses to its exact length.
- `c00_01_18shinatama.amb`: v6, priority 3, flags 3, sphere 10, detail 0/0, distances 10/50, base1
  `c00_01_18shinatama`, threshold 3. `mus_ambgrv1.amb`: v4, priority 1, flags 0, in/base/out
  `mus_ambgrv1_in`/`mus_ambgrv1`/`mus_ambgrv1_out`; group `mus_ambgrv1`: 2 channels, 6 permutations
  `mus_ambgrv1_1..6.aif`, weight 10. `mus_amasian.grp`: flags 1 (PreventRepeat). `alarm_loop.amb`: flags 1,
  distances 30/150. `kon_land_con.imp`: v3, group `kon_land_con`, priority 1, distances 10/100, angles 360/360/0.
- `SUBTsubtitles` 609 entries, first key `01_01_01`; `SUBTmessages` 147, first `good`, then `xwelcome`.
  Subtitle lookup: `c00_01_113shinatama` → key `00_01_113`; `c00_01_18shinatama` → `00_01_18`;
  `c00_01_35shinatama` → none; `mus_chase` → none.
- Level 1 sound objects: 117 (82 box, 35 sphere); first: id 8653 `roomtone_small02` box at
  (−656.30, 90.59, −607.65), extent ±(69, 91.5, 182.5); first sphere id 8663 `TransBox` radii 10/25, pitch 0.6.
  Level 2: 75.
- `TxtC` level1 13 (`TxtClevel_1a`… `_1m`), level2 5; `OPgelevel_1` 4 pages, page 4 picture `TXMPwh_1`.
- `ONGSgame_settings` event names in slot order: "", `door_fail`, `door_lock`, "", `use_hypo`, "",
  `inventory_fail`, `receive_ammo`, `receive_cell`, `receive_hypo`, `receive_lsi`, `compass`, `objective_new`,
  `objective_prompt`, `objective_complete`, `autosave`, "", "".
- Closure (scripts' sound names + placed volumes → groups → samples), both sets, level0 + level file: level 1
  133 names → 289 samples, level 2 83 names → 183 samples, **zero missing** [D].
  As built (milestone 5a Task 21, `SoundState.ScriptSounds`: the starting commands only, `chr_talk`'s line included,
  stops and volume changes left out): level 1 133 names (113 script ambients incl. `pause`, 1 impulse, 19 placed
  ambients) → 289 samples; level 2 84 names → 184 samples (the extra one is `chr_talk`'s `c02_62_11sci`); `pause` is
  the only name without a record; every reached sample exists, both sets.
- Dialogue semantics (interpreter test, no data): `_block` A (100 ticks) then plain B at tick 10 → B dropped;
  `_block` C → starts at tick 100; `_block pause` at tick 50 during C → resumes at C's end; `_interrupt` D → C stops.

### 10.1 As built (milestone 5a Task 21)

- The world (`SoundState`, `GameSounds`) only cues: `SoundCue` (impulse, ambient start/stop/volume, dialogue
  start/stop; tick, bus, slot, silent) and `SoundEvent`s; Godot realises them with its own random numbers
  (`AmbientPlayback`, `PlacedVolumeMixer`, `VoicePool`, `SoundMath` are pure helpers for it). A cue lives for the
  tick it was made on (cues of `main` until tick 0 is stepped). The state hash is unchanged by `Silent` (the skip)
  and by the player's random numbers (tested on level 1, 600 ticks).
- Dialogue: a line counts as playing for ticks [start, start + `Duration`); `_block` stalls and retries every tick;
  `_interrupt` cuts at once; `pause` (no record) starts nothing; `sound_dialog_play_pause` is a registered no-op.
  Unknown ambient and impulse names warn once in the sound library (`missing ambient sound X`), not in the script log.
- Music and script ambients: slots 0–15 (first free); stop and volume act on the first slot with the name (case
  ignored); a volume ramp of S seconds takes round(S × 60) ticks, linear, applied in the Presentation phase.
- Character sounds: TRAM sound lists and footsteps travel with the animation (`MoveAnimation.Sounds/Footsteps`); the
  variant chain search, the damage modifier (≥ 15 heavy, ≥ 10 medium, > 0 light) and the family tables of
  `GameSounds.SoundType`/`ImpactKind` are ours, written from the rules above. Footsteps look up the floor texture under
  the feet (a cast from 4 units above to 8 below) and play the impact table's sound per component (the exact
  modifier's entry, else Any; `ImpactData.Sounds`); the footstep point is the character's feet (no foot bones).
  Pain is simplified: a damaged living character's hurt sound plays 7 ticks after the first hit (later hits raise its
  kind: knocked down → medium, blown up → heavy), then none for 30 ticks; death always plays the death sound.
- Doors play their class sounds on Opening/Closing and the lock/unlock/fail/success event slots (unlock and success
  are empty) at the door; laser triggers hum their active ambient while active (slot 1000 + index) and play the hit
  impulse when tripped; particles' AmbientSound/EndAmbientSound/ImpulseSound actions and impact effects cue at the
  particle (an ambient stays where it started; slot 2²⁰ + particle id; it stops with the particle).

### 10.2 As built (milestone 5a Task 28, the Godot sound player)

- `SoundPlayer` reads the world after every tick and never writes to it: the tick's cues (impulses, dialogue lines,
  laser and particle ambients; silent cues play nothing), the script ambients and music straight from
  `SoundState.Ambients` (a slot that appears starts, one that goes stops gracefully, volumes ramp as the world's —
  so after a skip music is right again without special handling), the placed volumes (`PlacedVolumeMixer`, one voice
  per ambient name at its loudest) and detail sounds, all in world ticks. AE level 1 with scripts for 3,600 ticks has
  the same state hash (`d662d287930040e3`) windowed with sound, windowed with `--mute` and headless.
- Ambients play gapless through one `AudioStreamGenerator` per track (0.25 s queued) at the first segment's rate; a
  later segment of another rate is resampled (nearest sample). One-shots are `AudioStreamWav` of the decoded PCM.
  Godot's own attenuation is off; the loudness is master × bus (settings file) × call × permutation × group volume ×
  our linear distance factor, converted by R-SndVolume; Godot pans positioned voices (CanPan is not honoured: every
  positioned sound pans) and the buses stay at 0 dB (`--mute` mutes Master). Impact-velocity scaling (§6.4) is not
  applied (no impact speed reaches the player).
- Listener: Konoko's feet + 15 units × the body scale with the play camera's facing in follow mode, the camera
  director's pose otherwise. Detail sounds play at a random x/z offset within ±`SphereRadius` × 3 units.
- The closure decoded in the background at load: level 1 880 samples (AE, 0.3–1.5 s), level 1 without scripts 740.
  In level 1's first idle minute: 11 ambients (5 dialogue lines) and no one-shot; a short run with two punches 8
  one-shots.

### 10.3 As built (milestone 5a Task 29, text on screen)

- The UI font is a `SystemFont` (Helvetica Neue, Arial, Segoe UI, DejaVu Sans, Noto Sans; Godot's default as the
  fallback); every decoded string of levels 1 and 2 of both sets has its glyphs (`text glyphs missing: 0
  (windows-1251)` at load).
- Messages are drawn centred from 16 % of the window height down, subtitles centred above the HUD (ending at 86 %),
  in the lower letterbox bar while it is up; colour spans as §5.4 (e.g. the cyan `TAB` of `xtabhypo`); a shadow
  under every line. Text consoles are a modal page reader (picture: `TXMP` or `PSpc` of the page's name; a `PSpc` is
  drawn as its whole texture; headings in their stored colour, larger and bold), e.g. `level_1a`'s orange heading,
  three paragraphs and the picture `level_1_part` (`TXMPh_01`, 128 × 32).

### 10.4 As built (milestone 5b-1, callouts)

- An AI's vocalisation line (ONCC 0x2B0, chances 0x2BC; ai.md §9) is a `SoundCueKind.Callout` cue from
  `SoundState.Callout(line, at, speaker)`: positional at the speaker, on the dialogue bus, in one voice per speaker in
  the Godot player. It never takes the dialogue slot: a callout due while a script's `sound_dialog_play` line plays is
  skipped, and a script line is never dropped or delayed by a callout.
- Its subtitle is shown like a dialogue line's (for the line's length + 60 ticks) when no dialogue subtitle shows and
  no cutscene runs.
- Level 1's 18 classes name 29 distinct lines, all in its sound library (both sets). Lines said in 5b-1: startle,
  alert, pursue, check body, cower (taunts in 5b-3).

- **R-Shout** (demo D8): TRAM 0x56 (animations.md) names a vocalisation slot; a slot of SuperPunch, SuperKick, Super3 or
  Super4 says the class's line (the ONCC above) by its chance, as a callout at the feet, for the player and the AIs alike. AE
  level 0: slot 6 on `KON`/`STR`/`COM`/`RED`/`TAN` `COMpunch_heavy`, `TCTCOMpunch_fw`; slot 7 on the heavy kicks, `TCTCOMkick_fw`,
  `TANKERrun_kick`; slot 8 on `NINCOMfireball`; no slot 9. 34 classes have a punch line, 31 a kick line, 1 a super3 line, all at chance 100 [M];
  the lines are the `c18_79_*` ambients and have no subtitle.
  **Inferred:** that the line starts on the animation's frame 0 (the data gives no frame; the docs and scripts do not say).
  Slot 0 (taunts) is not said this way: the AI's taunt technique already says it, and a player's or scripted taunt stays
  silent. The roll uses `GameSounds`' own seeded `Random`, not the simulation's and in no hash (`HeavyShoutTests` compares the
  state hash at chances 0, 50 and 100). The player's sample closure now holds every class's vocalisations, so none decodes
  during play.

### 10.5 As built (demo D6a, melee and item sounds)

- **Melee impacts** (R-MeleeImpact, combat.md §11; characters.md "Melee effects"): each landed melee part cues the
  impact table's sounds at the contact point through `CombatWorld.Sounds` (3D falloff, effects bus): a punch on armour
  or cloth `punch_hvy`, on the head or neck `face_lite/med/hvy`; kicks and head butts `bdy_lite/med/hvy`; any blocked
  hit `blocks` (`ap_hit_shld` on a super shield); a heavy killing kick `killkick` instead of `bdy_hvy`. The swing sounds of the variant
  table (`kon_pnch_lt`, `med_arm` …) and the delayed hurt sound play as before, so a landed jab now has swing, thud
  and pain.
- **Items** (R-ItemSounds, `GameSounds.ItemSound`; the data names the sounds, the moments and player-only are ours, read from the slot names), unpositioned: `use_hypo` when a hypo is used;
  `inventory_fail` when the hypo key finds none and when a power-up is refused at the carry limit;
  `receive_ammo/cell/hypo/lsi` when a power-up is taken (shield and cloak have no slot). A hypo key press at (over)
  full health raises the **health-full** event, whose ONGS slot (5) is empty in both sets: silent, as in the original,
  although a `health_full` sound record exists (an option for later). `compass` (R-CompassSound; the moment is ours) plays when `target_set` points at a new target, not in a cutscene or within 300 ticks of a restore.
- **Conditions** (R-HealthAmbient): ONGS condition ambient 0 `health_low` loops while the living player's health is
  below 30 % (the HUD's low-health pulse threshold; ours) and 1 `health_over` while it is above the maximum (a hypo
  overdose), unpositioned, cue slots 900 + condition. `shield` (2) loops while she has a force shield and `invis` (3) while she has a cloak (hud.md §8).

## 11. What levels 1–2 need [D]

- **Level 1** (`EnvWarehouse`): dialogue 44 plain / 50 blocking / 4 interrupt distinct lines (115 blocking calls
  including 60 `pause` waits); music `atm_gr06`, `atm_ft68`, `mus_amasian`, `mus_ambgrv1`, `mus_chase`, `atm_low1` with
  start-at-0 + 3 s fade-in and 2–3 s fade-out; ambients `alarm_loop` (stopped later), `c00_20_07window`,
  `c00_38_24_forklifta/b`, `c00_38_24_truck`, `c00_52_13_crash_doors`, `gar_dr_up/down`, `truckleave`; impulse
  `kon_land_con`; 95 messages, 13 text consoles, 4 objectives, 117 placed volumes; plus character, footstep,
  weapon, door and event sounds.
- **Level 2** (`manplant`): 54 plain dialogue lines (case-insensitive names needed), 1 interrupt, `pause` 1; music
  `atm_cl12`, `atm_low_perc1`, `mus_ambgrv1b`, `mus_cool4_hd`, `mus_fiteb_hd`, `mus_sv` (and a stop of never-started
  `atm_cl11`: harmless); ambients `alarm_loop`, `deadlybrain_sound`; 5 text consoles, 4 objectives, 75 volumes.

## 12. Open questions

- Which copy of a duplicated sample the vanilla engine picks (level file vs level0): only `c00_01_29shinatama`;
  R-SndIndex picks level0.
- Exact voice count and mono/stereo split of the shipping build (the pool size is platform-defined); R-SndVoices
  uses 32.
- The hurt chance/timer semantics of the ONCC pain block (combat feel; probably 5b/combat polish).
- Whether to honour the AE English diary `IGSt` additions alongside the Russian text (mixed languages).

## Spec amendments (proposed)

1. §3.5 Formats: "ADPCM and raw PCM" → **MS-ADPCM only** (4-bit, standard 7 coefficients, 22.05 kHz mono/stereo and
   44.1 kHz mono) plus one AE PCM sample; no IMA4, no `.sep`, no Mac layout in either set. Decode **lazily with a
   per-level cache** and a pre-decoded closure, not everything at level load (AE level0 ≈ 460 MB decoded).
2. §3.5 Script sounds: music **is an ambient** (same commands, same records); `sound_music_stop` is not a fade (the
   segment ends, then the out-sound plays); fades are `sound_*_volume … seconds`, linear. Add
   `sound_dialog_play_interrupt` and the dialogue rules: plain plays are **dropped** while a line plays;
   `sound_dialog_play_block pause` is the scripts' "wait for the current line" idiom (60× in level 1); line end is
   measured in ticks from the sample's stored duration (keeps skip and checks deterministic).
3. §3.5 Subtitles: they **exist** (`SUBTsubtitles`, 609 lines; `SUBTmessages`, 147) and are **Russian Windows-1251**
   in the user's data → the text system needs an encoding rule and a Cyrillic-capable font. Many level-1 training
   lines have no subtitle by design (their text comes from `message`).
4. §3.5 Script text: `text_console` is a **modal paged reader** (pictures, headings, Next/Close; the game pauses),
   not the subtitle display; `message` uses its own area with timers and colour markup.
5. §3.5 Playback: add **placed sound volumes** (OBJC `SNDG`: 117 in level 1, 75 in level 2) — most of a level's
   ambience comes from them; listener = player's head (camera in cutscenes); data distances are in feet (×3);
   the original's volume→dB mapping (−33.3 dB × (1 − v)) should be kept for the original's mix.
6. §3.5 Game sounds: list the actual sources — TRAM sound lists, the per-variant sound-animation tables (`SABD`),
   ONCC pain sounds, footsteps through the impact-effect table and floor materials, particle sound actions (weapon
   fire), door classes, triggers and the game-settings event sounds (door fail/lock, pickups, objectives, autosave).
7. §3.6 Objectives: page text and hint from `OPge` → `IGPA` → `IGPG` → `IGSt`; the prompt is the `new_objective`
   message plus the `objective_new` event sound; `objective_set N silent` exists.
8. §4 Testing: OniSplit's WAV export is unusable as an oracle for 44.1 kHz samples; use ffmpeg's `adpcm_ms` on our
   own WAV header (bit-exact) and the stored `Duration` field.
9. §5 Risks: audio randomness must use its own RNG and tick-based timers (the original used wall time for fades and
   detail sounds) so audio never perturbs the deterministic world.
