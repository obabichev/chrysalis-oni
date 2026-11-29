# Demo roadmap: a private build playable through every level

- **Date:** 2026-11-03
- **Status:** Roadmap. The user asked to plan the pieces separately and do them one by one.
- **Goal:** the user can share the game with a few people (macOS and Windows), and they can play through all
  14 levels in the original's order. The original data is still used for now (each player points the game at their
  own Oni install; the build does not ship Bungie files).
- **Source:** three read-only audits from 2026-11-03: gameplay, effects and presentation, and packaging with each
  level's end condition. They are kept outside the repo; their findings are summarised here.

## Rulings

| Topic | Ruling | Why |
|---|---|---|
| Data set for the demo | **Vanilla**, decided by the user (2026-11-05). AE stays supported. | In AE, levels 12 (roof) and 14 (neuro) are replaced by bundled mods with different scripts (2026-11-23: optional mods the user's AE installer added; the game now runs the story's scripts, bsl.md §1). The data will be replaced later anyway. |
| What "ready" means | A player can go through the whole game with no lock or crash. Ideally the experience isn't too bad: every combo works, moves are predictable, enemies are adequate. (User, 2026-11-05.) | Faithfulness to the original matters less than this for the demo. |
| Data in the build | Not bundled. The first-start folder picker that already exists is used. | Sharing Bungie's files would be redistribution, even in private. |
| Order of work | Packaging first, then whatever blocks finishing a level, then feel and polish. | Testers can only report what they can reach. |
| Each item's process | Spec, plan and subagent-driven execution for big items (D3 guns, D6 effects). Short design and direct work for small ones. Every item ends merged, green and rebuilt. | Same flow as M1–M6. |

## Items, in order

| # | Item | Content | Size | Blocks the demo? |
|---|---|---|---|---|
| **D1** | Shareable build | Export presets for a macOS universal app (ad-hoc signature) and Windows x86_64. Export templates for the installed Godot .NET. Non-resource files (strings, fonts) included. A version label (project version + git hash) shown in the menu and the log. An "unlock all levels" option in Load as a safety valve. A "show log folder" entry for bug reports. A README for testers covering Gatekeeper and SmartScreen, the data folder, and where the log is. Intro without ffmpeg: skipped quietly (already the case), noted. | S–M | yes |
| **D2** | Level completion harness | A check that starts each level (from its first and its last save point) and drives it to its end condition: scripted inputs where cheap, or developer shortcuts that fire the end trigger or callbacks so the chain itself is proven. Reports per level: end reached, the next level loads, script errors, stubs called. Turns "unknown" into a list of blockers for D3–D5. | M | finds blockers |
| **D3** | Script commands that can stall a level | `ai2_kill` (levels 8, 14, 18), `ai2_followme` (8), `chr_neutral` / `ai2_neutralbehavior` (2, 8, 11, 12, 18, 19), `ai2_makeblind` / `ai2_makedeaf` / `ai2_makeaware` (6, 10, 14), `chr_unstoppable`, `chr_weapon_immune`, `powerup_spawn` / `weapon_spawn` where still stubbed, the Griffin choice variables (ending branch), plus whatever D2 finds. Lethal falls (`LethalFallHeight` is defined but never used, so a fall into a pit strands the player). | M | yes |
| **D4** | 5b-4: gun combat and alarms | As designed in the 5b spec §6: gunmen shoot (hold or charge by range), dodge, friend-safe line of sight, pick up dropped guns, run to alarm consoles, chase. The difficulty accuracy factor. | L | yes (from level 3 on, fights are hollow without it) |
| **D5** | Turrets, bosses, final level | Bosses done (ai.md §4.6, hud.md §8): Barabas's cannon by range, Sonic Stomp and jet return with `ai2_barabbas_retrievegun`, Mutant Muro's thunderbolt, the super ninja's fireball and teleport; how often and how long are ours, for the user's feel test. `chr_boss_shield` and `chr_super` done. Turrets done (level-objects.md §7.2). The final level's fight runs to its end in `scripts/ai-scenarios/boss19*.txt`. | M–L | yes for the last levels |
| **D6** | Effects and sound | Ordered by how noticeable they are: (1) melee impact particles (each attack names its hit particle, e.g. `konflash1`; read but never spawned) and block sparks; (2) melee impact sounds (the per-character impact table is unused, so hits have no thud); (3) item sounds (`use_hypo`, `receive_ammo/cell/hypo/lsi`, `inventory_fail`, `health_full`) and a hypo visual; (4) sky boxes (no sky code; most levels have one); (5) `env_shade` / `obj_shade` scripted lighting; (6) impact decals (bullet holes, scorches); (7) the 8 skipped particle actions (MoveDrift, GlassCharge, SuperParticle, RotateZ, ...) and lens flares; (8) holstered weapons on the body, terminal screens. Shield, cloak and Daodan visuals go with D5 and D7. Reflections stay in M7. | L | no (feel) |
| **D7** | Power-ups and inventory | Shield, cloak, hypo overdose and Daodan mode done (hud.md §8). Pause screen tabs: items, weapons, diary, help. | M | partly |
| **D8** | Play-through and performance pass | The user (and later the testers) play every level. Fix what they find. Performance in the big levels (every off-screen AI is fully simulated). Windowed FPS checks on an idle machine. | M | yes |
| **D9** | Mid-level saves | Exact snapshots of the running level, saved automatically, replacing the original save points ([design](2026-11-04-mid-level-saves-design.md)). The user wants it before the demo. | L | yes (user's choice) **Done**, merged 2026-11-08 after the user's play test. |

D1 and D2 come first and are independent of the rest. D3 depends on D2's findings. D5's Barabas part depends on D4.
D6 and D7 can run alongside D4 and D5 when they touch different code.

## To do later

Things to try by hand (asked for by the user, 2026-11-04). The fight sweep can't settle them (level-completion.md §4.6, §4.4).

- [ ] **Fairness:** standing still at the hottest spots she dies in 2.5–14 s in most levels. Are those deaths fair when she moves, especially the turret spots in levels 18 and 19?
- [ ] **Possible stall:** levels 11 and 18 might stall if a player backtracks into early areas. Inferred from harness runs, not from play: try it.

Before sharing a build:

- [ ] **Remove or gate the F9 test key** (full health, added for the user's own playtests; it works with the developer tools off).

Asked for by the user, 2026-11-05:

- [x] **Falling forever:** characters who fall out of the level keep falling. Fixed (merged 2026-11-05).
- [x] **Enemies that can't be killed:** fixed (merged 2026-11-05): the level 4 bomber takes her blows; Unkillables nothing ends are mortal; allies and scene characters stay protected.

For the user to do later (2026-11-05):

- [ ] **Re-test two fights and a fall:** punch the level 4 bomber near the fuse until he goes down; fight the SWAT in level 10's crossfire; walk off a ledge with no floor below and see her die and come back.
- [ ] **Windowed FPS checks:** say "run FPS". Each run needs one approval, because Godot can't open a window inside the sandbox.
- [ ] **NuGet's vulnerability check:** it's off for sandboxed commands (`NuGetAudit=false` in `.claude/settings.local.json`), since the sandbox's network filter blocks it. Run it now and then outside the sandbox, for example with `dotnet restore` in a normal terminal, before sharing a build.
- [x] **AE level 12's autosaves** (resolved 2026-11-23: the countdown was the optional Mukade Spasm mod's, picked in the user's AE installer; AE level 12 now runs the story's scripts, bsl.md §1): its countdown runs the whole level, and no save is made while a countdown runs, so after the start it never autosaves. Option: allow saves while more than 60 s are left. The user plays it and decides (2026-11-07). The demo uses vanilla, where this doesn't arise.
- [ ] **Look at the saves' screens:** the "Checkpoint saved" message (play level 1 past the training) and the pause menu's "2 min ago" notes, English and Russian; never seen in a window yet. `SCREENS="main earlier pause" bash scripts/menu-shots.sh` takes the menus (needs a display).
- [x] **Earlier autosave, then a death (user's call):** the user chose modern (2026-11-12): the chosen one becomes current. Built 2026-11-12 (branch d8-pt1-saves, saves.md §3): once restored, the rolling autosaves newer than it are deleted, so a death, Restart and Continue go back to it; later autosaves roll on. One the game refuses no longer restarts the level: refused before she leaves, back to the pause menu with a message; refused by the world, her newest autosave, with a message (EN/RU). Menu run `earlier-chosen`.
- [ ] **Tester guide:** say how saving works now (automatic, checkpoint message, Continue, Chapter Select, no Load) before the next export.
- [ ] **Every level walkable (user, 2026-11-08):** she starts in the right place, can go through the whole level on foot and reach the next one. levels-check proves the script chains but teleports her to each target; a walking check is being built (branch d8-walk) so the user's own walk-through shrinks to a short list of spots automation can't settle.
- [ ] **Play-through 1 (user, 2026-11-12, vanilla, Normal, levels 1–4; continues from level 6).** Found:
  1. Training: after picking up the pistol no HUD (ammo, health) appears; still no ammo display in level 1 after the training; it appears in level 2.
  2. Level 1 after the training: at the start she seems to hop in place and won't move; later a hint appears and she can move. The hanging-in-the-air pose at the start looks odd.
  3. Sprinting: strafing left/right doesn't work.
  4. Level 2: a picked-up gun fires, but once holstered it can't be drawn again (level 3: holster/draw fine).
  5. Level 3, three-floor building with three consoles: after the first console the floor's doors opened but the light over the upper door didn't turn on (it was on when she got there and the door opened).
  6. Level 3: she was under the hypo effect during a cutscene.
  7. Level 4, the airport's end: as the door opens and the cutscene starts, she fell over.
  User's answers: costumes vary on each new game (yes; built 2026-11-12); after choosing an earlier autosave, a death returns to the chosen one (yes; built 2026-11-12); Hard level 19's ally finishing Muro is fine for now. 2026-11-13: hypo in cutscenes stays as the original (glow and boost carry on); the level 4 fall was her model switching to a lying pose the moment the script took control as the door opened; likely cause a knockdown still playing at begin_cutscene, fixed 2026-11-13 (R-CutsceneGetUp, merge 09771da), with cutscene log lines in case it recurs. Not covered: knocked down in mid-air as a cutscene starts.
- [x] **Play-through 2, level 9 (AE):** she died in the first elevator cutscene (fell down the shaft between the two scripted rides) and went back to the level start. Fixed 2026-11-15 (R-EnvAnimHold, cutscenes.md); the levels check now fails on a cutscene fall (cutscenefalls=N). Side effect: Barabas stays up after his level 3 rocket ride.
- [x] **Play-through 3 (AE, levels 10-12), fixed 2026-11-23 (merge 687e171):** level 10's locked doors (ai2_lookatme keeps the patrol), Shinatama sits (R-CreepStill), the sprinklers strike (R-EmitFirst), outro cuts (R-AnimateCut); level 11's outro jump (R-NoCollision: no level collision or gravity); the user's AE install had two optional installer mods replacing levels 12 and 14 (Mukade Spasm, Truth of the Uncle): the story scripts are rebuilt from the installer's core packages (modern; user to confirm); an unkillable character out of the level is defeated (R-VoidFall); Bus error 10 cause fixed (finalizer-held Godot objects).
- [ ] **User to look at:** level 14's start sits next to switched-on turrets that target her since R-EmitFirst (the walk check switches them off); level 10's sprinklers are near-lethal as in the original.
- [x] **Play-through 4 (AE, levels 12-13), fixed 2026-11-26 (merge 51b8d06):** level 13's invisible wall before Muro: invisible one-sided wall quads are one-way gates (R-OneWayWall, collision.md §4.4); melee presses count only in the last 9 frames of a move, one next move at most (the original's rule; modern default also keeps a press made late in a pause; `[play] original_melee_buffer` / Settings > Gameplay). AI fighters keep the old buffer. The user tries the new melee timing by hand; look at the new toggle in the menu.
- [x] **Play-through 5 (AE, levels 13-14), fixed 2026-11-29 (merge 0d2a485):** level 13's timer is the big-head joke: chr_big_head draws heads 4x (R-BigHead, visual only); Shinatama's no-grav fly-by rises to the jump's peak and hangs (R-NoCollision). Level 14: turrets see nobody during a cutscene and a starting-active turret's timeout runs from level start (the intro knockdowns put her head through the wall); every in-use object but door panels is created (scan chair 51-59, level 4 bridges) and environment-animation boxes turn her whole body (BodyRotation); an open locked door lets an AI route through (modern, avoids the ambush softlock). The user looks at the level 14 intro and scan scene, the big heads and the fly-by on screen. Watch: navigation nopath lines on level 13; level 2 fights idle allowance 3.
- [ ] **Watch:** one AccessViolationException while building a character mesh (walk-levels, vanilla 12, 2026-11-25; rerun passed) — possibly related to the SurfaceArrays change of the Bus error fix.
- [ ] **Better saves tests:** the user signed off the autosaves on 2026-11-07 and asked for better tests later, e.g. the save moments themselves (where each level autosaves, what a death returns to), not only exact restores.
- [ ] **Fog and draw distance:** built and merged 2026-11-08 (docs/formats/environment.md). The user checks how it looks: in play, Page Up flips the fog shape (original / Godot's plain / off) and Page Down the view distance (the script's, up to 4× farther); level 13's closing-in fog is the one to watch. Ours is a close fit, not exact (past the start it can be 10–20 % thicker); an exact match needs a post-process shader. Open minors: the script check reads fog before the frame draws it (rare false failure); Page Up/Down aren't swallowed by the script console; no settings-menu entry yet.
- [ ] **Rare native crashes in headless checks:** exit 139 at quit (fixed for the load case, 2026-11-06) and "Bus error: 10" (exit 138): fights AE 6 save 4 (2026-11-08), saves AE boss8jet scene (2026-11-15), and in the 2026-11-23 round fights AE 4's stand (reported as "did not stand") and saves e2e AE 6 fights; reruns passed. Cause found 2026-11-23 from the macOS crash reports (~/Library/Logs/DiagnosticReports/Godot-*.ips): SIGBUS in .NET's finalizer thread, a Godot finalizer's native call reading a decommitted GC heap page, i.e. a StringName/Array/Dictionary/Variant destroyed through an unpinned pointer to a moved object (GodotPin). The game still left thousands a minute to the finalizer: a StringName per node name, sound bus and shader parameter, a Variant per packed mesh array and an Array and Dictionary per AddSurfaceFromArrays. Now none during play (GodotNames, SurfaceArrays; guarded by FinalizerLeakTests); what is left is Godot's own glue at startup (~5k objects, finalized in the first seconds) and GodotObject wrappers (no self pointer). The checks still retry only exit 134; the fights check now fails a crashed stand run instead of calling it an early end. Watch for more; if one recurs, read the newest Godot-*.ips first.
- [x] **Hard's class upgrades and random costumes:** built 2026-11-08 (ai.md §1.3, R-Class). On Hard an UpgradeDifficulty placement becomes a class of its variant's upgrade (easy → med → hard strikers, ninjas, reds, elites, tankers; TCTF lite → SWAT), and a RandomCostume placement a random class of its variant, whole. On Easy and Normal a costume is looks only (ours, the coordinator's ruling): the drawn body, animations and hit spheres, with the placed class's health and combat/AI numbers, because whole costume classes would change Normal's fights (striker_hard costumes are 45 or 70 health; hit spheres differ). Normal sweep, main against branch, on the levels with the most costumes: 8 of 10 runs identical; vanilla level 8 shifted slightly (hits on her 121 → 111, 8.2 → 7.8 min), from the costumes' hit spheres, since runs are deterministic (hard-report "Fix round 1"). Not swept on Normal: AE levels 2, 3, 4, 9, 11, 13, 14 (only hit spheres can differ). Open minors: a malformed ONCV file drops all its upgrades without a log line or test. Hard: nothing unfinishable on any level at save point 0, all save points of 3, 6, 9, 11, 14, 18, 19 checked; the later save points of 1, 2, 4, 8, 10, 12, 13 are unchecked.
  Original vs modern for the user: which classes a costume or upgrade can be is inferred (only the level file's and level0's), so vanilla level 1 on Hard gets no upgrades and differs from Normal only by the ×1.25 enemy health; AE upgrades level 1. Recommendation: keep (it is what the engine had loaded); say if Hard should be stronger there. Costumes now vary with each new game (built 2026-11-12, branch d8-pt1-saves): a game seed drawn at New Game and kept in the slot; the checks keep the fixed seed (ai.md §1.3).
- [ ] **Hard on level 19 (Hard only, before the class upgrades too):** from save point 4 a Griffin op kills Muro (tick 1152, both sets). The level isn't lost: Muro's death is the one it needs and starts the Outro; the sweep flags it because an ally, not Konoko, struck the blow. Look at whether an ally winning the boss fight for her is acceptable before testers play Hard. AE level 18's stand on Hard (2.5 s against Normal's 3.1 s floor) is also Hard-only and older.

## Done when (the demo)

1. Exported builds start on a clean macOS and a clean Windows machine, ask for the Oni folder, and reach the main menu.
2. The level completion harness ends every level and loads the next one, on vanilla (and AE where it differs).
3. Enemies fight with guns and run to alarms. Turrets and bosses work. No script command a level needs to finish is a
   stub.
4. The user has played through all levels and signed off.
