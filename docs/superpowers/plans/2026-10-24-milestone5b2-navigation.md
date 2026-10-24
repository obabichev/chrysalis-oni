# Milestone 5b-2: Navigation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Status: skeleton.** Every task below has its Files, Interfaces and "Scope and tests"; task writers build each task in
> a scratch copy of the repository (branch `plan-m5b2-scratch`, one commit per task, all checks green after each) and
> expand it into full TDD steps. A writer who has to change an interface or a ruling edits this skeleton in place and
> records it in the rulings as "Amended in Task N" / "Measured in Task N".

**Goal:** Enemies of levels 1–2 find their way the way the original's did, from the original data: a route over the room graph of the level's BNVs (ghost-quad connections, doors that the character cannot open refused), refined inside each room by A* over the room's 4-unit cost grid, with a dynamic overlay of doors, characters and script-switched scenery refreshed every 20 ticks, followed with short grid-ray smoothing, door waits and local avoidance of other characters. Patrols walk around crates and up stairs, pursuits chase through rooms and doors (opening unlocked ones by walking up to them), alarm runners reach their consoles, `ai2_movetoflag` works, hearing and the pursuit distance are measured along the room graph instead of straight lines, and no character runs at a wall or is skipped by the 5a unstick rule on the level 1–2 path legs. A per-tick search budget keeps every level at 60+ FPS.

**Architecture:** The decoder is already on main (nav-grids merge e75f50e): `Level.Navigation` (`LevelNavigation`: `NavRoom`s with `NavGrid`s, paired `NavConnection`s of kind Ghost/Door/Stairs), `docs/formats/ai.md` §5 with R-NavGrid, `onitool nav-align`, and the viewer's Shift+F9 / `--nav-grid` overlay. `OniNextgen.Simulation` gains a `Nav/` folder (flat namespace `OniNextgen.Simulation`): `NavGraph` (rooms, connections, in-room crossing costs, DOOR ↔ door-frame matching), `NavLocator` (point → room by box and floor height, with a per-character hint), `RoomGridSearch` (budgeted A* on one room's grid plus smoothing), `NavPlanner` (two-level routes and bounded room-graph path distances, with the door rules for movement and for sound), `NavSystem` (an `ILevelSystem`, `LevelWorld.Nav`: owns the graph, the overlay of doors / characters / pieces refreshed every 20 ticks, the search budget and the request queue) and `NavMover` (one character's route following: waypoints, crossing points, stairs, door waits, avoidance, re-plans, path errors). `PathFollower.Move` steers through a `NavMover` instead of straight at the point, so job paths, `ai2_dopath`, pursuit errands and alarm runs are all routed; the 5a straight mover with its unstick skip stays only as the logged fallback where there is no navigation. `AiHearing` and `AiBrain`'s pursuit checks ask `NavSystem` for path distances. Godot only presents: routes in the F11 AI overlay and the live door/overlay state in the Shift+F9 nav view.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS's `/bin/bash`), macOS dev machine (Apple M1 Max, 120 Hz display).

**Spec:** `docs/superpowers/specs/2026-10-23-milestone5b-enemy-ai-design.md` — 5b-2 is the second item of §6; §1 (user decisions, rulings D1–D11, overall Done-when 1–5), §3 (architecture: `Nav/` with NavGraph, RoomGrid A*, dynamic overlay, steering; error policy "a path that cannot be found counts a path error per the original and falls back to 5a's straight mover + unstick, logged"), §4 (testing) and §5 (risk "Nav alignment", resolved by the nav-grids merge) are binding. The facts, rules (ai.md §7 R-Nav, R-Hearing; §5 R-NavGrid) and oracles (ai.md §8 AKVA) are in `docs/formats/ai.md` (§2.2 hearing, §2.3 pursuit, §2.4 as built in 5b-1, §4.4 alarms, §5 navigation incl. "Alignment" and "What 5a lacks"); it extends `scripted-characters.md` (§14: R-Move, the ruling "Routes", the unstick set) and draws on `collision.md` §3 (BNV/AKVA, quad flags), `level-objects.md` §2 (doors: R-DoorTiming, R-DoorBlock, R-DoorClear, activation radius, OneWay/Manual) and §5–6 (scenery groups, `env_show`). The groundwork report of the nav-grids branch (recommendations 1–6, risks) is folded into the rulings below. Milestones 3–5b-1 (specs, plans, code: `CharacterController`, `CombatWorld` with its character separation, `LevelWorld` and its systems, `ScriptedBrain`, `PathFollower`, `AiBrain`, `AiSystem`, `AiHearing`, `Doors`, `Consoles`, `Scenery`, `PieceSwitch`, the HUD, the walk, duel, range, script, playthrough and ai checks) are the base; their principles, layering and error policy apply unchanged.

## Global Constraints

- Work happens on branch `m5b2-navigation`, which the controller creates from main (e75f50e or later) before Task 1 (no task creates or switches branches).
- Every commit message ends with a blank line and `Co-Authored-By: <the model that writes the commit> <noreply@anthropic.com>`. The shell setup below puts that model's name in `COMMIT_MODEL`; commits use `git commit -m "<subject>" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"`. Stage files with the explicit paths each task lists; never `git add -A` or `git add .`.
- Shell setup for every task. **Run every snippet in this plan with `bash`** (macOS's bash 3.2 is enough):
  ```bash
  cd ~/dev/oni-nextgen
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
  export COMMIT_MODEL="Claude Sonnet 5"   # your own model name: the model that writes the commit
  SHOTS="$HOME/dev/oni-legal-data/screenshots/m5b2"; mkdir -p "$SHOTS"
  ```
  Godot hangs without `DOTNET_ROOT`; always export it. Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars). No regression in movement, melee, firearms, scripts or AI: tasks that touch the controller, the movers, the brains, doors, `LevelWorld` or Play run `WALK_HEADLESS=1 bash scripts/walk-check.sh` (30 `ok` lines), `DUEL_HEADLESS=1 bash scripts/duel-check.sh` (12 duel lines), `RANGE_HEADLESS=1 bash scripts/range-check.sh` (22 range lines), `SCRIPT_HEADLESS=1 bash scripts/script-check.sh` (every level, `errors=0`, only allow-listed stubs), `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh` (both sets green) and `AI_HEADLESS=1 bash scripts/ai-check.sh` (both sets, levels 1–2). Pure data/search tasks (1–3) need only build and tests. All exit 0. After every task that touches `game/`, rebuild it (`dotnet build game/OniNextgen.Game.csproj`) so the user only has to run `godot-mono`.
- Layering: `OniNextgen.Formats` references nothing of ours; `OniNextgen.Scripting` references nothing; `OniNextgen.Simulation` references Formats and Scripting, never Godot; `game/` references all three. New Simulation files live in `src/OniNextgen.Simulation/Nav/` but keep the flat namespace `OniNextgen.Simulation` (as `Level/`, `Sound/`, `Ai/`). The navigation types of the decoder (`LevelNavigation`, `NavRoom`, `NavGrid`, `NavConnection`, `NavCellType`, `NavCells`) stay in `OniNextgen.Formats.Domain` unchanged unless a task records an amendment.
- **Coordinates.** Simulation and the navigation data both work in raw Oni units (1 unit = 0.1 m): `NavGrid` cells are addressed by Oni (x, z) as `Vector2(x, z)`, `Fighter.Ground` is the same plane. Grid lookups use only `NavGrid.CellCentre` / `TryCellAt` (R-NavGrid: nearest centre; never the original runtime's half-cell bias).
- **Deterministic 60 Hz world.** Simulation never reads a wall clock (`DateTime`, `Stopwatch`, `Time`) and never uses an unseeded `Random`. The search budget counts **cell expansions**, not time; queued requests are served in a stable order (request tick, then `Fighter.Id`); the overlay refreshes on fixed ticks (`world.Tick % 20 == 0` and on door phase/lock and piece events); ties in A* break by cell index. `LevelWorld.StateHash()` covers every character's route state (room, leg index, waypoint, re-plan and error counters) and the overlay version, and stays the determinism oracle. Frame-time measurements live only in tests and Godot.
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots, decoded grids or audio, **BSL script text or subtitle text** (tests pin counts, ids, room indices, positions and hashes; scenario files name only identifiers). Screenshots go to `$SHOTS` outside the repository.
- The leaked Oni engine source may be **read** to understand behaviour (cite it as [L] in docs, describe it in our own words); it is never copied, quoted, paraphrased line by line, linked from the repo or stored in it, and no identifier lists, constants tables or structures are transcribed from it. File/line citations appear only in agents' messages, never in the repository. The OniSplit and wiki rules of earlier milestones apply.
- The user's game data is **read-only**: nothing is ever written into either `GameDataFolder`.
- Tests: Simulation tests in `tests/OniNextgen.Formats.Tests/Simulation/` (new: `Nav*Tests.cs`); real-data tests use `[RealDataFact(RealData.AeVar, RealData.VanillaVar)]` in `tests/OniNextgen.Formats.Tests/RealDataTests/` and run on **both** data sets; unit tests use synthetic data only (`NavWorlds` from Task 1, plus `BoxCollisionWorld`, `LevelWorlds`, `AiWorlds`, `MoveAnimations`, `DatFileBuilder`).
- Godot project: `ImplicitUsings` is off in `game/` (explicit `using`s), `TreatWarningsAsErrors` is off there and on everywhere else; `game/src/ViewerArgs.cs` stays free of Godot types. The Godot installation is never modified. Windowed screenshots use only the game's own `--screenshot` flag. **FPS below 60 is a failure**, read after `--settle=300` frames (levels 1–4, scripts and AI running). **Automated runs never capture the mouse.**
- Error policy (spec §3): a level whose navigation is empty or failed to decode (a `LoadIssue` already) runs the 5a straight mover with its unstick rule, with one warning per level; a start or goal outside every room, or a route that cannot be found, counts a **path error** per the original (ruling "Path errors"), logged as `nopath <character> <path> #<point>`; the straight fallback is used only where the ruling says so and its skips stay `unstick …` lines. Nothing in navigation throws in Play.
- Leave other processes alone (other Godot runs may hold the CPU; never kill them).

## Review Focus

Five input classes the spec implies but no rule-by-rule test covers, most likely first. Each is pinned by a test in the owning task.

1. **The route changes under the walker's feet** (a door on the route is locked, closes or jams while the AI walks to it or stands in its doorway; a door opens and offers a shorter way; `env_show` hides or shows a group on the route; glass breaks; the AI is made passive mid-route and released after the world changed). Expected: within one overlay refresh (≤ 20 ticks) the route is re-planned from where the AI stands; an AI never pushes against a closed door it may not open (it stops at the door's wait point or turns away); a door with an AI in its doorway stays open (R-DoorClear) and the AI walks on; no unstick, no wall run. Task 4, `A_door_locked_on_the_route_replans_within_one_refresh`; Task 6, `A_door_that_locks_while_an_ai_waits_at_it_sends_it_another_way_or_ends_the_leg_with_a_path_error`.
2. **Starts and goals the grid does not cover cleanly** (a goal in an impassable or danger cell, a flag a few units above the floor, `LastKnown` of a Konoko in mid-jump or on a crate top, stacked rooms at a seam or on a landing over a stair room, a point outside every room, the level 4 grid-less room, a narrow stair room with no clear cell). Expected: the locator picks the room by box and nearest floor below; a goal in impassable cells snaps to the nearest passable cell within 3 cells, else a path error; a mid-air goal is located by its floor; the grid-less room is crossed straight; stairs with only border cells are passable. Task 1, `Stacked_rooms_and_stair_landings_locate_by_the_nearest_floor_below`; Task 2, `A_goal_in_impassable_cells_snaps_to_the_nearest_passable_cell_within_3`; Task 3, `A_mid_air_goal_routes_to_the_floor_below_it`.
3. **Crowds** (the level 2 hall: 15 characters routing at once; two AIs meeting head-on in a 1-cell corridor or a doorway; an AI whose waypoint is occupied by a passive or standing friend; 30 requests in one tick). Expected: the budget is never exceeded by more than one search, each request is served within a few ticks in a stable order, a head-on meeting resolves within 60 ticks (the higher `Fighter.Id` yields and side-steps), and the run is tick-for-tick reproducible. Task 6, `Two_ais_meeting_head_on_in_a_doorway_pass_within_60_ticks`; Task 10, `Thirty_requests_in_one_tick_are_served_in_order_within_the_budget`.
4. **A moving goal** (combat's pursuit restart at the target's actual position, a target running through rooms, `ai2_movetoflag` on a flag the script moves, an errand whose point jumps every tick because `ScriptedBrain.GoTo` rebuilds it). Expected: a goal that moves less than 8 units within the same room keeps the route and only replaces its last leg; a bigger move re-plans at most once per 20 ticks unless the goal leaves the planned goal room; search cost stays within the budget. Task 5, `A_goal_that_moves_a_little_keeps_the_route_and_a_big_move_replans_at_most_every_20_ticks`.
5. **Restart and state** (a retry or checkpoint load while AIs are mid-route, waiting at doors or queued for the budget; a revived AI; a character deleted while queued; a level loaded with `--no-scripts` where every door starts unlocked). Expected: queues and routes are dropped, a retry equals a fresh load at that save point tick for tick (state hash), a deleted character's request is discarded, and the no-script level routes through every door. Task 10, `Retry_while_ais_walk_routes_equals_a_fresh_load_at_that_save_point`; Task 4, `A_deleted_or_revived_character_drops_its_route_and_its_queued_request`.

## Rulings made while planning (deviations from the spec and its rules, with reasons)

These are decided here so the tasks agree; each implementing agent confirms them in its scratch build and records any measured deviation in this section before changing an interface.

- **Task boundaries (spec §6, 5b-2).** "Grid/graph decode and viewer overlay" is **done** (nav-grids merge: decoder, `onitool nav-align`, Shift+F9 / `--nav-grid`, ai.md §5); 5b-2 starts from `Level.Navigation`. Room graph, door matching and room location: Task 1. In-room A*, smoothing, budget primitive: Task 2. Two-level routes and bounded path distances: Task 3. Dynamic overlay and `NavSystem` in the world: Task 4. Route following in `PathFollower` (all movers on Nav), re-plans, path errors, fallback, stairs, the `nopath`/`wallrun` logs: Task 5. Door waits and character avoidance: Task 6. Hearing and pursuit by path distance: Task 7. `ai2_movetoflag`, alarm runs, FindAlarm, the no-path script, the patrol 4-failure skip: Task 8. Debug views: Task 9. Budget, determinism, docs: Task 10. The navigation scenario check and the final verification: Task 11. Why: pure data and search first (Tasks 1–3 cannot break a check), behaviour changes start in Task 5. Cost if wrong: re-sequencing only.
- **Graph (report rec. 1, ai.md §5 "Algorithm").** Nodes are the rooms with flag Room (every BNV of levels 1–4; a NoAi 0x8 room is skipped); edges are `NavConnection`s, already paired (the one unpaired level 3 connection is used one-way). A connection's **crossing point** is a point on its floor edge (`EdgeA`–`EdgeB`): the midpoint for costs, and for walking the point of the edge nearest the straight line between the previous and the next waypoint, kept the character's radius + 1 inside the edge's ends. The cost through a room from one connection to the next is the straight distance between their midpoints (the original's precomputed in × out table [L]), computed once per room at build; entering from a point is the straight distance to the first crossing. A* over the graph uses the straight distance to the goal as its heuristic. Cost if wrong: route choice between near-equal alternatives.
- **Doors on the graph (report rec. 3, risks).** A DOOR object belongs to a door-frame connection (both directions) when the door's position is within 20 units of the connection's midpoint (measured: level 1 87 of 97 doors on frames, 10 dummy doors on no connection; level 2 25 of 27). **Amended in Task 1:** links follow the original [L]: a connection takes the first door in object order within half its floor-edge width (flat) of its midpoint (3-D) that still has room; a door keeps one connection per direction, replacing one only for a clearly nearer, a narrower or the reverse partner; a replaced connection keeps its link; any connection kind qualifies (a few wide ghost quads beside a door are guarded one way). Measured: L1 87/97 doors, 178 connections (4 wide ghosts), 87/129 frames; L2 25/27, 53 (3), 25/37; L3 52/56, 107 (2), 53/102; L4 14/14, 30 (2), 14/22. `DoorMatchDistance` is dropped. The OneWay side of a route crossing is judged from the connection's source room centre [L] (`NavPlanner.DoorLets`, Task 3). Routing keys off `DoorState`, never off frame quads: a frame without a door is an open ghost connection; a door on no connection is ignored by routing (and by sound paths). A **movement** route may cross a door connection when `DoorState.CanOpen(who)` (unlocked and not jammed; a locked OneWay door only towards its open side) — a closed door it may open is fine (it opens by proximity), a door it may not open is no edge; Manual doors are crossed only if the character opens them with the use key (ruling "Manual doors"). Cost if wrong: a route through a door the AI then waits at forever (caught by the door-wait timeout, Task 6).
- **Room location (report rec. 6, risk "point-in-room ambiguity").** `NavLocator.RoomAt(point, hint)` takes the rooms whose box contains the point's (x, z) (inclusive, 1-unit margin) and whose floor lies at most 8 units above and 40 units below the point; the floor of a room is its stair plane's height at (x, z) for stair rooms, else its box minimum Y; among those it prefers the room whose floor is nearest below the point, then a room whose grid cell at the point is not Danger, then the hint (the character's last room), then the lower index. No BSP (AKBP) is decoded. Task 1 measures it on every clear cell centre of levels 1–4 (oracle: the share that locates to its own room; records seam/stacked cases). Cost if wrong: a wrong start room → a longer route or a path error; Task 1's measurement decides whether a side-plane (AKBA PLEA) test must be added. **Amended in Task 1:** the box rule located only 96.6–99.0 % of clear cells, so Task 1 decodes the BNVs' BSP (AKBP over PLEA; `NavRoom.BspRoot`, `NavVolumes`, `LevelNavigation.Volumes`, AKEV 0x38) and locates the original's way [L]: feet + 0.5 tested against the volumes; inside beats less than 5 units outside a wall plane; a straight-stair room only within its stair band; then stairs first, the smaller outside + height above the box floor, the smaller box, the hint, the lower index; ours on top: a point no volume holds falls back to a room by box (1 slack), floor (8 above, 40 below) and a passable grid cell. Measured (both sets): own room 99.33 / 97.21 / 99.37 / 98.62 %, a room that walks there 100 / 99.998 / 99.97 / 99.99 %, none unlocated; levels 1–2 path points, consoles and placements all locate except level 1's griffin, shinatama and kerr (below the level). The danger-cell preference is dropped. Levels 6, 8–14, 18, 19 decode fully (no fallback needed except on load failure).
- **In-room search (report rec. 2, ai.md §5 costs).** A* over the room's grid, 8-connected (diagonal steps cost √2 × the entered cell's cost, no diagonal past a blocked orthogonal neighbour), entering a cell costs `NavCells.Cost` × the step length (clear 1, near wall 2, borders 2.5/3/5/10, semi-passable 3.5, stairs 20, **danger 400** — passable, as in the original); **Impassable** (and overlay-blocked cells) are not expanded, except that a start or goal in impassable cells may leave or reach them over up to 3 impassable cells (the original flags such paths and does not fail them [L]); when the search fails, it is retried once with impassable cells at their data cost 1000 (scripted paths that cross AI-impassable designer marks, report risk 3); then it is a path error. The search runs from the entry crossing to the exit crossing of that room only (lazy refinement: the next room's grid is searched when the walker enters it), so a route costs one graph search plus one grid search per room actually walked. Smoothing: from the current waypoint, the farthest later grid waypoint whose straight segment crosses only cells of cost ≤ the most expensive cell of the raw path between them and no blocked cell is taken next (short grid-ray checks, ai.md §5). **Measured in Task 2:** smoothing is greedy (an unbroken run of clear rays, never across impassable raw cells); rays step one axis at a time and a cell only touched at a corner does not count for cost but still blocks when vetoed or impassable; a blocked start may leave through ≤ 3 blocked cells (`Snapped`). L1 BNV 0 end to end 422 expansions; the L3 largest grid end to end 17,434 of 26,562; every stair room's outlets connect. The retry with impassable cells is done in `NavPlanner.Refine`; `NavPlanner.RefineExpanded` counts both tries. Task 3 measured a level 3 cross-level route (11 rooms) at 72 graph states but 40,035 grid cells over its rooms: the per-tick budget (Task 4/10) must spread refinement room by room. A room without a grid (level 4's 0x14 room) is crossed straight. Cost if wrong: path shape; tests pin the rule.
- **Stairs (report rec. 4).** Stair rooms are ordinary graph nodes; their grid's clear/border band is searched like any grid (border-only bands of narrow stairs are passable); the outlet rows of the neighbouring rooms (stairs cells, cost 20) are crossed, not avoided. Heights are not planned: the controller climbs with its collision; the locator uses the stair plane. No jumps, ladders or drops (spec scope). Cost if wrong: a stair route the controller cannot climb — Task 11 walks a level 1 staircase in Godot.
- **Dynamic overlay (report rec. 3; ai.md §5 "three times a second" [L]).** `NavSystem` refreshes every 20 ticks and at once on a door phase or lock change and a piece switch: (a) door connections: open-for-movement per `CanOpen` and Manual, and closed-for-sound per `DoorState.Closed`; (b) characters: each living, colliding character other than the asking one stamps the cells within its radius + 2 units of its feet as blocked **for planning only** (its target and friends that are walking are not stamped; ruling "Avoidance"); (c) pieces: a scenery group (`PieceKind.Group`) or glass pane whose quads lie in a room is rasterised once per room at build (its floor-edge footprint, like the generator's wall lines); while the piece is collidable those cells stay as baked, while it is hidden or broken they are treated as their neighbours' cost (Clear when unknown). Task 4 measures which groups and panes of levels 1–4 touch any grid and records it. Overlay changes bump `NavSystem.Version`; a route whose rooms are touched by a change re-plans on the walker's next step. Cost if wrong: one rule in the overlay. **Measured in Task 4:** door rules are read live (`DoorLets`/`SoundThrough`); the version bumps once per change of what a route may cross (lock/unlock at once, a jam at the next refresh) and marks the rooms on both sides (`NavSystem.RoomVersion(room)`: a walker re-plans when a room of the rest of its route has a newer version than the route); opening and closing change no route. Character stamps refresh every 20 ticks but **do not bump the version** (walkers would re-plan every refresh; avoidance meets them); the asker's target and walking friends are not stamped for it. Piece footprints count only triangles that stand on the room's floor (lowest point within 4 units of it, highest more than 4 above; windows over sills excluded), cells closer than half a cell; the baked grids already carry them, so only a hidden or broken piece changes the grid (`INavOverlay.GridFor(room)`, a default member, amended): L1 4 groups, 103 cells (102 impassable in the data); L2 none; L3 1 group + 6 panes, 105 cells; L4 2 panes, 41 cells. The no-navigation warning is one printed `Log.Output` line, not a diagnostic.
- **Budget (spec "FPS ≥ 60 with a per-tick pathfinding budget").** **Measured in Task 10:** 6,000 kept (thirty ~1,275-cell searches in one tick served in id order over five ticks; level 3's farthest routes at most 6,440 cells a tick; level 2's 38 AIs sent at once: 38 graph plans 0.5–0.8 ms, brains' median 0.34–0.37 ms, worst 2.9–5.5 ms on the burst tick under foreign load, over 100 ms inside the parallel test suite, so the worst is recorded, not asserted; FPS levels 1–4 119–120).  `NavSystem.ExpansionsPerTick` = 6,000 grid cell expansions per tick for all characters. Graph searches (≤ 691 edges) and bounded path-distance queries are not budgeted (cheap; Task 10 measures). A grid search that would start after the tick's budget is spent is queued; queued requests are served first next tick in (request tick, `Fighter.Id`) order; a started search always completes (bounded by its room, ≤ 26,562 cells), so the budget can be exceeded by one search. While its request waits, a character stands (or keeps walking the still-valid part of its route). Task 10 measures the cost on levels 2 (38 AIs) and 3 (largest grids) and may retune the constant (recorded). Cost if wrong: a few ticks of standing before a long route. **Amended in Task 4:** `TryReserve(who, tick)` grants only the first waiting request (a new request waits while older ones do), `Release(who, cells)` charges the search's cells (the caller passes `Planner.RefineExpanded`); a request not asked again for a tick is dropped; deleted or revived characters drop their request.
- **Following (PathFollower on Nav).** `PathFollower.Move(world, self, target, distance)` asks the character's `NavMover` for this tick's intent instead of steering straight; arrival distances, movement modes, crouch handling, ReturnToNearest and every path point type keep their 5a semantics. Waypoints are reached within 2 units (crossings and smoothed grid points) — the leg's own arrival distance applies only at the goal. The mover re-plans when (a) the overlay changed rooms on its route, (b) the character is more than 12 units off its current segment (pushed, knocked down, separated), (c) the goal moved (Review Focus 4), (d) it made less than 2 units of progress in 60 ticks while not waiting at a door or yielding. Cost if wrong: re-plan frequency; tests pin it. **Measured in Task 5:** a waypoint also counts as reached once passed (the walker's projection beyond it), and the route's end counts as arrival (a snapped goal); (c) under 8 units within the goal's room moves only the route's end (the last waypoint follows when the grid ray is clear); (d) is a path error `NavFailure.NoProgress` (added) and re-plans the next tick; after any other failure the walker stands 60 ticks before trying again, so a point without a route is skipped after about 180 ticks. A pursuit errand keeps its route when its point moves (`PathFollower.Retarget`).
- **Path errors (ai.md §5 [L]; spec §3 error policy).** A failed plan (start or goal outside every room, no route, a grid search failing even with impassable cells allowed) or a re-plan forced by no progress counts one path error on the leg. Four path errors on a patrol or `ai2_dopath` point skip that point (the original's patrol rule), logged `nopath <character> <path> #<point>`, and run the character's CHAR **NoPath** script once per skip (`AiSystem.QueueScript`). A pursuit errand with a path error ends its GoTo where the AI stands as if arrived (the look-around), so a locked door ends a chase without running at it. An alarm run with a path error is given up (back to the job, logged). **The straight 5a mover + unstick is used only when the level has no navigation or the start point is outside every room** (the character fell off the graph); its skips stay `unstick …` lines. Why: the spec's "falls back to 5a's straight mover" would make a locked door a wall run, contrary to the 5b-2 Done-when; the fallback is kept for where navigation genuinely does not exist. Cost if wrong: one branch in `NavMover`. **Measured in Task 5:** the pursuit's path error is logged as `nopath <character> pursuit #1` too. **Measured in Task 8:** an alarm run is given up at its **first** path error (`nopath <character> alarm <id> #1`, back to the job, the console unused), so a skipped alarm point never counts as arrival. **Amended in Task 8 [L]:** the CHAR **NoPath script is never run**: the original has its runner (once per life, beside the alarm and combat scripts) but no code raises it; no character of levels 1–4 has one (level 9's `sniper1` names `hurt_sniper1`, which would fire its hurt script). Recommendation kept: original (the modern alternative, running it once per life on a 4-error skip, is one line in `ScriptedBrain.Watch`).
- **Wall runs (new log, the scenario check's "no running at walls").** **Measured in Task 11:** the allow-lists are kept in `scripts/ai-check.sh` and `scripts/playthrough-check.sh` (one line each: `nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`, the alarm cutscene spawning it behind door 73 still locked, as in the original); the ai-check's `hall_striker_2` line is gone by staging (the level unlocks door 11 before that spawn); the script-check only prints (levels 1–2: vanilla level 2 `nopath partner_cop_1 partner_1 #1`, door 3 locked until the level's `door_1`, which an unattended run never reaches).  Every scripted character whose movement intent is non-zero for 60 consecutive ticks while the controller reports a wall hit (`CharacterController.LastMove.HitWall`, added in Task 5) and it came less than 2 units closer to its waypoint is logged once per leg (**measured in Task 5: once per path point**, re-plans against the same wall would repeat it) as `wallrun <character> <activity>`. The playthrough, script and ai checks print them like the unstick lines; from Task 11 the ai-check and the playthrough-check fail on any `unstick`, `nopath` or `wallrun` line in levels 1–2 that is not on the check's documented allow-list. Cost if wrong: a noisy log line.
- **Doors on the move (ai.md §5 "Doors on the route are opened by walking into them" [L]).** Approaching a door connection whose door is `Closed`, the mover goes to the door's **wait point** (on its side of the doorway, inside the door's activation radius, outside `DoorState.InDoorway`'s box + 2 units), faces the door and stands until the door is no longer `Closed` (proximity opens it), then walks through; R-DoorClear keeps it open while the AI is in the doorway. A wait longer than 240 ticks, or the door becoming one it may not open, re-plans without that door (one path error). Cost if wrong: an AI hesitating at doors; Task 11 watches it. **Measured in Task 6:** the walker heads for the wait point once it is within 20 units (or inside the activation radius) and walks the last 10 (a run's stop slides ~10 units, a walk's ~4: starting to stop at the radius pushed into the panel); it stands within 2 units of the wait point or once nearer the door plane than it; wait point = half the door quads' thickness + radius + 3 from the plane, in line with the connection's midpoint, capped at the radius − 1. Giving a door up is `NavFailure.DoorShut` (added) with `NavSystem.Shun(who, door)` until the next path point; a lock re-plans through the version first, so with another way round it costs no error.
- **Manual doors.** ~~An AI may cross a Manual door only by using it (`Doors.TryOpenManual`).~~ **Measured in Task 1 [L]:** an AI on a route opens the door on the connection it is about to cross as soon as it is within the door's activation radius, Manual or not (no use key, no facing test; locks, jams and the OneWay side still apply); for routing a Manual door is an ordinary door edge; only casual local movement (combat manoeuvring off a route) treats a closed Manual door as an obstacle. Task 6 therefore opens a Manual door on the route with `Doors.Open(door, self)` (internal, same assembly) when the AI is `Near` it and `CanOpen`; `TryOpenManual` stays the player's. Level 1's door 16 is Manual. Cost if wrong: one rule. **Measured in Task 6:** level 2's door 21 is Manual too; without this the partner cops could not leave room 2 (Task 5's vanilla `nopath`/`wallrun partner_cop_1/2`).
- **Avoidance (ai.md §5 "local steering … avoids other characters" [L]; §9 open question).** Characters are in the planning overlay (above). On the move, a character checks the next 20 units of its segment against other living, colliding characters' cylinders (radius + own radius + 1): a blocking character that is walking the opposite way or standing makes it side-step to the side with passable grid cells (perpendicular offset up to 8 units, re-joining the segment after it); if both sides are blocked, the character with the higher `Fighter.Id` stands and yields for up to 60 ticks, then re-plans with that character stamped. Its own combat or pursuit target is never avoided (the fight closes in). Friends standing idle are stamped like anyone (our reading of "walked through only by friends who are idle" is that the original lets idle friends be pushed aside; we rely on `CombatWorld`'s separation for that and do not route through them; recorded in ai.md §9). Cost if wrong: crowd shuffling; Review Focus 3 pins it. **Measured in Task 6:** a blocker stands or comes the other way (characters going the same way are followed); the side point lies beside the blocker at the cylinder's distance, at most 8 off the walker's line, right first (head-on walkers both keep right and pass), on passable (not impassable or danger) unoccupied cells; with neither side the higher id, or anyone facing a standing blocker, yields: it backs away from a coming one (facing it) or stands, up to 60 ticks, then stamps the blocker at once (`NavSystem.Stamp`, added) and re-plans. The pursuit errand sets `NavMover.Ignore` (`Ai.CombatTarget ?? Ai.Focus`), registered with `NavSystem.SetTarget` (added) so the target is not stamped for it either. Synthetic test maps need near-wall rings beside walls, like the data's grids.
- **Hearing by path (spec §3 "5b-2 swaps in room-graph path distance"; ai.md §2.2 [L]).** A noise reaches a hearer when the straight distance to its feet is ≤ radius × acuity (the cheap reject) **and** either the sight ray from the noise to the hearer's eye is clear (`ICollisionWorld.CastSight`: walls and closed door pieces block, glass does not) or the **room-graph path distance** from the noise to the hearer's feet is ≤ radius × acuity, where a door connection whose door is `Closed` passes only the types its class allows (`DoorClass.Passes`) at `DoorClass.AiSoundDistanceFactor` × its length, and doors on no connection are ignored. One bounded room-graph search per noise (`NavPlanner.SoundField`, limit = radius × the largest acuity of the level's AIs) serves every hearer. Walls now block: a fight behind a solid wall is heard only around it within the radius. A level without navigation keeps the 5b-1 interim rule. Which ray the original uses for the clear-line shortcut is confirmed by Task 7 [L]; if it is the solid (shot) set, `Cast` replaces `CastSight` there (recorded). **Measured in Task 1 [L]:** it is the sight set (glass and invisible quads pass) plus physics objects' bounding spheres, from the noise to the hearer's **eye**; `CastSight` stays. The path is measured to the eye from the hearer's current room, bounded by radius × acuity. **Measured in Task 3 [L]:** a closed door's factor multiplies the path **beyond** the door's connection midpoint (cumulatively), not the whole path (`NavSoundField`); Task 7's door oracle becomes d_before + 2 × d_beyond. **Measured in Task 7 [L]:** the cheap reject is the straight distance to the hearer's **feet**; with a clear line the reach is that straight distance, else the field's path length to the eye; the line starts 2 units above the noise (`AiHearing.LineLift`, ours: noises at the feet lie on the floor); `Reach`/`Hear` take the hearer's located room (`int room`, amended: the field answers by room); the field is built when the first AI within a noise's straight reach asks. Cost if wrong: hearing through glass windows.
- **Pursuit distance by path (ai.md §2.3 [L]).** `AiBrain`'s checks use `NavSystem.PathDistance(from, to, limit)` (room graph, movement door rules for the AI, bounded by the CMBT pursuit distance): before and after the first glance, from where the AI stands to the contact — pursue only if a route shorter than the limit exists (no route: no pursuit); after the look-around and for a new target, from where the AI stands back to where it left its job — pursue if that route is shorter than the limit **or there is no route back** (the original's rule [L]). Pursuit distance 0 and forced targets keep 5b-1's "always". Consequence for the ai-check: a shot behind a **locked** door no longer draws a pursuit (no route); the guard glances 120 ticks and returns to its job; Task 7 amends `scripts/ai-scenarios/level1.txt` / `level2.txt` (the door stages expect `glance`, then `job`; a new stage with the door closed but unlocked expects `pursuit` and the guard through the door). **Measured in Task 7:** the job check asks an unbounded path (`float.PositiveInfinity`); level 2's 5b-1 guard `nookleft_thug_1` has CMBT 6 (pursuit distance 0: always pursues), so its door stage would end in `nopath nookleft_thug_1 pursuit #1`: the stage now uses `tech_thug_1` (CMBT 0) at flag 22 as the guard and `nookleft_thug_1` as the dummy; new knowledge during a glance (e.g. a bullet's impact near the door) is measured from the job and so still sends a guard after a contact it cannot reach (a pursuit ending in a path error), as in the original. ai-check: level 1 `7/7` at tick 2442 (was 6806), level 2 `5/5` at 5949/5947. Cost if wrong: a pursuit decision; one function.
- **`ai2_movetoflag c flag [setfacing]` (ai.md §3.1 [L]).** For an AI: like `ai2_dopath` with a one-point errand (MoveToFlag, or MoveAndFaceFlag when `setfacing` is given) on Nav; for the player (levels 3 and 4 use it under `ai2_takecontrol`): while `LevelWorld.TakeControl` is on, a `PlayerErrand` (a `PathFollower` with its own `NavMover`) drives her intent until it finishes; `ai2_takecontrol 0` or a new order drops it. Task 8 confirms the signature in dump_docs [L] and the `setfacing` meaning. **Measured in Task 8 [L]:** dump_docs `[ai_name:string | script_id:int] flag_id:int [setfacing:string{"setfacing"} | ]`; the original sets the path destination to the flag, stopping there and turning to the flag's rotation with `setfacing`; on the player without `ai2_takecontrol 1` it prints a console line and does nothing (ours: a warning); a missing flag is a script error there, a missing object here (house rule). The player's errand drives her through `Fighter.Driver` (dropped while a film or console holds her); its skips and wall runs are logged under her name. Cost if wrong: two script legs in levels 3–4 only.
- **Alarm runs (R-Alarm, 5b-2 part; the alarm state is 5b-4).** `ai2_doalarm` and FindAlarm runs are routed like any errand; the console chosen without an id is the nearest ready alarm console **by path distance** (straight distance breaks ties; unreachable consoles are skipped); a path error gives the run up (back to the job, `nopath` logged); the 1,200-tick give-up stays. The three re-path attempts, ignore/fight-back rules belong to 5b-4. **Measured in Task 8 [L]:** the search is bounded by the CMBT's alarm search distance (`CombatAlarm.SearchDistance`: 300, 1000 in CMBT 2), without navigation by straight distance within it; every level script gives `ai2_doalarm` an id, so the choice matters for FindAlarm only. Cost if wrong: which console is chosen.
- **Debug views (spec §3/§4).** The F11 / `--ai-debug` overlay draws each AI's current route (room crossings, smoothed waypoints, the goal, colour by state; a red cross at a path error's point), a line per AI adds `route k/n` or `wait door N` / `yield` / `nopath`; Shift+F9 / `--nav-grid` additionally shows the live overlay (blocked door connections red, closed-but-openable yellow, cells stamped by characters). Presentation only (not hashed). **Amended in Task 9:** `CharacterLabel.Route(LevelWorld world, NavMover? mover)` → `string?` (the world names the yielded-to character): `route k/n`, `plan`, `wait door N`, `yield NAME`, `nopath <NavFailure>`, `straight`; `CharacterLabel.MoverOf(world, fighter)` (added) picks the errand's, else the path's, else the player's errand mover, and only while it is stepped (`NavMover.SteppedAt`, added; `NavMover.Goal`, added, places the failure cross); labels gain a `nav:` line; the live overlay is a `NavLiveView` child of the nav view fed by `BuiltLevel.SyncNavigation`. Measured: level 1 with both overlays 120 FPS, the state hash unchanged.
- **The playthrough stays green.** Real routes change timings and may change fights (AIs reach Konoko through doors now). If a leg fails, the fixes allowed, in this order, are `console ai2_passive <name> 1` for enemies on legs that test something else, then `console chr_invincible <player> 1` around a leg; each is commented in `scripts/playthroughs/level1.txt` and listed here as "Measured in Task N". The level 2 opening tick (38,801 since 5a) may move; record the new tick. Cost if wrong: route maintenance. **Measured in Task 11:** unchanged through Tasks 5–11: tick 38,801 on both sets, no cheat; its only navigation line is the allow-listed `nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`.
- **Characters on the graph.** Every scripted character's mover keeps its last room as the locator hint; the player's room is located each overlay refresh (for path distances to her). Characters without a scripted brain do not route. Cost if wrong: none.

## Spec coverage

| Requirement (spec §6 5b-2, §3, §4, §1 Done-when) | Tasks |
|---|---|
| Grid/graph decode and viewer overlay | done (nav-grids merge); Task 1 builds the graph on it, Task 9 adds the live overlay |
| Two-level A* with door rules (graph over BNVs refusing doors the character cannot open; per-room grid A* with the cell costs) | 1, 2, 3 |
| Dynamic overlay (characters, doors, script-switched pieces; 20-tick refresh) | 4 |
| Steering and character avoidance; doors opened by walking up to them | 5, 6 |
| Path distance for hearing and pursuit | 3, 7 |
| `ai2_movetoflag` | 8 |
| PathFollower / alarm / pursuit on Nav | 5, 8 |
| Path errors per the original (no-path script, patrol skip after 4), straight fallback logged | 5, 8 |
| Debug overlays for paths and grids | 9 |
| Zero unsticks on level 1–2 path legs (5a unstick set first) | 3 (routes exist), 5, 11 |
| Chase through doors works; locked doors block; no running at walls | 6, 7, 11 |
| Walk, duel, range, script, playthrough, ai checks green; FPS ≥ 60 after `--settle=300` in levels 1–4 | every task; 10, 11 |
| Determinism (budget in expansions, stable queues, hashed route state) | 2, 4, 5, 10 |
| User feel test | 11 (pending the user) |

## File Structure

```
src/OniNextgen.Simulation/
  Nav/NavGraph.cs                             (new) NavGraph: rooms, connections, crossing costs, door matching
  Nav/NavLocator.cs                           (new) NavLocator: point → room (box + nearest floor below, hint)
  Nav/RoomGridSearch.cs                       (new) GridCell, NavSearchStatus, RoomGridSearch (A*, snapping, smoothing)
  Nav/NavPlanner.cs                           (new) NavMobility, NavLeg, NavRoute, NavFailure, NavPlan, NavSoundField, NavPlanner
  Nav/NavSystem.cs                            (new) NavSystem (ILevelSystem): overlay, version, budget, request queue, path distance
  Nav/NavMover.cs                             (new) NavMoveState, NavMover (route following, re-plans, door waits, avoidance, errors)
  Level/PathFollower.cs                       Move → NavMover; PathError event; 4-error skip; Unstuck only on the fallback
  Level/ScriptedBrain.cs                      errands/alarm runs on Nav; nopath/wallrun logs; FindAlarm by path; PlayerErrand hook
  Level/LevelWorld.cs                         Add(Nav = new NavSystem(this)) after Doors; player errand under TakeControl
  Level/CharacterOverrides.cs                 ai2_takecontrol drops the player errand
  Level/BasicCommands.cs, ScriptCheck.cs      ai2_movetoflag leaves the stub list
  Level/CharacterLabel.cs                     route line
  Level/Playthrough.cs                        (only if Task 11 needs a step: `hold <c> moving`)
  CharacterController.cs                      LastMove (the last CollisionMove)
  Ai/AiHearing.cs                             Reach by clear line or room-graph path (NavSystem), interim rule kept as fallback
  Ai/AiBrain.cs                               PathDistance hook in DesirePursuit
  Ai/AiSystem.cs                              one sound field per noise; NoPath script queue
game/
  src/AiDebugOverlay.cs                       routes, waypoints, path errors
  src/NavGridView.cs, LevelBuilder.cs         live overlay (door connection colours, stamped cells)
  src/PlayMode.cs / Main.cs                   feed NavSystem state to the views (no new keys)
tests/OniNextgen.Formats.Tests/
  Support/NavWorlds.cs                        (new) synthetic LevelNavigation from ASCII maps + a matching BoxCollisionWorld
  Simulation/NavGraphTests.cs, NavLocatorTests.cs, RoomGridSearchTests.cs, NavPlannerTests.cs, NavOverlayTests.cs,
             NavMoverTests.cs, NavDoorTests.cs, NavAvoidanceTests.cs, NavCommandTests.cs (new);
             PathFollowerTests.cs, ScriptedBrainTests.cs, AiHearingTests.cs, AiBrainTests.cs, AlarmTests.cs,
             CheckpointTests.cs, CharacterLabelTests.cs (extended)
  RealDataTests/NavRealDataTests.cs (new: graph, locator, routes of every level 1–2 path leg, budget),
             AiScenarioTests.cs (extended: hearing around walls, chase through a door), AiRealDataTests.cs (extended)
scripts/ai-check.sh, scripts/ai-scenarios/level1.txt, level2.txt    door stages amended (Task 7), nav scenarios (Task 11)
scripts/playthrough-check.sh, script-check.sh                       print nopath/wallrun lines (Task 5); fail on them in L1–2 (Task 11)
scripts/playthroughs/level1.txt               only if the ruling "The playthrough stays green" needs a cheat
docs/formats/ai.md (§2.2, §2.3, §5 as built, §6, §7 R-Nav, §9), scripted-characters.md (§14), level-objects.md (doors and AIs)
docs/viewer-checklist.md                      + milestone 5b-2 section; README.md (overlays, checks)
```

---

### Task 1: The room graph, door matching and room location

Build the simulation's view of `Level.Navigation`: the graph of rooms and connections with crossing points and the
per-room crossing costs, the original's DOOR ↔ connection links, and point → room location by the BNVs' own volumes
(their BSP, decoded here), plus the synthetic `NavWorlds` support every later task tests with. Pure data: nothing in
the world uses it yet.

Measured and ruled while building this task (the Rulings, amended in Task 1; ai.md §5 "Volumes", "Doors on
connections", "Room location", "Manual doors and AIs", "Other levels"):
- **Doors on connections** follow the original [L], not the 20-unit rule: a connection takes the first door in object
  order within half its floor-edge width (flat) of its midpoint (3-D) that still has room; a door keeps one connection
  per direction (two in all), replacing one only for a clearly nearer, a narrower or the reverse partner; a replaced
  connection keeps its link. Any connection kind qualifies, so a few wide ghost quads next to a door are guarded too (one
  way). Measured: L1 87 of 97 doors on connections, 178 connections with a door (4 wide ghosts), 87 of 129 frames; L2
  25/27, 53 (3), 25/37; L3 52/56, 107 (2), 53/102; L4 14/14, 30 (2), 14/22. `NavGraph.DoorMatchDistance` is dropped.
- **Room location** follows the original [L] with the BNVs' BSP (AKBP over PLEA, both decoded here; the skeleton's box +
  nearest-floor rule located only 96.6–99.0 % of clear cells, below the 99 % decision point): the feet + 0.5 are tested
  against each nearby volume; a volume the point is in beats one it is less than 5 units outside of through a wall plane;
  a straight-stair room only between its stair plane and its stair height; then stairs first, then the smaller
  "outside + height above the box floor", then the smaller box, the hint, the lower index. Ours on top: a point no volume
  holds falls back to a room whose box (1-unit slack), floor (8 above / 40 below) and passable grid cell take it.
  Measured on every clear cell inside its box (both sets): L1 99.33 % own room / 100 % a room that walks there; L2 97.21
  / 99.998 %; L3 99.37 / 99.97 %; L4 98.62 / 99.99 %; none unlocated. Levels 1–2: every move point of the job and
  `ai2_dopath` paths (104, 80), every console marker (21, 17) and every placement locate, except level 1's griffin,
  shinatama and kerr (260 units below the level, in no room). The danger-cell preference is dropped.
- **Other levels:** 6, 8–14, 18 and 19 decode fully on both sets (every room with a grid and a BSP).
- **[L] answers for later tasks:** an AI on a route opens the door of the connection it is about to cross by coming
  within its activation radius, Manual or not (no use key; locks, jams and OneWay sides still apply); only casual local
  movement treats a closed Manual door as an obstacle (Task 6). The hearing clear-line test is the sight test (glass
  and invisible quads pass) plus physics objects' spheres, from the noise to the hearer's eye (Task 7 keeps
  `CastSight`).

**Files:**
- Create: `src/OniNextgen.Simulation/Nav/NavGraph.cs`, `src/OniNextgen.Simulation/Nav/NavLocator.cs`, `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`
- Modify: `src/OniNextgen.Formats/Templates/Akva.cs` (`BnvBspNode`, `Akbp`, `Plea`), `src/OniNextgen.Formats/Templates/Akev.cs` (`BspNodes` link at 0x38), `src/OniNextgen.Formats/Domain/LevelNavigation.cs` (`NavRoom.BspRoot`, `NavVolumes`, `LevelNavigation.Volumes`, the loader reads AKBP/PLEA), `docs/formats/ai.md` (§2.2, §5, §8)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/NavGraphTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/NavLocatorTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Domain/LevelNavigationTests.cs`, `tests/OniNextgen.Formats.Tests/Templates/TemplateTests.cs`

**Interfaces:**
- Consumes: `LevelNavigation`, `NavRoom`, `NavConnection`, `NavGrid`, `BnvFlags`, `DoorState` (`Door.Object.Position`), `LevelDoor`, `Level.Navigation`, `AkevRecord`, `InstanceReader.ReadArrayCount16`.
- Produces:
  - Formats (amended): `readonly record struct BnvBspNode(uint Plane, int Inner, int Outer)`; `static class Akbp { BnvBspNode[] Read(InstanceRef) }`; `static class Plea { Vector4[] Read(InstanceRef) }`; `AkevRecord.BspNodes` (0x38); `NavRoom.BspRoot { get; init; } = -1`; `sealed class NavVolumes` — `static readonly NavVolumes Empty`; `NavVolumes(Vector4[] planes, BnvBspNode[] nodes)`; `int NodeCount`; `bool Contains(int root, Vector3 point, out float outside, out Vector3 normal)`; `LevelNavigation.Volumes { get; init; }`.
  - `sealed class NavGraph` — `static readonly NavGraph Empty`; `static NavGraph Build(LevelNavigation navigation, IReadOnlyList<DoorState> doors)`; `LevelNavigation Navigation`; `bool IsEmpty`; `IReadOnlyList<NavRoom> Rooms`; `IReadOnlyList<NavConnection> Connections`; `bool IsNode(int room)`; `int Reverse(int connection)`; `DoorState? DoorOn(int connection)`; `IReadOnlyList<int> ConnectionsOf(DoorState door)`; `float CrossingCost(int fromConnection, int toConnection)`; `static float FloorAt(NavRoom room, Vector2 xz)`; `static Vector3 Crossing(NavConnection c, Vector3 before, Vector3 after, float inset)`.
  - `sealed class NavLocator` — `const float OutsideAccept = 5f, FlatNormal = 0.5f, Lift = 0.5f, Margin = 1f, FloorAbove = 8f, FloorBelow = 40f`; `NavLocator(NavGraph graph)`; `int RoomAt(Vector3 point, int hint = -1)`; `bool Contains(NavRoom room, Vector3 point)` (the original's test only, no fallback).
  - Test support `NavWorlds`: `const float RoomHeight = 30`; `static LevelNavigation FromMap(float cell, params string[] rows)` (`.` `,` `#` `~` `s` `1`–`4` cells, space no room, seams `|` ghost, `D` door frame, `=` wall; rooms are 4-connected blocks; each grid covers its box plus one cell of danger); `static BoxCollisionWorld Walls(LevelNavigation nav, float height = 20)`; `static readonly ObjectAnimation Slide`; `static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0)`; `static IReadOnlyList<DoorState> DoorStates(params LevelDoor[] doors)` (a started `DoorTests.World` holding them).

Shell setup for every step (the Global Constraints' block):
```bash
cd ~/dev/oni-nextgen
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
```

- [ ] **Step 1: The test support: synthetic navigation and doors**

Create `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic navigation for the navigation tests: rooms with grids and connections drawn as ASCII maps, the matching
/// walls as a <see cref="BoxCollisionWorld"/>, and doors.
/// </summary>
public static class NavWorlds
{
    /// <summary>How high a map's rooms are (their box from y 0 up).</summary>
    public const float RoomHeight = 30;

    /// <summary>
    /// A level's navigation from a map: row r is z = r × <paramref name="cell"/>, column c is x = c × cell, every room's
    /// floor is y 0. Cells: <c>.</c> clear, <c>,</c> near wall, <c>#</c> impassable, <c>~</c> danger, <c>s</c> stairs,
    /// <c>1</c>–<c>4</c> border 1–4, a space no room. Seams between rooms: <c>|</c> a ghost connection, <c>D</c> a
    /// door-frame connection, <c>=</c> a wall without connection. A room is a 4-connected block of non-seam cells
    /// (numbered in reading order of their first cell); a seam cell joins the rooms on its two opposite sides (left and
    /// right, else above and below) and a run of equal seam cells between the same rooms is one connection each way,
    /// its edge through the seam cells' centres. A room's box reaches the centre line of its seams (else its cells'
    /// outer edges); its grid covers the box plus one cell all round: its own cells, its seams (<c>|</c>/<c>D</c> clear,
    /// <c>=</c> impassable), and danger elsewhere (no floor), like the original's grids.
    /// </summary>
    public static LevelNavigation FromMap(float cell, params string[] rows)
    {
        int depth = rows.Length, width = rows.Max(r => r.Length);
        char At(int c, int r) => c >= 0 && r >= 0 && r < depth && c < rows[r].Length ? rows[r][c] : ' ';
        bool IsSeam(char ch) => ch is '|' or 'D' or '=';
        bool IsCell(char ch) => ch != ' ' && !IsSeam(ch);

        // Rooms: 4-connected blocks of cells.
        var room = new int[width, depth];
        for (int c = 0; c < width; c++) for (int r = 0; r < depth; r++) room[c, r] = -1;
        int rooms = 0;
        for (int r = 0; r < depth; r++)
            for (int c = 0; c < width; c++)
            {
                if (!IsCell(At(c, r)) || room[c, r] >= 0) continue;
                var stack = new Stack<(int, int)>();
                stack.Push((c, r));
                room[c, r] = rooms;
                while (stack.Count > 0)
                {
                    var (x, z) = stack.Pop();
                    foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
                        if (IsCell(At(nx, nz)) && room[nx, nz] < 0)
                        {
                            room[nx, nz] = rooms;
                            stack.Push((nx, nz));
                        }
                }
                rooms++;
            }
        int RoomOf(int c, int r) => c >= 0 && r >= 0 && c < width && r < depth ? room[c, r] : -1;

        // Seams: which rooms each seam cell joins, and whether its run goes along z (a vertical seam) or along x.
        var seams = new List<(int C, int R, int A, int B, bool AlongZ, char Kind)>();
        for (int r = 0; r < depth; r++)
            for (int c = 0; c < width; c++)
            {
                char ch = At(c, r);
                if (!IsSeam(ch)) continue;
                int left = RoomOf(c - 1, r), right = RoomOf(c + 1, r), up = RoomOf(c, r - 1), down = RoomOf(c, r + 1);
                if (left >= 0 && right >= 0 && left != right) seams.Add((c, r, left, right, true, ch));
                else if (up >= 0 && down >= 0 && up != down) seams.Add((c, r, up, down, false, ch));
            }

        // Runs of equal seams between the same rooms: one connection each way per run of | or D.
        var runs = new List<(int A, int B, NavConnectionKind Kind, Vector3 EdgeA, Vector3 EdgeB)>();
        var done = new HashSet<(int, int)>();
        float half = cell / 2;
        foreach (var s in seams)
        {
            if (s.Kind == '=' || done.Contains((s.C, s.R))) continue;
            var run = seams.Where(o => o.A == s.A && o.B == s.B && o.Kind == s.Kind && o.AlongZ == s.AlongZ &&
                                       (s.AlongZ ? o.C == s.C : o.R == s.R)).ToList();
            // Only the consecutive cells from this one on.
            int step = 0;
            var cells = new List<(int C, int R)>();
            while (run.Any(o => s.AlongZ ? o.R == s.R + step : o.C == s.C + step))
            {
                cells.Add(s.AlongZ ? (s.C, s.R + step) : (s.C + step, s.R));
                step++;
            }
            foreach (var x in cells) done.Add(x);
            var first = cells[0];
            var last = cells[^1];
            Vector3 edgeA = s.AlongZ ? new(first.C * cell, 0, first.R * cell - half) : new(first.C * cell - half, 0, first.R * cell);
            Vector3 edgeB = s.AlongZ ? new(last.C * cell, 0, last.R * cell + half) : new(last.C * cell + half, 0, last.R * cell);
            runs.Add((s.A, s.B, s.Kind == 'D' ? NavConnectionKind.Door : NavConnectionKind.Ghost, edgeA, edgeB));
        }

        var connections = new List<NavConnection>();
        var navRooms = new NavRoom[rooms];
        for (int i = 0; i < rooms; i++)
        {
            var own = new List<(int C, int R)>();
            for (int r = 0; r < depth; r++) for (int c = 0; c < width; c++) if (room[c, r] == i) own.Add((c, r));
            var mine = seams.Where(s => s.A == i || s.B == i).Select(s => (s.C, s.R)).Distinct().ToList();
            int minC = own.Min(o => o.C), maxC = own.Max(o => o.C), minR = own.Min(o => o.R), maxR = own.Max(o => o.R);
            float boxMinX = mine.Any(s => s.C < minC) ? (minC - 1) * cell : minC * cell - half;
            float boxMaxX = mine.Any(s => s.C > maxC) ? (maxC + 1) * cell : maxC * cell + half;
            float boxMinZ = mine.Any(s => s.R < minR) ? (minR - 1) * cell : minR * cell - half;
            float boxMaxZ = mine.Any(s => s.R > maxR) ? (maxR + 1) * cell : maxR * cell + half;

            int gMinC = Math.Min(minC, mine.Count > 0 ? mine.Min(s => s.C) : minC) - 1;
            int gMaxC = Math.Max(maxC, mine.Count > 0 ? mine.Max(s => s.C) : maxC) + 1;
            int gMinR = Math.Min(minR, mine.Count > 0 ? mine.Min(s => s.R) : minR) - 1;
            int gMaxR = Math.Max(maxR, mine.Count > 0 ? mine.Max(s => s.R) : maxR) + 1;
            int gw = gMaxC - gMinC + 1, gd = gMaxR - gMinR + 1;
            var types = new NavCellType[gw * gd];
            var seamSet = mine.ToHashSet();
            for (int z = 0; z < gd; z++)
                for (int x = 0; x < gw; x++)
                {
                    int c = gMinC + x, r = gMinR + z;
                    char ch = At(c, r);
                    types[z * gw + x] = RoomOf(c, r) == i ? Type(ch)
                        : seamSet.Contains((c, r)) ? (ch == '=' ? NavCellType.Impassable : NavCellType.Clear)
                        : NavCellType.Danger;
                }
            var grid = new NavGrid(gw, gd, cell, new Vector2(gMinC * cell, gMinR * cell), types);

            var outgoing = new List<int>();
            for (int k = 0; k < runs.Count; k++)
            {
                var run = runs[k];
                if (run.A != i && run.B != i) continue;
                outgoing.Add(connections.Count);
                connections.Add(new NavConnection(i, run.A == i ? run.B : run.A, k, run.Kind, run.EdgeA, run.EdgeB));
            }
            navRooms[i] = new NavRoom(i, BnvFlags.Room, new Vector3(boxMinX, 0, boxMinZ), new Vector3(boxMaxX, RoomHeight, boxMaxZ),
                grid, default, 0, outgoing.ToArray());
        }
        return new LevelNavigation(navRooms, connections);
    }

    private static NavCellType Type(char ch) => ch switch
    {
        '.' => NavCellType.Clear,
        ',' => NavCellType.NearWall,
        '#' => NavCellType.Impassable,
        '~' => NavCellType.Danger,
        's' => NavCellType.Stairs,
        '1' => NavCellType.Border1,
        '2' => NavCellType.Border2,
        '3' => NavCellType.Border3,
        '4' => NavCellType.Border4,
        _ => throw new ArgumentException($"unknown map cell '{ch}'"),
    };

    /// <summary>
    /// A flat floor (y 0) with a box from the floor to <paramref name="height"/> over every run (along x) of impassable
    /// cells of the grids (a cell shared by two grids counts once).
    /// </summary>
    public static BoxCollisionWorld Walls(LevelNavigation nav, float height = 20)
    {
        var world = BoxCollisionWorld.Flat();
        var cells = new SortedSet<(int Z, int X)>();
        float size = 0;
        foreach (var r in nav.Rooms)
        {
            if (r.Grid is not { } grid) continue;
            size = grid.CellSize;
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                    if (grid[x, z] == NavCellType.Impassable)
                    {
                        var centre = grid.CellCentre(x, z);
                        cells.Add(((int)MathF.Round(centre.Y / size), (int)MathF.Round(centre.X / size)));
                    }
        }
        (int Z, int X)? start = null, last = null;
        void Flush()
        {
            if (start is not { } s || last is not { } l) return;
            world.Add(new Vector3((s.X - 0.5f) * size, 0, (s.Z - 0.5f) * size), new Vector3((l.X + 0.5f) * size, height, (l.Z + 0.5f) * size));
        }
        foreach (var c in cells)
        {
            if (last is { } l && l.Z == c.Z && l.X + 1 == c.X)
            {
                last = c;
                continue;
            }
            Flush();
            start = last = c;
        }
        Flush();
        return world;
    }

    /// <summary>The class animation of <see cref="Door"/>: 101 frames, open at 50, the panel slides 30 units along x and back.</summary>
    public static readonly ObjectAnimation Slide = new(new ObanRecord("slide", ObanFlags.None, Matrix4x4.Identity,
        Matrix4x4.Identity, 1, 101, 50, new[]
        {
            new ObanKey(Quaternion.Identity, Vector3.Zero, 0),
            new ObanKey(Quaternion.Identity, new Vector3(30, 0, 0), 50),
            new ObanKey(Quaternion.Identity, Vector3.Zero, 100),
        }));

    /// <summary>Door <paramref name="id"/> (object 7000 + id) at <paramref name="at"/> facing +Z, activation radius 30, its panel 15 above.</summary>
    public static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0)
    {
        var obj = new DoorObject((uint)(7000 + id), at, Vector3.Zero, "test_door", id, 0, flags,
            at + new Vector3(0, 16.5f, 0), 900, "", "", Array.Empty<ObjectEvent>());
        var panel = new SceneryObject(id, $"object_door_{id}", SceneryFlags.InUse, 0, id, 0, 65535,
            Matrix4x4.CreateTranslation(at + new Vector3(0, 15, 0)), Array.Empty<SceneryMesh>(), null, Array.Empty<EnvParticle>());
        return new LevelDoor(obj, new DoorClass("test_door", Slide, "door2_shrt", "door2_shrt", 0.5f), panel, null);
    }

    /// <summary>The doors in play (a started level world holding only them; see <see cref="OniNextgen.Formats.Tests.Simulation.DoorTests.World"/>).</summary>
    public static IReadOnlyList<DoorState> DoorStates(params LevelDoor[] doors) =>
        OniNextgen.Formats.Tests.Simulation.DoorTests.World(null, doors).Doors.All;
}
```

- [ ] **Step 2: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Domain/LevelNavigationTests.cs`, insert before the line
`    public void Rooms_get_their_grid_origin_and_connections_by_quad_kind()` (and its `[Fact]` line above it):
```csharp
    [Fact]
    public void Akbp_and_plea_are_read_and_a_bsp_walk_tells_inside_from_outside()
    {
        // The data's first BNV: a box x −502..−285, y 0..47, z −675..−450 as a chain of six planes (ai.md §5 "Volumes").
        var dat = new DatFileBuilder();
        var bsp = new PayloadWriter().At(0x1E).UInt16(6).At(0x20);
        uint[] planeOf = { 0, 0x80000001, 0x80000002, 3, 4, 0x80000005 };
        for (int i = 0; i < 6; i++) bsp.UInt32(planeOf[i]).Int32(i < 5 ? i + 1 : -1).Int32(-1);
        dat.Add("AKBP", null, bsp.ToArray());
        dat.Add("PLEA", null, new PayloadWriter().At(0x1C).Int32(6).At(0x20)
            .Vector3(0, 0, 1).Single(450).Vector3(1, 0, 0).Single(502).Vector3(0, 0, 1).Single(675)
            .Vector3(0, -1, 0).Single(0).Vector3(1, 0, 0).Single(285).Vector3(0, -1, 0).Single(47).ToArray());
        var file = InstanceFile.Parse("bsp.dat", dat.Build());

        var nodes = Akbp.Read(new InstanceRef(file, 0));
        Assert.Equal(6, nodes.Length);
        Assert.Equal(new BnvBspNode(0x80000001, 2, -1), nodes[1]);
        Assert.Equal(new BnvBspNode(0x80000005, -1, -1), nodes[5]);
        var planes = Plea.Read(new InstanceRef(file, 1));
        Assert.Equal(new Vector4(1, 0, 0, 285), planes[4]);

        var volumes = new NavVolumes(planes, nodes);
        Assert.True(volumes.Contains(0, new Vector3(-400, 10, -500), out _, out _));
        Assert.True(volumes.Contains(0, new Vector3(-502, 0, -675), out _, out _));    // on the faces: inside
        Assert.False(volumes.Contains(0, new Vector3(-280, 10, -500), out float outside, out var normal));
        Assert.Equal((5f, Vector3.UnitX), (outside, normal));
        Assert.False(volumes.Contains(0, new Vector3(-400, 50, -500), out outside, out normal));
        Assert.Equal((3f, Vector3.UnitY), (outside, normal));
        Assert.False(volumes.Contains(6, Vector3.Zero, out outside, out _));            // no such node
        Assert.Equal(float.PositiveInfinity, outside);
    }
```

In `tests/OniNextgen.Formats.Tests/Templates/TemplateTests.cs` (the AKEV test), replace:
```csharp
            .Int32(Link.Encode(9)).Int32(Link.Encode(10)).Int32(Link.Encode(11)).Int32(Link.Encode(12))
            .At(0x44).Int32(Link.Encode(16))
```
with:
```csharp
            .Int32(Link.Encode(9)).Int32(Link.Encode(10)).Int32(Link.Encode(11)).Int32(Link.Encode(12))
            .Int32(Link.Encode(13))
            .At(0x44).Int32(Link.Encode(16))
```
and replace:
```csharp
            Bnvs: Link.Encode(9), BnvSides: Link.Encode(10), Adjacencies: Link.Encode(16)), akev);
```
with:
```csharp
            Bnvs: Link.Encode(9), BnvSides: Link.Encode(10), Adjacencies: Link.Encode(16), BspNodes: Link.Encode(13)), akev);
```

Create `tests/OniNextgen.Formats.Tests/Simulation/NavGraphTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav, the room graph (ai.md §5 "Algorithm"; rulings "Graph", "Doors on the graph").</summary>
public class NavGraphTests
{
    /// <summary>Three rooms in a row, 4-unit cells: room 0 (x 0–4), a ghost seam at x 8, room 1 (x 12–16), a door frame at x 20 (rows 0–2), room 2.</summary>
    private static LevelNavigation Row() => NavWorlds.FromMap(4,
        "..|..D..",
        "..|..D..",
        "..=..D..");

    private static int Find(NavGraph graph, int from, int to) =>
        Enumerable.Range(0, graph.Connections.Count).Single(c => graph.Connections[c].From == from && graph.Connections[c].To == to);

    [Fact]
    public void Graph_nodes_are_room_flagged_bnvs_and_noai_rooms_are_skipped()
    {
        var nav = Row();
        var graph = NavGraph.Build(nav, Array.Empty<DoorState>());
        Assert.Equal(3, graph.Rooms.Count);
        Assert.All(Enumerable.Range(0, 3), r => Assert.True(graph.IsNode(r)));
        Assert.False(graph.IsNode(3));
        Assert.False(graph.IsEmpty);

        var flags = new[] { BnvFlags.Room | BnvFlags.NonAI, BnvFlags.None, BnvFlags.Room | BnvFlags.Stairs };
        var changed = new LevelNavigation(nav.Rooms.Select((r, i) => r with { Flags = flags[i] }).ToList(), nav.Connections);
        var other = NavGraph.Build(changed, Array.Empty<DoorState>());
        Assert.Equal(new[] { false, false, true }, Enumerable.Range(0, 3).Select(other.IsNode));

        var none = new LevelNavigation(nav.Rooms.Select(r => r with { Flags = BnvFlags.Room | BnvFlags.NonAI }).ToList(), nav.Connections);
        Assert.True(NavGraph.Build(none, Array.Empty<DoorState>()).IsEmpty);
        Assert.True(NavGraph.Empty.IsEmpty);
        Assert.Empty(NavGraph.Empty.Rooms);
    }

    [Fact]
    public void Every_connection_has_its_reverse_through_the_same_quad()
    {
        var graph = NavGraph.Build(Row(), Array.Empty<DoorState>());
        Assert.Equal(4, graph.Connections.Count);
        for (int c = 0; c < graph.Connections.Count; c++)
        {
            int r = graph.Reverse(c);
            Assert.NotEqual(-1, r);
            Assert.Equal((graph.Connections[c].From, graph.Connections[c].To, graph.Connections[c].Quad),
                (graph.Connections[r].To, graph.Connections[r].From, graph.Connections[r].Quad));
        }
        Assert.Equal(NavConnectionKind.Ghost, graph.Connections[Find(graph, 0, 1)].Kind);
        Assert.Equal(NavConnectionKind.Door, graph.Connections[Find(graph, 1, 2)].Kind);

        // A connection whose reverse is missing (level 3 has one) is used one way.
        var nav = Row();
        var oneWay = new LevelNavigation(nav.Rooms, nav.Connections.Take(1).ToList());
        Assert.Equal(-1, NavGraph.Build(oneWay, Array.Empty<DoorState>()).Reverse(0));
    }

    [Fact]
    public void Crossing_cost_is_the_straight_distance_between_midpoints()
    {
        var graph = NavGraph.Build(Row(), Array.Empty<DoorState>());
        int into1 = Find(graph, 0, 1), outOf1 = Find(graph, 1, 2);
        // The ghost edge runs x 8, z −2..6 (midpoint z 2); the door frame x 20, z −2..10 (midpoint z 4).
        Assert.Equal(new Vector3(8, 0, 2), graph.Connections[into1].Midpoint);
        Assert.Equal(new Vector3(20, 0, 4), graph.Connections[outOf1].Midpoint);
        Assert.Equal(Vector3.Distance(new Vector3(8, 0, 2), new Vector3(20, 0, 4)), graph.CrossingCost(into1, outOf1), 4);
        Assert.Equal(graph.CrossingCost(into1, outOf1), graph.CrossingCost(graph.Reverse(outOf1), graph.Reverse(into1)), 4);
        // Both connections must touch the same room.
        Assert.Throws<ArgumentException>(() => graph.CrossingCost(outOf1, into1));
    }

    [Fact]
    public void A_door_within_half_the_width_of_a_connection_midpoint_belongs_to_both_directions()
    {
        // The door frame is 12 wide (z −2..10) at x 20: a door within 6 units of (20, 0, 4) is linked.
        var near = NavWorlds.Door(1, new Vector3(21, 0, 9));
        var far = NavWorlds.Door(2, new Vector3(20, 0, 10.5f));
        var doors = NavWorlds.DoorStates(far, near);
        var graph = NavGraph.Build(Row(), doors);
        int there = Find(graph, 1, 2), back = Find(graph, 2, 1);
        Assert.Same(doors[1], graph.DoorOn(there));
        Assert.Same(doors[1], graph.DoorOn(back));
        Assert.Equal(new[] { there, back }.Order(), graph.ConnectionsOf(doors[1]));
        Assert.Empty(graph.ConnectionsOf(doors[0]));

        // The original links any connection, not only door frames: a door within half a wide ghost edge is on it too.
        var ghost = NavWorlds.DoorStates(NavWorlds.Door(3, new Vector3(8, 0, 4)));
        var withGhost = NavGraph.Build(Row(), ghost);
        Assert.Equal(new[] { Find(withGhost, 0, 1), Find(withGhost, 1, 0) }.Order(), withGhost.ConnectionsOf(ghost[0]));
    }

    [Fact]
    public void A_frame_without_a_door_is_an_open_connection_and_a_door_on_no_frame_is_ignored()
    {
        var doors = NavWorlds.DoorStates(NavWorlds.Door(1, new Vector3(100, 0, 100)));
        var graph = NavGraph.Build(Row(), doors);
        Assert.All(Enumerable.Range(0, graph.Connections.Count), c => Assert.Null(graph.DoorOn(c)));
        Assert.Empty(graph.ConnectionsOf(doors[0]));
    }

    [Fact]
    public void A_connection_takes_one_door_the_first_in_object_order()
    {
        // Two doors in the same frame: the first in object order takes both directions, the second gets nothing.
        var doors = NavWorlds.DoorStates(NavWorlds.Door(1, new Vector3(20, 0, 4)), NavWorlds.Door(2, new Vector3(20, 0, 3)));
        var graph = NavGraph.Build(Row(), doors);
        Assert.Equal(new[] { Find(graph, 1, 2), Find(graph, 2, 1) }.Order(), graph.ConnectionsOf(doors[0]));
        Assert.Empty(graph.ConnectionsOf(doors[1]));
    }

    [Fact]
    public void The_walking_crossing_is_the_edge_point_nearest_the_line_kept_inside_by_the_inset()
    {
        var edge = new NavConnection(0, 1, 0, NavConnectionKind.Ghost, new Vector3(0, 2, -20), new Vector3(0, 4, 20));
        // The straight line crosses the edge: that point (the height follows the edge).
        Assert.Equal(new Vector3(0, 3.25f, 5), NavGraph.Crossing(edge, new Vector3(-10, 0, 5), new Vector3(10, 0, 5), 3));
        Assert.Equal(new Vector3(0, 3, 0), NavGraph.Crossing(edge, new Vector3(-10, 0, -10), new Vector3(10, 0, 10), 3));
        // It passes beyond an end: the end, kept the inset inside.
        Assert.Equal(-17, NavGraph.Crossing(edge, new Vector3(-10, 0, -30), new Vector3(10, 0, -30), 3).Z, 4);
        // It does not reach the edge: the edge point nearest the segment, kept inside.
        Assert.Equal(17, NavGraph.Crossing(edge, new Vector3(-10, 0, 30), new Vector3(-5, 0, 40), 3).Z, 4);
        Assert.Equal(8, NavGraph.Crossing(edge, new Vector3(-10, 0, 8), new Vector3(-4, 0, 8), 3).Z, 4);
        // An edge narrower than twice the inset: its midpoint.
        var narrow = new NavConnection(0, 1, 0, NavConnectionKind.Door, new Vector3(0, 0, -2), new Vector3(0, 0, 2));
        Assert.Equal(Vector3.Zero, NavGraph.Crossing(narrow, new Vector3(-10, 0, 1.5f), new Vector3(10, 0, 1.5f), 3));
    }

    [Fact]
    public void Floor_of_a_stair_room_follows_its_plane()
    {
        // y = 0.5 x + 2: −0.5 x + y − 2 = 0 (the data's planes grow upwards: b > 0).
        var stairs = new NavRoom(0, BnvFlags.Room | BnvFlags.Stairs, new Vector3(0, 2, 0), new Vector3(40, 22, 10), null,
            new Vector4(-0.5f, 1, 0, -2), 20, Array.Empty<int>());
        Assert.Equal(7, NavGraph.FloorAt(stairs, new Vector2(10, 5)), 4);
        Assert.Equal(22, NavGraph.FloorAt(stairs, new Vector2(40, 0)), 4);
        var flat = stairs with { Flags = BnvFlags.Room, StairPlane = default };
        Assert.Equal(2, NavGraph.FloorAt(flat, new Vector2(10, 5)));
        var level = stairs with { StairPlane = new Vector4(1, 0, 0, 0) };   // a plane without height: the box floor
        Assert.Equal(2, NavGraph.FloorAt(level, new Vector2(10, 5)));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/NavLocatorTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Ruling "Room location" (amended in Task 1): the original's point-in-room test by volume [L] (rooms without a BSP are
/// their box), its preferences, and our fallback by box, floor and a passable grid cell.
/// </summary>
public class NavLocatorTests
{
    private static NavLocator Locator(LevelNavigation nav) => new(NavGraph.Build(nav, Array.Empty<DoorState>()));

    private static NavRoom Box(int index, float x0, float x1, float y0, float y1, BnvFlags flags = BnvFlags.Room) =>
        new(index, flags, new Vector3(x0, y0, 0), new Vector3(x1, y1, 40), null, default, 0, Array.Empty<int>());

    [Fact]
    public void A_point_inside_one_box_locates_to_it()
    {
        // Room 0 x −2..8, room 1 x 8..18 (the seam's centre line), both z −2..2 and y 0..30.
        var nav = NavWorlds.FromMap(4, "..|..");
        var locator = Locator(nav);
        Assert.Equal(0, locator.RoomAt(new Vector3(2, 0, 0)));
        Assert.Equal(1, locator.RoomAt(new Vector3(14, 0, 0)));
        Assert.Equal(1, locator.RoomAt(new Vector3(14, 25, 0)));       // in the air, in the volume
        Assert.Equal(1, locator.RoomAt(new Vector3(22.9f, 0, 0)));     // just outside a wall (under 5 units)
        Assert.Equal(-1, locator.RoomAt(new Vector3(23.1f, 0, 0)));
        // Above the ceiling or under the floor is outside a flat plane: only the fallback by grid may take it (floor 40
        // below, 8 above at most).
        Assert.Equal(1, locator.RoomAt(new Vector3(14, 35, 0)));
        Assert.Equal(-1, locator.RoomAt(new Vector3(14, 41, 0)));
        Assert.Equal(-1, locator.RoomAt(new Vector3(14, -9, 0)));
        Assert.True(locator.Contains(nav.Rooms[0], new Vector3(2, 0, 0)));
        Assert.False(locator.Contains(nav.Rooms[1], new Vector3(2, 0, 0)));
        Assert.False(locator.Contains(nav.Rooms[1], new Vector3(14, 35, 0)));   // Contains has no fallback
    }

    [Fact]
    public void Stacked_rooms_and_stair_landings_locate_by_the_nearest_floor_below()
    {
        // Room 0: the ground x 0..40 (y 0..30); room 1: a floor over it (y 30..60); room 2: stairs x 40..80 rising from
        // y 0 to 30 (−0.75 x + y + 30 = 0, stair height 30); room 3: the landing x 80..120 (y 30..60); room 4: a room under
        // the landing (y 0..25).
        var rooms = new[]
        {
            Box(0, 0, 40, 0, 30),
            Box(1, 0, 40, 30, 60),
            Box(2, 40, 80, 0, 60, BnvFlags.Room | BnvFlags.Stairs) with { StairPlane = new Vector4(-0.75f, 1, 0, 30), StairHeight = 30 },
            Box(3, 80, 120, 30, 60),
            Box(4, 80, 120, 0, 25),
        };
        var locator = Locator(new LevelNavigation(rooms, Array.Empty<NavConnection>()));
        Assert.Equal(0, locator.RoomAt(new Vector3(10, 0, 10)));
        Assert.Equal(1, locator.RoomAt(new Vector3(10, 30, 10)));      // standing on the upper floor
        Assert.Equal(0, locator.RoomAt(new Vector3(10, 20, 10)));      // mid-air under it: still the ground room
        Assert.Equal(2, locator.RoomAt(new Vector3(60, 15, 10)));      // on the stairs (the plane gives 15)
        Assert.Equal(2, locator.RoomAt(new Vector3(60, 40, 10)));      // a jump over the stairs, within their height
        Assert.Equal(3, locator.RoomAt(new Vector3(100, 30, 10)));     // on the landing, not the room under it
        Assert.Equal(4, locator.RoomAt(new Vector3(100, 1, 10)));
        // At the top of the stairs both hold the point: a stair room beats another, whatever the hint.
        Assert.Equal(2, locator.RoomAt(new Vector3(80, 30, 10)));
        Assert.Equal(2, locator.RoomAt(new Vector3(80, 30, 10), hint: 3));
        // Under the stair plane the stair room does not hold it (nor does any other here).
        Assert.Equal(-1, locator.RoomAt(new Vector3(60, 5, 10)));
    }

    [Fact]
    public void At_a_seam_the_room_it_lies_in_wins_then_the_smaller_then_the_hint()
    {
        var nav = NavWorlds.FromMap(4,
            "...|...",
            "...|...");
        var locator = Locator(nav);
        var seam = new Vector3(12, 0, 0);
        Assert.Equal(0, locator.RoomAt(seam));                       // on both boxes' face: equal, the lower index
        Assert.Equal(1, locator.RoomAt(seam, hint: 1));
        Assert.Equal(1, locator.RoomAt(seam + new Vector3(0.5f, 0, 0), hint: 0));   // in room 1, just outside room 0

        var wider = Locator(NavWorlds.FromMap(4,
            "...|.....",
            "...|....."));
        Assert.Equal(0, wider.RoomAt(seam, hint: 1));                // the smaller box wins before the hint
    }

    [Fact]
    public void A_point_in_no_volume_falls_back_to_a_room_whose_grid_walks_there()
    {
        // One room (box −2..42 square) whose volume is only the half x + z ≤ 40 (a BSP of one plane).
        var nav = NavWorlds.FromMap(4,
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "...........",
            "..........~",
            ".........~~");
        float k = 1 / MathF.Sqrt(2);
        var volumes = new NavVolumes(new[] { new Vector4(k, 0, k, -40 * k) }, new[] { new BnvBspNode(0, -1, -1) });
        var room = nav.Rooms[0] with { BspRoot = 0 };
        var locator = Locator(new LevelNavigation(new[] { room }, nav.Connections) { Volumes = volumes });
        Assert.True(locator.Contains(room, new Vector3(10, 0, 10)));
        Assert.False(locator.Contains(room, new Vector3(30, 0, 30)));    // 14 units outside the diagonal
        Assert.Equal(0, locator.RoomAt(new Vector3(10, 0, 10)));
        Assert.Equal(0, locator.RoomAt(new Vector3(30, 0, 30)));         // the grid is clear there: ours takes it
        Assert.Equal(-1, locator.RoomAt(new Vector3(40, 0, 40)));        // danger there: nothing
    }

    [Fact]
    public void A_point_outside_every_room_is_minus_one()
    {
        var locator = Locator(NavWorlds.FromMap(4, "..|..", "..|.."));
        Assert.Equal(-1, locator.RoomAt(new Vector3(-10, 0, 0)));
        Assert.Equal(-1, locator.RoomAt(new Vector3(2, 0, 100), hint: 0));
        Assert.Equal(-1, locator.RoomAt(new Vector3(1000, 0, -1000)));
    }

    [Fact]
    public void Empty_navigation_locates_nothing()
    {
        var locator = new NavLocator(NavGraph.Empty);
        Assert.Equal(-1, locator.RoomAt(Vector3.Zero));
        Assert.Equal(-1, locator.RoomAt(new Vector3(5, 5, 5), hint: 0));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs` (the oracles are the measured values above):
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Navigation in play on the real levels, both sets (R-Nav; ai.md §5, §8): the graph, door links, room location.</summary>
public class NavRealDataTests(ITestOutputHelper output)
{
    private static readonly int[] Levels = { 1, 2, 3, 4 };

    private static LevelNavigation Navigation(GameData data, int level)
    {
        using var files = data.OpenLevel(level);
        return NavigationLoader.Read(files, LevelLoader.ReadEnvironment(files));
    }

    /// <summary>The level without running its scripts, on a flat floor: its doors in play and its objects (dispose its Data).</summary>
    private static LevelWorld World(GameData data, int level)
    {
        var loaded = LevelDataLoader.Load(data, level, Armory.Load(data), new LevelDataOptions(Scripts: level <= 2));
        var floor = BoxCollisionWorld.Flat(loaded.Player!.Placement.Position.Y);
        return new LevelWorld(loaded, floor, floor, new LevelWorldOptions { Scripts = false });
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Graph_counts_match_the_decoder()
    {
        var oracle = new Dictionary<int, (int Rooms, int Connections, int Unpaired)>
        {
            [1] = (240, 528, 0), [2] = (70, 138, 0), [3] = (286, 691, 1), [4] = (167, 440, 0),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var nav = Navigation(data, level);
                var graph = NavGraph.Build(nav, Array.Empty<DoorState>());
                int nodes = Enumerable.Range(0, graph.Rooms.Count).Count(graph.IsNode);
                int unpaired = Enumerable.Range(0, graph.Connections.Count).Count(c => graph.Reverse(c) < 0);
                output.WriteLine($"{set} level {level}: {nodes} nodes of {graph.Rooms.Count} rooms, {graph.Connections.Count} connections, " +
                                 $"{unpaired} unpaired; {nav.Volumes.NodeCount} BSP nodes");
                // Every room has a BSP volume.
                Assert.All(nav.Rooms, r => Assert.InRange(r.BspRoot, 0, nav.Volumes.NodeCount - 1));
                Assert.False(graph.IsEmpty);
                Assert.Equal(oracle[level], (nodes, graph.Connections.Count, unpaired));
                Assert.Equal(graph.Rooms.Count, nodes);
                Assert.All(Enumerable.Range(0, graph.Connections.Count).Where(c => graph.Reverse(c) >= 0),
                    c => Assert.Equal(c, graph.Reverse(graph.Reverse(c))));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Doors_link_to_connections_as_measured()
    {
        // Doors on a connection / doors; connections with a door (of them not door frames); door-frame quads with a door / all.
        var oracle = new Dictionary<int, (int OnConnection, int Doors, int Linked, int NotFrames, int Frames, int AllFrames)>
        {
            [1] = (87, 97, 178, 4, 87, 129),
            [2] = (25, 27, 53, 3, 25, 37),
            [3] = (52, 56, 107, 2, 53, 102),
            [4] = (14, 14, 30, 2, 14, 22),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var world = World(data, level);
                using var loaded = world.Data;
                var doors = world.Doors.All;
                var graph = NavGraph.Build(world.Data.Level.Navigation, doors);
                var linked = Enumerable.Range(0, graph.Connections.Count).Where(c => graph.DoorOn(c) is not null).ToList();
                int onConnection = doors.Count(d => graph.ConnectionsOf(d).Count > 0);
                int notFrames = linked.Count(c => graph.Connections[c].Kind != NavConnectionKind.Door);
                var frames = graph.Connections.Where(c => c.Kind == NavConnectionKind.Door).Select(c => c.Quad).ToHashSet();
                int framesWithDoor = linked.Where(c => graph.Connections[c].Kind == NavConnectionKind.Door)
                    .Select(c => graph.Connections[c].Quad).Distinct().Count();
                var perDoor = doors.Where(d => graph.ConnectionsOf(d).Count > 0).GroupBy(d => graph.ConnectionsOf(d).Count)
                    .OrderBy(g => g.Key).Select(g => $"{g.Count()} with {g.Key}");
                output.WriteLine($"{set} level {level}: {onConnection} of {doors.Count} doors on connections ({string.Join(", ", perDoor)}); " +
                                 $"{linked.Count} connections with a door ({notFrames} not door frames: " +
                                 $"{string.Join(", ", linked.Where(c => graph.Connections[c].Kind != NavConnectionKind.Door).Select(c => $"{graph.Connections[c].From}->{graph.Connections[c].To} door {graph.DoorOn(c)!.Id} width {graph.Connections[c].Width:0}"))}); " +
                                 $"{framesWithDoor} of {frames.Count} door frames have a door");
                Assert.Equal(oracle[level], (onConnection, doors.Count, linked.Count, notFrames, framesWithDoor, frames.Count));
                // Every door on a connection is on its reverse too, unless the reverse already has another door.
                foreach (int c in linked)
                    if (graph.Reverse(c) is int r and >= 0 && graph.DoorOn(r) is null)
                        output.WriteLine($"  one-way link: {graph.Connections[c].From}->{graph.Connections[c].To} door {graph.DoorOn(c)!.Id}");
            }
        }
    }

    /// <summary>
    /// The ruling's decision point: every clear cell centre of a room's grid inside the room's box, at the room's floor
    /// there (<see cref="NavGraph.FloorAt"/>), locates to its own room or to another whose grid cell there is passable
    /// (rooms overlap: both grids draw that floor), and never to none.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Clear_cell_centres_locate_to_their_own_room_or_one_that_walks_there()
    {
        var oracle = new Dictionary<int, (int Cells, int Own, int Usable)>
        {
            [1] = (224_094, 222_599, 224_094), [2] = (43_459, 42_248, 43_458),
            [3] = (323_928, 321_877, 323_842), [4] = (352_539, 347_669, 352_502),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var graph = NavGraph.Build(Navigation(data, level), Array.Empty<DoorState>());
                var locator = new NavLocator(graph);
                int cells = 0, own = 0, usable = 0, none = 0;
                var wrong = new Dictionary<(int Own, int Got), int>();
                foreach (var room in graph.Rooms)
                {
                    if (room.Grid is not { } grid) continue;
                    for (int z = 0; z < grid.Depth; z++)
                        for (int x = 0; x < grid.Width; x++)
                        {
                            var c = grid.CellCentre(x, z);
                            if (grid[x, z] != NavCellType.Clear || c.X < room.Min.X || c.X > room.Max.X || c.Y < room.Min.Z || c.Y > room.Max.Z)
                                continue;
                            cells++;
                            int got = locator.RoomAt(new Vector3(c.X, NavGraph.FloorAt(room, c), c.Y));
                            if (got == room.Index) own++;
                            if (got < 0) none++;
                            else if (got == room.Index || Passable(graph.Rooms[got], c)) usable++;
                            else wrong[(room.Index, got)] = wrong.GetValueOrDefault((room.Index, got)) + 1;
                        }
                }
                output.WriteLine($"{set} level {level}: of {cells} clear cell centres {own} ({(double)own / cells:P2}) locate to their room, " +
                                 $"{usable} ({(double)usable / cells:P2}) to a room that walks there, {none} to none");
                foreach (var ((from, got), n) in wrong.OrderByDescending(kv => kv.Value).Take(4))
                    output.WriteLine($"  room {from} ({graph.Rooms[from].Flags}) -> room {got} ({graph.Rooms[got].Flags}): {n}");
                Assert.Equal(oracle[level], (cells, own, usable));
                Assert.Equal(0, none);
                Assert.True(usable >= cells * 0.999);
            }
        }
    }

    private static bool Passable(NavRoom room, Vector2 xz) =>
        room.Grid is { } grid && grid.TryCellAt(xz, out int x, out int z) && grid[x, z] is not (NavCellType.Danger or NavCellType.Impassable);

    /// <summary>The PATR points that move (flags and points) of a level's job paths and <c>ai2_dopath</c> paths.</summary>
    private static IEnumerable<(string Path, int Index, Vector3 At)> MovePoints(LevelWorld world)
    {
        var paths = world.Data.Placements.Where(p => p.Job == CharacterJob.Patrol)
            .Select(p => world.Data.Characters.PathsById.GetValueOrDefault(p.PatrolId)).OfType<PatrolPath>().ToList();
        var named = world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => c.Name == "ai2_dopath" && c.Args.Count >= 2)
            .Select(c => c.Args[1] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" });
        paths.AddRange(named.Select(n => world.Data.Characters.PathsByName.GetValueOrDefault(n)).OfType<PatrolPath>());
        foreach (var path in paths.Distinct().OrderBy(p => p.Name, StringComparer.Ordinal))
            for (int i = 0; i < path.Points.Count; i++)
            {
                var point = path.Points[i];
                Vector3? at = point.Type switch
                {
                    PathPointType.MoveToPoint or PathPointType.MoveThroughPoint => point.Point,
                    PathPointType.MoveToFlag or PathPointType.MoveAndFaceFlag or PathPointType.Guard or PathPointType.MoveNearFlag
                        or PathPointType.MoveThroughFlag => world.Data.Objects.Flags.TryGetValue(point.Flag, out var f) ? f.Position : null,
                    _ => null,
                };
                if (at is { } p) yield return (path.Name, i, p);
            }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_and_2_path_point_and_flag_locates_to_a_room()
    {
        // Level 1's griffin, shinatama and kerr stand below the level (y −260), in no room.
        var oracle = new Dictionary<int, (int Points, int Consoles, int Placements)> { [1] = (0, 0, 3), [2] = (0, 0, 0) };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in new[] { 1, 2 })
            {
                var world = World(data, level);
                using var loaded = world.Data;
                var graph = NavGraph.Build(world.Data.Level.Navigation, world.Doors.All);
                var locator = new NavLocator(graph);
                var points = MovePoints(world).ToList();
                var lost = points.Where(p => locator.RoomAt(p.At) < 0).ToList();
                var consoles = world.Data.Objects.Consoles.Where(c => locator.RoomAt(c.Marker) < 0).ToList();
                var placements = world.Data.Placements.Where(p => locator.RoomAt(p.Position) < 0).ToList();
                output.WriteLine($"{set} level {level}: {points.Count - lost.Count} of {points.Count} path points, " +
                                 $"{world.Data.Objects.Consoles.Count - consoles.Count} of {world.Data.Objects.Consoles.Count} console markers, " +
                                 $"{world.Data.Placements.Count - placements.Count} of {world.Data.Placements.Count} placements located");
                foreach (var (path, index, at) in lost) output.WriteLine($"  path {path} #{index} at {at}");
                foreach (var c in consoles) output.WriteLine($"  console {c.Object.ConsoleId} marker {c.Marker}");
                foreach (var p in placements) output.WriteLine($"  placement {p.Name} at {p.Position}");
                Assert.Equal(oracle[level], (lost.Count, consoles.Count, placements.Count));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_other_level_builds_a_graph_or_reports_why()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in new[] { 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 })
            {
                using var files = data.OpenLevel(level);
                var env = LevelLoader.ReadEnvironment(files);
                LevelNavigation nav;
                try
                {
                    nav = NavigationLoader.Read(files, env);
                }
                catch (OniFormatException ex)
                {
                    output.WriteLine($"{set} level {level}: no navigation: {ex.Message}");
                    throw;
                }
                var graph = NavGraph.Build(nav, Array.Empty<DoorState>());
                int unpaired = Enumerable.Range(0, graph.Connections.Count).Count(c => graph.Reverse(c) < 0);
                int gridless = nav.Rooms.Count(r => r.Grid is null);
                var flags = nav.Rooms.GroupBy(r => r.Flags).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
                output.WriteLine($"{set} level {level}: {nav.Rooms.Count} rooms ({string.Join(", ", flags)}), {nav.CellCount} cells, " +
                                 $"{gridless} without a grid, {graph.Connections.Count} connections ({unpaired} unpaired), " +
                                 $"{nav.Volumes.NodeCount} BSP nodes");
                Assert.False(graph.IsEmpty);
                Assert.All(nav.Rooms, r => Assert.InRange(r.BspRoot, 0, nav.Volumes.NodeCount - 1));
            }
        }
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavGraphTests|FullyQualifiedName~NavLocatorTests|FullyQualifiedName~LevelNavigationTests|FullyQualifiedName~TemplateTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'NavGraph' could not be found` (and the
same for `NavLocator`, `NavVolumes`, `Akbp`, `BnvBspNode`, `Plea`; `AkevRecord` has no `BspNodes`).

- [ ] **Step 4: Decode the BNVs' BSP (AKBP over PLEA)**

In `src/OniNextgen.Formats/Templates/Akev.cs`, replace:
```csharp
/// connections between them (docs/formats/ai.md §5).
/// </summary>
public sealed record AkevRecord(
    int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures,
    Vector3 BoundsMin, Vector3 BoundsMax, int QuadGroupList = 0, int QuadGroupIds = 0,
    int Bnvs = 0, int BnvSides = 0, int Adjacencies = 0);
```
with:
```csharp
/// connections between them, BspNodes (AKBP) the BSP trees that say which points lie in a BNV (docs/formats/ai.md §5).
/// </summary>
public sealed record AkevRecord(
    int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures,
    Vector3 BoundsMin, Vector3 BoundsMax, int QuadGroupList = 0, int QuadGroupIds = 0,
    int Bnvs = 0, int BnvSides = 0, int Adjacencies = 0, int BspNodes = 0);
```
and replace:
```csharp
            Adjacencies: r.ReadInt32(0x44));
```
with:
```csharp
            Adjacencies: r.ReadInt32(0x44),
            BspNodes: r.ReadInt32(0x38));
```

At the end of `src/OniNextgen.Formats/Templates/Akva.cs` (after the `Akaa` class), add:
```csharp
/// <summary>
/// One node of a BNV's BSP (AKBP element, 12 bytes) [L]: a PLEA plane (bit 31 = reversed) and the node to test next
/// when the point is on the plane's inner side (value ≤ 0) or its outer side; −1 there ends the test: inside on the inner
/// side, outside on the outer side.
/// </summary>
public readonly record struct BnvBspNode(uint Plane, int Inner, int Outer);

/// <summary>AKBP: the BSP nodes of the BNVs, a uint16 count at 0x1E, 12-byte nodes at 0x20 (0xFFFFFFFF children read as −1).</summary>
public static class Akbp
{
    public static readonly Tag Id = Tag.Parse("AKBP");

    public static BnvBspNode[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 12);
        var result = new BnvBspNode[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * 12;
            result[i] = new BnvBspNode(r.ReadUInt32(b), r.ReadInt32(b + 4), r.ReadInt32(b + 8));
        }
        return result;
    }
}

/// <summary>PLEA: the environment's plane equations (a, b, c, d: a x + b y + c z + d = 0), count at 0x1C, 16 bytes each at 0x20.</summary>
public static class Plea
{
    public static readonly Tag Id = Tag.Parse("PLEA");

    public static Vector4[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 16);
        var result = new Vector4[count];
        for (int i = 0; i < count; i++) result[i] = new Vector4(r.ReadVector3(0x20 + i * 16), r.ReadSingle(0x20 + i * 16 + 12));
        return result;
    }
}
```

In `src/OniNextgen.Formats/Domain/LevelNavigation.cs`, replace:
```csharp
    public bool IsStairs => (Flags & (BnvFlags.Stairs | BnvFlags.SpiralStairs)) != 0;
}
```
with:
```csharp
    public bool IsStairs => (Flags & (BnvFlags.Stairs | BnvFlags.SpiralStairs)) != 0;

    /// <summary>The root of the BNV's BSP in <see cref="LevelNavigation.Volumes"/> (−1: none; the box is the volume).</summary>
    public int BspRoot { get; init; } = -1;
}

/// <summary>
/// The BSP trees of the BNVs (AKBP over PLEA) [L]: a point lies in a BNV when the walk from its root ends on an inner
/// side. Walking from a node, a point whose value a x + b y + c z + d for the node's plane (negated when the plane index
/// has bit 31) is at most 0 goes to the inner child, else to the outer child; a missing inner child means inside, a
/// missing outer child outside, and that plane is the one that rejects the point.
/// </summary>
public sealed class NavVolumes
{
    public static readonly NavVolumes Empty = new(Array.Empty<Vector4>(), Array.Empty<BnvBspNode>());

    private readonly Vector4[] _planes;
    private readonly BnvBspNode[] _nodes;

    public NavVolumes(Vector4[] planes, BnvBspNode[] nodes)
    {
        _planes = planes;
        _nodes = nodes;
    }

    public int NodeCount => _nodes.Length;

    /// <summary>
    /// Whether <paramref name="point"/> lies in the volume whose BSP starts at <paramref name="root"/>; when it does not,
    /// <paramref name="outside"/> is its value for the rejecting plane (its distance outside it, for a unit normal) and
    /// <paramref name="normal"/> that plane's normal. False with an infinite distance for a root or plane out of range.
    /// </summary>
    public bool Contains(int root, Vector3 point, out float outside, out Vector3 normal)
    {
        outside = float.PositiveInfinity;
        normal = Vector3.Zero;
        int at = root;
        for (int steps = 0; (uint)at < (uint)_nodes.Length && steps <= _nodes.Length; steps++)
        {
            var node = _nodes[at];
            uint index = node.Plane & 0x7FFFFFFF;
            if (index >= (uint)_planes.Length) return false;
            var plane = (node.Plane & 0x80000000) != 0 ? -_planes[index] : _planes[index];
            float value = plane.X * point.X + plane.Y * point.Y + plane.Z * point.Z + plane.W;
            if (value <= 0)
            {
                if (node.Inner < 0) return true;
                at = node.Inner;
            }
            else
            {
                if (node.Outer < 0)
                {
                    outside = value;
                    normal = new Vector3(plane.X, plane.Y, plane.Z);
                    return false;
                }
                at = node.Outer;
            }
        }
        return false;
    }
}
```

replace:
```csharp
    public IReadOnlyList<NavRoom> Rooms { get; }
    public IReadOnlyList<NavConnection> Connections { get; }
```
with:
```csharp
    public IReadOnlyList<NavRoom> Rooms { get; }
    public IReadOnlyList<NavConnection> Connections { get; }

    /// <summary>The rooms' BSP volumes (<see cref="NavRoom.BspRoot"/>); empty when the level has none.</summary>
    public NavVolumes Volumes { get; init; } = NavVolumes.Empty;
```
replace:
```csharp
/// <summary>Reads AKVA/AKBA/AKAA and the grids in the level .raw (docs/formats/ai.md §5).</summary>
```
with:
```csharp
/// <summary>Reads AKVA/AKBA/AKAA, the BNVs' BSP (AKBP over PLEA) and the grids in the level .raw (docs/formats/ai.md §5).</summary>
```
replace:
```csharp
        return Build(bnvs, sides, adjacencies, env.Data, (offset, size) =>
            raw?.Read(offset, size) ?? throw new OniFormatException(fileName, "BNV grid needs the level .raw file"), fileName);
    }
```
with:
```csharp
        var nav = Build(bnvs, sides, adjacencies, env.Data, (offset, size) =>
            raw?.Read(offset, size) ?? throw new OniFormatException(fileName, "BNV grid needs the level .raw file"), fileName);
        if (akev.BspNodes == 0 || akev.Planes == 0) return nav;
        var nodes = Akbp.Read(Require(files.Resolve(from, akev.BspNodes, unresolved), from, "BNV BSP (AKBP)"));
        var planes = Plea.Read(Require(files.Resolve(from, akev.Planes, unresolved), from, "planes (PLEA)"));
        return new LevelNavigation(nav.Rooms, nav.Connections) { Volumes = new NavVolumes(planes, nodes) };
    }
```
and replace:
```csharp
            rooms[i] = new NavRoom(i, bnv.Flags, bnv.Min, bnv.Max, grid, bnv.StairPlane, bnv.StairHeight, outgoing.ToArray());
```
with:
```csharp
            rooms[i] = new NavRoom(i, bnv.Flags, bnv.Min, bnv.Max, grid, bnv.StairPlane, bnv.StairHeight, outgoing.ToArray())
            {
                BspRoot = bnv.BspRoot,
            };
```

- [ ] **Step 5: The room graph**

Create `src/OniNextgen.Simulation/Nav/NavGraph.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The level's room graph for routing (R-Nav, ai.md §5 "Algorithm"): the rooms of <see cref="LevelNavigation"/> with flag
/// Room (a NoAi room is no node) and its paired ghost-quad connections. Crossing a room from one connection to the next
/// costs the straight distance between their floor-edge midpoints [L]. Doors are linked to connections the original's
/// way (ruling "Doors on the graph", amended in Task 1) [L]: a connection takes the first door, in object order, whose
/// position lies within half the connection's floor-edge width (measured flat) of the edge's midpoint (measured in 3-D)
/// and that has room for it; a door keeps at most two connections, one per direction, and a further one only replaces
/// a clearly (10 %) farther one, or a roughly (within 10 %) as far but wider one, or a roughly as far and as wide one
/// whose reverse is the door's other connection. A replaced connection keeps the door. Routing reads only
/// <see cref="DoorOn"/>: a frame without a door is an open connection, a door on no connection is ignored.
/// </summary>
public sealed class NavGraph
{
    public static readonly NavGraph Empty = Build(LevelNavigation.Empty, Array.Empty<DoorState>());

    private readonly int[] _reverse;
    private readonly DoorState?[] _doorOn;
    private readonly Dictionary<DoorState, List<int>> _byDoor;

    private NavGraph(LevelNavigation navigation, int[] reverse, DoorState?[] doorOn, Dictionary<DoorState, List<int>> byDoor)
    {
        Navigation = navigation;
        _reverse = reverse;
        _doorOn = doorOn;
        _byDoor = byDoor;
        IsEmpty = !Enumerable.Range(0, navigation.Rooms.Count).Any(IsNode);
    }

    public LevelNavigation Navigation { get; }

    /// <summary>True when the level has no room to route in (no navigation, or it failed to decode).</summary>
    public bool IsEmpty { get; }

    public IReadOnlyList<NavRoom> Rooms => Navigation.Rooms;
    public IReadOnlyList<NavConnection> Connections => Navigation.Connections;

    public static NavGraph Build(LevelNavigation navigation, IReadOnlyList<DoorState> doors)
    {
        var connections = navigation.Connections;
        var pairs = new Dictionary<(int, int, int), int>();
        for (int c = 0; c < connections.Count; c++) pairs.TryAdd((connections[c].From, connections[c].To, connections[c].Quad), c);
        var reverse = new int[connections.Count];
        for (int c = 0; c < connections.Count; c++)
            reverse[c] = pairs.TryGetValue((connections[c].To, connections[c].From, connections[c].Quad), out int r) ? r : -1;

        var doorOn = new DoorState?[connections.Count];
        var byDoor = new Dictionary<DoorState, List<int>>();
        var slots = new DoorSlot[doors.Count, 2];
        for (int c = 0; c < connections.Count; c++)
        {
            var connection = connections[c];
            float width = FlatWidth(connection);
            for (int d = 0; d < doors.Count; d++)
            {
                float distanceSq = Vector3.DistanceSquared(doors[d].Door.Object.Position, connection.Midpoint);
                if (distanceSq > width * width / 4) continue;
                int slot = SlotFor(connections, slots, d, c, distanceSq, width);
                if (slot < 0) continue;
                slots[d, slot] = new DoorSlot(c + 1, distanceSq, width);
                doorOn[c] = doors[d];
                if (!byDoor.TryGetValue(doors[d], out var list)) byDoor[doors[d]] = list = new List<int>();
                list.Add(c);
                break;
            }
        }
        return new NavGraph(navigation, reverse, doorOn, byDoor);
    }

    /// <summary>A door's link to a connection: <see cref="Taken"/> is the connection index + 1 (0: free).</summary>
    private readonly record struct DoorSlot(int Taken, float DistanceSq, float Width)
    {
        public int Connection => Taken - 1;
    }

    /// <summary>Which of the door's two links connection <paramref name="c"/> takes (−1: neither) [L].</summary>
    private static int SlotFor(IReadOnlyList<NavConnection> connections, DoorSlot[,] slots, int door, int c,
        float distanceSq, float width)
    {
        var s0 = slots[door, 0];
        var s1 = slots[door, 1];
        var connection = connections[c];
        bool SameWay(DoorSlot s) => s.Taken > 0 && connections[s.Connection].From == connection.From && connections[s.Connection].To == connection.To;
        bool Opposite(DoorSlot s) => s.Taken > 0 && connections[s.Connection].From == connection.To && connections[s.Connection].To == connection.From;
        // A door never links two connections that go the same way: only the slot of a same-way link may be replaced.
        bool may0 = !SameWay(s1), may1 = !SameWay(s0);
        if (may0 && s0.Taken == 0) return 0;
        if (may1 && s1.Taken == 0) return 1;
        if (may0 && s0.DistanceSq > 1.1f * distanceSq) return 0;
        if (may1 && s1.DistanceSq > 1.1f * distanceSq) return 1;
        if (may0 && s0.DistanceSq > 0.9f * distanceSq && s0.Width > width) return 0;
        if (may1 && s1.DistanceSq > 0.9f * distanceSq && s1.Width > width) return 1;
        if (may0 && s0.DistanceSq > 0.9f * distanceSq && s0.Width > 0.9f * width && Opposite(s1)) return 0;
        if (may1 && s1.DistanceSq > 0.9f * distanceSq && s1.Width > 0.9f * width && Opposite(s0)) return 1;
        return -1;
    }

    private static float FlatWidth(NavConnection c) => new Vector2(c.EdgeB.X - c.EdgeA.X, c.EdgeB.Z - c.EdgeA.Z).Length();

    /// <summary>Whether the room is a node of the graph: flag Room and not NoAi.</summary>
    public bool IsNode(int room) =>
        (uint)room < (uint)Rooms.Count && (Rooms[room].Flags & (BnvFlags.Room | BnvFlags.NonAI)) == BnvFlags.Room;

    /// <summary>The connection back through the same quad (−1: unpaired, one in level 3).</summary>
    public int Reverse(int connection) => _reverse[connection];

    /// <summary>The door linked to the connection, or null.</summary>
    public DoorState? DoorOn(int connection) => _doorOn[connection];

    /// <summary>The connections the door is linked to, in connection order (empty: a door on no connection).</summary>
    public IReadOnlyList<int> ConnectionsOf(DoorState door) =>
        _byDoor.TryGetValue(door, out var list) ? list : Array.Empty<int>();

    /// <summary>
    /// The cost of crossing the room between entering through <paramref name="fromConnection"/> and leaving through
    /// <paramref name="toConnection"/>: the straight distance between their midpoints [L].
    /// </summary>
    public float CrossingCost(int fromConnection, int toConnection)
    {
        var from = Connections[fromConnection];
        var to = Connections[toConnection];
        if (from.To != to.From)
            throw new ArgumentException($"connection {fromConnection} enters room {from.To}, {toConnection} leaves room {to.From}");
        return Vector3.Distance(from.Midpoint, to.Midpoint);
    }

    /// <summary>
    /// The floor height of the room at an Oni (x, z): a stair room's plane (a x + b y + c z + d = 0), else the box's
    /// minimum Y.
    /// </summary>
    public static float FloorAt(NavRoom room, Vector2 xz)
    {
        var p = room.StairPlane;
        if (!room.IsStairs || MathF.Abs(p.Y) < 1e-6f) return room.Min.Y;
        return -(p.X * xz.X + p.Z * xz.Y + p.W) / p.Y;
    }

    /// <summary>
    /// Where to walk over the connection's floor edge between <paramref name="before"/> and <paramref name="after"/>: the
    /// edge point nearest the straight segment between them (on the plane x–z), kept <paramref name="inset"/> units
    /// inside the edge's ends (the midpoint when the edge is narrower than twice the inset). The height follows the edge.
    /// </summary>
    public static Vector3 Crossing(NavConnection c, Vector3 before, Vector3 after, float inset)
    {
        var a = new Vector2(c.EdgeA.X, c.EdgeA.Z);
        var edge = new Vector2(c.EdgeB.X, c.EdgeB.Z) - a;
        float length = edge.Length();
        if (length < 1e-4f || length <= 2 * inset) return c.Midpoint;
        var p = new Vector2(before.X, before.Z);
        var q = new Vector2(after.X, after.Z);
        float t = EdgeParameter(a, edge, p, q);
        float margin = inset / length;
        t = Math.Clamp(t, margin, 1 - margin);
        return Vector3.Lerp(c.EdgeA, c.EdgeB, t);
    }

    /// <summary>The parameter (0–1) of the edge point nearest the segment p–q: their intersection, else the best end.</summary>
    private static float EdgeParameter(Vector2 a, Vector2 edge, Vector2 p, Vector2 q)
    {
        var d = q - p;
        float denominator = Cross(edge, d);
        if (MathF.Abs(denominator) > 1e-6f)
        {
            float t = Cross(p - a, d) / denominator;
            float u = Cross(p - a, edge) / denominator;
            if (t is >= 0 and <= 1 && u is >= 0 and <= 1) return t;
        }
        // No crossing: the nearest pair has an end of one segment; try the edge's ends and the segment's ends projected.
        float best = 0, bestDistance = float.MaxValue;
        foreach (float candidate in new[] { 0f, 1f, Project(a, edge, p), Project(a, edge, q) })
        {
            float distance = DistanceToSegment(a + edge * candidate, p, q);
            if (distance < bestDistance - 1e-6f) (best, bestDistance) = (candidate, distance);
        }
        return best;
    }

    private static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

    private static float Project(Vector2 a, Vector2 edge, Vector2 point) =>
        Math.Clamp(Vector2.Dot(point - a, edge) / edge.LengthSquared(), 0, 1);

    private static float DistanceToSegment(Vector2 point, Vector2 p, Vector2 q)
    {
        var d = q - p;
        float t = d.LengthSquared() < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(point - p, d) / d.LengthSquared(), 0, 1);
        return Vector2.Distance(point, p + d * t);
    }
}
```

- [ ] **Step 6: Room location**

Create `src/OniNextgen.Simulation/Nav/NavLocator.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// Point → room, the original's way (ruling "Room location", amended in Task 1) [L]. The point tested is the feet raised by
/// <see cref="Lift"/> (the original's pathfinding location). A room holds it when it lies in the room's volume (the BNV's
/// BSP, <see cref="NavVolumes"/>; a room without one is its box), or less than <see cref="OutsideAccept"/> units outside
/// a wall-like plane of it (one whose normal is less than <see cref="FlatNormal"/> vertical; never outside a floor or
/// ceiling); never when it is more than <see cref="OutsideAccept"/> below the room's box floor, and a straight-stair
/// room only between its stair plane and its stair height above it. Of the rooms that hold it, one it lies in beats one
/// it lies outside of, then a stair room beats another, then the smaller distance wins (how far outside plus the height
/// above or below the box floor); equal distances go to the smaller box, then the hint, then the lower index. Ours: a
/// point no room holds (the grids draw some floor just outside their volume) goes to a room whose box holds its (x, z)
/// with <see cref="Margin"/> of slack, whose floor (<see cref="NavGraph.FloorAt"/>) lies at most
/// <see cref="FloorAbove"/> above and <see cref="FloorBelow"/> below it and whose grid cell there is neither danger nor
/// impassable: the nearest floor, then the lower index.
/// </summary>
public sealed class NavLocator
{
    /// <summary>How far outside a room's wall a point may lie and still be in it (Oni units) [L].</summary>
    public const float OutsideAccept = 5f;

    /// <summary>A rejecting plane whose normal's Y is above this is a floor or ceiling (the walkable limit) [L].</summary>
    public const float FlatNormal = 0.5f;

    /// <summary>The feet are raised this much before the test, so a point on a floor is inside its room [L].</summary>
    public const float Lift = 0.5f;

    /// <summary>The fallback by box and grid: slack around the box, how far the floor may lie above and below the point.</summary>
    public const float Margin = 1f, FloorAbove = 8f, FloorBelow = 40f;

    private const float BucketSize = 64f;

    private readonly NavGraph _graph;
    private readonly Dictionary<(int, int), List<int>> _buckets = new();

    public NavLocator(NavGraph graph)
    {
        _graph = graph;
        for (int r = 0; r < graph.Rooms.Count; r++)
        {
            if (!graph.IsNode(r)) continue;
            var room = graph.Rooms[r];
            for (int bx = Bucket(room.Min.X - OutsideAccept); bx <= Bucket(room.Max.X + OutsideAccept); bx++)
                for (int bz = Bucket(room.Min.Z - OutsideAccept); bz <= Bucket(room.Max.Z + OutsideAccept); bz++)
                {
                    if (!_buckets.TryGetValue((bx, bz), out var list)) _buckets[(bx, bz)] = list = new List<int>();
                    list.Add(r);
                }
        }
    }

    private static int Bucket(float v) => (int)MathF.Floor(v / BucketSize);

    /// <summary>The room holding <paramref name="point"/> (Oni units, the feet); <paramref name="hint"/> breaks exact ties; −1: none.</summary>
    public int RoomAt(Vector3 point, int hint = -1)
    {
        if (!_buckets.TryGetValue((Bucket(point.X), Bucket(point.Z)), out var rooms)) return -1;
        point.Y += Lift;
        int best = -1;
        bool bestInside = false, bestStairs = false;
        float bestDistance = 0, bestVolume = 0;
        foreach (int r in rooms)
        {
            var room = _graph.Rooms[r];
            if (!Holds(room, point, out bool inside, out float distance)) continue;
            bool stairs = (room.Flags & BnvFlags.Stairs) != 0;
            var size = room.Max - room.Min;
            float volume = MathF.Abs(size.X * size.Y * size.Z);
            if (best >= 0)
            {
                if (inside != bestInside)
                {
                    if (!inside) continue;
                }
                else if (stairs != bestStairs)
                {
                    if (!stairs) continue;
                }
                else if (MathF.Abs(distance - bestDistance) <= 1e-3f)
                {
                    // Rooms come in index order: the lower index stays unless this one is smaller or the hint.
                    if (volume > bestVolume || volume == bestVolume && r != hint) continue;
                }
                else if (distance > bestDistance) continue;
            }
            (best, bestInside, bestStairs, bestDistance, bestVolume) = (r, inside, stairs, distance, volume);
        }
        return best >= 0 ? best : ByGrid(rooms, point - new Vector3(0, Lift, 0));
    }

    /// <summary>Ours, when no room holds the point: a room by box, floor and a passable grid cell; −1: none.</summary>
    private int ByGrid(List<int> rooms, Vector3 point)
    {
        int best = -1;
        float bestHeight = 0;
        foreach (int r in rooms)
        {
            var room = _graph.Rooms[r];
            if (point.X < room.Min.X - Margin || point.X > room.Max.X + Margin ||
                point.Z < room.Min.Z - Margin || point.Z > room.Max.Z + Margin) continue;
            var xz = new Vector2(point.X, point.Z);
            float height = point.Y - NavGraph.FloorAt(room, xz);
            if (height < -FloorAbove || height > FloorBelow) continue;
            if (room.Grid is not { } grid || !grid.TryCellAt(xz, out int x, out int z) ||
                grid[x, z] is NavCellType.Danger or NavCellType.Impassable) continue;
            if (best >= 0 && MathF.Abs(height) >= MathF.Abs(bestHeight)) continue;
            (best, bestHeight) = (r, height);
        }
        return best;
    }

    /// <summary>Whether the room holds the point (the feet) by the original's test (no preference among rooms, no fallback).</summary>
    public bool Contains(NavRoom room, Vector3 point) =>
        _graph.IsNode(room.Index) && Holds(room, point + new Vector3(0, Lift, 0), out _, out _);

    /// <summary>The room's test [L]: in it or just outside a wall, not under its floor, within a stair room's band.</summary>
    private bool Holds(NavRoom room, Vector3 point, out bool inside, out float distance)
    {
        distance = 0;
        inside = Inside(room, point, out float outside, out var normal);
        if (!inside && (outside >= OutsideAccept || MathF.Abs(normal.Y) > FlatNormal)) return false;
        float height = point.Y - room.Min.Y;
        if (height < -OutsideAccept) return false;
        if ((room.Flags & BnvFlags.Stairs) != 0)
        {
            var p = room.StairPlane;
            float above = p.X * point.X + p.Y * point.Y + p.Z * point.Z + p.W;
            if (above < 0 || above > room.StairHeight) return false;
        }
        distance = (inside ? 0 : outside) + MathF.Abs(height);
        return true;
    }

    /// <summary>The volume test: the BNV's BSP, else the box (outside by the largest excess, through that axis's face).</summary>
    private bool Inside(NavRoom room, Vector3 point, out float outside, out Vector3 normal)
    {
        var volumes = _graph.Navigation.Volumes;
        if (room.BspRoot >= 0 && room.BspRoot < volumes.NodeCount) return volumes.Contains(room.BspRoot, point, out outside, out normal);
        var below = room.Min - point;
        var above = point - room.Max;
        var excess = Vector3.Max(below, above);
        outside = MathF.Max(excess.X, MathF.Max(excess.Y, excess.Z));
        normal = outside == excess.Y ? Vector3.UnitY : outside == excess.X ? Vector3.UnitX : Vector3.UnitZ;
        return outside <= 0;
    }
}
```

- [ ] **Step 7: Record the measurements and the [L] answers**

In `docs/formats/ai.md` §2.2, replace the sentence ending `… no longer than that radius.` (the one starting
`A non-passive, non-deaf AI hears it`) so that it reads:
```markdown
A non-passive, non-deaf AI hears it if within radius × acuity **and** either
there is a clear line from the sound to its eye or a **path through the room graph** from the sound to it no longer
than that radius. The clear line is the sight test (the quads that stop AI vision: glass and invisible quads let it
pass) plus the bounding spheres of physics objects; the path runs from the sound to the hearer's eye, starting from the
hearer's current room, and may be at most radius × acuity long [L]. Through a **closed** door the path is allowed only for the sound types the door class allows and
is lengthened by its muffling: every door class of levels 1–4 lets **only gunfire** through, at double path length
(attenuation 0.5) [D].
```
In §5, insert before the paragraph starting `**What 5a lacks.**`:
```markdown
**Volumes [D, L] (decoder `Akbp`/`Plea`, `NavVolumes`).** AKEV 0x38 links AKBP, the BSP nodes of the BNVs (a
uint16 count at 0x1E; 12-byte nodes at 0x20: a PLEA plane index with bit 31 = reversed, then the inner and the outer
child, 0xFFFFFFFF = none); AKEV 0x0C links PLEA (count at 0x1C; a, b, c, d floats from 0x20). A BNV's AKVA field 0x00 is
its root. A point lies in the BNV when walking from the root ends on an inner side: at each node the point's plane value
(a x + b y + c z + d, negated for a reversed index) at most 0 goes to the inner child, above 0 to the outer child; no
inner child means inside, no outer child outside, rejected by that plane [L]. Every room of levels 1–4, 6, 8–14, 18 and
19 has a root (BSP nodes: L1 1,440, L2 465, L3 1,732, L4 1,005). Level 1's first rooms are axis boxes written as a
chain of six planes. Stair-room planes grow upwards (b > 0): 0 on the stair floor, the stair height at the top of the
band; the walkable stair floor is the plane (levels 1–4: within 4.4 units).

**Doors on connections [L, D] (`NavGraph`).** The original links each connection to the first door, in object order,
whose position lies within half the connection's floor-edge width (measured flat) of the edge's midpoint (measured in
3-D) and that still has room for it: a door keeps one connection per direction, two in all; a further connection
replaces a kept one only when it is clearly (10 %) nearer, or about as near (within 10 %) and narrower, or about as near
and as wide and the reverse of the door's other one, and a replaced connection keeps its door link. Any connection
kind qualifies, so a door standing within half the width of a wide open ghost quad also guards it, one way only.
Routing asks only "which door is on this connection": a door frame without a door is open, a door on no connection is
ignored. Measured (both sets): L1 87 of 97 doors on connections (10 on none), 178 connections with a door (174 in door
frames, 4 wide ghost quads, one way each: 140→209, 147→209, 154→208, 161→208), 87 of the 129 door-frame quads with
a door; L2 25 of 27 doors, 53 connections (3 wide ghosts: 3→4 door 3, 4→5 and 5→4 door 2), 25 of 37 frames; L3 52 of
56 doors, 107 connections (11→13 and 13→11 door 48), 53 of 102 frames (one frame one way, 170→174 door 5); L4 14 of
14 doors, 30 connections (62→75 door 12, 65→72 door 13), 14 of 22 frames.

**Room location [L, D] (`NavLocator`).** The original finds a character's room from its pathfinding location (the feet
0.5 units up) [L]: among the BNVs near the point, one the point lies in (by its BSP) counts, and so does one it lies
less than 5 units outside of through a wall-like plane (normal less than 0.5 vertical), never one it lies outside of
through a floor or ceiling, never one whose box floor is more than 5 units above it, and a straight-stair BNV only
while the point's stair-plane value lies between 0 and the stair height. An inside BNV beats an outside one, a stair
BNV beats another, then the smaller sum of the outside distance and the height above the box floor; equal sums go to
the smaller box. Ours on top: a point no BNV holds (grids draw some floor just outside their non-box volumes) goes to a
room whose box (1-unit slack) holds it, whose floor is at most 8 above and 40 below it and whose grid cell there is
neither danger nor impassable. Measured on every clear cell centre inside its room's box, at that room's floor (both
sets): L1 99.33% locate to their own room, 100% to a room whose grid walks there (overlapping rooms: both grids draw
that floor), none unlocated; L2 97.21% / 99.998% (1 cell); L3 99.37% / 99.97% (86 cells of room 16 fall into the stair
band of room 283); L4 98.62% / 99.99%. Levels 1–2: every move point of the job and `ai2_dopath` paths (104 and 80),
every console marker (21 and 17) and every placement locate, except level 1's griffin, shinatama and kerr, placed in
no room 260 units below the level.

**Manual doors and AIs [L].** An AI following a route opens the door on the connection it is about to cross by
walking up to it: once within the door's activation radius it opens the door if it may (locks, jams and the OneWay
side as for anyone), whether or not the door is Manual; no use key, no facing test. For routing, the graph refuses
only doors the AI may not open. Only casual local movement (combat manoeuvring outside a route) treats a closed
Manual door as an obstacle.

**Other levels [D].** Levels 6, 8–14, 18 and 19 decode completely on both sets (318, 261, 314, 177, 151, 268, 28,
149, 258 and 237 rooms; every room with a grid and a BSP; connections paired except 2 in level 12), so the 5a
fallback for "no navigation" is needed only for levels whose data fails to load.
```
In §8, insert before the line starting `- AKVA: BNV counts`:
```markdown
- Navigation in play (5b-2 Task 1, `NavRealDataTests`): door links and room location as in §5 "Doors on
  connections" and "Room location"; BSP nodes 1,440 / 465 / 1,732 / 1,005.
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavGraphTests|FullyQualifiedName~NavLocatorTests|FullyQualifiedName~LevelNavigationTests|FullyQualifiedName~TemplateTests"`
Expected: PASS: 38 passed (NavGraphTests 8, NavLocatorTests 6, the new decoder test, the existing ones).

Run: `dotnet test --filter "FullyQualifiedName~NavRealDataTests"` (with the data)
Expected: PASS: 5 passed. Both sets alike: rooms/connections/unpaired 240/528/0, 70/138/0, 286/691/1, 167/440/0 and
BSP nodes 1,440 / 465 / 1,732 / 1,005; the door links as measured above; clear cells L1 222,599 of 224,094 own room
(all usable), L2 42,248 / 43,458 of 43,459, L3 321,877 / 323,842 of 323,928, L4 347,669 / 352,502 of 352,539, none
unlocated; levels 1–2: 104 / 80 path points and 21 / 17 console markers all located, 3 level 1 placements not; levels 6,
8–14, 18, 19 all build (level 12 has 2 unpaired connections).

- [ ] **Step 9: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1398 passed and 220 skipped without the data (before this task 1383 and 215); 1618 passed, none skipped,
with it; the game builds with 0 errors and 0 warnings. (Pure data: the Godot checks are not needed.)

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Formats/Domain/LevelNavigation.cs \
  src/OniNextgen.Formats/Templates/Akev.cs \
  src/OniNextgen.Formats/Templates/Akva.cs \
  src/OniNextgen.Simulation/Nav/NavGraph.cs \
  src/OniNextgen.Simulation/Nav/NavLocator.cs \
  tests/OniNextgen.Formats.Tests/Domain/LevelNavigationTests.cs \
  tests/OniNextgen.Formats.Tests/Templates/TemplateTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/NavGraphTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/NavLocatorTests.cs \
  tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs \
  docs/formats/ai.md
git commit -m "Task 1: The room graph, door matching and room location" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 2: Searching one room's grid

A* over one room's grid with the data's cell costs, snapping of goals in blocked cells, the escape of starts in blocked
cells, the impassable mode (the planner's retry, Task 3), smoothing by grid rays, and the expansion count the budget
uses (Task 4).

Measured and ruled while building this task (ruling "In-room search"):
- The search steps to 8 neighbours, entering a cell costs `NavCells.Cost` × the step length in cells; impassable or
  vetoed cells are blocked (impassable at 1000 when allowed); a diagonal never passes a blocked orthogonal neighbour; the
  heuristic is the octile distance; open-list ties go to the lower cell index.
- A blocked start may leave through at most 3 further blocked cells (status `Snapped`); a blocked goal moves to the free
  cell within 3 cells nearest the goal point (ties: lower index), else `NoPath`.
- Smoothing is greedy: from each waypoint, the last later raw point reachable by an unbroken run of clear rays, a ray
  allowing only cells no dearer than the dearest raw cell so far and never extending across impassable raw cells. Rays
  walk the grid one axis at a time (an exact corner also visits a side cell); a cell only touched at a corner does not
  count for cost but still closes the gap when vetoed or impassable.
- Real data (both sets): level 1 BNV 0 from its first to its last clear cell: 3 waypoints, cost 71.2 (straight 70.9
  cells), 422 of 3,599 cells expanded; every stair room of levels 1–4 has a path between its outlets (41, 9, 32 rooms,
  34 pairs in level 3; 6 and 14 rooms without a clear cell; none snapped; at most 4,654 cells); level 3's largest grid
  (room 47, 57 × 466 = 26,562 cells) end to end: found, 17,434 cells expanded.

**Files:**
- Create: `src/OniNextgen.Simulation/Nav/RoomGridSearch.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/RoomGridSearchTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`

**Interfaces:**
- Consumes: Task 1 (`NavWorlds.FromMap`), `NavGrid`, `NavCellType`, `NavCells.Cost`.
- Produces: `readonly record struct GridCell(int X, int Z)`; `enum NavSearchStatus { Found, NoPath, Snapped }`; `delegate bool CellBlocked(int x, int z)`; `sealed class RoomGridSearch` — `const int SnapCells = 3, ImpassableEscapeCells = 3`; `RoomGridSearch(int maxCells)`; `int Expanded`; `NavSearchStatus Find(NavGrid grid, Vector2 from, Vector2 to, CellBlocked? blocked, bool allowImpassable, List<Vector2> waypoints)`; `static bool RayClear(NavGrid grid, Vector2 a, Vector2 b, float maxCost, CellBlocked? blocked)`; `static float PathCost(NavGrid grid, IReadOnlyList<Vector2> points)` (Σ cell cost × length inside the cell, in cells; outside the grid 1000).

Shell setup as in Task 1.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/RoomGridSearchTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Ruling "In-room search": A* over one room's grid with the data's cell costs, snapping, the impassable retry, smoothing.</summary>
public class RoomGridSearchTests
{
    /// <summary>The grid of a one-room map (4-unit cells; <see cref="NavWorlds.FromMap"/> adds a ring of danger cells).</summary>
    private static NavGrid Grid(params string[] rows) => NavWorlds.FromMap(4, rows).Rooms[0].Grid!;

    /// <summary>The centre of map cell (column, row).</summary>
    private static Vector2 P(float column, float row) => new(column * 4, row * 4);

    private static (NavSearchStatus Status, List<Vector2> Waypoints) Find(NavGrid grid, Vector2 from, Vector2 to,
        CellBlocked? blocked = null, bool allowImpassable = false, RoomGridSearch? search = null)
    {
        var waypoints = new List<Vector2>();
        var status = (search ?? new RoomGridSearch(grid.Cells.Length)).Find(grid, from, to, blocked, allowImpassable, waypoints);
        return (status, waypoints);
    }

    /// <summary>Every segment of the walk from <paramref name="from"/> crosses only cells no dearer than <paramref name="maxCost"/>.</summary>
    private static void AssertClear(NavGrid grid, Vector2 from, List<Vector2> waypoints, float maxCost, CellBlocked? blocked = null)
    {
        var at = from;
        foreach (var w in waypoints)
        {
            Assert.True(RoomGridSearch.RayClear(grid, at, w, maxCost, blocked), $"{at} -> {w}");
            at = w;
        }
    }

    [Fact]
    public void A_straight_open_floor_gives_one_waypoint()
    {
        var grid = Grid("..........", "..........", "..........");
        var (status, waypoints) = Find(grid, P(0, 1), P(9, 1));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(9, 1) }, waypoints);
        Assert.Equal(9, RoomGridSearch.PathCost(grid, new[] { P(0, 1), P(9, 1) }), 3);
    }

    [Fact]
    public void It_goes_around_an_impassable_crate()
    {
        var grid = Grid(
            "..........",
            "..........",
            "....##....",
            "....##....",
            "..........",
            "..........");
        var from = P(1, 2);
        var (status, waypoints) = Find(grid, from, P(8, 3));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.False(RoomGridSearch.RayClear(grid, from, P(8, 3), 1, null));    // the straight line hits the crate
        Assert.True(waypoints.Count >= 2);
        Assert.Equal(P(8, 3), waypoints[^1]);
        AssertClear(grid, from, waypoints, 1);
    }

    [Fact]
    public void Diagonals_cost_root_two_and_never_cut_a_blocked_corner()
    {
        var open = Grid("......", "......", "......", "......", "......");
        var (status, waypoints) = Find(open, P(0, 0), P(4, 4));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(4, 4) }, waypoints);
        Assert.Equal(4 * MathF.Sqrt(2), RoomGridSearch.PathCost(open, new[] { P(0, 0), P(4, 4) }), 3);

        // The two free cells touch only at a corner between two impassable cells: no way.
        var corner = Grid(
            "####",
            "#.##",
            "##.#",
            "####");
        var search = new RoomGridSearch(corner.Cells.Length);
        Assert.Equal(NavSearchStatus.NoPath, Find(corner, P(1, 1), P(2, 2), search: search).Status);
        Assert.Equal(1, search.Expanded);
        Assert.False(RoomGridSearch.RayClear(corner, P(1, 1), P(2, 2), 1, null));   // the ray visits a side cell
    }

    [Fact]
    public void Near_wall_and_border_cells_are_avoided_when_a_clear_way_is_not_much_longer()
    {
        // The cost order of the data's cell types (ai.md §5).
        var types = new[]
        {
            NavCellType.Clear, NavCellType.NearWall, NavCellType.Border1, NavCellType.Border2, NavCellType.SemiPassable,
            NavCellType.Border3, NavCellType.Border4, NavCellType.Stairs, NavCellType.Danger, NavCellType.Impassable,
        };
        Assert.Equal(new[] { 1f, 2f, 2.5f, 3f, 3.5f, 5f, 10f, 20f, 400f, 1000f }, types.Select(NavCells.Cost));

        var grid = Grid(
            "..........",
            "..........",
            ".,,,,,,,,.",
            "..........");
        var (status, waypoints) = Find(grid, P(0, 2), P(9, 2));
        Assert.Equal(NavSearchStatus.Found, status);
        AssertClear(grid, P(0, 2), waypoints, 1);

        // With no clear way round, it walks the near-wall cells.
        var corridor = Grid(
            "##########",
            ".,,,,,,,,.",
            "##########");
        (status, waypoints) = Find(corridor, P(0, 1), P(9, 1));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(9, 1) }, waypoints);
        Assert.Equal(1 * 0.5f + 8 * 2 + 1 * 0.5f, RoomGridSearch.PathCost(corridor, new[] { P(0, 1), P(9, 1) }), 3);
    }

    [Fact]
    public void Danger_cells_are_crossed_only_when_there_is_no_other_way()
    {
        var gap = Grid(
            "...........",
            "...........",
            "~~~~~~~~~..",
            "...........");
        var (status, waypoints) = Find(gap, P(4, 0), P(4, 3));
        Assert.Equal(NavSearchStatus.Found, status);
        AssertClear(gap, P(4, 0), waypoints, 1);

        var band = Grid(
            "...........",
            "...........",
            "~~~~~~~~~~~",
            "...........");
        (status, waypoints) = Find(band, P(4, 0), P(4, 3));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(4, 3) }, waypoints);
        Assert.True(RoomGridSearch.PathCost(band, new[] { P(4, 0), P(4, 3) }) >= 400);
    }

    /// <summary>A 5 × 3 block of impassable cells (columns 2–6, rows 2–4) in an open room.</summary>
    private static readonly string[] Block =
    {
        "...........",
        "...........",
        "..#####....",
        "..#####....",
        "..#####....",
        "...........",
    };

    /// <summary>A 9 × 9 block of impassable cells (columns 0–8) beside two free columns.</summary>
    private static readonly string[] DeepBlock = Enumerable.Repeat("#########..", 9).ToArray();

    [Fact]
    public void A_start_inside_impassable_cells_escapes_over_up_to_3_cells()
    {
        var grid = Grid(Block);
        var (status, waypoints) = Find(grid, P(4, 3), P(9, 0));
        Assert.Equal(NavSearchStatus.Snapped, status);
        Assert.Equal(P(9, 0), waypoints[^1]);

        // Four cells deep: no way out.
        Assert.Equal(NavSearchStatus.NoPath, Find(Grid(DeepBlock), P(4, 4), P(10, 4)).Status);
    }

    [Fact]
    public void A_goal_in_impassable_cells_snaps_to_the_nearest_passable_cell_within_3()
    {
        var grid = Grid(Block);
        var (status, waypoints) = Find(grid, P(9, 5), P(4, 3));
        Assert.Equal(NavSearchStatus.Snapped, status);
        Assert.Equal(P(4, 1), waypoints[^1]);    // rows 1 and 5 are as near: the lower cell index
        Assert.Equal(NavSearchStatus.NoPath, Find(Grid(DeepBlock), P(10, 4), P(4, 4)).Status);
    }

    [Fact]
    public void Without_a_way_it_is_no_path_and_with_impassable_allowed_it_crosses_the_mark()
    {
        var grid = Grid(
            "#######",
            "#.....#",
            "#######",
            "#.....#",
            "#######");
        Assert.Equal(NavSearchStatus.NoPath, Find(grid, P(3, 1), P(3, 3)).Status);
        var (status, waypoints) = Find(grid, P(3, 1), P(3, 3), allowImpassable: true);
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(P(3, 3), waypoints[^1]);
        Assert.Equal(1000 + 0.5f + 0.5f, RoomGridSearch.PathCost(grid, new[] { P(3, 1) }.Concat(waypoints).ToList()), 3);
    }

    [Fact]
    public void A_blocked_cell_veto_is_respected()
    {
        var grid = Grid(".......", ".......", ".......", ".......", ".......");
        Assert.True(grid.TryCellAt(P(3, 4), out int gapX, out int gapZ));
        CellBlocked wall = (x, z) => x == gapX && z != gapZ;    // column 3 blocked except at row 4
        var (status, waypoints) = Find(grid, P(0, 0), P(6, 0), wall);
        Assert.Equal(NavSearchStatus.Found, status);
        AssertClear(grid, P(0, 0), waypoints, 1, wall);
        Assert.Contains(waypoints, w => w.Y >= P(0, 3).Y);
    }

    [Fact]
    public void Smoothing_never_crosses_a_more_expensive_cell_than_the_raw_path()
    {
        var grid = Grid(
            ".........",
            ".........",
            "....,....",
            ".........",
            ".........");
        var (status, waypoints) = Find(grid, P(0, 2), P(8, 2));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.True(waypoints.Count >= 2);
        AssertClear(grid, P(0, 2), waypoints, 1);
    }

    [Fact]
    public void Ties_break_by_cell_index_so_results_are_reproducible()
    {
        var grid = Grid(
            ".......",
            "...#...",
            "...#...",
            "...#...",
            ".......");
        var search = new RoomGridSearch(grid.Cells.Length);
        var first = Find(grid, P(1, 2), P(5, 2), search: search);
        var again = Find(grid, P(1, 2), P(5, 2), search: search);
        var fresh = Find(grid, P(1, 2), P(5, 2));
        Assert.Equal(first.Waypoints, again.Waypoints);
        Assert.Equal(first.Waypoints, fresh.Waypoints);
        // Over the top and under the bottom cost the same: the lower cell index (the top) wins.
        Assert.All(first.Waypoints, w => Assert.True(w.Y <= P(0, 2).Y));
    }

    [Fact]
    public void A_border_only_stair_band_is_passable()
    {
        var grid = Grid(
            "~~~~~~~~~~",
            "4444444444",
            "3333333333",
            "4444444444",
            "~~~~~~~~~~");
        var (status, waypoints) = Find(grid, P(0, 2), P(9, 2));
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Equal(new[] { P(9, 2) }, waypoints);
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`, insert before the lines
`    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]` / `    public void Every_other_level_builds_a_graph_or_reports_why()`:
```csharp
    /// <summary>The first and the last clear cell centre of a grid (in cell order).</summary>
    private static (Vector2 First, Vector2 Last) ClearEnds(NavGrid grid)
    {
        int first = Array.IndexOf(grid.Cells, NavCellType.Clear), last = Array.LastIndexOf(grid.Cells, NavCellType.Clear);
        return (grid.CellCentre(first % grid.Width, first / grid.Width), grid.CellCentre(last % grid.Width, last / grid.Width));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_bnv_0_corner_to_corner_has_a_path()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var grid = Navigation(data, 1).Rooms[0].Grid!;
            Assert.Equal((59, 61, new Vector2(-510, -683)), (grid.Width, grid.Depth, grid.Origin));
            var (from, to) = ClearEnds(grid);
            var search = new RoomGridSearch(grid.Cells.Length);
            var waypoints = new List<Vector2>();
            var status = search.Find(grid, from, to, null, false, waypoints);
            float cost = RoomGridSearch.PathCost(grid, new[] { from }.Concat(waypoints).ToList());
            output.WriteLine($"{set}: {from} -> {to}: {status}, {waypoints.Count} waypoints, cost {cost:0.0}, " +
                             $"straight {Vector2.Distance(from, to) / 4:0.0} cells, {search.Expanded} of {grid.Cells.Length} cells expanded");
            Assert.Equal(NavSearchStatus.Found, status);
            Assert.Equal(to, waypoints[^1]);
            // The grid's first clear cell lies in its margin row (the floor reaches past the box).
            Assert.Equal((new Vector2(-482, -683), new Vector2(-298, -467)), (from, to));
            Assert.Equal((3, 422), (waypoints.Count, search.Expanded));
            Assert.Equal(71.2, cost, 1);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_stair_room_of_levels_1_to_4_has_a_path_between_its_outlets()
    {
        var oracle = new Dictionary<int, (int Rooms, int NoClear, int Pairs, int Snapped)>
        {
            [1] = (41, 0, 41, 0), [2] = (9, 6, 9, 0), [3] = (32, 14, 34, 0), [4] = (14, 0, 14, 0),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var nav = Navigation(data, level);
                var search = new RoomGridSearch(nav.Rooms.Max(r => r.Grid?.Cells.Length ?? 0));
                var waypoints = new List<Vector2>();
                int rooms = 0, noClear = 0, pairs = 0, snapped = 0, most = 0;
                var failed = new List<string>();
                foreach (var room in nav.Rooms.Where(r => r.IsStairs))
                {
                    var grid = room.Grid!;
                    rooms++;
                    if (!grid.Cells.Contains(NavCellType.Clear)) noClear++;
                    var outlets = room.Connections.Select(c => nav.Connections[c].Midpoint).Select(m => new Vector2(m.X, m.Z))
                        .Distinct().ToList();
                    for (int i = 1; i < outlets.Count; i++)
                    {
                        pairs++;
                        var status = search.Find(grid, outlets[0], outlets[i], null, false, waypoints);
                        most = Math.Max(most, search.Expanded);
                        if (status == NavSearchStatus.Snapped) snapped++;
                        if (status == NavSearchStatus.NoPath) failed.Add($"room {room.Index} outlet 0 -> {i}");
                    }
                }
                output.WriteLine($"{set} level {level}: {rooms} stair rooms ({noClear} without a clear cell), {pairs} outlet pairs, " +
                                 $"{snapped} snapped, {failed.Count} without a path; at most {most} cells expanded");
                foreach (var f in failed) output.WriteLine($"  {f}");
                Assert.Empty(failed);
                Assert.Equal(oracle[level], (rooms, noClear, pairs, snapped));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Largest_grid_search_expands_at_most_its_cells()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var room = Navigation(data, 3).Rooms.MaxBy(r => r.Grid?.Cells.Length ?? 0)!;
            var grid = room.Grid!;
            var (from, to) = ClearEnds(grid);
            var search = new RoomGridSearch(grid.Cells.Length);
            var waypoints = new List<Vector2>();
            var status = search.Find(grid, from, to, null, false, waypoints);
            output.WriteLine($"{set} level 3 room {room.Index} ({grid.Width} x {grid.Depth} = {grid.Cells.Length} cells): {status}, " +
                             $"{waypoints.Count} waypoints, {search.Expanded} cells expanded");
            Assert.Equal((47, 26_562), (room.Index, grid.Cells.Length));
            Assert.Equal(NavSearchStatus.Found, status);
            Assert.Equal(17_434, search.Expanded);
            Assert.InRange(search.Expanded, 1, grid.Cells.Length);
        }
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~RoomGridSearchTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'RoomGridSearch' could not be found`
(and `NavSearchStatus`, `CellBlocked`).

- [ ] **Step 3: The grid search**

Create `src/OniNextgen.Simulation/Nav/RoomGridSearch.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>A cell of a room's grid (x along Oni X, z along Oni Z).</summary>
public readonly record struct GridCell(int X, int Z);

/// <summary>How a grid search ended.</summary>
public enum NavSearchStatus
{
    Found,
    NoPath,

    /// <summary>Found after moving the start or the goal out of blocked cells.</summary>
    Snapped,
}

/// <summary>The overlay's veto on a cell of the searched grid (characters, closed doors; null: none).</summary>
public delegate bool CellBlocked(int x, int z);

/// <summary>
/// A* over one room's grid (ruling "In-room search"; ai.md §5 costs). Steps go to the 8 neighbours; entering a cell costs
/// its <see cref="NavCells.Cost"/> × the step's length in cells (1, or √2 on a diagonal), so clear 1, near wall 2,
/// borders 2.5/3/5/10, semi-passable 3.5, stairs 20 and danger 400 are all passable; a diagonal step never passes a
/// blocked orthogonal neighbour. A cell is blocked when it is Impassable (unless the search allows impassable cells, at
/// their data cost 1000) or the overlay vetoes it. A start in blocked cells may leave them through at most
/// <see cref="ImpassableEscapeCells"/> further blocked cells; a goal in blocked cells moves to the nearest free cell
/// within <see cref="SnapCells"/> cells (by distance from the goal, then cell index), or there is no path. The
/// heuristic is the octile distance (cost 1 per cell), and ties in the open list go to the lower cell index, so equal
/// searches give equal paths. The raw path (the start, the centres of the cells between, the goal) is smoothed:
/// from each waypoint the walker goes straight to the last of the following raw points it can reach by an unbroken run
/// of clear grid rays (<see cref="RayClear"/>, allowing only cells no dearer than the dearest raw cell on the way, never
/// past a blocked cell, never across impassable cells). Buffers are reused between searches; one search object serves
/// grids of up to the size it was made for.
/// </summary>
public sealed class RoomGridSearch
{
    public const int SnapCells = 3, ImpassableEscapeCells = 3;

    private static readonly float ImpassableCost = NavCells.Cost(NavCellType.Impassable);
    private static readonly float Diagonal = MathF.Sqrt(2);

    private readonly float[] _cost;
    private readonly int[] _parent;
    private readonly int[] _seen;
    private readonly int[] _closed;
    private readonly sbyte[] _escape;
    private readonly PriorityQueue<int, (float, int)> _open = new();
    private readonly List<int> _cells = new();
    private readonly List<Vector2> _raw = new();
    private readonly List<float> _rawCost = new();
    private int _stamp;

    public RoomGridSearch(int maxCells)
    {
        _cost = new float[maxCells];
        _parent = new int[maxCells];
        _seen = new int[maxCells];
        _closed = new int[maxCells];
        _escape = new sbyte[maxCells];
    }

    /// <summary>Cells expanded by the last search (the budget's unit).</summary>
    public int Expanded { get; private set; }

    /// <summary>
    /// The path from <paramref name="from"/> to <paramref name="to"/> (Oni x, z) over <paramref name="grid"/>: smoothed
    /// waypoints into <paramref name="waypoints"/>, without <paramref name="from"/>, ending at the goal (or the free cell
    /// it moved to). Points outside the grid count from the nearest cell on its edge.
    /// </summary>
    public NavSearchStatus Find(NavGrid grid, Vector2 from, Vector2 to, CellBlocked? blocked, bool allowImpassable,
        List<Vector2> waypoints)
    {
        if (grid.Cells.Length > _cost.Length)
            throw new ArgumentException($"a grid of {grid.Cells.Length} cells for a search of {_cost.Length}", nameof(grid));
        waypoints.Clear();
        Expanded = 0;
        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_seen);
            Array.Clear(_closed);
            _stamp = 1;
        }
        int width = grid.Width;
        var start = Clamp(grid, from);
        var goal = Clamp(grid, to);
        bool Blocked(int x, int z) => !allowImpassable && grid[x, z] == NavCellType.Impassable || blocked?.Invoke(x, z) == true;
        float CostOf(int x, int z) => grid[x, z] == NavCellType.Impassable ? ImpassableCost : NavCells.Cost(grid[x, z]);

        bool snapped = Blocked(start.X, start.Z);
        var goalPoint = to;
        if (Blocked(goal.X, goal.Z))
        {
            if (Snap(grid, to, goal, Blocked) is not { } free) return NavSearchStatus.NoPath;
            goal = free;
            goalPoint = grid.CellCentre(free.X, free.Z);
            snapped = true;
        }

        int startIndex = start.Z * width + start.X, goalIndex = goal.Z * width + goal.X;
        _open.Clear();
        _cost[startIndex] = 0;
        _parent[startIndex] = -1;
        _escape[startIndex] = (sbyte)(Blocked(start.X, start.Z) ? 0 : -1);
        _seen[startIndex] = _stamp;
        _open.Enqueue(startIndex, (Heuristic(start, goal), startIndex));
        bool found = false;
        while (_open.TryDequeue(out int at, out _))
        {
            if (_closed[at] == _stamp) continue;
            _closed[at] = _stamp;
            Expanded++;
            if (at == goalIndex)
            {
                found = true;
                break;
            }
            int x = at % width, z = at / width;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = x + dx, nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= grid.Depth) continue;
                    int next = nz * width + nx;
                    if (_closed[next] == _stamp) continue;
                    bool diagonal = dx != 0 && dz != 0;
                    if (diagonal && (Blocked(nx, z) || Blocked(x, nz))) continue;
                    int escape = -1;
                    if (Blocked(nx, nz))
                    {
                        if (_escape[at] < 0 || _escape[at] >= ImpassableEscapeCells) continue;
                        escape = _escape[at] + 1;
                    }
                    float cost = _cost[at] + (diagonal ? Diagonal : 1) * CostOf(nx, nz);
                    if (_seen[next] == _stamp && cost >= _cost[next]) continue;
                    _seen[next] = _stamp;
                    _cost[next] = cost;
                    _parent[next] = at;
                    _escape[next] = (sbyte)escape;
                    _open.Enqueue(next, (cost + Heuristic(new GridCell(nx, nz), goal), next));
                }
        }
        if (!found) return NavSearchStatus.NoPath;

        // The raw path: the start, the centres of the cells between, the goal; with each point's cell cost.
        _cells.Clear();
        for (int c = goalIndex; c >= 0; c = _parent[c]) _cells.Add(c);
        _cells.Reverse();
        _raw.Clear();
        _rawCost.Clear();
        for (int i = 0; i < _cells.Count; i++)
        {
            int c = _cells[i];
            _raw.Add(i == 0 ? from : i == _cells.Count - 1 ? goalPoint : grid.CellCentre(c % width, c / width));
            _rawCost.Add(CostOf(c % width, c / width));
        }
        if (_raw.Count == 1) _raw.Add(goalPoint);
        if (_rawCost.Count == 1) _rawCost.Add(_rawCost[0]);
        Smooth(grid, blocked, waypoints);
        return snapped ? NavSearchStatus.Snapped : NavSearchStatus.Found;
    }

    /// <summary>From each waypoint, the last raw point reachable by an unbroken run of clear rays (see the class).</summary>
    private void Smooth(NavGrid grid, CellBlocked? blocked, List<Vector2> waypoints)
    {
        int last = _raw.Count - 1;
        int i = 0;
        while (i < last)
        {
            int j = i + 1;
            float dearest = MathF.Max(_rawCost[i], _rawCost[j]);
            while (j < last)
            {
                float next = MathF.Max(dearest, _rawCost[j + 1]);
                if (next >= ImpassableCost || !RayClear(grid, _raw[i], _raw[j + 1], next, blocked)) break;
                dearest = next;
                j++;
            }
            waypoints.Add(_raw[j]);
            i = j;
        }
    }

    /// <summary>The cell of a point (nearest centre), clamped onto the grid.</summary>
    private static GridCell Clamp(NavGrid grid, Vector2 point)
    {
        grid.TryCellAt(point, out int x, out int z);
        return new GridCell(Math.Clamp(x, 0, grid.Width - 1), Math.Clamp(z, 0, grid.Depth - 1));
    }

    /// <summary>The free cell within <see cref="SnapCells"/> of <paramref name="cell"/> nearest the point (then the lower index).</summary>
    private static GridCell? Snap(NavGrid grid, Vector2 point, GridCell cell, Func<int, int, bool> blocked)
    {
        GridCell? best = null;
        float bestDistance = float.MaxValue;
        for (int z = Math.Max(0, cell.Z - SnapCells); z <= Math.Min(grid.Depth - 1, cell.Z + SnapCells); z++)
            for (int x = Math.Max(0, cell.X - SnapCells); x <= Math.Min(grid.Width - 1, cell.X + SnapCells); x++)
            {
                if (blocked(x, z)) continue;
                float distance = Vector2.DistanceSquared(grid.CellCentre(x, z), point);
                if (distance < bestDistance) (best, bestDistance) = (new GridCell(x, z), distance);
            }
        return best;
    }

    /// <summary>The octile distance in cells (the cheapest possible cost).</summary>
    private static float Heuristic(GridCell a, GridCell b)
    {
        int dx = Math.Abs(a.X - b.X), dz = Math.Abs(a.Z - b.Z);
        return Math.Max(dx, dz) + (Diagonal - 1) * Math.Min(dx, dz);
    }

    /// <summary>
    /// Whether the straight segment a–b (Oni x, z) crosses only grid cells that are inside the grid, not vetoed and no
    /// dearer than <paramref name="maxCost"/>. The walk visits every cell the segment touches, stepping one axis at a time
    /// (at an exact corner it also visits a side cell), so it never slips between two diagonal neighbours: a cell only
    /// touched at a corner must not be vetoed or (unless <paramref name="maxCost"/> allows it) impassable, but its cost
    /// does not count.
    /// </summary>
    public static bool RayClear(NavGrid grid, Vector2 a, Vector2 b, float maxCost, CellBlocked? blocked)
    {
        var line = new GridLine(grid, a, b);
        while (line.Next(out int x, out int z, out float length))
        {
            if (x < 0 || z < 0 || x >= grid.Width || z >= grid.Depth || blocked?.Invoke(x, z) == true) return false;
            var type = grid[x, z];
            // A cell only touched at a corner costs nothing, but an impassable one still closes the gap.
            if (NavCells.Cost(type) > maxCost && (length > 1e-4f || type == NavCellType.Impassable)) return false;
        }
        return true;
    }

    /// <summary>
    /// The cost of walking the polyline over the grid: for every cell a segment crosses, the cell's cost × the length
    /// of the segment inside it, in cells (outside the grid: the impassable cost). A straight run over clear cells costs
    /// its length in cells.
    /// </summary>
    public static float PathCost(NavGrid grid, IReadOnlyList<Vector2> points)
    {
        float total = 0;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var line = new GridLine(grid, points[i], points[i + 1]);
            while (line.Next(out int x, out int z, out float length))
            {
                bool inside = x >= 0 && z >= 0 && x < grid.Width && z < grid.Depth;
                total += length * (inside ? NavCells.Cost(grid[x, z]) : ImpassableCost);
            }
        }
        return total;
    }

    /// <summary>
    /// The cells a segment crosses, in order, with the length of the segment inside each (in cells); at an exact corner
    /// the walk visits the cell along X first (with no length), then goes on along Z.
    /// </summary>
    private struct GridLine
    {
        private readonly Vector2 _direction;
        private readonly int _stepX, _stepZ;
        private readonly float _deltaX, _deltaZ, _length;
        private float _nextX, _nextZ, _at;
        private int _x, _z;
        private bool _done;

        public GridLine(NavGrid grid, Vector2 a, Vector2 b)
        {
            // Grid space: cell (x, z) spans [x − ½, x + ½) around its centre; shift by ½ so cells are [x, x + 1).
            var u = (a - grid.Origin) / grid.CellSize + new Vector2(0.5f);
            var v = (b - grid.Origin) / grid.CellSize + new Vector2(0.5f);
            _direction = v - u;
            _length = _direction.Length();
            _x = (int)MathF.Floor(u.X);
            _z = (int)MathF.Floor(u.Y);
            _stepX = Math.Sign(_direction.X);
            _stepZ = Math.Sign(_direction.Y);
            // Parameters along the segment (0–1) of the next X and Z cell boundaries, and the parameter step per cell.
            _deltaX = _stepX == 0 ? float.MaxValue : 1 / MathF.Abs(_direction.X);
            _deltaZ = _stepZ == 0 ? float.MaxValue : 1 / MathF.Abs(_direction.Y);
            _nextX = _stepX == 0 ? float.MaxValue : ((_stepX > 0 ? MathF.Floor(u.X) + 1 - u.X : u.X - MathF.Floor(u.X)) * _deltaX);
            _nextZ = _stepZ == 0 ? float.MaxValue : ((_stepZ > 0 ? MathF.Floor(u.Y) + 1 - u.Y : u.Y - MathF.Floor(u.Y)) * _deltaZ);
            _at = 0;
            _done = false;
        }

        public bool Next(out int x, out int z, out float length)
        {
            x = _x;
            z = _z;
            length = 0;
            if (_done) return false;
            float leave = MathF.Min(1, MathF.Min(_nextX, _nextZ));
            length = (leave - _at) * _length;
            if (leave >= 1)
            {
                _done = true;
                return true;
            }
            _at = leave;
            if (_nextX <= _nextZ)
            {
                _x += _stepX;
                _nextX += _deltaX;
            }
            else
            {
                _z += _stepZ;
                _nextZ += _deltaZ;
            }
            return true;
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~RoomGridSearchTests"`
Expected: PASS: 12 passed.

Run: `dotnet test --filter "FullyQualifiedName~NavRealDataTests"` (with the data)
Expected: PASS: 8 passed, the numbers above on both sets.

- [ ] **Step 5: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1410 passed and 223 skipped without the data; 1633 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 6: Commit**

```bash
git add src/OniNextgen.Simulation/Nav/RoomGridSearch.cs \
  tests/OniNextgen.Formats.Tests/Simulation/RoomGridSearchTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs
git commit -m "Task 2: Searching one room's grid" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 3: Routes across rooms and path distances

The two-level planner: a graph search with the movement door rules from the start's room to the goal's, lazily refined
per room by Task 2 (with the impassable retry); bounded path distances; and one bounded sound search per noise with the
sound door rules. Pure functions over the graph and an overlay interface; no world yet.

Measured and ruled while building this task:
- The graph search runs over (room, entry connection) states (exact; the original searched rooms and re-opened them
  [L]): start → a connection's midpoint straight, room crossings by `CrossingCost`, last connection → goal straight;
  heuristic the straight distance to the goal; ties by connection index; it never steps back into the room just left
  [L]. Crossings for walking are `NavGraph.Crossing` with the inset radius + 1 (3 without a character).
- Door rules are static helpers the overlays share: `NavPlanner.DoorLets` (no door, or not jammed and unlocked, or
  locked OneWay with the connection coming from its open side, judged from the source room's box centre, as the
  original stores the side per connection [L]; Manual doors count like any door) and `NavPlanner.SoundThrough` (an
  open or moving-but-passable door passes at 1; a closed one only the class's types, at `AiSoundDistanceFactor`).
  `StaticNavOverlay` takes an optional graph and reads its doors live (interface amended).
- Sound muffling multiplies everything **beyond** the door's connection midpoint, cumulatively [L] (a gunshot 6 units
  before a closed door and 8 beyond it is 6 + 2 × 8 = 22 away), not the whole path as the 5b-1 interim rule did.
- A goal is moved down onto its room's floor (`NavGraph.FloorAt`), so a mid-air goal routes to the floor below it.
- `NavPlanner.Expanded` (graph states of the last search) and `NavPlanner.RefineExpanded` (grid cells of the last
  `Refine`, both tries) are added for the budget (Task 4) and the measurements; `NavSoundField.Expanded` likewise.
- Real data (both sets): every leg of the job and `ai2_dopath` paths of levels 1–2 with every door open has a route
  whose every room has a grid path (L1 37 legs, 15 crossing rooms; L2 46, 23; route / straight median 1.00, max 6.47 and
  7.21); the 5a unstick legs all route (level 1 `Alarm_Bay4_Striker_1` #3 2 rooms, `Alarm_Bay4_Striker_2` #1 3 rooms and
  #3; level 2 `partner_1` #1 2 rooms, #2 6 rooms 541 long for 423 straight, `partner_2` #2 3 rooms) — they were wall
  slides inside rooms, which the grid paths now walk round; flag 46 → 47 (the ai-check pursuit) goes through door 16
  (2 rooms, 129 units); with the level's placed locks, door 16 locked leaves no route (and no path distance), unlocked
  restores the same legs; level 3 room 0 → room 56 (2,485 straight): 11 rooms, 3,138 long, 72 of 691 graph states, its
  refinement 40,035 grid cells in all (spread over the rooms walked, Task 4's budget).

**Files:**
- Create: `src/OniNextgen.Simulation/Nav/NavPlanner.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/NavPlannerTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`, `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs` (`Door` gains `yaw`)

**Interfaces:**
- Consumes: Tasks 1–2; `DoorState` (`Jammed`, `Locked`, `Closed`, internal `Normal`, `Door.Object.Flags/Position`, `Door.Class`), `DoorClass` (`Passes`, `AiSoundDistanceFactor`), `AiSoundType`, `Fighter.Controller.Shape.Radius`, `LevelWorld.Scripts.Execute` (tests).
- Produces:
  - `interface INavOverlay { bool MayCross(int connection, Fighter? who); bool SoundPasses(int connection, AiSoundType type, out float factor); CellBlocked? BlockedFor(int room, Fighter? who); int Version { get; } }`; `sealed class StaticNavOverlay(NavGraph? graph = null) : INavOverlay` (no graph: all open; with one: its doors live; no cells blocked; version 0).
  - `enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath }`; `readonly record struct NavLeg(int Room, int Exit, Vector3 Crossing)`; `sealed record NavRoute(IReadOnlyList<NavLeg> Legs, Vector3 Goal, float Length, int Version)`; `readonly record struct NavPlan(NavRoute? Route, NavFailure Failure)`.
  - `sealed class NavSoundField` — `int Expanded`; `float? DistanceTo(Vector3 point, int room)`.
  - `sealed class NavPlanner` — `const float DefaultInset = 3f`; `NavPlanner(NavGraph graph, NavLocator locator, INavOverlay overlay)`; `int Expanded`; `int RefineExpanded`; `static bool DoorLets(NavGraph graph, int connection)`; `static bool SoundThrough(NavGraph graph, int connection, AiSoundType type, out float factor)`; `NavPlan Plan(Vector3 from, Vector3 to, Fighter? who, int fromHint = -1)`; `NavSearchStatus Refine(NavRoute route, int leg, Vector3 from, Fighter? who, RoomGridSearch search, List<Vector2> waypoints)`; `float? PathDistance(Vector3 from, Vector3 to, float limit, Fighter? who)`; `NavSoundField SoundField(Vector3 from, float limit, AiSoundType type)`.
  - Test support: `NavWorlds.Door(int id, Vector3 at, DoorFlags flags = 0, float yaw = 0)`.

Shell setup as in Task 1.

- [ ] **Step 1: Doors that face along x in the test support**

In `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`, replace:
```csharp
    /// <summary>Door <paramref name="id"/> (object 7000 + id) at <paramref name="at"/> facing +Z, activation radius 30, its panel 15 above.</summary>
    public static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0)
    {
        var obj = new DoorObject((uint)(7000 + id), at, Vector3.Zero, "test_door", id, 0, flags,
            at + new Vector3(0, 16.5f, 0), 900, "", "", Array.Empty<ObjectEvent>());
```
with:
```csharp
    /// <summary>
    /// Door <paramref name="id"/> (object 7000 + id) at <paramref name="at"/> facing +Z turned by <paramref name="yaw"/>
    /// degrees about Y, activation radius 30, its panel 15 above.
    /// </summary>
    public static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0, float yaw = 0)
    {
        var obj = new DoorObject((uint)(7000 + id), at, new Vector3(0, yaw, 0), "test_door", id, 0, flags,
            at + new Vector3(0, 16.5f, 0), 900, "", "", Array.Empty<ObjectEvent>());
```

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/NavPlannerTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav, the two-level planner: routes over the room graph with the door rules, lazy refinement, path and sound distances.</summary>
public class NavPlannerTests
{
    /// <summary>
    /// Three rooms in a row, 4-unit cells: room 0 (x −2..8), a ghost seam at x 8 (z −2..6), room 1 (x 8..20), a door frame at
    /// x 20 (z −2..10, midpoint (20, 0, 4)), room 2 (x 20..30).
    /// </summary>
    private static LevelNavigation Row() => NavWorlds.FromMap(4,
        "..|..D..",
        "..|..D..",
        "..=..D..");

    private static readonly Vector3 DoorAt = new(20, 0, 4);

    private static NavPlanner Planner(LevelNavigation nav, IReadOnlyList<DoorState>? doors = null)
    {
        var graph = NavGraph.Build(nav, doors ?? Array.Empty<DoorState>());
        return new NavPlanner(graph, new NavLocator(graph), new StaticNavOverlay(graph));
    }

    private static NavRoute Route(NavPlanner planner, Vector3 from, Vector3 to)
    {
        var plan = planner.Plan(from, to, null);
        Assert.Equal(NavFailure.None, plan.Failure);
        return plan.Route!;
    }

    [Fact]
    public void Same_room_route_has_one_leg()
    {
        var route = Route(Planner(Row()), new Vector3(0, 0, 0), new Vector3(4, 0, 4));
        Assert.Equal(new[] { new NavLeg(0, -1, new Vector3(4, 0, 4)) }, route.Legs);
        Assert.Equal(new Vector3(4, 0, 4), route.Goal);
        Assert.Equal(MathF.Sqrt(32), route.Length, 4);
        Assert.Equal(0, route.Version);
    }

    [Fact]
    public void A_route_crosses_rooms_through_their_connections_in_order()
    {
        var nav = Row();
        var route = Route(Planner(nav), new Vector3(0, 0, 0), new Vector3(28, 0, 4));
        Assert.Equal(new[] { 0, 1, 2 }, route.Legs.Select(l => l.Room));
        Assert.Equal((0, 1), (nav.Connections[route.Legs[0].Exit].From, nav.Connections[route.Legs[0].Exit].To));
        Assert.Equal((1, 2), (nav.Connections[route.Legs[1].Exit].From, nav.Connections[route.Legs[1].Exit].To));
        Assert.Equal(-1, route.Legs[2].Exit);
        Assert.Equal(8, route.Legs[0].Crossing.X, 4);
        Assert.Equal(20, route.Legs[1].Crossing.X, 4);
        // Crossings lie on the edges, the inset (3) inside their ends.
        Assert.InRange(route.Legs[0].Crossing.Z, 1, 3);
        Assert.InRange(route.Legs[1].Crossing.Z, 1, 7);
        float walked = Vector3.Distance(Vector3.Zero, route.Legs[0].Crossing) + Vector3.Distance(route.Legs[0].Crossing, route.Legs[1].Crossing)
                       + Vector3.Distance(route.Legs[1].Crossing, route.Goal);
        Assert.Equal(walked, route.Length, 4);
    }

    [Fact]
    public void The_cheaper_of_two_doorways_is_taken()
    {
        var nav = NavWorlds.FromMap(4,
            "....|....",
            "....=....",
            "....=....",
            "....=....",
            "....|....");
        var planner = Planner(nav);
        var top = Route(planner, new Vector3(0, 0, 0), new Vector3(32, 0, 0));
        Assert.Equal(0, nav.Connections[top.Legs[0].Exit].Midpoint.Z);
        var bottom = Route(planner, new Vector3(0, 0, 16), new Vector3(32, 0, 16));
        Assert.Equal(16, nav.Connections[bottom.Legs[0].Exit].Midpoint.Z);
    }

    [Fact]
    public void A_locked_door_is_no_edge_and_a_closed_unlocked_one_is()
    {
        var locked = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt, DoorFlags.InitialLocked)));
        Assert.Equal(NavFailure.NoRoute, locked.Plan(new Vector3(0, 0, 0), new Vector3(28, 0, 4), null).Failure);
        Assert.Null(locked.PathDistance(new Vector3(0, 0, 0), new Vector3(28, 0, 4), 1000, null));
        Assert.NotNull(locked.PathDistance(new Vector3(0, 0, 0), new Vector3(14, 0, 4), 1000, null));

        var doors = NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt));
        Assert.Equal(DoorPhase.Closed, doors[0].Phase);
        Assert.Equal(3, Route(Planner(Row(), doors), new Vector3(0, 0, 0), new Vector3(28, 0, 4)).Legs.Count);
    }

    [Fact]
    public void A_locked_oneway_door_is_an_edge_only_towards_its_open_side()
    {
        // The door plane faces along x (turned 90°): rooms 1 and 2 lie on its two sides; Reverse swaps the open side.
        bool[] Ways(DoorFlags flags)
        {
            var planner = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt, DoorFlags.InitialLocked | DoorFlags.OneWay | flags, 90)));
            return new[]
            {
                planner.Plan(new Vector3(14, 0, 4), new Vector3(28, 0, 4), null).Failure == NavFailure.None,
                planner.Plan(new Vector3(28, 0, 4), new Vector3(14, 0, 4), null).Failure == NavFailure.None,
            };
        }
        var plain = Ways(0);
        var reversed = Ways(DoorFlags.Reverse);
        Assert.Single(plain, w => w);
        Assert.Equal(plain.Select(w => !w), reversed);
    }

    [Fact]
    public void A_jammed_door_is_no_edge()
    {
        var planner = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt, DoorFlags.Jammed)));
        Assert.Equal(NavFailure.NoRoute, planner.Plan(new Vector3(14, 0, 4), new Vector3(28, 0, 4), null).Failure);
    }

    [Fact]
    public void No_route_is_no_route_not_a_straight_line()
    {
        var planner = Planner(NavWorlds.FromMap(4, "..=..", "..=.."));
        var plan = planner.Plan(new Vector3(0, 0, 0), new Vector3(14, 0, 0), null);
        Assert.Equal((NavFailure.NoRoute, (NavRoute?)null), (plan.Failure, plan.Route));
        Assert.Null(planner.PathDistance(new Vector3(0, 0, 0), new Vector3(14, 0, 0), 1000, null));
    }

    [Fact]
    public void Start_or_goal_outside_every_room_fails_with_its_reason()
    {
        var planner = Planner(Row());
        Assert.Equal(NavFailure.StartOutside, planner.Plan(new Vector3(-50, 0, 0), new Vector3(28, 0, 4), null).Failure);
        Assert.Equal(NavFailure.GoalOutside, planner.Plan(new Vector3(0, 0, 0), new Vector3(28, 0, 60), null).Failure);
        var none = new NavPlanner(NavGraph.Empty, new NavLocator(NavGraph.Empty), new StaticNavOverlay());
        Assert.Equal(NavFailure.NoNavigation, none.Plan(Vector3.Zero, Vector3.One, null).Failure);
        Assert.Null(none.PathDistance(Vector3.Zero, Vector3.One, 1000, null));
    }

    [Fact]
    public void A_mid_air_goal_routes_to_the_floor_below_it()
    {
        var route = Route(Planner(Row()), new Vector3(0, 0, 0), new Vector3(28, 25, 4));
        Assert.Equal(2, route.Legs[^1].Room);
        Assert.Equal(new Vector3(28, 0, 4), route.Goal);
        Assert.Equal(route.Goal, route.Legs[^1].Crossing);
    }

    [Fact]
    public void Path_distance_is_at_least_the_straight_distance_and_bounded_by_the_limit()
    {
        var planner = Planner(Row());
        var from = new Vector3(0, 0, 0);
        var to = new Vector3(28, 0, 4);
        // Into the ghost edge's midpoint (8, 0, 2), across room 1 to the door frame's (20, 0, 4), on to the goal.
        float expected = Vector3.Distance(from, new Vector3(8, 0, 2)) + Vector3.Distance(new Vector3(8, 0, 2), DoorAt) + Vector3.Distance(DoorAt, to);
        Assert.Equal(expected, planner.PathDistance(from, to, 1000, null)!.Value, 4);
        Assert.True(expected >= Vector3.Distance(from, to));
        Assert.Null(planner.PathDistance(from, to, expected - 0.1f, null));
        Assert.Equal(4, planner.PathDistance(from, new Vector3(4, 0, 0), 10, null));
        Assert.Null(planner.PathDistance(from, new Vector3(4, 0, 0), 3, null));
    }

    [Fact]
    public void Sound_through_a_closed_door_passes_gunfire_only_at_double_length()
    {
        var planner = Planner(Row(), NavWorlds.DoorStates(NavWorlds.Door(1, DoorAt)));
        var noise = new Vector3(14, 0, 4);
        var hearer = new Vector3(28, 0, 4);
        // 6 up to the door frame's midpoint, then 8 beyond it, doubled.
        Assert.Equal(6 + 2 * 8, planner.SoundField(noise, 300, AiSoundType.Gunshot).DistanceTo(hearer, 2)!.Value, 4);
        Assert.Null(planner.SoundField(noise, 300, AiSoundType.Melee).DistanceTo(hearer, 2));
        Assert.Null(planner.SoundField(noise, 21, AiSoundType.Gunshot).DistanceTo(hearer, 2));
    }

    [Fact]
    public void Sound_through_an_open_door_or_a_frame_without_a_door_counts_plain_length()
    {
        var noise = new Vector3(14, 0, 4);
        var hearer = new Vector3(28, 0, 4);
        Assert.Equal(14, Planner(Row()).SoundField(noise, 300, AiSoundType.Melee).DistanceTo(hearer, 2)!.Value, 4);

        // Konoko stands at the origin, within the door's activation radius: it opens.
        var world = DoorTests.World(null, NavWorlds.Door(1, DoorAt));
        for (int i = 0; i < 60; i++) world.Step();
        Assert.False(world.Doors.All[0].Closed);
        var open = Planner(Row(), world.Doors.All);
        Assert.Equal(14, open.SoundField(noise, 300, AiSoundType.Melee).DistanceTo(hearer, 2)!.Value, 4);
    }

    [Fact]
    public void A_sound_field_answers_many_hearers_from_one_search()
    {
        var planner = Planner(Row());
        var noise = new Vector3(0, 0, 0);
        var field = planner.SoundField(noise, 1000, AiSoundType.Gunshot);
        int expanded = planner.Expanded;
        Assert.True(expanded > 0);
        Assert.Equal(expanded, field.Expanded);
        var hearers = new[] { (new Vector3(4, 0, 4), 0), (new Vector3(14, 0, 0), 1), (new Vector3(28, 0, 4), 2), (new Vector3(24, 0, 8), 2) };
        var heard = hearers.Select(h => field.DistanceTo(h.Item1, h.Item2)).ToList();
        foreach (var ((point, _), distance) in hearers.Zip(heard))
            Assert.Equal(planner.PathDistance(noise, point, 1000, null)!.Value, distance!.Value, 3);
        Assert.Null(field.DistanceTo(new Vector3(28, 0, 4), -1));
    }

    [Fact]
    public void Refining_a_room_without_a_grid_goes_straight()
    {
        var nav = Row();
        var rooms = nav.Rooms.ToArray();
        rooms[1] = rooms[1] with { Grid = null };
        var planner = Planner(new LevelNavigation(rooms, nav.Connections));
        var route = Route(planner, new Vector3(0, 0, 0), new Vector3(28, 0, 4));
        var waypoints = new List<Vector2>();
        var search = new RoomGridSearch(64);
        Assert.Equal(NavSearchStatus.Found, planner.Refine(route, 1, route.Legs[0].Crossing, null, search, waypoints));
        Assert.Equal(new[] { new Vector2(route.Legs[1].Crossing.X, route.Legs[1].Crossing.Z) }, waypoints);
        Assert.Equal(0, planner.RefineExpanded);
    }

    [Fact]
    public void Refining_crosses_impassable_designer_marks_only_when_nothing_else_works()
    {
        // The start's cell is walled in by impassable cells (a designer's no-go mark) on every side.
        var nav = NavWorlds.FromMap(4,
            "#######|..",
            "#.#....|..",
            "###....|..",
            "#######|..");
        var planner = Planner(nav);
        var route = Route(planner, new Vector3(4, 0, 4), new Vector3(36, 0, 4));
        var waypoints = new List<Vector2>();
        var search = new RoomGridSearch(nav.Rooms.Max(r => r.Grid!.Cells.Length));
        var status = planner.Refine(route, 0, new Vector3(4, 0, 4), null, search, waypoints);
        Assert.NotEqual(NavSearchStatus.NoPath, status);
        Assert.Equal(new Vector2(route.Legs[0].Crossing.X, route.Legs[0].Crossing.Z), waypoints[^1]);
        Assert.True(planner.RefineExpanded > search.Expanded);    // the first try failed and counts too
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`, replace the `World` helper:
```csharp
    /// <summary>The level without running its scripts, on a flat floor: its doors in play and its objects (dispose its Data).</summary>
    private static LevelWorld World(GameData data, int level)
    {
        var loaded = LevelDataLoader.Load(data, level, Armory.Load(data), new LevelDataOptions(Scripts: level <= 2));
        var floor = BoxCollisionWorld.Flat(loaded.Player!.Placement.Position.Y);
        return new LevelWorld(loaded, floor, floor, new LevelWorldOptions { Scripts = false });
    }
```
with (with `locks` the doors keep their placed locks; door 16 starts locked):
```csharp
    /// <summary>
    /// The level, not started, on a flat floor: its doors in play and its objects (dispose its Data). Without
    /// <paramref name="locks"/> every door starts unlocked (ruling "--no-scripts"); with it the doors keep their placed
    /// locks and jams.
    /// </summary>
    private static LevelWorld World(GameData data, int level, bool locks = false)
    {
        var loaded = LevelDataLoader.Load(data, level, Armory.Load(data), new LevelDataOptions(Scripts: level <= 2));
        var floor = BoxCollisionWorld.Flat(loaded.Player!.Placement.Position.Y);
        return new LevelWorld(loaded, floor, floor, new LevelWorldOptions { Scripts = locks });
    }
```
and insert before the lines `    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]` /
`    public void Every_other_level_builds_a_graph_or_reports_why()`:
```csharp
    /// <summary>Plans <paramref name="from"/> → <paramref name="to"/> and refines every leg in turn; the failure, the route and the grid cells expanded.</summary>
    private static (NavFailure Failure, NavRoute? Route, int Cells) Walk(NavPlanner planner, RoomGridSearch search, Vector3 from, Vector3 to)
    {
        var plan = planner.Plan(from, to, null);
        if (plan.Route is not { } route) return (plan.Failure, null, 0);
        var waypoints = new List<Vector2>();
        var at = from;
        int cells = 0;
        for (int leg = 0; leg < route.Legs.Count; leg++)
        {
            var status = planner.Refine(route, leg, at, null, search, waypoints);
            cells += planner.RefineExpanded;
            if (status == NavSearchStatus.NoPath) return (NavFailure.NoGridPath, route, cells);
            at = route.Legs[leg].Crossing;
        }
        return (NavFailure.None, route, cells);
    }

    private static (NavPlanner Planner, RoomGridSearch Search) PlannerFor(LevelNavigation nav, IReadOnlyList<DoorState>? doors = null)
    {
        var graph = NavGraph.Build(nav, doors ?? Array.Empty<DoorState>());
        return (new NavPlanner(graph, new NavLocator(graph), new StaticNavOverlay(doors is null ? null : graph)),
            new RoomGridSearch(nav.Rooms.Max(r => r.Grid?.Cells.Length ?? 0)));
    }

    /// <summary>
    /// Every leg (consecutive move points) of every job and <c>ai2_dopath</c> path of levels 1–2, every door open, has a
    /// route whose every room has a grid path.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_and_2_path_leg_has_a_route()
    {
        var oracle = new Dictionary<int, (int Legs, int Failed, int Crossing)> { [1] = (37, 0, 15), [2] = (46, 0, 23) };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in new[] { 1, 2 })
            {
                var world = World(data, level);
                using var loaded = world.Data;
                var (planner, search) = PlannerFor(world.Data.Level.Navigation);
                var points = MovePoints(world).ToList();
                int legs = 0, crossing = 0;
                var ratios = new List<float>();
                var failed = new List<string>();
                for (int i = 1; i < points.Count; i++)
                {
                    if (points[i].Path != points[i - 1].Path || Vector3.Distance(points[i - 1].At, points[i].At) < 1) continue;
                    legs++;
                    var (failure, route, _) = Walk(planner, search, points[i - 1].At, points[i].At);
                    if (failure != NavFailure.None)
                    {
                        failed.Add($"{points[i].Path} #{points[i].Index}: {failure}");
                        continue;
                    }
                    if (route!.Legs.Count > 1) crossing++;
                    ratios.Add(route.Length / Vector3.Distance(points[i - 1].At, points[i].At));
                }
                ratios.Sort();
                output.WriteLine($"{set} level {level}: {legs} legs, {failed.Count} without a route, {crossing} cross rooms; " +
                                 $"route / straight length: median {ratios[ratios.Count / 2]:0.00}, max {ratios[^1]:0.00}");
                foreach (var f in failed) output.WriteLine($"  {f}");
                Assert.Equal(oracle[level], (legs, failed.Count, crossing));
            }
        }
    }

    /// <summary>The leg into point <paramref name="index"/> of <paramref name="path"/>: from the previous move point, else from the character's placement.</summary>
    private static (Vector3 From, Vector3 To) Leg(LevelWorld world, string character, string path, int index)
    {
        var points = MovePoints(world).Where(p => p.Path == path).ToList();
        var to = points.Single(p => p.Index == index).At;
        var before = points.LastOrDefault(p => p.Index < index);
        return (before.Path is null ? world.Data.Placements.First(p => p.Name == character).Position : before.At, to);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_5a_unstick_legs_have_routes()
    {
        var legs = new (int Level, string Character, string Path, int Point)[]
        {
            (1, "Alarm_Bay4_Striker_1", "Alarm_Bay4_Striker_1", 3), (1, "Alarm_Bay4_Striker_2", "Alarm_Bay4_Striker_2", 1),
            (1, "Alarm_Bay4_Striker_2", "Alarm_Bay4_Striker_2", 3), (2, "partner_cop_1", "partner_1", 1),
            (2, "partner_cop_1", "partner_1", 2), (2, "partner_cop_2", "partner_2", 2),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var group in legs.GroupBy(l => l.Level))
            {
                var world = World(data, group.Key);
                using var loaded = world.Data;
                var (planner, search) = PlannerFor(world.Data.Level.Navigation, world.Doors.All);
                foreach (var (level, character, path, point) in group)
                {
                    var (from, to) = Leg(world, character, path, point);
                    var (failure, route, cells) = Walk(planner, search, from, to);
                    output.WriteLine($"{set} level {level} {character} {path} #{point}: {failure}, {route?.Legs.Count} rooms, " +
                                     $"length {route?.Length:0} (straight {Vector3.Distance(from, to):0}), {cells} cells expanded");
                    Assert.Equal(NavFailure.None, failure);
                }
                if (group.Key != 1) continue;
                // The ai-check's level 1 pursuit: from flag 46 to the dummy at flag 47, through door 16 unlocked.
                var flags = world.Data.Objects.Flags;
                var chase = Walk(planner, search, flags[46].Position, flags[47].Position);
                output.WriteLine($"{set} level 1 Bay1_Thug_1 pursuit: {chase.Failure}, {chase.Route?.Legs.Count} rooms, length {chase.Route?.Length:0}");
                Assert.Equal(NavFailure.None, chase.Failure);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_door_16_locked_cuts_the_route_and_unlocked_restores_it()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var world = World(data, 1, locks: true);
            using var loaded = world.Data;
            var graph = NavGraph.Build(world.Data.Level.Navigation, world.Doors.All);
            var planner = new NavPlanner(graph, new NavLocator(graph), new StaticNavOverlay(graph));
            var door = world.Doors.WithId(16).Single();
            Assert.True(world.Scripts.Execute("door_unlock 16").Ok);
            var from = world.Data.Objects.Flags[46].Position;
            var to = world.Data.Objects.Flags[47].Position;
            Assert.Equal(2, graph.ConnectionsOf(door).Count);

            var open = planner.Plan(from, to, null);
            Assert.Contains(open.Route!.Legs, l => l.Exit >= 0 && graph.DoorOn(l.Exit) == door);
            Assert.True(world.Scripts.Execute("door_lock 16").Ok);
            Assert.True(door.Locked);
            var locked = planner.Plan(from, to, null);
            var lockedDistance = planner.PathDistance(from, to, 10_000, null);
            Assert.True(world.Scripts.Execute("door_unlock 16").Ok);
            var again = planner.Plan(from, to, null);
            output.WriteLine($"{set}: door 16 ({door.Door.Object.Flags}) open: {open.Route.Legs.Count} rooms, length {open.Route.Length:0}; " +
                             $"locked: {locked.Failure}; unlocked again: {again.Route?.Legs.Count} rooms");
            Assert.Equal(NavFailure.NoRoute, locked.Failure);
            Assert.Null(lockedDistance);
            Assert.Equal(open.Route.Legs, again.Route!.Legs);
        }
    }

    /// <summary>The clear cell centre nearest the room's box centre, on the room's floor.</summary>
    private static Vector3 MiddleClear(NavRoom room)
    {
        var grid = room.Grid!;
        var centre = new Vector2((room.Min.X + room.Max.X) / 2, (room.Min.Z + room.Max.Z) / 2);
        var best = Enumerable.Range(0, grid.Cells.Length).Where(i => grid.Cells[i] == NavCellType.Clear)
            .Select(i => grid.CellCentre(i % grid.Width, i / grid.Width)).MinBy(c => Vector2.DistanceSquared(c, centre));
        return new Vector3(best.X, NavGraph.FloorAt(room, best), best.Y);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_level_3_cross_level_route_costs_one_graph_search()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var nav = Navigation(data, 3);
            var (planner, search) = PlannerFor(nav);
            // From the first clear cell of the first room to the farthest room's last clear cell.
            var first = nav.Rooms.First(r => r.Grid is not null && !r.IsStairs);
            var from = MiddleClear(first);
            var far = nav.Rooms.Where(r => r.Grid is not null && !r.IsStairs && r.Grid.Cells.Contains(NavCellType.Clear))
                .MaxBy(r => Vector3.Distance((r.Min + r.Max) / 2, from))!;
            var to = MiddleClear(far);
            var (failure, route, cells) = Walk(planner, search, from, to);
            planner.Plan(from, to, null);
            output.WriteLine($"{set} level 3 room {first.Index} -> room {far.Index}: {failure}, {route?.Legs.Count} rooms, length {route?.Length:0} " +
                             $"(straight {Vector3.Distance(from, to):0}); graph search {planner.Expanded} of {nav.Connections.Count} connections, " +
                             $"refinement {cells} cells");
            Assert.Equal(NavFailure.None, failure);
            Assert.InRange(planner.Expanded, 1, nav.Connections.Count);
            Assert.Equal((first.Index, far.Index, 11, 72, 40_035), (first.Index, far.Index, route!.Legs.Count, planner.Expanded, cells));
        }
    }
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavPlannerTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'NavPlanner' could not be found` (and
`StaticNavOverlay`, `NavRoute`, `NavFailure`, …).

- [ ] **Step 4: The planner**

Create `src/OniNextgen.Simulation/Nav/NavPlanner.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What the planner asks of the world's dynamic state (ruling "Dynamic overlay"): whether a character may cross a
/// connection, whether and how muffled a noise passes one, which cells of a room are blocked for a character, and a
/// version that changes with any of it.
/// </summary>
public interface INavOverlay
{
    bool MayCross(int connection, Fighter? who);
    bool SoundPasses(int connection, AiSoundType type, out float factor);
    CellBlocked? BlockedFor(int room, Fighter? who);
    int Version { get; }
}

/// <summary>
/// An overlay without characters or pieces. Without a graph every connection is open; with one, the doors on it are
/// read live by <see cref="NavPlanner.DoorLets"/> and <see cref="NavPlanner.SoundThrough"/> (tests, and a world before
/// its navigation system).
/// </summary>
public sealed class StaticNavOverlay(NavGraph? graph = null) : INavOverlay
{
    public bool MayCross(int connection, Fighter? who) => graph is null || NavPlanner.DoorLets(graph, connection);

    public bool SoundPasses(int connection, AiSoundType type, out float factor)
    {
        factor = 1;
        return graph is null || NavPlanner.SoundThrough(graph, connection, type, out factor);
    }

    public CellBlocked? BlockedFor(int room, Fighter? who) => null;
    public int Version => 0;
}

/// <summary>Why a plan failed.</summary>
public enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath }

/// <summary>
/// One room of a route: walk through <see cref="Room"/> to <see cref="Crossing"/> on connection <see cref="Exit"/>'s floor
/// edge (−1: the goal's room, <see cref="Crossing"/> is the goal).
/// </summary>
public readonly record struct NavLeg(int Room, int Exit, Vector3 Crossing);

/// <summary>A route over the room graph: its legs in order, the goal (on its room's floor), the straight length along the crossings, the overlay version it was planned at.</summary>
public sealed record NavRoute(IReadOnlyList<NavLeg> Legs, Vector3 Goal, float Length, int Version);

/// <summary>A route, or why there is none.</summary>
public readonly record struct NavPlan(NavRoute? Route, NavFailure Failure);

/// <summary>
/// The room-graph distances from one noise (R-Hearing's path part, ruling "Hearing by path"), searched once and asked by
/// every hearer: <see cref="DistanceTo"/> is null beyond the search's limit or without a way.
/// </summary>
public sealed class NavSoundField
{
    internal static readonly NavSoundField None = new(null, Vector3.Zero, -1, float.PositiveInfinity, Array.Empty<float>(), Array.Empty<float>(), 0);

    private readonly NavGraph? _graph;
    private readonly Vector3 _from;
    private readonly int _room;
    private readonly float _limit;
    private readonly float[] _cost, _factor;

    internal NavSoundField(NavGraph? graph, Vector3 from, int room, float limit, float[] cost, float[] factor, int expanded)
    {
        _graph = graph;
        _from = from;
        _room = room;
        _limit = limit;
        _cost = cost;
        _factor = factor;
        Expanded = expanded;
    }

    /// <summary>Connections settled by the search.</summary>
    public int Expanded { get; }

    /// <summary>The path distance from the noise to <paramref name="point"/> in <paramref name="room"/> (its located room).</summary>
    public float? DistanceTo(Vector3 point, int room)
    {
        if (_graph is null || _room < 0 || room < 0) return null;
        float best = room == _room ? Vector3.Distance(_from, point) : float.PositiveInfinity;
        var connections = _graph.Connections;
        for (int c = 0; c < _cost.Length; c++)
        {
            if (connections[c].To != room || float.IsPositiveInfinity(_cost[c])) continue;
            best = MathF.Min(best, _cost[c] + _factor[c] * Vector3.Distance(connections[c].Midpoint, point));
        }
        return best <= _limit ? best : null;
    }
}

/// <summary>
/// The two-level planner (R-Nav; ai.md §5 "Algorithm"; rulings "Graph", "Doors on the graph", "In-room search"). A
/// route is a graph search over (room, entry connection) states: from the start point to a connection's floor-edge
/// midpoint costs the straight distance, crossing a room from one connection to the next costs
/// <see cref="NavGraph.CrossingCost"/>, and from the last connection to the goal the straight distance; the heuristic is
/// the straight distance to the goal; equal priorities go to the lower connection index; a connection the overlay
/// refuses is no edge, and going back into the room just left is never tried [L]. The legs' walking
/// crossings are <see cref="NavGraph.Crossing"/> between the previous point and the next connection's midpoint (or the
/// goal), kept the character's radius + 1 inside the edge. Rooms are refined lazily (<see cref="Refine"/>: one grid
/// search per room actually walked, retried once with impassable cells allowed). Path distances use the same costs,
/// bounded by a limit; sound paths through a closed door are allowed only for the types its class lets through and
/// multiply everything beyond the door's connection (not the way up to it) by the class's distance factor [L].
/// </summary>
public sealed class NavPlanner
{
    /// <summary>The crossing inset without a character (Oni units).</summary>
    public const float DefaultInset = 3f;

    private readonly NavGraph _graph;
    private readonly NavLocator _locator;
    private readonly INavOverlay _overlay;
    private readonly float[] _cost;
    private readonly int[] _parent;
    private readonly int[] _seen;
    private readonly int[] _closed;
    private readonly float[] _factor;
    private readonly PriorityQueue<int, (float, int)> _open = new();
    private int _stamp;

    public NavPlanner(NavGraph graph, NavLocator locator, INavOverlay overlay)
    {
        _graph = graph;
        _locator = locator;
        _overlay = overlay;
        int n = graph.Connections.Count + 1;
        _cost = new float[n];
        _parent = new int[n];
        _seen = new int[n];
        _closed = new int[n];
        _factor = new float[n];
    }

    /// <summary>Graph states (connections) expanded by the last plan, path distance or sound field.</summary>
    public int Expanded { get; private set; }

    /// <summary>Grid cells expanded by the last <see cref="Refine"/>, both tries together (the budget's unit).</summary>
    public int RefineExpanded { get; private set; }

    /// <summary>
    /// [L] Whether a route may cross the connection: no door on it, or a door that is not jammed and either unlocked or
    /// locked OneWay with the connection coming from its open side (the side of the connection's source room centre).
    /// Manual doors count like any other: an AI opens them by walking up (ai.md §5 "Manual doors and AIs").
    /// </summary>
    public static bool DoorLets(NavGraph graph, int connection)
    {
        if (graph.DoorOn(connection) is not { } door) return true;
        if (door.Jammed) return false;
        if (!door.Locked) return true;
        var flags = door.Door.Object.Flags;
        if ((flags & DoorFlags.OneWay) == 0) return false;
        var room = graph.Rooms[graph.Connections[connection].From];
        bool front = Vector3.Dot(door.Normal, (room.Min + room.Max) / 2 - door.Door.Object.Position) > 0;
        return (flags & DoorFlags.Reverse) != 0 ? !front : front;
    }

    /// <summary>
    /// [L] Whether a noise of <paramref name="type"/> passes the connection, and the factor on its length from there on:
    /// no door or a door that is not closed (<see cref="DoorState.Closed"/>) passes at 1; a closed door only the types its
    /// class lets through, at <see cref="DoorClass.AiSoundDistanceFactor"/>; a closed door without a class passes nothing.
    /// </summary>
    public static bool SoundThrough(NavGraph graph, int connection, AiSoundType type, out float factor)
    {
        factor = 1;
        if (graph.DoorOn(connection) is not { Closed: true } door) return true;
        if (door.Door.Class is not { } doorClass || !doorClass.Passes(type) || doorClass.AiSoundDistanceFactor is not { } f) return false;
        factor = f;
        return true;
    }

    /// <summary>The route from <paramref name="from"/> to <paramref name="to"/> for <paramref name="who"/>: rooms and crossings only.</summary>
    public NavPlan Plan(Vector3 from, Vector3 to, Fighter? who, int fromHint = -1)
    {
        Expanded = 0;
        if (_graph.IsEmpty) return new NavPlan(null, NavFailure.NoNavigation);
        int start = _locator.RoomAt(from, fromHint);
        if (start < 0) return new NavPlan(null, NavFailure.StartOutside);
        int goalRoom = _locator.RoomAt(to);
        if (goalRoom < 0) return new NavPlan(null, NavFailure.GoalOutside);
        var goal = to with { Y = NavGraph.FloorAt(_graph.Rooms[goalRoom], new Vector2(to.X, to.Z)) };
        if (start == goalRoom)
            return new NavPlan(new NavRoute(new[] { new NavLeg(start, -1, goal) }, goal, Vector3.Distance(from, goal), _overlay.Version),
                NavFailure.None);

        int last = Search(from, start, goal, goalRoom, float.PositiveInfinity, c => _overlay.MayCross(c, who), null);
        if (last < 0) return new NavPlan(null, NavFailure.NoRoute);
        var chain = new List<int>();
        for (int c = last; c >= 0; c = _parent[c]) chain.Add(c);
        chain.Reverse();

        float inset = who is null ? DefaultInset : who.Controller.Shape.Radius + 1;
        var legs = new List<NavLeg>(chain.Count + 1);
        var at = from;
        float length = 0;
        for (int i = 0; i < chain.Count; i++)
        {
            var connection = _graph.Connections[chain[i]];
            var next = i + 1 < chain.Count ? _graph.Connections[chain[i + 1]].Midpoint : goal;
            var crossing = NavGraph.Crossing(connection, at, next, inset);
            legs.Add(new NavLeg(connection.From, chain[i], crossing));
            length += Vector3.Distance(at, crossing);
            at = crossing;
        }
        legs.Add(new NavLeg(goalRoom, -1, goal));
        length += Vector3.Distance(at, goal);
        return new NavPlan(new NavRoute(legs, goal, length, _overlay.Version), NavFailure.None);
    }

    /// <summary>
    /// The grid path through leg <paramref name="leg"/>'s room from <paramref name="from"/> to the leg's crossing into
    /// <paramref name="waypoints"/> (Oni x, z): the overlay's blocked cells vetoed, retried once with impassable cells
    /// allowed; a room without a grid is crossed straight.
    /// </summary>
    public NavSearchStatus Refine(NavRoute route, int leg, Vector3 from, Fighter? who, RoomGridSearch search, List<Vector2> waypoints)
    {
        var target = route.Legs[leg].Crossing;
        var to = new Vector2(target.X, target.Z);
        if (_graph.Rooms[route.Legs[leg].Room].Grid is not { } grid)
        {
            waypoints.Clear();
            waypoints.Add(to);
            return NavSearchStatus.Found;
        }
        var blocked = _overlay.BlockedFor(route.Legs[leg].Room, who);
        var start = new Vector2(from.X, from.Z);
        var status = search.Find(grid, start, to, blocked, false, waypoints);
        RefineExpanded = search.Expanded;
        if (status != NavSearchStatus.NoPath) return status;
        status = search.Find(grid, start, to, blocked, true, waypoints);
        RefineExpanded += search.Expanded;
        return status;
    }

    /// <summary>The route length from <paramref name="from"/> to <paramref name="to"/> for <paramref name="who"/>; null without a route within <paramref name="limit"/>.</summary>
    public float? PathDistance(Vector3 from, Vector3 to, float limit, Fighter? who)
    {
        Expanded = 0;
        if (_graph.IsEmpty) return null;
        int start = _locator.RoomAt(from), goalRoom = _locator.RoomAt(to);
        if (start < 0 || goalRoom < 0) return null;
        if (start == goalRoom)
        {
            float straight = Vector3.Distance(from, to);
            return straight <= limit ? straight : null;
        }
        int last = Search(from, start, to, goalRoom, limit, c => _overlay.MayCross(c, who), null);
        if (last < 0) return null;
        float distance = _cost[_graph.Connections.Count];
        return distance <= limit ? distance : null;
    }

    /// <summary>The bounded sound distances from a noise at <paramref name="from"/> (one search for every hearer).</summary>
    public NavSoundField SoundField(Vector3 from, float limit, AiSoundType type)
    {
        Expanded = 0;
        if (_graph.IsEmpty) return NavSoundField.None;
        int start = _locator.RoomAt(from);
        if (start < 0) return new NavSoundField(_graph, from, -1, limit, Array.Empty<float>(), Array.Empty<float>(), 0);
        float Through(int c) => _overlay.SoundPasses(c, type, out float f) ? f : 0;
        Search(from, start, from, -1, limit, null, Through);
        int n = _graph.Connections.Count;
        var cost = new float[n];
        var factor = new float[n];
        for (int c = 0; c < n; c++)
        {
            bool reached = _seen[c] == _stamp && _cost[c] <= limit;
            cost[c] = reached ? _cost[c] : float.PositiveInfinity;
            factor[c] = reached ? _factor[c] : 1;
        }
        return new NavSoundField(_graph, from, start, limit, cost, factor, Expanded);
    }

    /// <summary>
    /// The graph search over connections. Movement passes <paramref name="mayCross"/>; sound passes
    /// <paramref name="soundFactor"/> (0: no way; otherwise the factor on this crossing and beyond). With a goal room it
    /// returns the last connection of the cheapest way (−1: none within <paramref name="limit"/>); without one
    /// (<paramref name="goalRoom"/> −1) it settles everything within the limit and returns −1.
    /// </summary>
    private int Search(Vector3 from, int start, Vector3 goal, int goalRoom, float limit, Func<int, bool>? mayCross,
        Func<int, float>? soundFactor)
    {
        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_seen);
            Array.Clear(_closed);
            _stamp = 1;
        }
        _open.Clear();
        var connections = _graph.Connections;
        int goalState = connections.Count;
        float Heuristic(Vector3 p) => goalRoom < 0 ? 0 : Vector3.Distance(p, goal);

        void Offer(int state, int parent, float cost, float factor, Vector3 at)
        {
            if (state != goalState && cost > limit) return;
            if (_seen[state] == _stamp && cost >= _cost[state]) return;
            _seen[state] = _stamp;
            _cost[state] = cost;
            _parent[state] = parent;
            _factor[state] = factor;
            float f = cost + (state == goalState ? 0 : factor * Heuristic(at));
            if (f > limit) return;
            _open.Enqueue(state, (f, state));
        }

        bool Allowed(int c, out float factor)
        {
            factor = 1;
            if (!_graph.IsNode(connections[c].To)) return false;
            if (soundFactor is not null)
            {
                factor = soundFactor(c);
                return factor > 0;
            }
            return mayCross is null || mayCross(c);
        }

        foreach (int c in _graph.Rooms[start].Connections)
        {
            if (!Allowed(c, out float f)) continue;
            Offer(c, -1, Vector3.Distance(from, connections[c].Midpoint), f, connections[c].Midpoint);
        }
        while (_open.TryDequeue(out int state, out _))
        {
            if (_closed[state] == _stamp) continue;
            _closed[state] = _stamp;
            if (state == goalState) return _parent[state];
            Expanded++;
            var connection = connections[state];
            float factor = _factor[state];
            if (connection.To == goalRoom)
                Offer(goalState, state, _cost[state] + factor * Vector3.Distance(connection.Midpoint, goal), factor, goal);
            foreach (int next in _graph.Rooms[connection.To].Connections)
            {
                if (connections[next].To == connection.From || _closed[next] == _stamp || !Allowed(next, out float f)) continue;
                Offer(next, state, _cost[state] + factor * _graph.CrossingCost(state, next), factor * f, connections[next].Midpoint);
            }
        }
        return -1;
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavPlannerTests"`
Expected: PASS: 15 passed.

Run: `dotnet test --filter "FullyQualifiedName~NavRealDataTests"` (with the data)
Expected: PASS: 12 passed, the numbers above on both sets.

- [ ] **Step 6: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1425 passed and 227 skipped without the data; 1652 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Simulation/Nav/NavPlanner.cs \
  tests/OniNextgen.Formats.Tests/Simulation/NavPlannerTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs
git commit -m "Task 3: Routes across rooms and path distances" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 4: The dynamic overlay and NavSystem

Bring navigation into the world: `NavSystem` (`LevelWorld.Nav`) builds the graph, locator and planner from the level,
keeps the overlay of doors, characters and switched pieces (20-tick refresh plus events), owns the expansion budget and
the request queue, and answers path distances. Nothing moves on it yet.

Measured and ruled while building this task (the Rulings, "Measured in Task 4" / "Amended in Task 4"; ai.md §5
"Dynamic overlay"):
- **Position:** `Add(Nav = new NavSystem(this))` right after `Doors` (it links the doors to connections at build and
  listens to their events); `ScriptCharacters` is created later, so `LevelWorld` calls `Nav.Watch(Characters)` right
  after adding it (deleted and revived characters drop their request, room hint and stamps). It steps in the Timer
  phase: budget reset, stale requests dropped, pieces polled, and on `Tick % 20 == 0` the refresh.
- **Doors:** `MayCross`/`SoundPasses` read the doors live (`NavPlanner.DoorLets`/`SoundThrough`); the version bumps
  **once per change** of what a route may cross (lock/unlock at once through `LockChanged`, a phase event re-checks too,
  a jam, which raises no event, at the next refresh), marking the rooms on both sides of the door's connections. Opening
  and closing change no route.
- **Characters:** stamped every refresh (radius + 2 around the feet, in the located room); a search for `who` skips
  the cells of everyone but `who`, its combat or pursuit target (`ScriptedBrain.Ai.CombatTarget ?? Ai.Focus`) and
  friends that were walking. Stamps **do not bump the version** (moving characters would re-plan every route every 20
  ticks; avoidance meets them, Task 6).
- **Pieces:** footprints only for triangles that **stand on the room's floor** (lowest point within 4 units of the
  floor, highest more than 4 above; the skeleton's "quads in the room" would have freed windows over sills: level 2's
  30 panes all touched a grid that way); cells closer than half a cell. The baked grids already carry them (level 1:
  102 of 103 cells impassable), so a solid piece changes nothing and a hidden or broken one frees its cells (cheapest
  other neighbour, clear without one). Measured (both sets): L1 4 of 19 groups (201, 2010, 2011, 2012), 0 of 18 panes,
  4 piece-room pairs, 103 cells (102 impassable in the data); L2 none; L3 1 of 5 groups (778), 6 of 102 panes, 10
  pairs, 105 cells (105); L4 0 of 3 groups, 2 of 50 panes, 6 pairs, 41 cells (41). Building a level's `NavSystem`
  takes 1–12 ms and 0.2–1.9 MB (notes, not asserted).
- **Interfaces amended:** `INavOverlay` gains `NavGrid? GridFor(int room) => null` (a default member, so
  `StaticNavOverlay` is unchanged) and `NavPlanner.Refine` searches `GridFor(room) ?? the data's grid` (and resets
  `RefineExpanded` for a grid-less room); `NavSystem.Release(Fighter who, int cells)` takes the cells to charge (the
  caller passes `Planner.RefineExpanded`); added `NavSystem.Search` (the shared `RoomGridSearch`), `RoomVersion(int
  room)` (the version of the last change that touched the room: a walker re-plans when a room of its route has a newer
  one than the route), `Queue`, `Footprints`, `StampMargin`, `FloorReach`, `Watch`, `WarnUnavailable(string who)` (the
  error policy's one warning per level, printed through `Log.Output` like the unstick lines, not a diagnostic, so
  synthetic levels without rooms stay warning-free). Queue rule: only the first waiting request is granted, a new
  request waits while older ones do, a request not asked again for a tick is dropped.
- **Test support:** `LevelWorlds.Data(…, LevelNavigation? navigation = null)`; `NavWorlds.World(nav, player, others,
  doors, pieces, flags, characters, main, options, doorHalfWidth)` (a started world over a map, its walls, doors and
  pieces) and `NavWorlds.Sides(Box)`.

**Files:**
- Create: `src/OniNextgen.Simulation/Nav/NavSystem.cs`
- Modify: `src/OniNextgen.Simulation/Nav/NavPlanner.cs` (`INavOverlay.GridFor`; `Refine` uses it), `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`Nav` after `Doors`, `Nav.Watch(Characters)`), `docs/formats/ai.md` (§5 "Dynamic overlay")
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/NavOverlayTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs` (`navigation`), `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs` (`World`, `Sides`)

**Interfaces:**
- Consumes: Tasks 1–3 (`NavGraph`, `NavLocator`, `NavPlanner` with `DoorLets`/`SoundThrough`/`RefineExpanded`, `RoomGridSearch`, `INavOverlay`, `NavWorlds`); `LevelWorld` (`Data.Level.Navigation`/`Pieces`/`Collision.Pieces`, `Doors` with `PhaseChanged`/`LockChanged`, `Pieces.Solid`, `Combat.Fighters`, `Characters` with `Removed`/`Revived`/`Of`, `Tick`, `Log.Output`), `Fighter` (`Collides`, `Ground`, `Team`, `Intent.Move.Moving`, `Controller.Shape.Radius`), `ScriptedBrain.Ai` (`CombatTarget`, `Focus.Character`), `Teams.Hostile`, `AiNoise`, `OniSpace.Scale`, `NavCells.Cost`.
- Produces:
  - `INavOverlay.GridFor(int room)` (default null; amended).
  - `sealed class NavSystem : ILevelSystem, INavOverlay` — `const int RefreshTicks = 20, ExpansionsPerTick = 6000`; `const float StampMargin = 2f, FloorReach = 4f`; `NavSystem(LevelWorld world)`; `NavGraph Graph`; `NavLocator Locator`; `NavPlanner Planner`; `RoomGridSearch Search`; `bool Available`; `int Version`; `int BudgetLeft`; `IReadOnlyList<int> ChangedRooms`; `int RoomVersion(int room)`; `IEnumerable<Fighter> Queue`; `IReadOnlyList<(int Room, GridCell Cell)> Stamped`; `IEnumerable<(PieceKey Piece, int Room, IReadOnlyList<int> Cells)> Footprints`; `bool TryReserve(Fighter who, int tick)`; `void Release(Fighter who, int cells)`; `int RoomOf(Fighter who)`; `float? PathDistance(Vector3 from, Vector3 to, float limit, Fighter? who)`; `NavSoundField SoundField(AiNoise noise, float limit)`; `void WarnUnavailable(string who)`; `internal void Watch(ScriptCharacters characters)`; the `INavOverlay` members (`MayCross`, `SoundPasses`, `BlockedFor`, `GridFor`, `Version`); `Hash` (version, budget, queue, hints, stamp count).
  - `LevelWorld.Nav`.
  - Test support: `LevelWorlds.Data(…, LevelNavigation? navigation = null)`; `NavWorlds.World(LevelNavigation nav, Vector3 player, IReadOnlyList<CharacterPlacement>? others = null, IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<(LevelPiece Piece, Box Box)>? pieces = null, IReadOnlyList<FlagObject>? flags = null, LevelCharacterData? characters = null, string main = "", LevelWorldOptions? options = null, float doorHalfWidth = 10)`; `NavWorlds.Sides(Box b)`.

Shell setup as in Task 1.

- [ ] **Step 1: Worlds with navigation in the test support**

In `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs`, replace:
```csharp
    /// <paramref name="combatProfiles"/> the CMBT profiles by id (default none).
    /// </summary>
    public static LevelData Data(string[]? scripts = null, IReadOnlyList<CharacterPlacement>? placements = null,
        LevelObjects? objects = null, LevelPieces? pieces = null, int number = 1, LevelCharacterData? characters = null,
        ShotCollision? shots = null, ParticleLibrary? particles = null, LevelCollision? collision = null, Armory? armory = null,
        SoundLibrary? sounds = null, GameSoundSources? gameSounds = null, GameText? text = null,
        IReadOnlyDictionary<string, FighterSetup>? setups = null, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null)
    {
```
with:
```csharp
    /// <paramref name="combatProfiles"/> the CMBT profiles by id (default none); <paramref name="navigation"/> the level's
    /// rooms and grids (default none).
    /// </summary>
    public static LevelData Data(string[]? scripts = null, IReadOnlyList<CharacterPlacement>? placements = null,
        LevelObjects? objects = null, LevelPieces? pieces = null, int number = 1, LevelCharacterData? characters = null,
        ShotCollision? shots = null, ParticleLibrary? particles = null, LevelCollision? collision = null, Armory? armory = null,
        SoundLibrary? sounds = null, GameSoundSources? gameSounds = null, GameText? text = null,
        IReadOnlyDictionary<string, FighterSetup>? setups = null, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null,
        LevelNavigation? navigation = null)
    {
```
and after the line `                ShotCollision = shots ?? ShotCollision.Empty, Collision = collision ?? LevelCollision.Empty,` insert:
```csharp
                Navigation = navigation ?? LevelNavigation.Empty,
```

In `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`, insert before the class's closing `}` (after `DoorStates`):
```csharp
    /// <summary>
    /// A started level world over <paramref name="nav"/>: the walls of <see cref="Walls"/>, the player
    /// (<see cref="LevelWorlds.Player"/>) at <paramref name="player"/>, the <paramref name="others"/> spawned by
    /// <c>main</c> before <paramref name="main"/> runs, <paramref name="doors"/> (each a panel 30 high and
    /// 2 × <paramref name="doorHalfWidth"/> wide across its doorway, as a box piece and as collision triangles) and
    /// <paramref name="pieces"/> (script groups or glass panes, each a box: a piece of the collision world and its four
    /// sides as collision triangles), with <paramref name="flags"/> and <paramref name="characters"/>' paths.
    /// </summary>
    public static LevelWorld World(LevelNavigation nav, Vector3 player, IReadOnlyList<CharacterPlacement>? others = null,
        IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<(LevelPiece Piece, Box Box)>? pieces = null,
        IReadOnlyList<FlagObject>? flags = null, LevelCharacterData? characters = null, string main = "",
        LevelWorldOptions? options = null, float doorHalfWidth = 10)
    {
        var box = Walls(nav, RoomHeight);
        var faces = new Dictionary<PieceKey, PieceFaces>();
        var levelPieces = new List<LevelPiece>();
        int quad = 0;
        foreach (var d in doors ?? Array.Empty<LevelDoor>())
        {
            var key = new PieceKey(PieceKind.Door, (int)d.Object.ObjectId);
            var at = d.Object.Position;
            bool alongX = MathF.Abs(MathF.Sin(d.Object.Rotation.Y * MathF.PI / 180)) < 0.5f;   // facing ±Z: the panel runs along x
            var half = alongX ? new Vector3(doorHalfWidth, 0, 0.5f) : new Vector3(0.5f, 0, doorHalfWidth);
            var panel = new Box(at - half, at + half + new Vector3(0, 30, 0));
            box.AddPiece(key, panel);
            faces[key] = new PieceFaces(Sides(panel), new string?[8]);
            levelPieces.Add(new LevelPiece(key, new[] { quad++ }, null, true));
        }
        foreach (var (piece, shape) in pieces ?? Array.Empty<(LevelPiece, Box)>())
        {
            box.AddPiece(piece.Key, shape);
            faces[piece.Key] = new PieceFaces(Sides(shape), new string?[8]);
            levelPieces.Add(piece);
        }
        string spawns = string.Concat((others ?? Array.Empty<CharacterPlacement>()).Select(o => $"ai2_spawn {o.Name}\n"));
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{spawns}{main}\n}}\n" },
            placements: new[] { LevelWorlds.Player() with { Position = player } }.Concat(others ?? Array.Empty<CharacterPlacement>()).ToList(),
            objects: LevelWorlds.Objects(doors: doors, flags: flags), pieces: new LevelPieces(levelPieces),
            collision: new LevelCollision(Array.Empty<Vector3>(), 0) { Pieces = faces }, characters: characters, navigation: nav);
        var world = LevelWorlds.World(data, options, box);
        world.Start();
        return world;
    }

    /// <summary>A box's four upright sides as triangles in engine metres (what the loader gives a piece's collision).</summary>
    public static Vector3[] Sides(Box b)
    {
        var (lo, hi) = (b.Min, b.Max);
        Vector3 C(float x, float y, float z) => new Vector3(x, y, z) * OniSpace.Scale;
        var corners = new[] { (lo.X, lo.Z), (hi.X, lo.Z), (hi.X, hi.Z), (lo.X, hi.Z) };
        var faces = new List<Vector3>();
        for (int i = 0; i < 4; i++)
        {
            var (x0, z0) = corners[i];
            var (x1, z1) = corners[(i + 1) % 4];
            faces.AddRange(new[] { C(x0, lo.Y, z0), C(x1, lo.Y, z1), C(x1, hi.Y, z1), C(x0, lo.Y, z0), C(x1, hi.Y, z1), C(x0, hi.Y, z0) });
        }
        return faces.ToArray();
    }
```

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/NavOverlayTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav in the world (rulings "Dynamic overlay", "Budget"): <see cref="NavSystem"/>'s overlay, budget and queue.</summary>
public class NavOverlayTests
{
    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x −2..48), a door frame at x 48 (z −2..18, midpoint (48, 0, 8)), room 1 (x 48..98).
    /// </summary>
    private static LevelNavigation TwoRooms() => NavWorlds.FromMap(4,
        "............D............",
        "............D............",
        "............D............",
        "............D............",
        "............D............");

    private static readonly Vector3 DoorAt = new(48, 0, 8);

    /// <summary>Door 1 in the frame (its panel across z), the player at (4, 0, 8), out of its reach; the others spawned.</summary>
    private static LevelWorld World(params CharacterPlacement[] others) =>
        NavWorlds.World(TwoRooms(), new Vector3(4, 0, 8), others, new[] { NavWorlds.Door(1, DoorAt, yaw: 90) });

    /// <summary>A not-initially-present character of Konoko's class at (x, 0, z), team Syndicate unless told.</summary>
    private static CharacterPlacement Guard(uint id, string name, float x, float z, CharacterTeam team = CharacterTeam.Syndicate) =>
        SpawnTests.Placement(id, name, team: team) with { Position = new Vector3(x, 0, z) };

    private static Fighter Of(LevelWorld world, string name) => world.Characters.Find(BslValue.Of(name))!.Fighter;

    private static void MoveTo(LevelWorld world, Fighter f, Vector3 at) =>
        f.Controller.Push(new Vector2(at.X - f.Position.X, at.Z - f.Position.Z), world.Combat.Level);

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Overlay_refreshes_every_20_ticks_and_at_once_on_a_door_change()
    {
        var world = World();
        var nav = world.Nav;
        int door = nav.Graph.ConnectionsOf(world.Doors.All[0])[0];
        world.Step();   // tick 0: the first refresh
        Assert.Equal(0, nav.Version);
        var stamped = nav.Stamped.ToList();
        Assert.NotEmpty(stamped);
        Assert.All(stamped, s => Assert.Equal(0, s.Room));

        // A lock is seen at once: the version bumps and both rooms of the door's connections change.
        world.Scripts.Execute("door_lock 1");
        Assert.Equal(1, nav.Version);
        Assert.Equal(new[] { 0, 1 }, nav.ChangedRooms.Order());
        Assert.Equal((1, 1), (nav.RoomVersion(0), nav.RoomVersion(1)));
        Assert.False(nav.MayCross(door, null));
        world.Scripts.Execute("door_lock 1");   // no change, no bump
        Assert.Equal(1, nav.Version);

        // A jam raises no event: it is seen at the next refresh (tick 20); so are the characters' new places.
        world.Scripts.Execute("door_unlock 1");
        Assert.Equal(2, nav.Version);
        world.Scripts.Execute("door_jam 1");
        MoveTo(world, world.Player!, new Vector3(20, 0, 8));
        Run(world, 19);   // ticks 1..19
        Assert.Equal((2, 20), (nav.Version, world.Tick));
        Assert.Equal(stamped, nav.Stamped);
        world.Step();   // tick 20
        Assert.Equal(3, nav.Version);
        Assert.Equal(new[] { 0, 1 }, nav.ChangedRooms.Order());
        Assert.False(nav.MayCross(door, null));
        Assert.NotEqual(stamped, nav.Stamped);
        Run(world, 20);   // tick 40: nothing changed
        Assert.Equal(3, nav.Version);
        Assert.Empty(nav.ChangedRooms);
    }

    [Fact]
    public void A_door_locked_on_the_route_replans_within_one_refresh()
    {
        var world = World();
        var nav = world.Nav;
        world.Step();
        var plan = nav.Planner.Plan(new Vector3(4, 0, 8), new Vector3(90, 0, 8), world.Player);
        Assert.Equal(NavFailure.None, plan.Failure);
        var route = plan.Route!;
        Assert.Equal(new[] { 0, 1 }, route.Legs.Select(l => l.Room));
        Assert.Same(world.Doors.All[0], nav.Graph.DoorOn(route.Legs[0].Exit));

        world.Scripts.Execute("door_lock 1");
        // The route's rooms changed after it was planned: its walker re-plans, and there is no way now.
        Assert.All(route.Legs, l => Assert.True(nav.RoomVersion(l.Room) > route.Version));
        Assert.Contains(route.Legs[0].Room, nav.ChangedRooms);
        Assert.Equal(NavFailure.NoRoute, nav.Planner.Plan(new Vector3(4, 0, 8), new Vector3(90, 0, 8), world.Player).Failure);
        Assert.Null(nav.PathDistance(new Vector3(4, 0, 8), new Vector3(90, 0, 8), 1000, world.Player));
        world.Scripts.Execute("door_unlock 1");
        Assert.Equal(NavFailure.None, nav.Planner.Plan(new Vector3(4, 0, 8), new Vector3(90, 0, 8), world.Player).Failure);
        Assert.Equal(2, nav.Version);
    }

    [Fact]
    public void Characters_stamp_cells_for_planning_but_not_their_own_or_their_target()
    {
        var world = World(Guard(2, "guard", 24, 0), Guard(3, "pal", 36, 16, CharacterTeam.TCTF));
        var nav = world.Nav;
        var player = world.Player!;
        var guard = Of(world, "guard");
        var pal = Of(world, "pal");
        world.Scripts.Execute("ai2_passive guard 1");
        world.Scripts.Execute("ai2_passive pal 1");
        world.Step();   // tick 0: everyone stands and stamps
        var grid = nav.Graph.Rooms[0].Grid!;
        bool Blocks(Fighter asker, Fighter at)
        {
            Assert.True(grid.TryCellAt(at.Ground, out int x, out int z));
            return nav.BlockedFor(0, asker)?.Invoke(x, z) == true;
        }
        Assert.True(Blocks(player, guard));
        Assert.True(Blocks(player, pal));
        Assert.False(Blocks(player, player));   // never its own
        Assert.True(Blocks(guard, player));
        Assert.False(Blocks(guard, guard));
        Assert.Null(nav.BlockedFor(1, player));   // nobody in room 1

        // The guard's target is not stamped for it.
        world.Scripts.Execute("ai2_passive guard 0");
        world.Scripts.Execute("ai2_attack guard 0");
        world.Step();
        Assert.Same(player, AiWorlds.Brain(world, "guard").Ai.CombatTarget);
        Assert.False(Blocks(guard, player));
        Assert.True(Blocks(guard, pal));

        // A friend that was walking at the refresh is not stamped for its friends (the player and pal are friends).
        world.Scripts.Execute("ai2_passive guard 1");
        world.PlayerBrain.Input = AiWorlds.Move(new Vector2(1, 0), walk: true);
        Run(world, (20 - world.Tick % 20) % 20 + 1);   // up to and through the next refresh, walking
        Assert.Equal(1, world.Tick % 20);
        Assert.True(player.Intent.Move.Moving);
        Assert.Equal(0, nav.RoomOf(player));
        Assert.False(Blocks(pal, player));
        Assert.True(Blocks(guard, pal));
    }

    /// <summary>Room 0 split by a wall of impassable cells at column 6 (x 22..26), drawn by a piece's box (x 23..25, z 0..16).</summary>
    private static (LevelWorld World, NavGrid Grid) Barrier(LevelPiece piece)
    {
        var nav = NavWorlds.FromMap(4,
            "......#......",
            "......#......",
            "......#......",
            "......#......",
            "......#......");
        var box = new Box(new Vector3(23, 0, 0), new Vector3(25, 30, 16));
        var world = NavWorlds.World(nav, new Vector3(4, 0, 8), pieces: new[] { (piece, box) });
        return (world, nav.Rooms[0].Grid!);
    }

    /// <summary>The cost of the grid path across the barrier (the planner's grid: the overlay's, else the data's).</summary>
    private static float Across(LevelWorld world, NavGrid data)
    {
        var grid = world.Nav.GridFor(0) ?? data;
        var waypoints = new List<Vector2>();
        Assert.NotEqual(NavSearchStatus.NoPath, world.Nav.Search.Find(grid, new Vector2(4, 8), new Vector2(44, 8), null, false, waypoints));
        return RoomGridSearch.PathCost(grid, waypoints.Prepend(new Vector2(4, 8)).ToList());
    }

    [Fact]
    public void A_hidden_group_frees_its_cells_and_a_shown_one_blocks_them()
    {
        var group = new PieceKey(PieceKind.Group, 7);
        var (world, grid) = Barrier(new LevelPiece(group, new[] { 100 }, 7, true));
        var nav = world.Nav;
        Assert.Equal((group, 0, 5), nav.Footprints.Select(f => (f.Piece, f.Room, f.Cells.Count)).Single());
        world.Step();
        Assert.Null(nav.GridFor(0));
        float around = Across(world, grid);
        Assert.True(around > 400, $"{around}");   // only round the wall's ends, through the danger cells beyond the room

        world.Scripts.Execute("env_show 7 0");
        world.Step();   // seen in the next Timer phase
        Assert.Equal((1, 1), (nav.Version, nav.RoomVersion(0)));
        var freed = nav.GridFor(0)!;
        Assert.All(Enumerable.Range(0, 5), z => Assert.Equal(NavCellType.Clear, freed[7, z + 1]));
        Assert.Equal(NavCellType.Impassable, grid[7, 1]);   // the data's grid is untouched
        Assert.Equal(10, Across(world, grid), 3);   // straight through: 10 clear cells

        world.Scripts.Execute("env_show 7 1");
        world.Step();
        Assert.Equal(2, nav.Version);
        Assert.Null(nav.GridFor(0));
        Assert.Equal(around, Across(world, grid));
    }

    [Fact]
    public void A_broken_glass_pane_frees_its_cells()
    {
        var pane = new PieceKey(PieceKind.Glass, 50);
        var (world, grid) = Barrier(new LevelPiece(pane, new[] { 50 }, null, true));
        var nav = world.Nav;
        world.Step();
        Assert.True(Across(world, grid) > 400);
        world.Scenery.Damage(pane, new Vector3(24, 10, 8), Vector3.UnitX);
        Assert.True(world.Scenery.IsBroken(pane));
        world.Step();
        Assert.Equal(1, nav.Version);
        Assert.Equal(10, Across(world, grid), 3);
    }

    [Fact]
    public void Budget_allows_one_search_past_the_limit_and_queues_the_rest_in_tick_then_id_order()
    {
        var world = World(Guard(2, "a", 8, 4), Guard(3, "b", 8, 12), Guard(4, "c", 16, 8));
        var nav = world.Nav;
        world.Step();
        var (first, second, third) = (Of(world, "a"), Of(world, "b"), Of(world, "c"));
        Assert.True(first.Id < second.Id && second.Id < third.Id);
        int tick = world.Tick;

        Assert.True(nav.TryReserve(first, tick));
        nav.Release(first, 4000);
        Assert.Equal(2000, nav.BudgetLeft);
        Assert.True(nav.TryReserve(third, tick));   // budget left: it starts and completes, overrunning by one search
        nav.Release(third, 5000);
        Assert.Equal(-3000, nav.BudgetLeft);
        Assert.False(nav.TryReserve(second, tick));
        Assert.False(nav.TryReserve(world.Player!, tick));
        Assert.Equal(new[] { world.Player!, second }, nav.Queue);   // the same tick: by id

        world.Step();
        tick = world.Tick;
        Assert.Equal(NavSystem.ExpansionsPerTick, nav.BudgetLeft);
        Assert.False(nav.TryReserve(first, tick));   // a new request waits behind the older ones
        Assert.Equal(new[] { world.Player!, second, first }, nav.Queue);
        Assert.False(nav.TryReserve(second, tick));   // not the first waiting
        Assert.True(nav.TryReserve(world.Player!, tick));
        nav.Release(world.Player!, 6500);
        Assert.False(nav.TryReserve(second, tick));   // spent
        Assert.Equal(new[] { second, first }, nav.Queue);

        world.Step();
        tick = world.Tick;
        Assert.False(nav.TryReserve(first, tick));
        Assert.True(nav.TryReserve(second, tick));
        nav.Release(second, 10);
        Assert.True(nav.TryReserve(first, tick));
        nav.Release(first, 10);
        Assert.Empty(nav.Queue);

        // A queued request nobody asks for again is dropped after a tick.
        Assert.True(nav.TryReserve(third, tick));
        nav.Release(third, 7000);
        Assert.False(nav.TryReserve(second, tick));
        Run(world, 2);   // its own tick, then one more
        Assert.Equal(new[] { second }, nav.Queue);
        world.Step();
        Assert.Empty(nav.Queue);
    }

    [Fact]
    public void A_deleted_or_revived_character_drops_its_route_and_its_queued_request()
    {
        var world = World(Guard(2, "a", 8, 4), Guard(3, "b", 8, 12));
        var nav = world.Nav;
        world.Step();
        var (a, b) = (Of(world, "a"), Of(world, "b"));
        Assert.True(nav.TryReserve(world.Player!, world.Tick));
        nav.Release(world.Player!, NavSystem.ExpansionsPerTick);
        Assert.False(nav.TryReserve(a, world.Tick));
        Assert.False(nav.TryReserve(b, world.Tick));
        Assert.Equal(new[] { a, b }, nav.Queue);

        world.Scripts.Execute("chr_delete a");
        Assert.Equal(new[] { b }, nav.Queue);
        world.Scripts.Execute("chr_set_health b 0");
        world.Scripts.Execute("chr_set_health b 50");   // revived
        Assert.Empty(nav.Queue);
    }

    [Fact]
    public void No_navigation_means_not_available_and_no_warnings_beyond_one()
    {
        var world = LevelWorlds.Box("func void main(void) { }");
        world.Start();
        var nav = world.Nav;
        Assert.False(nav.Available);
        Assert.True(nav.Graph.IsEmpty);
        world.Step();
        Assert.Empty(world.Log.Diagnostics);
        Assert.Null(nav.PathDistance(Vector3.Zero, new Vector3(10, 0, 0), 100, world.Player));
        Assert.Null(nav.SoundField(new AiNoise(AiSoundType.Gunshot, Vector3.Zero, 100, null, null, 0, AiNoiseSource.Script), 100)
            .DistanceTo(new Vector3(10, 0, 0), 0));
        Assert.Equal(-1, nav.RoomOf(world.Player!));
        Assert.Equal(NavFailure.NoNavigation, nav.Planner.Plan(Vector3.Zero, new Vector3(10, 0, 0), world.Player).Failure);
        var printed = new List<string>();
        world.Log.Output = printed.Add;
        nav.WarnUnavailable("konoko");
        nav.WarnUnavailable("konoko");
        Assert.Equal(new[] { "warning: the level has no navigation, characters walk straight (konoko first)" }, printed);
        Assert.Empty(world.Log.Diagnostics);
    }

    [Fact]
    public void Overlay_state_is_in_the_hash()
    {
        var one = World(Guard(2, "a", 8, 4));
        var two = World(Guard(2, "a", 8, 4));
        one.Step();
        two.Step();
        Assert.Equal(one.StateHash(), two.StateHash());
        Assert.True(one.Nav.TryReserve(one.Player!, one.Tick));
        one.Nav.Release(one.Player!, NavSystem.ExpansionsPerTick);
        Assert.NotEqual(one.StateHash(), two.StateHash());   // the budget
        Assert.True(two.Nav.TryReserve(two.Player!, two.Tick));
        two.Nav.Release(two.Player!, NavSystem.ExpansionsPerTick);
        Assert.Equal(one.StateHash(), two.StateHash());
        Assert.False(one.Nav.TryReserve(Of(one, "a"), one.Tick));
        Assert.NotEqual(one.StateHash(), two.StateHash());   // the queue
        Assert.False(two.Nav.TryReserve(Of(two, "a"), two.Tick));
        Assert.Equal(one.StateHash(), two.StateHash());
        one.Scripts.Execute("door_jam 1");
        two.Scripts.Execute("door_jam 1");
        for (int i = 0; i < 20; i++)
        {
            one.Step();
            two.Step();
        }
        Assert.Equal(1, one.Nav.Version);
        Assert.Equal(one.StateHash(), two.StateHash());
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, insert before the line
`    /// <summary>Logs the player's input and the noises handed over, in the Perception phase.</summary>`:
```csharp
    [Fact]
    public void Navigation_steps_right_after_the_doors()
    {
        var world = LevelWorlds.Box();
        var systems = world.Systems.ToList();
        Assert.Same(world.Nav, world.System<NavSystem>());
        Assert.Equal(systems.IndexOf(world.Doors) + 1, systems.IndexOf(world.Nav));
    }

```

In `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`, insert before the class's closing `}` (after
`Every_other_level_builds_a_graph_or_reports_why`):
```csharp

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Levels_1_to_4_build_their_nav_system_in_under_the_load_budget()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var world = World(data, level);
                // A second navigation system over the same world: its build time and memory are notes, not asserted.
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var nav = new NavSystem(world);
                clock.Stop();
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                output.WriteLine($"{set} level {level}: navigation system built in {clock.Elapsed.TotalMilliseconds:0} ms, " +
                                 $"{bytes / 1024} KB allocated");
                Assert.True(nav.Available);
                Assert.Equal((0, NavSystem.ExpansionsPerTick), (nav.Version, nav.BudgetLeft));
                world.Data.Dispose();
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Script_switched_pieces_on_grids_are_listed()
    {
        // Groups and glass panes with a footprint, piece-room pairs, footprint cells, of them impassable in the data.
        var oracle = new Dictionary<int, (int Groups, int Panes, int Pairs, int Cells, int Impassable)>
        {
            [1] = (4, 0, 4, 103, 102), [2] = (0, 0, 0, 0, 0), [3] = (1, 6, 10, 105, 105), [4] = (0, 2, 6, 41, 41),
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in Levels)
            {
                var world = World(data, level);
                var nav = world.Nav;
                var feet = nav.Footprints.ToList();
                int groups = feet.Where(f => f.Piece.Kind == PieceKind.Group).Select(f => f.Piece).Distinct().Count();
                int panes = feet.Where(f => f.Piece.Kind == PieceKind.Glass).Select(f => f.Piece).Distinct().Count();
                int allGroups = world.Data.Level.Pieces.All.Count(p => p.Key.Kind == PieceKind.Group);
                int allPanes = world.Data.Level.Pieces.Glass.Count;
                int cells = feet.Sum(f => f.Cells.Count);
                // How the baked grids have those cells: impassable (the generator drew the piece) or not.
                int blocked = 0;
                foreach (var f in feet)
                {
                    var grid = nav.Graph.Rooms[f.Room].Grid!;
                    blocked += f.Cells.Count(i => grid.Cells[i] == NavCellType.Impassable);
                }
                output.WriteLine($"{set} level {level}: {groups} of {allGroups} groups and {panes} of {allPanes} glass panes touch a grid " +
                                 $"({feet.Count} piece-room pairs, {cells} cells, {blocked} of them impassable in the data); groups " +
                                 string.Join(" ", feet.Where(f => f.Piece.Kind == PieceKind.Group).Select(f => f.Piece.Id).Distinct()));
                Assert.Equal(oracle[level], (groups, panes, feet.Count, cells, blocked));
                world.Data.Dispose();
            }
        }
    }
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavOverlayTests"`
Expected: FAIL: the build stops with `error CS1061: 'LevelWorld' does not contain a definition for 'Nav'` and
`error CS0246: The type or namespace name 'NavSystem' could not be found`.

- [ ] **Step 4: The grid as switched pieces leave it**

In `src/OniNextgen.Simulation/Nav/NavPlanner.cs`, replace:
```csharp
/// connection, whether and how muffled a noise passes one, which cells of a room are blocked for a character, and a
/// version that changes with any of it.
/// </summary>
public interface INavOverlay
{
    bool MayCross(int connection, Fighter? who);
    bool SoundPasses(int connection, AiSoundType type, out float factor);
    CellBlocked? BlockedFor(int room, Fighter? who);
    int Version { get; }
}
```
with:
```csharp
/// connection, whether and how muffled a noise passes one, which cells of a room are blocked for a character, the
/// room's grid as switched pieces leave it (amended in Task 4; null: the data's grid), and a version that changes with
/// any of it.
/// </summary>
public interface INavOverlay
{
    bool MayCross(int connection, Fighter? who);
    bool SoundPasses(int connection, AiSoundType type, out float factor);
    CellBlocked? BlockedFor(int room, Fighter? who);
    NavGrid? GridFor(int room) => null;
    int Version { get; }
}
```
and replace:
```csharp
    /// <paramref name="waypoints"/> (Oni x, z): the overlay's blocked cells vetoed, retried once with impassable cells
    /// allowed; a room without a grid is crossed straight.
    /// </summary>
    public NavSearchStatus Refine(NavRoute route, int leg, Vector3 from, Fighter? who, RoomGridSearch search, List<Vector2> waypoints)
    {
        var target = route.Legs[leg].Crossing;
        var to = new Vector2(target.X, target.Z);
        if (_graph.Rooms[route.Legs[leg].Room].Grid is not { } grid)
```
with:
```csharp
    /// <paramref name="waypoints"/> (Oni x, z) over the overlay's grid of the room (<see cref="INavOverlay.GridFor"/>, else
    /// the data's): the overlay's blocked cells vetoed, retried once with impassable cells allowed; a room without a grid
    /// is crossed straight.
    /// </summary>
    public NavSearchStatus Refine(NavRoute route, int leg, Vector3 from, Fighter? who, RoomGridSearch search, List<Vector2> waypoints)
    {
        var target = route.Legs[leg].Crossing;
        var to = new Vector2(target.X, target.Z);
        RefineExpanded = 0;
        if ((_overlay.GridFor(route.Legs[leg].Room) ?? _graph.Rooms[route.Legs[leg].Room].Grid) is not { } grid)
```

- [ ] **Step 5: The navigation system**

Create `src/OniNextgen.Simulation/Nav/NavSystem.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Navigation in the world (R-Nav; rulings "Dynamic overlay", "Budget", "Characters on the graph"): the level's graph,
/// locator and planner, the dynamic overlay the planner reads, the per-tick search budget with its request queue, and
/// path distances. The overlay has three parts [L]:
/// <list type="bullet">
/// <item>doors: whether a route may cross a connection (<see cref="NavPlanner.DoorLets"/>) and whether a noise passes it
/// (<see cref="NavPlanner.SoundThrough"/>) are read live from the doors; a change of what a route may cross (a lock, an
/// unlock, a jam) bumps <see cref="Version"/> and marks the rooms of the door's connections changed: at once on a lock
/// or phase event, a jam (which raises none) at the next refresh;</item>
/// <item>characters: every <see cref="RefreshTicks"/> ticks each living, colliding character stamps the cells of its
/// located room within its radius + <see cref="StampMargin"/> of its feet; the stamps block grid searches of every other
/// character, except the asker's combat or pursuit target and friends that were walking. Stamps are for planning only:
/// they do not bump the version (moving characters would re-plan every route every refresh; a character on the way is
/// met by avoidance, Task 6);</item>
/// <item>pieces: each script group and glass pane with character-colliding triangles that stand on a room's floor (their
/// lowest point within <see cref="FloorReach"/> of the floor, their highest more than that above it: a barrier, a crate,
/// a pane down to the floor, not a window over a sill nor a floor panel) has a footprint: the room's grid cells closer
/// than half a cell (flat) to those triangles, found once at build. While the piece is solid the baked cells stand; while it is hidden
/// or broken (polled every tick) its footprint cells take the cheapest type of their other neighbours (clear without
/// one) in the grid <see cref="GridFor"/> gives the planner, and the version bumps.</item>
/// </list>
/// The budget counts grid-cell expansions (<see cref="ExpansionsPerTick"/> per tick for every character): a character
/// asks <see cref="TryReserve"/> before a grid search and calls <see cref="Release"/> with the search's cells after it;
/// a search that would start with the budget spent, or while earlier requests still wait, is queued and served from
/// the next tick on in (request tick, <see cref="Fighter.Id"/>) order: only the first waiting request is granted, so a
/// granted search always completes and the budget is overrun by at most one search. A queued request that is not asked
/// again in a tick is dropped. Deleted and revived characters drop their request, hint and stamps.
/// Graph searches and path distances are not budgeted.
/// </summary>
public sealed class NavSystem : ILevelSystem, INavOverlay
{
    public const int RefreshTicks = 20, ExpansionsPerTick = 6000;

    /// <summary>How far beyond its radius a character stamps cells (Oni units).</summary>
    public const float StampMargin = 2f;

    /// <summary>A piece's triangle stands on a room's floor when its lowest point is within this of the floor and its highest more than this above it (Oni units).</summary>
    public const float FloorReach = 4f;

    private readonly LevelWorld _world;
    private readonly bool[] _lets;
    private readonly int[] _roomVersion;
    private readonly List<int> _changed = new();
    private readonly List<Request> _queue = new();
    private readonly Dictionary<Fighter, int> _hints = new();
    private readonly List<Stamp> _stamps = new();
    private readonly List<(int Room, GridCell Cell)> _stamped = new();
    private readonly List<PieceFootprint> _footprints = new();
    private readonly Dictionary<int, NavGrid> _patched = new();
    private Fighter? _granted;
    private bool _warned;

    public NavSystem(LevelWorld world)
    {
        _world = world;
        var level = world.Data.Level;
        Graph = NavGraph.Build(level.Navigation, world.Doors.All);
        Locator = new NavLocator(Graph);
        Planner = new NavPlanner(Graph, Locator, this);
        int cells = Graph.Rooms.Select(r => r.Grid?.Cells.Length ?? 0).DefaultIfEmpty(0).Max();
        Search = new RoomGridSearch(Math.Max(1, cells));
        Available = !Graph.IsEmpty;
        _lets = new bool[Graph.Connections.Count];
        for (int c = 0; c < _lets.Length; c++) _lets[c] = NavPlanner.DoorLets(Graph, c);
        _roomVersion = new int[Graph.Rooms.Count];
        if (Available) BuildFootprints(level);
        world.Doors.LockChanged += (door, _) => DoorChanged(door);
        world.Doors.PhaseChanged += (door, _) => DoorChanged(door);
        BudgetLeft = ExpansionsPerTick;
    }

    public NavGraph Graph { get; }
    public NavLocator Locator { get; }
    public NavPlanner Planner { get; }

    /// <summary>The grid search every character's refinement uses (sized to the level's largest grid).</summary>
    public RoomGridSearch Search { get; }

    /// <summary>The level has navigation (a room graph); without it characters walk straight (5a).</summary>
    public bool Available { get; }

    /// <summary>Bumped by every overlay change a route may care about (doors it may cross, pieces on grids).</summary>
    public int Version { get; private set; }

    /// <summary>Grid cells the searches may still expand in this tick (negative: overrun by the last search).</summary>
    public int BudgetLeft { get; private set; }

    /// <summary>The rooms changed since the last refresh (in order of change, once each).</summary>
    public IReadOnlyList<int> ChangedRooms => _changed;

    /// <summary>The characters' stamped cells of the last refresh (for the view).</summary>
    public IReadOnlyList<(int Room, GridCell Cell)> Stamped => _stamped;

    /// <summary>The script groups and glass panes whose footprint touches a grid: the piece, its room, its cell indices.</summary>
    public IEnumerable<(PieceKey Piece, int Room, IReadOnlyList<int> Cells)> Footprints =>
        _footprints.Select(f => (f.Piece, f.Room, (IReadOnlyList<int>)f.Cells));

    /// <summary>The version of the last change that touched <paramref name="room"/> (0: never changed).</summary>
    public int RoomVersion(int room) => (uint)room < (uint)_roomVersion.Length ? _roomVersion[room] : 0;

    /// <summary>The waiting requests in the order they are served (request tick, id).</summary>
    public IEnumerable<Fighter> Queue => _queue.Select(r => r.Who);

    public void Register(CommandRegistry commands)
    {
    }

    /// <summary>
    /// Deleted and revived characters forget their navigation (called by <see cref="LevelWorld"/> once the characters
    /// system exists).
    /// </summary>
    internal void Watch(ScriptCharacters characters)
    {
        characters.Removed += c => Forget(c.Fighter);
        characters.Revived += c => Forget(c.Fighter);
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Timer || !Available) return;
        BudgetLeft = ExpansionsPerTick;
        _granted = null;
        // A request nobody asked again last tick is dropped (the character no longer needs it, or left the world).
        _queue.RemoveAll(r => r.Asked < _world.Tick - 1 || !_world.Combat.Fighters.Contains(r.Who));
        PollPieces();
        if (_world.Tick % RefreshTicks == 0) Refresh();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Version);
        hasher.Add(BudgetLeft);
        hasher.Add(_queue.Count);
        foreach (var r in _queue)
        {
            hasher.Add(r.Tick);
            hasher.Add(r.Who.Id);
        }
        foreach (var (who, room) in _hints)
        {
            hasher.Add(who.Id);
            hasher.Add(room);
        }
        hasher.Add(_stamps.Count);
    }

    /// <summary>
    /// Whether <paramref name="who"/> may run a grid search now (then it calls <see cref="Release"/> after it). False:
    /// the request is queued (or stays queued) and is served on a later tick in order; ask again every tick.
    /// </summary>
    public bool TryReserve(Fighter who, int tick)
    {
        int at = _queue.FindIndex(r => r.Who == who);
        if (at >= 0) _queue[at] = _queue[at] with { Asked = tick };
        if (BudgetLeft > 0 && _granted is null && (at == 0 || at < 0 && _queue.Count == 0))
        {
            if (at == 0) _queue.RemoveAt(0);
            _granted = who;
            return true;
        }
        if (at < 0)
        {
            var request = new Request(tick, who, tick);
            int index = _queue.FindIndex(r => r.Tick > tick || r.Tick == tick && r.Who.Id > who.Id);
            _queue.Insert(index < 0 ? _queue.Count : index, request);
        }
        return false;
    }

    /// <summary>
    /// The granted search of <paramref name="who"/> is done: its <paramref name="cells"/> (e.g.
    /// <see cref="NavPlanner.RefineExpanded"/>) are charged to the tick's budget.
    /// </summary>
    public void Release(Fighter who, int cells)
    {
        if (_granted != who) return;
        _granted = null;
        BudgetLeft -= cells;
    }

    /// <summary>The character's room (−1: in none), located with its last room as the hint.</summary>
    public int RoomOf(Fighter who)
    {
        int room = Locator.RoomAt(who.Position, _hints.TryGetValue(who, out int hint) ? hint : -1);
        if (room >= 0) _hints[who] = room;
        return room;
    }

    /// <summary>The route length for <paramref name="who"/> (movement door rules; null: no route within the limit or no navigation).</summary>
    public float? PathDistance(Vector3 from, Vector3 to, float limit, Fighter? who) =>
        Available ? Planner.PathDistance(from, to, limit, who) : null;

    /// <summary>The bounded sound distances from a noise (one search for every hearer).</summary>
    public NavSoundField SoundField(AiNoise noise, float limit) =>
        Available ? Planner.SoundField(noise.Position, limit, noise.Type) : NavSoundField.None;

    /// <summary>
    /// The error policy's one warning per level without navigation, printed (<see cref="ScriptLog.Output"/>, like the
    /// unstick lines) for the first character that has to walk straight; later calls do nothing. A printed line, not a
    /// diagnostic: synthetic levels without rooms stay free of warnings.
    /// </summary>
    public void WarnUnavailable(string who)
    {
        if (_warned || Available) return;
        _warned = true;
        _world.Log.Output?.Invoke($"warning: the level has no navigation, characters walk straight ({who} first)");
    }

    public bool MayCross(int connection, Fighter? who) => NavPlanner.DoorLets(Graph, connection);

    public bool SoundPasses(int connection, AiSoundType type, out float factor) =>
        NavPlanner.SoundThrough(Graph, connection, type, out factor);

    /// <summary>The grid with the hidden pieces' footprints freed, or null for the data's own.</summary>
    public NavGrid? GridFor(int room) => _patched.GetValueOrDefault(room);

    public CellBlocked? BlockedFor(int room, Fighter? who)
    {
        if (Graph.Rooms[room].Grid is not { } grid) return null;
        var target = who is null ? null : TargetOf(who);
        HashSet<int>? blocked = null;
        foreach (var s in _stamps)
        {
            if (s.Room != room || s.Who == who || s.Who == target) continue;
            if (who is not null && s.Moving && !Teams.Hostile(who.Team, s.Who.Team)) continue;   // a walking friend
            (blocked ??= new HashSet<int>()).Add(s.Cell);
        }
        if (blocked is null) return null;
        int width = grid.Width;
        return (x, z) => blocked.Contains(z * width + x);
    }

    /// <summary>The asker's combat or pursuit target: never stamped for it (the fight closes in).</summary>
    private Fighter? TargetOf(Fighter who) =>
        _world.Characters.Of(who)?.Brain is ScriptedBrain brain ? brain.Ai.CombatTarget ?? brain.Ai.Focus?.Character : null;

    private void Forget(Fighter who)
    {
        _queue.RemoveAll(r => r.Who == who);
        _hints.Remove(who);
        _stamps.RemoveAll(s => s.Who == who);
        if (_granted == who) _granted = null;
    }

    private void DoorChanged(DoorState door) => Recheck(Graph.ConnectionsOf(door));

    /// <summary>
    /// The connections whose crossing rule changed (a lock, an unlock, a jam) bump the version once and mark their
    /// rooms (both sides).
    /// </summary>
    private void Recheck(IEnumerable<int> connections)
    {
        List<int>? rooms = null;
        foreach (int c in connections)
        {
            bool lets = NavPlanner.DoorLets(Graph, c);
            if (lets == _lets[c]) continue;
            _lets[c] = lets;
            rooms ??= new List<int>();
            rooms.Add(Graph.Connections[c].From);
            rooms.Add(Graph.Connections[c].To);
        }
        if (rooms is not null) Bump(rooms);
    }

    private void Bump(IEnumerable<int> rooms)
    {
        Version++;
        foreach (int room in rooms)
        {
            _roomVersion[room] = Version;
            if (!_changed.Contains(room)) _changed.Add(room);
        }
    }

    /// <summary>The 20-tick refresh: the changed list restarts, jams are seen, the characters stamp their cells.</summary>
    private void Refresh()
    {
        _changed.Clear();
        Recheck(Enumerable.Range(0, _lets.Length).Where(c => Graph.DoorOn(c) is not null));
        _stamps.Clear();
        _stamped.Clear();
        foreach (var f in _world.Combat.Fighters)
        {
            if (!f.Collides) continue;
            int room = RoomOf(f);
            if (room < 0 || Graph.Rooms[room].Grid is not { } grid) continue;
            float reach = f.Controller.Shape.Radius + StampMargin;
            var feet = f.Ground;
            if (!grid.TryCellAt(feet, out int cx, out int cz)) continue;
            int span = (int)MathF.Ceiling(reach / grid.CellSize);
            for (int z = Math.Max(0, cz - span); z <= Math.Min(grid.Depth - 1, cz + span); z++)
                for (int x = Math.Max(0, cx - span); x <= Math.Min(grid.Width - 1, cx + span); x++)
                {
                    if (Vector2.Distance(grid.CellCentre(x, z), feet) > reach) continue;
                    _stamps.Add(new Stamp(room, z * grid.Width + x, f, f.Intent.Move.Moving));
                    _stamped.Add((room, new GridCell(x, z)));
                }
        }
    }

    /// <summary>A footprint piece that became solid or not since the last poll rebuilds its room's grid.</summary>
    private void PollPieces()
    {
        HashSet<int>? rooms = null;
        foreach (var f in _footprints)
        {
            bool solid = _world.Pieces.Solid(f.Piece);
            if (solid == f.Solid) continue;
            f.Solid = solid;
            (rooms ??= new HashSet<int>()).Add(f.Room);
        }
        if (rooms is null) return;
        foreach (int room in rooms.Order()) Patch(room);
        Bump(rooms.Order());
    }

    /// <summary>The room's grid with every footprint of a piece that is not solid freed (none: the data's grid).</summary>
    private void Patch(int room)
    {
        var grid = Graph.Rooms[room].Grid!;
        var free = new HashSet<int>();
        foreach (var f in _footprints)
            if (f.Room == room && !f.Solid) free.UnionWith(f.Cells);
        if (free.Count == 0)
        {
            _patched.Remove(room);
            return;
        }
        var cells = (NavCellType[])grid.Cells.Clone();
        foreach (int i in free.Order())
        {
            int x = i % grid.Width, z = i / grid.Width;
            var best = NavCellType.Clear;
            float cost = float.PositiveInfinity;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, nz = z + dz;
                    if (dx == 0 && dz == 0 || nx < 0 || nz < 0 || nx >= grid.Width || nz >= grid.Depth) continue;
                    if (free.Contains(nz * grid.Width + nx) || grid[nx, nz] == NavCellType.Impassable) continue;
                    float c = NavCells.Cost(grid[nx, nz]);
                    if (c < cost) (best, cost) = (grid[nx, nz], c);
                }
            cells[i] = best;
        }
        _patched[room] = new NavGrid(grid.Width, grid.Depth, grid.CellSize, grid.Origin, cells);
    }

    /// <summary>The footprints of the level's script groups and glass panes on the rooms' grids (once, at build).</summary>
    private void BuildFootprints(Level level)
    {
        foreach (var piece in level.Pieces.All)
        {
            if (piece.Key.Kind == PieceKind.Door || !level.Collision.Pieces.TryGetValue(piece.Key, out var faces)) continue;
            var triangles = faces.Faces.Select(f => f / OniSpace.Scale).ToArray();
            for (int room = 0; room < Graph.Rooms.Count; room++)
            {
                if (!Graph.IsNode(room) || Graph.Rooms[room].Grid is not { } grid) continue;
                var cells = Footprint(Graph.Rooms[room], grid, triangles);
                if (cells.Length > 0) _footprints.Add(new PieceFootprint(piece.Key, room, cells) { Solid = true });
            }
        }
    }

    /// <summary>The cells of <paramref name="grid"/> closer than half a cell (flat) to a triangle that stands on the room's floor.</summary>
    private static int[] Footprint(NavRoom room, NavGrid grid, Vector3[] triangles)
    {
        var cells = new SortedSet<int>();
        float half = grid.CellSize / 2;
        var gridMin = grid.Origin - new Vector2(half);
        var gridMax = grid.Origin + new Vector2(grid.Width * grid.CellSize - half, grid.Depth * grid.CellSize - half);
        for (int t = 0; t + 2 < triangles.Length; t += 3)
        {
            Vector3 a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
            var lo = Vector2.Min(Vector2.Min(Flat(a), Flat(b)), Flat(c)) - new Vector2(half);
            var hi = Vector2.Max(Vector2.Max(Flat(a), Flat(b)), Flat(c)) + new Vector2(half);
            if (hi.X < gridMin.X || hi.Y < gridMin.Y || lo.X > gridMax.X || lo.Y > gridMax.Y) continue;
            float floor = NavGraph.FloorAt(room, (Flat(a) + Flat(b) + Flat(c)) / 3);
            float minY = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), maxY = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            if (MathF.Abs(minY - floor) > FloorReach || maxY <= floor + FloorReach) continue;
            int x0 = Math.Max(0, (int)MathF.Floor((lo.X - gridMin.X) / grid.CellSize));
            int z0 = Math.Max(0, (int)MathF.Floor((lo.Y - gridMin.Y) / grid.CellSize));
            int x1 = Math.Min(grid.Width - 1, (int)MathF.Floor((hi.X - gridMin.X) / grid.CellSize));
            int z1 = Math.Min(grid.Depth - 1, (int)MathF.Floor((hi.Y - gridMin.Y) / grid.CellSize));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (FlatDistance(grid.CellCentre(x, z), Flat(a), Flat(b), Flat(c)) < half) cells.Add(z * grid.Width + x);
        }
        return cells.ToArray();
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    /// <summary>The distance on the plane x–z from a point to a (projected) triangle: 0 inside it.</summary>
    private static float FlatDistance(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
        float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
        bool negative = d1 < 0 || d2 < 0 || d3 < 0, positive = d1 > 0 || d2 > 0 || d3 > 0;
        if (!(negative && positive) && MathF.Abs(Cross(b - a, c - a)) > 1e-6f) return 0;
        return MathF.Min(Segment(p, a, b), MathF.Min(Segment(p, b, c), Segment(p, c, a)));
    }

    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a;
        float t = d.LengthSquared() < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(p - a, d) / d.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + d * t);
    }

    private readonly record struct Request(int Tick, Fighter Who, int Asked);

    private readonly record struct Stamp(int Room, int Cell, Fighter Who, bool Moving);

    private sealed class PieceFootprint(PieceKey piece, int room, int[] cells)
    {
        public PieceKey Piece { get; } = piece;
        public int Room { get; } = room;
        public int[] Cells { get; } = cells;
        public bool Solid { get; set; }
    }
}
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, after the line
`        Add(Doors = new Doors(this, unlockAll: !options.Scripts || data.Scripts is null));` insert:
```csharp
        // R-Nav: right after the doors, whose links it builds on; it resets its budget and refreshes in the Timer phase.
        Add(Nav = new NavSystem(this));
```
after the line `        Add(Characters = new ScriptCharacters(this));` insert:
```csharp
        Nav.Watch(Characters);
```
and after the `Doors` property (`    public Doors Doors { get; }` and its blank line) insert:
```csharp
    /// <summary>Navigation: the room graph, the dynamic overlay, the search budget and path distances (R-Nav).</summary>
    public NavSystem Nav { get; }

```

- [ ] **Step 6: Record the overlay in ai.md**

In `docs/formats/ai.md` §5, after the paragraph **Other levels [D].** (ending `…is needed only for levels whose data
fails to load.`) add:
```markdown
**Dynamic overlay [L, D] (`NavSystem`, `LevelWorld.Nav`, stepped right after the doors).** The original refreshes its
overlay three times a second [L]; ours every 20 ticks and at once on events. Doors: whether a route may cross a
connection is read live (`NavPlanner.DoorLets`); a change of it (a lock or unlock event at once, a jam, which raises no
event, at the next refresh) bumps the overlay version once and marks the rooms on both sides of the door's
connections; a door opening or closing changes no route (a closed door an AI may open is crossed by walking up to it).
Sound reads `NavPlanner.SoundThrough` live. Characters: at each refresh every living, colliding character stamps the
cells of its located room within its radius + 2 of its feet; a grid search skips the cells stamped by others, except
the asker's combat or pursuit target and friends that were walking; stamps do not bump the version (walkers would
re-plan every refresh; a character in the way is met by avoidance). Pieces: a script group or glass pane gets a
footprint on a room's grid where its character-colliding triangles stand on that room's floor (their lowest point
within 4 units of it, their highest more than 4 above it), the cells closer than half a cell to them; while the piece
is solid the baked cells stand (the generator drew the piece: 102 of level 1's 103 footprint cells are impassable in
the data); hidden (`env_show g 0`) or broken, its cells take the cheapest type of their other neighbours in the grid
the planner searches (`GridFor`), polled every tick. Measured (both sets): level 1 4 of 19 groups (201, 2010, 2011,
2012), no pane, 103 cells (102 impassable in the data); level 2 none (its 30 panes are windows over sills); level 3 1
of 5 groups (778) and 6 of 102 panes, 10 piece-room pairs, 105 cells (105); level 4 no group, 2 of 50 panes, 6 pairs,
41 cells (41). Budget: 6,000 grid-cell expansions per tick for all characters; a search that would start with the
budget spent, or while older requests wait, is queued and served from the next tick in (request tick, id) order, one
search past the budget at most; a request not asked again for a tick is dropped, and so are a deleted or revived
character's. Building it takes 1–12 ms and 0.2–1.9 MB per level (levels 1–4). A level without navigation is not
available: characters walk straight, with one warning per level.
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavOverlayTests|FullyQualifiedName~LevelWorldTests"`
Expected: PASS (NavOverlayTests 9 passed).

Run: `dotnet test --filter "FullyQualifiedName~NavRealDataTests"` (with the data)
Expected: PASS: 14 passed; `Script_switched_pieces_on_grids_are_listed` prints the counts above on both sets.

- [ ] **Step 8: Run the whole suite, build the game and run the checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1435 passed and 229 skipped without the data; 1664 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

Run, each from the repository root: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: all exit 0: walk 30 `ok` lines; duel 12 lines; range 22 lines; script-check every level of both sets
`errors=0` with only the allow-listed stubs (the hashes change: the new system is hashed); playthrough `stages 16/16
level 2 opening reached at tick 38801` on both sets; ai-check level 1 `stages 6/6 finished at tick 6968`, level 2
`stages 4/4 finished at tick 5711` (AE) / `5709` (vanilla). The printed unstick lines are 5a's: playthrough
`Alarm_Bay4_Striker_1 #3`, `Alarm_Bay4_Striker_2 #1`, `#3`; ai-check those and `Bay1_Thug_1 pursuit #1`, level 2
`hall_striker_2 hall_ambush_1 #1`. Nothing moves on Nav yet, so the unstick lines are the 5a ones.

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/Nav/NavSystem.cs src/OniNextgen.Simulation/Nav/NavPlanner.cs \
  src/OniNextgen.Simulation/Level/LevelWorld.cs docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/NavOverlayTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs
git commit -m "Task 4: The dynamic overlay and NavSystem" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 5: Following routes (PathFollower on Nav)

Every path leg is routed: `NavMover` follows a `NavRoute` (crossings, refined waypoints, stairs), re-plans by the
ruling's four triggers, counts path errors and applies the 4-error skip with the `nopath` log, and falls back to the
straight 5a mover only where there is no navigation; `PathFollower.Move` uses it, so job paths, `ai2_dopath`, pursuit
errands and alarm runs move on Nav. Adds `CharacterController.LastMove` and the `wallrun` log, and the checks print the
new lines.

Measured and ruled while building this task (the Rulings, "Measured in Task 5" / "Amended in Task 5"):
- **Following:** a waypoint counts as reached within 2 units **or once passed** (the walker's projection on its segment
  beyond the waypoint), so a turning walker never circles a corner; the route's end counts as arrival (`Arrived`; a goal
  in blocked cells ends at the nearest free cell), so the leg's own arrival distance still applies at the goal when the
  route reaches it. Re-plan triggers as ruled; (a) uses `NavSystem.RoomVersion` of the rest of the route against the
  route's version; (c) a goal that moves less than 8 units within its room moves the route's end (in the last room the
  last waypoint follows when the grid ray to it is clear, else that room is searched again), a bigger move re-plans at
  most every 20 ticks, at once when the goal leaves the planned room; (d) less than 2 units of progress towards the
  current waypoint in 60 ticks of walking is a path error (`NavFailure.NoProgress`, added) and re-plans the next tick.
  After any other failure it stands 60 ticks before trying again; so a point with no route is skipped after about 180
  ticks (four errors). A start outside every room (or `StartOutside`) walks straight at the goal and tries to plan again
  every 20 ticks.
- **Path errors and logs:** `PathFollower.PathSkipped` (four errors on a point) → `nopath <character> <path> #<point>`;
  a pursuit errand ends at its first path error as if arrived and logs the same line; `wallrun <character> <activity>` is
  logged **once per path point** (not per room: re-plans against the same wall would repeat it). `PathFollower.WallRun`
  forwards the mover's event (added). `ScriptedBrain.GoTo` keeps its errand when the pursuit's point moves
  (`PathFollower.Retarget`, internal: the move point's position changes without restarting the point), so the route
  adapts instead of being planned anew every tick. The alarm run's own path-error rule stays Task 8's.
- **No navigation:** `PathFollower` keeps the 5a code path exactly (no `NavMover` is made; `Nav` stays null) and
  `NavSystem.WarnUnavailable` prints one `warning: the level has no navigation, characters walk straight (<name>
  first)` line; the 5a `PathFollowerTests` run unchanged.
- **Test support:** `NavWorlds.World(…, IReadOnlyList<Box>? boxes = null)` (further static boxes: stairs, walls the
  grid does not know).
- The checks: see Step 9 (playthrough and ai-check unchanged in result; the 5a
  unstick set of level 1 is gone, two legs now end as `nopath`/`wallrun`, the remaining level 1–2 lines are door cases
  for Task 6 and the locked doors of the level's script).

**Files:**
- Create: `src/OniNextgen.Simulation/Nav/NavMover.cs`
- Modify: `src/OniNextgen.Simulation/Level/PathFollower.cs` (Move → `NavMover`; `Nav`, `PathSkipped`, `WallRun`, `Retarget`; `Unstuck` only on the straight fallback), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (`ScriptedBrains.PathErrors`/`WallRuns`, `ReportPathError`, `ReportWallRun`; the errand keeps its route for a moving point; a pursuit's path error ends it; route state hashed), `src/OniNextgen.Simulation/CharacterController.cs` (`LastMove`), `src/OniNextgen.Simulation/Nav/NavPlanner.cs` (`NavFailure.NoProgress`), `scripts/playthrough-check.sh`, `scripts/script-check.sh`, `scripts/ai-check.sh` (print `nopath`/`wallrun` lines de-duplicated like `unstick`), `docs/formats/scripted-characters.md` (§16 R-Move on Nav)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/NavMoverTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/PathFollowerTests.cs` (one test on nav; the 5a tests run on worlds without navigation, unchanged), `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs` (`boxes`)

**Interfaces:**
- Consumes: Tasks 1–4 (`NavSystem` with `Planner`, `Search`, `Locator`, `TryReserve`/`Release`, `RoomOf`, `RoomVersion`, `GridFor`, `WarnUnavailable`; `NavPlanner.Plan`/`Refine`/`RefineExpanded`; `RoomGridSearch.RayClear`; `NavRoute`, `NavLeg`, `NavGraph.FloorAt`), `PathFollower` (`Move`, `Next`, `Unstuck`, `Mode`, `StuckTicks`), `MovementIntent`, `Fighter` (`Ground`, `Position`, `Controller.Shape`), `CollisionMove`, `ScriptedBrains.ReportUnstuck`, `AiBrainTests.Heard` (tests).
- Produces:
  - `enum NavMoveState { Idle, Planning, Walking, WaitingForDoor, Yielding, Arrived, Failed, Straight }`.
  - `NavFailure.NoProgress` (amended).
  - `sealed class NavMover` — `const float WaypointReach = 2f, OffRouteDistance = 12f, GoalMoveTolerance = 8f, ProgressDistance = 2f; const int ProgressTicks = 60, MaxPathErrors = 4, WallRunTicks = 60, GoalReplanTicks = 20`; `NavMover(LevelWorld world, Fighter self)`; `NavMoveState State`; `NavRoute? Route`; `int Leg`; `IReadOnlyList<Vector2> Waypoints`; `int Waypoint`; `int PathErrors`; `int Plans`; `NavFailure LastFailure`; `MovementIntent Step(Vector3 goal, float arrive, bool walk, bool crouch)`; `void Reset()`; `void Hash(StateHasher hasher)`; `event Action<NavFailure>? PathError`; `event Action? WallRun`.
  - `PathFollower.Nav` (`NavMover?`, made on the first move when `world.Nav.Available`); `event Action<PatrolPath, int>? PathSkipped`; `event Action? WallRun`; `internal void Retarget(Vector3 point)`; `PathFollower.Unstuck` fires only on the straight fallback.
  - `CharacterController.LastMove` (`CollisionMove`).
  - `ScriptedBrains.PathErrors` / `WallRuns` (`IReadOnlyList<string>`: `nopath <character> <path> #<point>`, `wallrun <character> <activity>`), printed through `Log.Output` like `unstick`.
  - Test support: `NavWorlds.World(…, IReadOnlyList<Box>? boxes = null)`.

Shell setup as in Task 1.

- [ ] **Step 1: Further boxes in the test worlds**

In `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`, replace:
```csharp
    /// sides as collision triangles), with <paramref name="flags"/> and <paramref name="characters"/>' paths.
    /// </summary>
    public static LevelWorld World(LevelNavigation nav, Vector3 player, IReadOnlyList<CharacterPlacement>? others = null,
        IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<(LevelPiece Piece, Box Box)>? pieces = null,
        IReadOnlyList<FlagObject>? flags = null, LevelCharacterData? characters = null, string main = "",
        LevelWorldOptions? options = null, float doorHalfWidth = 10)
    {
        var box = Walls(nav, RoomHeight);
```
with:
```csharp
    /// sides as collision triangles), with <paramref name="flags"/> and <paramref name="characters"/>' paths, and
    /// <paramref name="boxes"/> as further static geometry (steps, walls the grids do not know; added in Task 5).
    /// </summary>
    public static LevelWorld World(LevelNavigation nav, Vector3 player, IReadOnlyList<CharacterPlacement>? others = null,
        IReadOnlyList<LevelDoor>? doors = null, IReadOnlyList<(LevelPiece Piece, Box Box)>? pieces = null,
        IReadOnlyList<FlagObject>? flags = null, LevelCharacterData? characters = null, string main = "",
        LevelWorldOptions? options = null, float doorHalfWidth = 10, IReadOnlyList<Box>? boxes = null)
    {
        var box = Walls(nav, RoomHeight);
        foreach (var b in boxes ?? Array.Empty<Box>()) box.Add(b.Min, b.Max, b.Texture, b.SeeThrough);
```

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/NavMoverTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav's route following (rulings "Following", "Path errors", "Wall runs"): <see cref="NavMover"/> under <see cref="PathFollower"/>.</summary>
public class NavMoverTests
{
    /// <summary>Where the player waits: outside every room, far from everything.</summary>
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>
    /// One room, 4-unit cells, x 0..76, z 0..24, with a 3 × 3-cell crate (x 30..42, z 6..18, a wall box) ringed by near-wall
    /// cells in its middle: the straight line from (8, 12) to (68, 12) runs into it.
    /// </summary>
    private static LevelNavigation Crate() => NavWorlds.FromMap(4,
        "....................",
        ".......,,,,,........",
        ".......,###,........",
        ".......,###,........",
        ".......,###,........",
        ".......,,,,,........",
        "....................");

    /// <summary>
    /// Three rooms in a row, 4-unit cells: room 0 (x 0..28), a ghost doorway at x 32 (z −2..6), room 1 (x 36..64), an open
    /// door frame at x 68 (z −2..10), room 2 (x 72..100); the seams' other cells are walls.
    /// </summary>
    private static LevelNavigation Row() => NavWorlds.FromMap(4,
        "........|........D........",
        "........|........D........",
        "........=........D........",
        "........=........=........");

    /// <summary>A long open room: x 0..116, z 0..44.</summary>
    private static LevelNavigation Hall() => NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray());

    private static CharacterPlacement Walker(Vector3 at, CharacterTeam team = CharacterTeam.TCTF) =>
        SpawnTests.Placement(2, "walker", team: team) with { Position = at, Scripts = CharacterScripts.None };

    private static PathPoint To(Vector3 point) => new(P.MoveToPoint, Point: point);

    /// <summary>A started world over <paramref name="nav"/> with the walker at <paramref name="at"/>, following <paramref name="path"/> alone (no AI).</summary>
    private static (LevelWorld World, Fighter Walker, PathFollower Follower) Follow(LevelNavigation nav, Vector3 at, PatrolPath path,
        IReadOnlyList<Box>? boxes = null)
    {
        var world = NavWorlds.World(nav, Away, new[] { Walker(at) }, boxes: boxes);
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var follower = new PathFollower(path, world.Data.Objects.Flags);
        walker.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return (world, walker.Fighter, follower);
    }

    private static int RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return i;
            world.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void A_patrol_walks_around_a_crate_to_its_point_without_unstick()
    {
        var goal = new Vector3(68, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(8, 0, 12), Path("p", 1, To(goal)));
        int unsticks = 0, plans = 0, waypoints = 0;
        follower.Unstuck += (_, _) => unsticks++;
        var states = new HashSet<NavMoveState>();
        RunUntil(world, () =>
        {
            if (follower.Nav is { } nav && !follower.Finished)
            {
                states.Add(nav.State);
                plans = Math.Max(plans, nav.Plans);
                waypoints = Math.Max(waypoints, nav.Waypoints.Count);
                Assert.Equal(0, nav.PathErrors);
            }
            return follower.Finished;
        }, 600);
        Assert.Equal(0, unsticks);
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(1, plans);
        Assert.True(waypoints >= 2, $"{waypoints} waypoints: not round the crate");
        Assert.Equal(new[] { NavMoveState.Walking }, states);
    }

    [Fact]
    public void A_route_through_two_doorways_is_walked_in_order()
    {
        var goal = new Vector3(96, 0, 4);
        var (world, walker, follower) = Follow(Row(), new Vector3(4, 0, 4), Path("p", 1, To(goal)));
        var rooms = new List<int>();
        var legs = new List<int>();
        NavRoute? route = null;
        RunUntil(world, () =>
        {
            int room = world.Nav.RoomOf(walker);
            if (rooms.Count == 0 || rooms[^1] != room) rooms.Add(room);
            if (follower.Nav is { Route: { } r } nav && (legs.Count == 0 || legs[^1] != nav.Leg))
            {
                legs.Add(nav.Leg);
                route = r;
            }
            return follower.Finished;
        }, 900);
        Assert.Equal(new[] { 0, 1, 2 }, rooms);
        Assert.Equal(new[] { 0, 1, 2 }, legs);
        Assert.Equal(new[] { 0, 1, 2 }, route!.Legs.Select(l => l.Room));
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void Waypoints_are_passed_within_2_units_and_the_goal_within_the_points_distance()
    {
        var goal = new Vector3(68, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(8, 0, 12), Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Walk), To(goal)));
        world.Step();
        var nav = follower.Nav!;
        var passed = new List<float>();
        float closest = float.PositiveInfinity, stride = 0;
        int waypoint = nav.Waypoint;
        var last = walker.Ground;
        RunUntil(world, () =>
        {
            stride = MathF.Max(stride, Vector2.Distance(last, walker.Ground));
            last = walker.Ground;
            if (nav.Waypoint != waypoint)
            {
                if (nav.Waypoint > waypoint) passed.Add(closest);   // not the goal: the point's distance ends the leg there
                waypoint = nav.Waypoint;
                closest = float.PositiveInfinity;
            }
            if (waypoint < nav.Waypoints.Count) closest = MathF.Min(closest, Vector2.Distance(walker.Ground, nav.Waypoints[waypoint]));
            return follower.Finished;
        }, 1200);
        Assert.True(passed.Count >= 2, $"{passed.Count} waypoints");
        // Seen once per tick: each was reached within 2 units (the walker moves at most one stride past the check).
        Assert.All(passed, d => Assert.InRange(d, 0, NavMover.WaypointReach + stride));
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance);
    }

    /// <summary>
    /// Room 0 (x 0..40) on the floor, stair room 1 (x 40..84: ten steps of 2 up to y 20 at x 76), room 2 (x 84..126) on
    /// the landing at y 20; the boxes are the steps.
    /// </summary>
    private static (LevelNavigation Nav, Box[] Steps) Stairs()
    {
        var flat = NavWorlds.FromMap(4,
            "..........|..........|..........",
            "..........|..........|..........",
            "..........|..........|..........",
            "..........|..........|..........");
        var rooms = flat.Rooms.ToArray();
        rooms[1] = rooms[1] with
        {
            Flags = BnvFlags.Room | BnvFlags.Stairs, Max = rooms[1].Max with { Y = 50 },
            StairPlane = new Vector4(-0.5f, 1, 0, 20), StairHeight = 30,   // the floor y = (x − 40) / 2
        };
        rooms[2] = rooms[2] with { Min = rooms[2].Min with { Y = 20 }, Max = rooms[2].Max with { Y = 50 } };
        var steps = Enumerable.Range(0, 10).Select(i => new Box(new Vector3(40 + 4 * i, 0, -10), new Vector3(140, 2 * (i + 1), 30))).ToArray();
        return (new LevelNavigation(rooms, flat.Connections), steps);
    }

    [Fact]
    public void A_stair_room_band_is_walked_up_and_down()
    {
        var (nav, steps) = Stairs();
        var up = new Vector3(110, 20, 6);
        var down = new Vector3(8, 0, 6);
        var (world, walker, follower) = Follow(nav, new Vector3(8, 0, 6), Path("p", 1, To(up), To(down)), steps);
        Assert.Equal(new[] { 0, 1, 2 }, world.Nav.Planner.Plan(down, up, walker).Route!.Legs.Select(l => l.Room));
        RunUntil(world, () => follower.Index == 1, 900);
        Assert.InRange(Flat(walker, up), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(20, walker.Position.Y, 1);
        RunUntil(world, () => follower.Finished, 900);
        Assert.InRange(Flat(walker, down), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(0, walker.Position.Y, 1);
        Assert.Equal(0, follower.Nav!.PathErrors);
    }

    [Fact]
    public void Pushed_off_the_route_by_more_than_12_units_replans_from_where_it_stands()
    {
        var goal = new Vector3(110, 0, 8);
        var (world, walker, follower) = Follow(Hall(), new Vector3(4, 0, 8), Path("p", 1, To(goal)));
        Run(world, 30);
        var nav = follower.Nav!;
        Assert.Equal((1, NavMoveState.Walking), (nav.Plans, nav.State));
        walker.Controller.Push(new Vector2(0, 8), world.Combat.Level);   // 8: still on the route's segment within 12
        Run(world, 2);
        Assert.Equal(1, nav.Plans);
        walker.Controller.Push(new Vector2(0, 20), world.Combat.Level);
        Run(world, 2);
        Assert.Equal(2, nav.Plans);
        Assert.Equal(0, nav.PathErrors);
        RunUntil(world, () => follower.Finished, 900);
    }

    /// <summary>An ai2_dopath errand to (100, 0, 20) across <see cref="Hall"/>, and a wall the grid does not know at x 50..52.</summary>
    private static (LevelWorld World, ScriptedBrain Brain, List<string> Lines) Blocked()
    {
        var errand = Path("errand", 6, PathFollowerTests.Mode(PathMovementMode.Run), To(new Vector3(100, 0, 20)));
        var world = NavWorlds.World(Hall(), Away, new[] { Walker(new Vector3(8, 0, 20)) }, characters: Paths(errand),
            boxes: new[] { new Box(new Vector3(50, 0, -20), new Vector3(52, 40, 60)) });
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        world.Scripts.Execute("ai2_dopath walker errand");
        return (world, AiWorlds.Brain(world, "walker"), lines);
    }

    [Fact]
    public void No_progress_for_60_ticks_replans_and_four_failures_skip_the_point_with_a_nopath_line()
    {
        var (world, brain, lines) = Blocked();
        world.Step();
        var nav = brain.Current!.Nav!;
        var errors = new List<(int Tick, NavFailure Failure)>();
        nav.PathError += f => errors.Add((world.Tick, f));
        RunUntil(world, () => brain.Current?.Path.Name != "errand", 900);
        Assert.Equal(Enumerable.Repeat(NavFailure.NoProgress, 4), errors.Select(e => e.Failure));
        // Each try walks into the wall again and stands there 60 ticks without progress.
        Assert.All(errors.Zip(errors.Skip(1)), p => Assert.InRange(p.Second.Tick - p.First.Tick, NavMover.ProgressTicks, NavMover.ProgressTicks + 30));
        Assert.Equal(new[] { "nopath walker errand #1" }, world.Brains.PathErrors);
        Assert.Contains("nopath walker errand #1", lines);
        Assert.Empty(world.Brains.Unsticks);
        Assert.Null(brain.Current);   // the errand ended; no job: idle
    }

    [Fact]
    public void A_goal_that_moves_a_little_keeps_the_route_and_a_big_move_replans_at_most_every_20_ticks()
    {
        var nav = NavWorlds.FromMap(4,
            "..............................|..........",
            "..............................|..........",
            "..............................|..........",
            "..............................|..........");
        var world = NavWorlds.World(nav, Away, new[] { Walker(new Vector3(4, 0, 6)) });
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var mover = new NavMover(world, walker.Fighter);
        var goal = new Vector3(100, 0, 6);
        walker.Brain = new DelegateBrain((_, _) => new CombatIntent(mover.Step(goal, 4, true, false)));
        Run(world, 5);
        Assert.Equal(1, mover.Plans);

        // A little (half a unit a tick, 15 in all): the route stays, its end follows.
        for (int i = 0; i < 30; i++)
        {
            goal.Z = 6 + (i % 2 == 0 ? 0.5f : 0);
            goal.X += 0.5f;
            world.Step();
        }
        Assert.Equal(1, mover.Plans);
        Assert.Equal(goal.X, mover.Route!.Goal.X, 3);

        // A lot (10 units back and forth every tick) in the same room: a re-plan at most every 20 ticks.
        int before = mover.Plans;
        for (int i = 0; i < 60; i++)
        {
            goal.X = i % 2 == 0 ? 90 : 100;
            world.Step();
        }
        Assert.Equal(before + 3, mover.Plans);

        // Into the next room: at once.
        before = mover.Plans;
        goal = new Vector3(140, 0, 6);
        world.Step();
        Assert.Equal(before + 1, mover.Plans);
        Assert.Equal(1, mover.Route!.Legs[^1].Room);
        Assert.Equal(0, mover.PathErrors);
    }

    [Fact]
    public void A_pursuit_errand_with_no_route_ends_as_arrived_where_it_stands()
    {
        // Two rooms with door 1 locked between them; the guard in room 0 hears a gunshot of Konoko's in room 1.
        var two = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var guard = SpawnTests.Placement(2, "guard") with { Position = new Vector3(8, 0, 8), Scripts = CharacterScripts.None };
        var world = NavWorlds.World(two, new Vector3(88, 0, 8), new[] { guard },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 8), DoorFlags.InitialLocked, yaw: 90) });
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        var brain = AiWorlds.Brain(world, "guard");
        var at = brain.Character.Fighter.Position;
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        RunUntil(world, () => world.Brains.PathErrors.Count > 0, 120);
        Assert.Equal(new[] { "nopath guard pursuit #1" }, world.Brains.PathErrors);
        Run(world, 30);
        Assert.Null(brain.Errand);
        Assert.Equal(AiState.Pursuit, brain.State);
        Assert.NotEqual(CharacterPursuit.GoTo, brain.Ai.Mode);   // arrived: it looks around where it stands
        Assert.InRange(Vector3.Distance(at, brain.Character.Fighter.Position), 0, 3);
        Assert.Single(world.Brains.PathErrors);
        Assert.Empty(world.Brains.Unsticks);
    }

    [Fact]
    public void Without_navigation_it_walks_straight_and_unsticks_as_in_5a()
    {
        var flag = Flag(1, 0, 150);
        var path = Path("p", 1, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2));
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var (world, walker, _) = PathFollowerTests.World(new[] { flag, Flag(2, -100, 0) }, new[] { path }, collision: wall);
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        var follower = new PathFollower(path, world.Data.Objects.Flags);
        walker.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        var skipped = new List<int>();
        follower.Unstuck += (_, i) => skipped.Add(i);
        RunUntil(world, () => follower.Index > 0, 600);
        Assert.Equal(new[] { 0 }, skipped);
        Assert.Null(follower.Nav);
        Assert.False(world.Nav.Available);
        Assert.Equal(new[] { "warning: the level has no navigation, characters walk straight (walker first)" }, lines);
    }

    [Fact]
    public void A_start_outside_every_room_walks_straight_to_rejoin_the_graph()
    {
        var goal = new Vector3(60, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(-40, 0, 26), Path("p", 1, To(goal)));
        world.Step();
        Assert.Equal((NavMoveState.Straight, NavFailure.StartOutside), (follower.Nav!.State, follower.Nav.LastFailure));
        Assert.True(walker.Intent.Move.Moving);
        RunUntil(world, () => follower.Nav.Route is not null, 300);
        Assert.Equal(0, world.Nav.RoomOf(walker));
        RunUntil(world, () => follower.Finished, 900);
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(0, follower.Nav.PathErrors);
    }

    [Fact]
    public void Sixty_ticks_of_moving_into_a_wall_log_one_wallrun()
    {
        var (world, brain, lines) = Blocked();
        RunUntil(world, () => world.Brains.WallRuns.Count > 0, 600);
        Assert.Equal(new[] { "wallrun walker path errand #1" }, world.Brains.WallRuns);
        Assert.Contains("wallrun walker path errand #1", lines);
        RunUntil(world, () => brain.Current is null, 900);   // re-plans and the skip do not log it again
        Assert.Single(world.Brains.WallRuns);
    }

    [Fact]
    public void Route_state_is_in_the_hash()
    {
        LevelWorld Make() => Blocked().World;
        var one = Make();
        var two = Make();
        for (int i = 0; i < 100; i++)
        {
            one.Step();
            two.Step();
            Assert.Equal(one.StateHash(), two.StateHash());
        }
        AiWorlds.Brain(one, "walker").Current!.Nav!.Reset();
        Assert.NotEqual(one.StateHash(), two.StateHash());
    }

    /// <summary>Takes the whole budget in the Timer phase of the next tick (it is added after the navigation system).</summary>
    private sealed class Hog(LevelWorld world) : ILevelSystem
    {
        public bool On { get; set; }

        public void Register(CommandRegistry commands)
        {
        }

        public void Step(LevelPhase phase)
        {
            if (phase != LevelPhase.Timer || !On) return;
            On = false;
            Assert.True(world.Nav.TryReserve(world.Player!, world.Tick));
            world.Nav.Release(world.Player!, NavSystem.ExpansionsPerTick);
        }

        public void Hash(StateHasher hasher)
        {
        }
    }

    [Fact]
    public void While_its_request_is_queued_it_stands()
    {
        var goal = new Vector3(68, 0, 12);
        var (world, walker, follower) = Follow(Crate(), new Vector3(8, 0, 12), Path("p", 1, To(goal)));
        var hog = new Hog(world) { On = true };
        world.Add(hog);
        var at = walker.Position;
        world.Step();
        Assert.Equal(NavMoveState.Planning, follower.Nav!.State);
        Assert.False(walker.Intent.Move.Moving);
        Assert.Equal(new[] { walker }, world.Nav.Queue);
        Assert.Equal(at, walker.Position);
        world.Step();
        Assert.Equal(NavMoveState.Walking, follower.Nav.State);
        Assert.True(walker.Intent.Move.Moving);
        Assert.Empty(world.Nav.Queue);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/PathFollowerTests.cs`, insert before the class's closing `}` (after
`Resume_with_return_to_nearest_picks_the_nearest_movement_point`):
```csharp

    [Fact]
    public void ReturnToNearest_and_movement_modes_keep_their_meaning_on_nav()
    {
        // A hall (x 0..116, z 0..44) with navigation: the walker routes, and modes and ReturnToNearest work as on 5a's straight lines.
        var nav = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray());
        var points = new[] { new Vector3(20, 0, 8), new Vector3(60, 0, 8), new Vector3(100, 0, 8) };
        foreach (var (mode, walk) in new[] { (PathMovementMode.Walk, true), (PathMovementMode.Run, false) })
        {
            var path = Path("n", 1, true, new[] { Mode(mode) }.Concat(points.Select(p => new PathPoint(P.MoveToPoint, Point: p))).ToArray());
            var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(4, 0, 30) };
            var world = NavWorlds.World(nav, new Vector3(-400, 0, -400), new[] { walker });
            var fighter = world.Characters.Find(BslValue.Of("walker"))!;
            var follower = Follow(world, fighter, path);
            Run(world, 10);
            Assert.Equal((NavMoveState.Walking, walk, false), (follower.Nav!.State, fighter.Fighter.Intent.Move.Walk, fighter.Fighter.Intent.Move.Crouch));
            Assert.True(fighter.Fighter.Intent.Move.Moving);

            follower.Resume(new Vector2(96, 30));
            Assert.Equal(3, follower.Index);   // the point nearest to (96, 30)
            Assert.Equal((NavMoveState.Idle, 0), (follower.Nav.State, follower.Nav.Plans));
            world.Step();
            Assert.Equal(1, follower.Nav.Plans);
            Assert.Equal(points[2], follower.Nav.Route!.Goal);
        }
    }
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavMoverTests|FullyQualifiedName~PathFollowerTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'NavMover' could not be found` (and
`NavMoveState`, `PathFollower.Nav`, `ScriptedBrains.PathErrors`, `WallRuns`, …).

- [ ] **Step 4: The route follower**

In `src/OniNextgen.Simulation/Nav/NavPlanner.cs`, replace:
```csharp
/// <summary>Why a plan failed.</summary>
public enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath }
```
with:
```csharp
/// <summary>Why a plan failed (<see cref="NoProgress"/>: a walker made no progress on its route; added in Task 5).</summary>
public enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath, NoProgress }
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
```
with:
```csharp
    /// <summary>The feet's last collision move (on the ground or in the air) and what it hit (the ruling "Wall runs").</summary>
    public CollisionMove LastMove { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
```
and replace:
```csharp
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
```
with:
```csharp
        LastMove = moved;
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
```
and replace:
```csharp
        Position = moved.Position;
        _lastVelocity = Vector2.Zero;
```
with:
```csharp
        LastMove = moved;
        Position = moved.Position;
        _lastVelocity = Vector2.Zero;
```

Create `src/OniNextgen.Simulation/Nav/NavMover.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>What a character's route following is doing.</summary>
public enum NavMoveState
{
    Idle,

    /// <summary>Its grid search waits for the budget (it stands).</summary>
    Planning,

    Walking,
    WaitingForDoor,
    Yielding,

    /// <summary>The last waypoint of the goal's room is reached.</summary>
    Arrived,

    /// <summary>The last plan failed (a path error); it stands until the next try.</summary>
    Failed,

    /// <summary>No navigation, or it stands outside every room: it walks straight (5a, with the unstick rule).</summary>
    Straight,
}

/// <summary>
/// One character's route following (R-Nav; rulings "Following", "Path errors", "Wall runs"): a route over the room graph
/// (<see cref="NavPlanner.Plan"/>), each room refined into grid waypoints when the walker enters it
/// (<see cref="NavPlanner.Refine"/>, within the tick's budget: <see cref="NavSystem.TryReserve"/>), followed by steering
/// straight at the next waypoint; a waypoint counts as reached within <see cref="WaypointReach"/> units or once passed
/// (its segment's end projected behind the walker), the last one of a room is the crossing into the next. It re-plans
/// from where it stands when (a) the overlay changed a room of the rest of the route after it was planned
/// (<see cref="NavSystem.RoomVersion"/>), (b) it is more than <see cref="OffRouteDistance"/> units off its segment,
/// (c) the goal moved: less than <see cref="GoalMoveTolerance"/> within the goal's room keeps the route and only moves
/// its end (the last room's waypoints are searched again only when the walker is in it and the straight way to the new
/// goal is not clear); a bigger move re-plans at most every <see cref="GoalReplanTicks"/> ticks, at once when the goal
/// left the planned goal room; (d) it came less than <see cref="ProgressDistance"/> units closer to its waypoint in
/// <see cref="ProgressTicks"/> ticks of walking. A failed plan (goal outside every room, no route, no grid path even with
/// impassable cells) and a no-progress re-plan count one path error (<see cref="PathError"/>); after a failure it stands
/// and tries again after <see cref="ProgressTicks"/> ticks. A start outside every room (or a level without navigation)
/// walks straight at the goal, trying to plan again every <see cref="GoalReplanTicks"/> ticks. Moving into a wall
/// (<see cref="CharacterController.LastMove"/>) for <see cref="WallRunTicks"/> consecutive ticks with less than
/// <see cref="ProgressDistance"/> units of progress raises <see cref="WallRun"/> once until the next <see cref="Reset"/>
/// (once per path point).
/// </summary>
public sealed class NavMover
{
    public const float WaypointReach = 2f, OffRouteDistance = 12f, GoalMoveTolerance = 8f, ProgressDistance = 2f;
    public const int ProgressTicks = 60, MaxPathErrors = 4, WallRunTicks = 60, GoalReplanTicks = 20;

    private readonly LevelWorld _world;
    private readonly Fighter _self;
    private readonly List<Vector2> _waypoints = new();
    private Vector2 _from;
    private Vector3 _goal;
    private int _goalRoom = -1;
    private bool _refined;
    private int _plannedAt = int.MinValue / 2;
    private int _retryAt;
    private float _best = float.PositiveInfinity;
    private int _stall;
    private int _wallTicks, _lastStep = int.MinValue / 2;
    private float _wallFrom;
    private bool _wallLogged, _moved;

    public NavMover(LevelWorld world, Fighter self)
    {
        _world = world;
        _self = self;
    }

    public NavMoveState State { get; private set; }
    public NavRoute? Route { get; private set; }

    /// <summary>The route's room being walked (an index into <see cref="NavRoute.Legs"/>).</summary>
    public int Leg { get; private set; }

    /// <summary>The current room's grid waypoints (Oni x, z), ending at its crossing or the goal.</summary>
    public IReadOnlyList<Vector2> Waypoints => _waypoints;

    /// <summary>The waypoint walked to (an index into <see cref="Waypoints"/>).</summary>
    public int Waypoint { get; private set; }

    /// <summary>Path errors since the last <see cref="Reset"/> (the 4-error skip counts them per point).</summary>
    public int PathErrors { get; private set; }

    /// <summary>Plans made since the last <see cref="Reset"/>.</summary>
    public int Plans { get; private set; }

    public NavFailure LastFailure { get; private set; }

    public event Action<NavFailure>? PathError;
    public event Action? WallRun;

    /// <summary>
    /// One tick towards <paramref name="goal"/>: the intent to the next waypoint (walking, crouched as asked), or none
    /// while it plans, has failed, or has arrived (<see cref="State"/> tells). <paramref name="arrive"/> is the leg's
    /// arrival distance (the caller checks the goal itself).
    /// </summary>
    public MovementIntent Step(Vector3 goal, float arrive, bool walk, bool crouch)
    {
        int tick = _world.Tick;
        TrackWall(tick);
        var nav = _world.Nav;
        if (!nav.Available)
        {
            nav.WarnUnavailable(_world.NameOf(_self));
            State = NavMoveState.Straight;
            return Straight(goal, walk, crouch);
        }
        if (State == NavMoveState.Failed && tick < _retryAt) return Stand();
        if (State == NavMoveState.Straight && tick - _plannedAt < GoalReplanTicks) return Straight(goal, walk, crouch);
        if (Route is null || State is NavMoveState.Failed or NavMoveState.Straight || MustReplan(goal, tick))
        {
            if (!Plan(goal, tick)) return State == NavMoveState.Straight ? Straight(goal, walk, crouch) : Stand();
        }
        if (!_refined && !Refine(tick)) return Stand();

        var ground = _self.Ground;
        while (true)
        {
            while (Waypoint < _waypoints.Count && Reached(ground, _waypoints[Waypoint]))
            {
                _from = _waypoints[Waypoint++];
                ResetProgress();
            }
            if (Waypoint < _waypoints.Count) break;
            if (Leg + 1 >= Route!.Legs.Count)
            {
                State = NavMoveState.Arrived;
                return Stand();
            }
            Leg++;
            _refined = false;
            if (!Refine(tick)) return Stand();
        }

        var target = _waypoints[Waypoint];
        float distance = Vector2.Distance(ground, target);
        if (distance < _best - ProgressDistance || float.IsPositiveInfinity(_best))
        {
            _best = distance;
            _stall = 0;
        }
        else if (++_stall >= ProgressTicks)
        {
            Fail(NavFailure.NoProgress, tick);   // re-plans on the next tick
            return Stand();
        }
        State = NavMoveState.Walking;
        return Go(target - ground, walk, crouch);
    }

    /// <summary>Forgets the route and the path errors (a new point, a new path).</summary>
    public void Reset()
    {
        Route = null;
        _waypoints.Clear();
        Leg = Waypoint = 0;
        State = NavMoveState.Idle;
        PathErrors = Plans = 0;
        LastFailure = NavFailure.None;
        _refined = false;
        _goalRoom = -1;
        _plannedAt = int.MinValue / 2;
        _retryAt = 0;
        ResetProgress();
        _wallTicks = 0;
        _wallLogged = false;
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((int)State);
        hasher.Add(Leg);
        hasher.Add(Waypoint);
        hasher.Add(PathErrors);
        hasher.Add(Plans);
        hasher.Add(Route?.Version ?? -1);
        hasher.Add(Route?.Legs.Count ?? -1);
        hasher.Add(_waypoints.Count);
        hasher.Add(_goal);
        hasher.Add(_stall);
        hasher.Add(_wallTicks);
    }

    /// <summary>Re-plan triggers (a)–(c); a small goal move within its room only moves the route's end.</summary>
    private bool MustReplan(Vector3 goal, int tick)
    {
        var nav = _world.Nav;
        var route = Route!;
        for (int i = Leg; i < route.Legs.Count; i++)
            if (nav.RoomVersion(route.Legs[i].Room) > route.Version) return true;   // (a)
        if (_refined && Waypoint < _waypoints.Count && OffSegment(_self.Ground) > OffRouteDistance) return true;   // (b)
        if (goal == _goal) return false;
        int room = nav.Locator.RoomAt(goal, _goalRoom);
        if (room != _goalRoom) return true;   // (c) it left the planned goal room
        float moved = Vector2.Distance(new Vector2(goal.X, goal.Z), new Vector2(_goal.X, _goal.Z));
        if (moved >= GoalMoveTolerance) return tick - _plannedAt >= GoalReplanTicks;
        MoveEnd(goal);
        return false;
    }

    /// <summary>A small goal move: the route's last leg ends at the new goal; walking the last room, its last waypoint moves too when the way there is clear.</summary>
    private void MoveEnd(Vector3 goal)
    {
        var route = Route!;
        var floor = goal with { Y = NavGraph.FloorAt(_world.Nav.Graph.Rooms[_goalRoom], new Vector2(goal.X, goal.Z)) };
        var legs = route.Legs.ToArray();
        legs[^1] = legs[^1] with { Crossing = floor };
        Route = route with { Legs = legs, Goal = floor };
        _goal = goal;
        if (Leg != legs.Length - 1 || !_refined) return;
        var end = new Vector2(goal.X, goal.Z);
        var start = Waypoint > 0 ? _waypoints[Waypoint - 1] : _from;
        var grid = _world.Nav.GridFor(_goalRoom) ?? _world.Nav.Graph.Rooms[_goalRoom].Grid;
        if (grid is null || Waypoint == _waypoints.Count - 1 && RoomGridSearch.RayClear(grid, start, end, 1, null)) _waypoints[^1] = end;
        else _refined = false;
    }

    /// <summary>Plans a route from where it stands; false: no route this tick (failed, or walking straight).</summary>
    private bool Plan(Vector3 goal, int tick)
    {
        var nav = _world.Nav;
        _plannedAt = tick;
        _goal = goal;
        var plan = nav.Planner.Plan(_self.Position, goal, _self, nav.RoomOf(_self));
        Plans++;
        if (plan.Failure is NavFailure.StartOutside or NavFailure.NoNavigation)
        {
            Route = null;
            State = NavMoveState.Straight;
            LastFailure = plan.Failure;
            return false;
        }
        if (plan.Route is not { } route)
        {
            Fail(plan.Failure, tick);
            return false;
        }
        Route = route;
        _goalRoom = route.Legs[^1].Room;
        Leg = 0;
        _refined = false;
        return true;
    }

    /// <summary>The grid waypoints of the current room, within the tick's budget; false: queued (it stands) or failed.</summary>
    private bool Refine(int tick)
    {
        var nav = _world.Nav;
        if (!nav.TryReserve(_self, tick))
        {
            State = NavMoveState.Planning;
            return false;
        }
        var status = nav.Planner.Refine(Route!, Leg, _self.Position, _self, nav.Search, _waypoints);
        nav.Release(_self, nav.Planner.RefineExpanded);
        if (status == NavSearchStatus.NoPath)
        {
            Fail(NavFailure.NoGridPath, tick);
            return false;
        }
        _refined = true;
        Waypoint = 0;
        _from = _self.Ground;
        ResetProgress();
        State = NavMoveState.Walking;
        return true;
    }

    private void Fail(NavFailure failure, int tick)
    {
        Route = null;
        _refined = false;
        _waypoints.Clear();
        State = NavMoveState.Failed;
        LastFailure = failure;
        PathErrors++;
        _retryAt = failure == NavFailure.NoProgress ? tick + 1 : tick + ProgressTicks;
        ResetProgress();
        PathError?.Invoke(failure);
    }

    private bool Reached(Vector2 ground, Vector2 waypoint)
    {
        if (Vector2.Distance(ground, waypoint) <= WaypointReach) return true;
        var segment = waypoint - _from;
        float length = segment.LengthSquared();
        return length > 1e-6f && Vector2.Dot(ground - _from, segment) >= length;   // passed it
    }

    private float OffSegment(Vector2 ground)
    {
        var a = _from;
        var d = _waypoints[Waypoint] - a;
        float t = d.LengthSquared() < 1e-12f ? 0 : Math.Clamp(Vector2.Dot(ground - a, d) / d.LengthSquared(), 0, 1);
        return Vector2.Distance(ground, a + d * t);
    }

    private MovementIntent Straight(Vector3 goal, bool walk, bool crouch) => Go(new Vector2(goal.X, goal.Z) - _self.Ground, walk, crouch);

    private MovementIntent Go(Vector2 to, bool walk, bool crouch)
    {
        float length = to.Length();
        _moved = length > 1e-4f;
        return _moved ? new MovementIntent(to / length, Walk: walk, Crouch: crouch) : Stand();
    }

    private MovementIntent Stand()
    {
        _moved = false;
        return MovementIntent.None;
    }

    private void ResetProgress()
    {
        _best = float.PositiveInfinity;
        _stall = 0;
    }

    /// <summary>
    /// The ruling "Wall runs": counts the ticks it moved (the last step's intent) into a wall (the controller's last
    /// move) without coming <see cref="ProgressDistance"/> closer to its waypoint; a step that is not the next tick's
    /// starts the count again.
    /// </summary>
    private void TrackWall(int tick)
    {
        bool consecutive = tick == _lastStep + 1;
        _lastStep = tick;
        var target = _refined && Waypoint < _waypoints.Count ? _waypoints[Waypoint] : new Vector2(_goal.X, _goal.Z);
        float distance = Vector2.Distance(_self.Ground, target);
        if (!consecutive || !_moved || !_self.Controller.LastMove.HitWall)
        {
            _wallTicks = 0;
            return;
        }
        if (_wallTicks++ == 0) _wallFrom = distance;
        if (_wallTicks < WallRunTicks || _wallFrom - distance >= ProgressDistance || _wallLogged) return;
        _wallLogged = true;
        WallRun?.Invoke();
    }
}
```

- [ ] **Step 5: PathFollower on Nav**

In `src/OniNextgen.Simulation/Level/PathFollower.cs`, replace:
```csharp
/// done. Between points the character walks or runs straight at the target with the normal controller and its wall
/// sliding; when it has not come 2 units closer in 120 ticks the point is skipped at once (<see cref="Unstuck"/>). A
/// point whose flag the level lacks is skipped with a missing-object warning. Looks, glances and scans are instant
/// no-ops (no head aim exists in 5a): a guard turns to its flag's facing and waits.
```
with:
```csharp
/// done. Between points the character follows a route (R-Nav, <see cref="NavMover"/>, made on its first move): rooms,
/// grid waypoints, re-plans; the route's end counts as arrival (a goal in blocked cells ends at the nearest free cell);
/// <see cref="NavMover.MaxPathErrors"/> path errors on one point skip it (<see cref="PathSkipped"/>, the original's
/// patrol rule). Where there is no route to follow (a level without navigation, a character outside every room) it walks
/// or runs straight at the target with the normal controller and its wall sliding, and when it has not come 2 units
/// closer in 120 ticks the point is skipped at once (<see cref="Unstuck"/>; 5a's rule, kept only there). A point whose
/// flag the level lacks is skipped with a missing-object warning. Looks, glances and scans are instant no-ops (no head
/// aim exists in 5a): a guard turns to its flag's facing and waits.
```
and replace:
```csharp
    public PatrolPath Path { get; }
```
with:
```csharp
    public PatrolPath Path { get; private set; }

    /// <summary>The route follower of the current move (null before the first move, and on a level without navigation).</summary>
    public NavMover? Nav { get; private set; }
```
and replace:
```csharp
    /// <summary>A point was skipped because the character made no progress towards it (the path and the point's index).</summary>
    public event Action<PatrolPath, int>? Unstuck;
```
with:
```csharp
    /// <summary>
    /// A point was skipped because the character made no progress towards it walking straight (the path and the point's
    /// index): only where it has no route (5a's rule).
    /// </summary>
    public event Action<PatrolPath, int>? Unstuck;

    /// <summary>A point was skipped after <see cref="NavMover.MaxPathErrors"/> path errors (the path and the point's index).</summary>
    public event Action<PatrolPath, int>? PathSkipped;

    /// <summary>The route follower logged a wall run on the current point (the ruling "Wall runs").</summary>
    public event Action? WallRun;
```
and replace:
```csharp
    /// R-Move: towards <paramref name="target"/> until within <paramref name="distance"/> (horizontally); then, when
    /// <paramref name="advance"/>, the next point (null: the caller goes on in this tick). Skips the point when stuck.
```
with:
```csharp
    /// R-Move: towards <paramref name="target"/> until within <paramref name="distance"/> (horizontally) or at the route's
    /// end; then, when <paramref name="advance"/>, the next point (null: the caller goes on in this tick). On a route it
    /// skips the point after <see cref="NavMover.MaxPathErrors"/> path errors; walking straight, when stuck.
```
and replace:
```csharp
        if (d < _best - StuckProgress || float.IsPositiveInfinity(_best))
```
with:
```csharp
        if (world.Nav.Available)
        {
            if (Gait(self, out bool walking, out bool crouching) is { } crouchFirst) return crouchFirst;
            if (Nav is null)
            {
                Nav = new NavMover(world, self);
                Nav.WallRun += () => WallRun?.Invoke();
            }
            var routed = Nav.Step(target, distance, walking, crouching);
            switch (Nav.State)
            {
                case NavMoveState.Arrived:
                    if (advance) Next();
                    return null;
                case NavMoveState.Failed when Nav.PathErrors >= NavMover.MaxPathErrors:
                    int skipped = Index;
                    Next();
                    PathSkipped?.Invoke(Path, skipped);
                    return null;
                case not NavMoveState.Straight:
                    return routed;
            }
        }
        else world.Nav.WarnUnavailable(world.NameOf(self));
        // Straight (5a, the ruling "Path errors": no navigation or outside every room): the unstick rule.
        if (d < _best - StuckProgress || float.IsPositiveInfinity(_best))
```
and replace:
```csharp
        bool walk = Mode is PathMovementMode.ByAlertLevel or PathMovementMode.Walk or PathMovementMode.WalkNoAim or PathMovementMode.Creep;
        // Creep and crouch move crouched when the class can (strikers have no crouch walk: they walk upright).
        bool crouch = Mode is (PathMovementMode.Crouch or PathMovementMode.Creep)
                      && self.Moves.Candidates(AnimationState.Crouch, walk ? AnimationType.CrouchWalk : AnimationType.CrouchRun,
                          self.Controller.Varient).Count > 0;
        // Crouch first, then move: a crouch pressed while moving would be a forward roll (movement.md §6).
        if (crouch && CharacterController.Group(self.Controller.State) is not (CharacterController.StateGroup.Crouched
                or CharacterController.StateGroup.CrouchMoving))
            return new MovementIntent(Vector2.Zero, Crouch: true);
        return new MovementIntent(to / d, Walk: walk, Crouch: crouch);
```
with:
```csharp
        if (Gait(self, out bool walk, out bool crouch) is { } first) return first;
        return new MovementIntent(to / d, Walk: walk, Crouch: crouch);
    }

    /// <summary>
    /// Walk or run, crouched or not, by the movement mode; the crouch-only intent while it must crouch before moving
    /// (null: it may move).
    /// </summary>
    private MovementIntent? Gait(Fighter self, out bool walk, out bool crouch)
    {
        walk = Mode is PathMovementMode.ByAlertLevel or PathMovementMode.Walk or PathMovementMode.WalkNoAim or PathMovementMode.Creep;
        // Creep and crouch move crouched when the class can (strikers have no crouch walk: they walk upright).
        crouch = Mode is (PathMovementMode.Crouch or PathMovementMode.Creep)
                 && self.Moves.Candidates(AnimationState.Crouch, walk ? AnimationType.CrouchWalk : AnimationType.CrouchRun,
                     self.Controller.Varient).Count > 0;
        // Crouch first, then move: a crouch pressed while moving would be a forward roll (movement.md §6).
        if (crouch && CharacterController.Group(self.Controller.State) is not (CharacterController.StateGroup.Crouched
                or CharacterController.StateGroup.CrouchMoving))
            return new MovementIntent(Vector2.Zero, Crouch: true);
        return null;
    }

    /// <summary>
    /// A pursuit's moving goal (ruling "Following" (c)): the current move point's position becomes
    /// <paramref name="point"/> without starting the point again, so its route adapts instead of being planned anew.
    /// </summary>
    internal void Retarget(Vector3 point)
    {
        if (Index >= Path.Points.Count || Path.Points[Index].Type is not (PathPointType.MoveToPoint or PathPointType.MoveThroughPoint)) return;
        var points = Path.Points.ToArray();
        points[Index] = points[Index] with { Point = point };
        Path = Path with { Points = points };
        _best = float.PositiveInfinity;
        _stuck = 0;
```
and replace:
```csharp
    }

    /// <summary>MoveNear/MoveThrough: their distance, 0 meaning arrival (R-Arrive).</summary>
```
with:
```csharp
        Nav?.Reset();
    }

    /// <summary>MoveNear/MoveThrough: their distance, 0 meaning arrival (R-Arrive).</summary>
```

- [ ] **Step 6: The brains: errands, logs, hash**

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`, replace:
```csharp
/// <c>ai2_doalarm</c>, or the AI's FindAlarm, sends it running straight to a console's marker (an errand like
/// <c>ai2_dopath</c>); on arrival it uses the console (<see cref="Consoles.Use"/>) and goes back to its job; after
/// <see cref="AlarmGiveUpTicks"/> ticks it gives up. Path finding is milestone 5b-2.
```
with:
```csharp
/// <c>ai2_doalarm</c>, or the AI's FindAlarm, sends it running to a console's marker (an errand like
/// <c>ai2_dopath</c>); on arrival it uses the console (<see cref="Consoles.Use"/>) and goes back to its job; after
/// <see cref="AlarmGiveUpTicks"/> ticks it gives up. R-Nav (5b-2): every path leg is routed (<see cref="PathFollower"/>
/// on <see cref="NavMover"/>); a pursuit's moving point keeps its errand and moves its goal; a pursuit errand with a
/// path error ends where the AI stands as if arrived (logged as <c>nopath</c>); skipped points and wall runs are logged.
```
and replace:
```csharp
    /// <summary>A pursuit's errand to <paramref name="to"/> (a new one when the point moves); its end is the AI's arrival.</summary>
    private MovementIntent GoTo(Fighter self, Vector3 to, bool run)
    {
        if (_errand is null || _errandTo != to)
        {
            var path = new PatrolPath(0, PursuitPath, -1, false, new[]
            {
                new PathPoint(PathPointType.MovementMode, Value: (int)(run ? PathMovementMode.Run : PathMovementMode.Walk)),
                new PathPoint(PathPointType.MoveThroughPoint, Distance: AiBrain.ArriveDistance, Point: to),
            });
            _errand = new PathFollower(path, _world.Data.Objects.Flags);
            _errand.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
            _errandTo = to;
        }
        var move = _errand.Step(_world, self);
```
with:
```csharp
    /// <summary>
    /// A pursuit's errand to <paramref name="to"/>; when the point moves, the errand keeps its route and moves its goal
    /// (ruling "Following" (c)). Its end is the AI's arrival, and so is a path error (ruling "Path errors": a locked door
    /// ends the chase where the AI stands, logged as <c>nopath</c>).
    /// </summary>
    private MovementIntent GoTo(Fighter self, Vector3 to, bool run)
    {
        var mode = run ? PathMovementMode.Run : PathMovementMode.Walk;
        if (_errand is null)
        {
            var path = new PatrolPath(0, PursuitPath, -1, false, new[]
            {
                new PathPoint(PathPointType.MovementMode, Value: (int)mode),
                new PathPoint(PathPointType.MoveThroughPoint, Distance: AiBrain.ArriveDistance, Point: to),
            });
            _errand = new PathFollower(path, _world.Data.Objects.Flags);
            Watch(_errand);
            _errandTo = to;
        }
        else if (_errandTo != to)
        {
            _errand.Mode = mode;
            _errand.Retarget(to);
            _errandTo = to;
        }
        var move = _errand.Step(_world, self);
        if (_errand.Nav is { State: NavMoveState.Failed } && !_errand.Finished)
        {
            _world.Brains.ReportPathError(Character, _errand.Path, _errand.Index);
            _arrived = true;
            DropErrand();
            return MovementIntent.None;
        }
```
and replace:
```csharp
        Current.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
```
with:
```csharp
        Watch(Current);
    }

    /// <summary>The logs of a path being followed: unsticks (straight only), 4-error skips and wall runs.</summary>
    private void Watch(PathFollower follower)
    {
        follower.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
        follower.PathSkipped += (p, index) => _world.Brains.ReportPathError(Character, p, index);
        follower.WallRun += () => _world.Brains.ReportWallRun(Character, follower.Activity);
```
and replace:
```csharp
/// [L]. A revived character's brain restarts its job; every skipped path point is logged as
/// <c>unstick &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c> (the ruling "Routes": 5b's first path-finding test set).
```
with:
```csharp
/// [L]. A revived character's brain restarts its job; every path point skipped walking straight is logged as
/// <c>unstick &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c> (the ruling "Routes": 5b's first path-finding test set),
/// every path error that skips a point or ends a pursuit as <c>nopath &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c>
/// and every wall run (R-Nav, ruling "Wall runs") as <c>wallrun &lt;character&gt; &lt;activity&gt;</c>.
```
and replace:
```csharp
    private readonly List<string> _unsticks = new();
```
with:
```csharp
    private readonly List<string> _unsticks = new(), _pathErrors = new(), _wallRuns = new();
```
and replace:
```csharp
    public void Register(CommandRegistry commands)
```
with:
```csharp
    /// <summary>Every <c>nopath …</c> line so far.</summary>
    public IReadOnlyList<string> PathErrors => _pathErrors;

    /// <summary>Every <c>wallrun …</c> line so far.</summary>
    public IReadOnlyList<string> WallRuns => _wallRuns;

    public void Register(CommandRegistry commands)
```
and replace:
```csharp
        }
    }

    /// <summary>The ruling "Routes": a skipped point is logged and kept.</summary>
    internal void ReportUnstuck(ScriptCharacter character, PatrolPath path, int index)
    {
        string line = $"unstick {character.Name} {path.Name} #{index}";
        _unsticks.Add(line);
```
with:
```csharp
            Hash(hasher, brain.Current?.Nav);
            Hash(hasher, brain.Errand?.Nav);
        }
    }

    private static void Hash(StateHasher hasher, NavMover? mover)
    {
        if (mover is null) hasher.Add(-1);
        else mover.Hash(hasher);
    }

    /// <summary>The ruling "Routes": a skipped point is logged and kept.</summary>
    internal void ReportUnstuck(ScriptCharacter character, PatrolPath path, int index) =>
        Report(_unsticks, $"unstick {character.Name} {path.Name} #{index}");

    /// <summary>The ruling "Path errors": a point skipped after four path errors, or a pursuit ended by one.</summary>
    internal void ReportPathError(ScriptCharacter character, PatrolPath path, int index) =>
        Report(_pathErrors, $"nopath {character.Name} {path.Name} #{index}");

    /// <summary>The ruling "Wall runs": 60 ticks of moving into a wall without progress, once per point.</summary>
    internal void ReportWallRun(ScriptCharacter character, string activity) =>
        Report(_wallRuns, $"wallrun {character.Name} {activity}");

    private void Report(List<string> lines, string line)
    {
        lines.Add(line);
```

- [ ] **Step 7: The checks print the new lines; the docs**

In `scripts/ai-check.sh`, replace:
```bash
# de-duplicated ("[SET]   unstick <character> <path> #<point>"). Pass: exit 0 (every stage of every run done, no script
```
with:
```bash
# de-duplicated ("[SET]   unstick <character> <path> #<point>"), and every navigation path error and wall run the same way
# ("[SET]   nopath <character> <path> #<point>", "[SET]   wallrun <character> <activity>"). Pass: exit 0 (every stage of every run done, no script
```
and replace:
```bash
      echo "$out" | grep -E '^unstick ' | sort -u | sed "s/^/[$set]   /" || true
```
with:
```bash
      echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u | sed "s/^/[$set]   /" || true
```

In `scripts/playthrough-check.sh`, replace:
```bash
# scripted character skipped as stuck, de-duplicated ("[SET]   unstick <character> <path> #<point>"). Pass: exit 0 (every
```
with:
```bash
# scripted character skipped as stuck, de-duplicated ("[SET]   unstick <character> <path> #<point>"), and its navigation path
# errors and wall runs the same way ("[SET]   nopath <character> <path> #<point>", "[SET]   wallrun <character> <activity>"). Pass: exit 0 (every
```
and replace:
```bash
    echo "$out" | grep -E '^unstick ' | sort -u | sed "s/^/[$set]   /" || true
```
with:
```bash
    echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u | sed "s/^/[$set]   /" || true
```

In `scripts/script-check.sh`, replace:
```bash
# "[SET]   unstick <character> <path> #<point>", once each (5b's path-finding test set; looping paths repeat them). A run that Godot aborts (exit 134)
```
with:
```bash
# "[SET]   unstick <character> <path> #<point>", once each (5b's path-finding test set; looping paths repeat them), and so
# do its navigation path errors and wall runs ("[SET]   nopath <character> <path> #<point>", "[SET]   wallrun <character>
# <activity>"). A run that Godot aborts (exit 134)
```
and replace:
```bash
    echo "$OUT" | grep -E '^unstick ' | sort -u | sed "s/^/[$set]   /" || true
```
with:
```bash
    echo "$OUT" | grep -E '^(unstick|nopath|wallrun) ' | sort -u | sed "s/^/[$set]   /" || true
```

In `docs/formats/scripted-characters.md` §16, replace:
```markdown
- **R-Arrive:** MoveTo/MoveAndFace/Guard arrive within 4 units (then turn to the flag's facing for face/guard
```
with:
```markdown
- **R-Move (5b-2, on Nav; `NavMover` under `PathFollower`):** every move between points (job paths, `ai2_dopath`,
  pursuit errands, alarm runs) follows a route (ai.md §5): rooms and their crossings, each room's grid waypoints
  searched when the walker enters it within the tick's search budget (it stands while its request waits), steered
  straight at the next waypoint, which counts as reached within 2 units or once passed. It re-plans from where it
  stands when a room of the rest of the route changed in the overlay (a lock, a jam, a hidden group), when it is more
  than 12 units off its segment, when the goal moved (under 8 units within the goal's room only the route's end moves;
  more at most every 20 ticks, at once when the goal leaves the planned room), and when it came less than 2 units
  closer to its waypoint in 60 ticks of walking. Path errors: a failed plan (goal in no room, no route, no grid path
  even across impassable marks) or a no-progress re-plan; it stands 60 ticks and tries again (a no-progress one at
  once); the fourth on one point skips it (`nopath <character> <path> #<point>`); a pursuit errand ends at its first
  (as if arrived, logged the same way). The route's end counts as arrival (a goal in blocked cells ends at the nearest
  free cell). Arrival distances, movement modes, crouch-first and ReturnToNearest keep their 5a meaning. The straight
  5a mover with its unstick rule remains only on a level without navigation (one printed warning) and for a character
  outside every room (it walks straight at the goal and tries to plan again every 20 ticks). Moving into a wall
  (`CharacterController.LastMove.HitWall`) for 60 consecutive ticks with less than 2 units of progress logs
  `wallrun <character> <activity>` once per point. A pursuit whose point moves keeps its errand and moves its goal.
- **R-Arrive:** MoveTo/MoveAndFace/Guard arrive within 4 units (then turn to the flag's facing for face/guard
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavMoverTests|FullyQualifiedName~PathFollowerTests|FullyQualifiedName~ScriptedBrainTests"`
Expected: PASS (NavMoverTests 13 passed; the 5a PathFollowerTests and ScriptedBrainTests unchanged and passing).

- [ ] **Step 9: Run the whole suite, build the game and run the checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1449 passed and 229 skipped without the data; 1678 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

Run, each from the repository root: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: all exit 0: walk 30 `ok` lines; duel 12 lines; range 22 lines; script-check every level of both sets
`errors=0` with only the allow-listed stubs; playthrough `stages 16/16 level 2 opening reached at tick 38801` on
both sets; ai-check level 1 `stages 6/6 finished at tick 6806` (both sets), level 2 `stages 4/4 finished at tick 5711`
(AE) / `5709` (vanilla). The printed lines (both sets alike unless named): playthrough `nopath Alarm_Bay4_Striker_2
Alarm_Bay4_Striker_2 #1`, `wallrun Alarm_Bay4_Striker_1 path Alarm_Bay4_Striker_1 #3` (the 5a unsticks
`Alarm_Bay4_Striker_1 #3` and `Alarm_Bay4_Striker_2 #3` are gone); ai-check level 1 those two and `nopath Bay1_Thug_1
pursuit #1` (door 16 locked: the chase ends where the guard stands, no wall run), level 2 `nopath hall_striker_2
hall_ambush_1 #1`; script-check levels 1 and 2 (AE) none; level 2 vanilla `nopath partner_cop_1 partner_1 #1`
(rooms 3 → 6 while the doors on the way are locked), `nopath partner_cop_1 partner_1 #2`, `nopath partner_cop_2
partner_2 #2` and `wallrun partner_cop_1 path partner_1 #2`, `wallrun partner_cop_2 path partner_2 #2` (both at door
21, a Manual door the movers open from Task 6 on); later levels: `nopath A_N1 patrol_01 #1`, `#4`, `D_N25 patrol_25
#2`, `#4`, `#6`, `#7`, `E_SuperNinja pursuit #1`, `IntroNinja patrol_00 #3`, `#4` and `unstick A_N8 patrol_08 #1`, `#2`,
`#7`, `sbg_ninja patrol_72 #0`, `#1` (AE; characters outside every room walk straight), recorded for later milestones.

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Simulation/Nav/NavMover.cs src/OniNextgen.Simulation/Nav/NavPlanner.cs \
  src/OniNextgen.Simulation/Level/PathFollower.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  src/OniNextgen.Simulation/CharacterController.cs \
  scripts/ai-check.sh scripts/playthrough-check.sh scripts/script-check.sh docs/formats/scripted-characters.md \
  tests/OniNextgen.Formats.Tests/Simulation/NavMoverTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/PathFollowerTests.cs \
  tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs
git commit -m "Task 5: Following routes (PathFollower on Nav)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 6: Doors and other characters on the move

The mover opens doors the original way (walk up, wait at the wait point until the door is passable, Manual doors by
walking within their radius), gives up on a door that will not open, and avoids other characters (side-step, yield by
id, re-plan with the blocker stamped).

Measured and ruled while building this task (the Rulings "Doors on the move", "Manual doors", "Avoidance": "Measured in
Task 6" / "Amended in Task 6"; ai.md §5 "Doors and other characters on the move", §9; level-objects.md §2.6):
- **Waiting:** the walker heads for the wait point as soon as it is within 20 units (`AvoidLookahead`) or the walker is
  inside the door's activation radius, walking the last 10 (`DoorApproach`): a run's stop slides about 10 units and a
  walk's about 4, so a walker that only began to stop inside the radius pushed into the panel. It stands once within 2
  units of the wait point **or nearer the door plane than it** (the slide), never turning back. Wait point: on the
  walker's side of the door plane, in line with the connection's midpoint, half the door quads' thickness along the
  normal + radius + 3 from the plane (`InDoorway`'s margin + 2), capped at the activation radius − 1.
- **Giving a door up:** a door it may no longer open, or a wait of 240 ticks, is one path error with the new
  `NavFailure.DoorShut` and a re-plan without the door (`NavSystem.Shun(who, door)`, cleared by the mover's `Reset`,
  i.e. at the next path point: the overlay's `MayCross` refuses a shunned door for that character). A lock bumps the
  overlay version first, so with another way round the walker re-plans without an error; without one the plan fails
  with `NoRoute`.
- **Manual doors:** opened with `Doors.Open(door, self)` once within the activation radius, as Task 1 measured [L].
  This is what lets the level 2 partner cops through door 21 (Task 5's `wallrun`/`nopath` there).
- **Avoidance:** a blocker is a living, colliding character (not `Ignore`) within 20 units ahead whose cylinder
  (radii + 1) the walker's segment crosses and that stands or comes the other way (characters going the same way are
  followed). The side point is beside the blocker at the cylinder's distance, its offset from the walker's line at most
  8 (`SideStep`); right first (so two walkers meeting head-on both keep right and pass), then left; the point and the
  way to it must be passable grid cells (not impassable or danger) with nobody else there. With neither, the higher
  id (or anyone facing a standing blocker) yields: it backs away from a coming blocker (walking backwards, facing it) or
  stands before a standing one, for up to 60 ticks, then stamps the blocker at once (`NavSystem.Stamp`, added) and
  re-plans. `NavMover.Ignore` (its target) is set by the pursuit errand (`Ai.CombatTarget ?? Ai.Focus`) and registered
  with `NavSystem.SetTarget` (added) so the target is not stamped for its searches either.
- **Synthetic maps** need near-wall rings (`,`) beside walls, like the data's grids: a 3.5-radius character on a clear
  cell next to an impassable one touches the wall.
- **Test support:** `NavWorlds.Door(…, float radius = 30, bool animated = true)` (a small activation radius; a class
  without animation never opens).
- The checks: see Step 8 (the vanilla level 2 partner cops now pass the Manual door 21;
  `wallrun` is gone from levels 1–2; every remaining level 1–2 `nopath` is a locked door on the only way).

**Files:**
- Modify: `src/OniNextgen.Simulation/Nav/NavMover.cs` (doors, avoidance), `src/OniNextgen.Simulation/Nav/NavSystem.cs` (`Shun`, `Unshun`, `Stamp`, `SetTarget`; stamps kept in one list), `src/OniNextgen.Simulation/Nav/NavPlanner.cs` (`NavFailure.DoorShut`), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (the pursuit sets `Ignore`), `docs/formats/ai.md` (§5 doors and avoidance; §9 the steering question), `docs/formats/level-objects.md` (§2.6 AIs on a route). `Doors.cs` is unchanged: `DoorState.BoundsMin`/`BoundsMax`/`Normal` and `Doors.Open` are internal and the mover is in the same assembly.
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/NavDoorTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/NavAvoidanceTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs` (`Door` radius and animation)

**Interfaces:**
- Consumes: Task 5 (`NavMover`, `PathFollower.Nav`); `Doors.Open` (internal), `DoorState` (`Closed`, `CanOpen`, `Manual`, `Phase`, internal `Normal`/`BoundsMin`/`BoundsMax`, `Door.Object.SquaredActivationRadius`), `NavGraph.DoorOn`/`Connections`, `CombatWorld.Fighters`, `Fighter.Collides`/`Id`/`Intent.Move`, `AiBrain.CombatTarget`/`Focus`.
- Produces:
  - `NavMover` gains `const int DoorWaitTicks = 240, YieldTicks = 60; const float AvoidLookahead = 20f, SideStep = 8f, DoorApproach = 10f`; `DoorState? WaitingFor`; `Fighter? YieldingTo`; `static Vector3 WaitPoint(DoorState door, NavConnection connection, Fighter self)`; `Fighter? Ignore { get; set; }`.
  - `NavFailure.DoorShut` (amended).
  - `NavSystem.Shun(Fighter who, DoorState door)`, `Unshun(Fighter who)`, `Stamp(Fighter who)`, `SetTarget(Fighter who, Fighter? target)` (added; hashed).
  - Test support: `NavWorlds.Door(int id, Vector3 at, DoorFlags flags = 0, float yaw = 0, float radius = 30, bool animated = true)`.

Shell setup as in Task 1.

- [ ] **Step 1: Doors that never open or open late, in the test support**

In `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`, replace:
```csharp
    /// degrees about Y, activation radius 30, its panel 15 above.
    /// </summary>
    public static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0, float yaw = 0)
    {
        var obj = new DoorObject((uint)(7000 + id), at, new Vector3(0, yaw, 0), "test_door", id, 0, flags,
            at + new Vector3(0, 16.5f, 0), 900, "", "", Array.Empty<ObjectEvent>());
        var panel = new SceneryObject(id, $"object_door_{id}", SceneryFlags.InUse, 0, id, 0, 65535,
            Matrix4x4.CreateTranslation(at + new Vector3(0, 15, 0)), Array.Empty<SceneryMesh>(), null, Array.Empty<EnvParticle>());
        return new LevelDoor(obj, new DoorClass("test_door", Slide, "door2_shrt", "door2_shrt", 0.5f), panel, null);
```
with:
```csharp
    /// degrees about Y, activation radius <paramref name="radius"/> (added in Task 6), its panel 15 above; without
    /// <paramref name="animated"/> its class has no animation, so it never opens (added in Task 6).
    /// </summary>
    public static LevelDoor Door(int id, Vector3 at, DoorFlags flags = 0, float yaw = 0, float radius = 30, bool animated = true)
    {
        var obj = new DoorObject((uint)(7000 + id), at, new Vector3(0, yaw, 0), "test_door", id, 0, flags,
            at + new Vector3(0, 16.5f, 0), radius * radius, "", "", Array.Empty<ObjectEvent>());
        var panel = new SceneryObject(id, $"object_door_{id}", SceneryFlags.InUse, 0, id, 0, 65535,
            Matrix4x4.CreateTranslation(at + new Vector3(0, 15, 0)), Array.Empty<SceneryMesh>(), null, Array.Empty<EnvParticle>());
        return new LevelDoor(obj, new DoorClass("test_door", animated ? Slide : null, "door2_shrt", "door2_shrt", 0.5f), panel, null);
```

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/NavDoorTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav's doors on the move (rulings "Doors on the move", "Manual doors"): waits, openings, locks, give-ups.</summary>
public class NavDoorTests
{
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>Two rooms (x 0..44 and 52..96, z 0..16) and a door frame at x 48 (z −2..14, midpoint (48, 0, 6)).</summary>
    private static LevelNavigation TwoRooms() => NavWorlds.FromMap(4,
        "............D............",
        "............D............",
        "............D............",
        "............D............");

    /// <summary>
    /// <see cref="TwoRooms"/> 40 deep, with a wall (ringed by near-wall cells) below the door frame and a ghost doorway at
    /// z 30..42 (a way round).
    /// </summary>
    private static LevelNavigation WayRound() => NavWorlds.FromMap(4,
        "............D............",
        "............D............",
        "............D............",
        "............D............",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "............|............",
        "............|............",
        "............|............");

    private static readonly Vector3 DoorAt = new(48, 0, 6);
    private static readonly Vector3 West = new(8, 0, 6), East = new(88, 0, 6);

    /// <summary>Door 1 in the frame (16 wide, facing along x).</summary>
    private static LevelDoor Door(DoorFlags flags = 0, float radius = 30, bool animated = true) =>
        NavWorlds.Door(1, DoorAt, flags, yaw: 90, radius: radius, animated: animated);

    /// <summary>A started world with the walker at <paramref name="from"/> following a run to <paramref name="to"/> alone.</summary>
    private static (LevelWorld World, Fighter Walker, PathFollower Follower) Walk(LevelNavigation nav, LevelDoor door, Vector3 from, Vector3 to)
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = from, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(nav, Away, new[] { walker }, new[] { door }, doorHalfWidth: 8);
        var fighter = world.Characters.Find(BslValue.Of("walker"))!;
        var follower = new PathFollower(Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Run), new PathPoint(P.MoveToPoint, Point: to)),
            world.Data.Objects.Flags);
        fighter.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return (world, fighter.Fighter, follower);
    }

    private static int RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return i;
            world.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void An_ai_walks_up_to_a_closed_door_waits_at_its_wait_point_and_goes_through_once_it_opens()
    {
        // An activation radius of 12: the door opens only once the walker is about at its wait point (7 from the door).
        var (world, walker, follower) = Walk(TwoRooms(), Door(radius: 12), West, East);
        var door = world.Doors.All[0];
        int waited = 0;
        Vector3? waitedAt = null;
        RunUntil(world, () =>
        {
            if (follower.Nav is { State: NavMoveState.WaitingForDoor } nav)
            {
                Assert.Same(door, nav.WaitingFor);
                if (!walker.Intent.Move.Moving)
                {
                    waited++;
                    waitedAt ??= walker.Position;
                }
            }
            return follower.Finished;
        }, 900);
        Assert.InRange(waited, 10, 60);   // the door's opening until its panels no longer fill the doorway
        var wait = NavMover.WaitPoint(door, world.Nav.Graph.Connections[world.Nav.Graph.ConnectionsOf(door)[0]], walker);
        Assert.InRange(Vector2.Distance(new Vector2(waitedAt!.Value.X, waitedAt.Value.Z), new Vector2(DoorAt.X - 7, DoorAt.Z)), 0,
            NavMover.WaypointReach + 0.5f);
        Assert.Equal(DoorAt.X + 7, wait.X, 3);   // seen from the far side now: the other side of the door
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
        Assert.Equal(1, world.Nav.RoomOf(walker));
    }

    [Fact]
    public void It_never_pushes_against_a_closed_door()
    {
        var (world, walker, follower) = Walk(TwoRooms(), Door(radius: 12), West, East);
        var door = world.Doors.All[0];
        RunUntil(world, () =>
        {
            Assert.False(door.Closed && walker.Controller.LastMove.HitWall && Math.Abs(walker.Position.X - DoorAt.X) < 10,
                $"pushing the closed door at tick {world.Tick}");
            return follower.Finished;
        }, 900);
    }

    [Fact]
    public void The_door_stays_open_while_it_is_in_the_doorway()
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = West, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(TwoRooms(), Away, new[] { walker }, new[] { Door() }, doorHalfWidth: 8);
        var fighter = world.Characters.Find(BslValue.Of("walker"))!;
        var follower = new PathFollower(Path("p", 1, new PathPoint(P.MoveToPoint, Point: DoorAt), new PathPoint(P.Pause, Frames: 100000)),
            world.Data.Objects.Flags);
        fighter.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        var door = world.Doors.All[0];
        RunUntil(world, () => follower.Index == 1, 600);
        for (int i = 0; i < 600; i++)
        {
            world.Step();
            Assert.False(door.Closed, $"closed at tick {world.Tick}");
        }
    }

    [Fact]
    public void A_locked_door_is_routed_around_when_another_way_exists()
    {
        var (world, walker, follower) = Walk(WayRound(), Door(DoorFlags.InitialLocked), West, East);
        bool waited = false;
        RunUntil(world, () =>
        {
            waited |= follower.Nav?.WaitingFor is not null;
            return follower.Finished;
        }, 1200);
        Assert.False(waited);
        Assert.True(world.Doors.All[0].Closed);
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void A_door_that_locks_while_an_ai_waits_at_it_sends_it_another_way_or_ends_the_leg_with_a_path_error()
    {
        // A door that never opens (its class has no animation): the walker waits at it; then the door is locked.
        foreach (bool wayRound in new[] { true, false })
        {
            var (world, walker, follower) = Walk(wayRound ? WayRound() : TwoRooms(), Door(animated: false), West, East);
            RunUntil(world, () => follower.Nav?.State == NavMoveState.WaitingForDoor && !walker.Intent.Move.Moving, 600);
            var errors = new List<NavFailure>();
            follower.Nav!.PathError += errors.Add;
            world.Scripts.Execute("door_lock 1");
            if (wayRound)
            {
                RunUntil(world, () => follower.Finished, 1200);   // re-planned within the tick: round by the ghost doorway
                Assert.Empty(errors);
                Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
            }
            else
            {
                world.Step();
                Assert.Equal(new[] { NavFailure.NoRoute }, errors);
                Assert.Equal(NavMoveState.Failed, follower.Nav.State);
                Assert.False(walker.Intent.Move.Moving);
            }
        }
    }

    [Fact]
    public void A_wait_longer_than_240_ticks_replans_without_that_door()
    {
        var (world, walker, follower) = Walk(WayRound(), Door(animated: false), West, East);
        RunUntil(world, () => follower.Nav?.State == NavMoveState.WaitingForDoor, 600);
        int from = world.Tick;
        var errors = new List<(int Tick, NavFailure Failure)>();
        follower.Nav!.PathError += f => errors.Add((world.Tick, f));
        RunUntil(world, () => follower.Finished, 1500);
        Assert.Equal(NavFailure.DoorShut, Assert.Single(errors).Failure);
        Assert.InRange(errors[0].Tick - from, NavMover.DoorWaitTicks - 1, NavMover.DoorWaitTicks + 1);
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
        Assert.True(world.Doors.All[0].Closed);
    }

    [Fact]
    public void A_manual_door_on_the_route_is_opened_when_the_ai_comes_within_its_radius()
    {
        var (world, walker, follower) = Walk(TwoRooms(), Door(DoorFlags.Manual), West, East);
        var door = world.Doors.All[0];
        float? openedAt = null;
        world.Doors.PhaseChanged += (_, phase) =>
        {
            if (phase == DoorPhase.Opening) openedAt ??= Vector3.Distance(walker.Position, DoorAt);
        };
        RunUntil(world, () => follower.Finished, 900);
        Assert.InRange(openedAt!.Value, 25, 30);   // as it came within the radius (30), a few units a tick
        Assert.InRange(Flat(walker, East), 0, PathFollower.ArriveDistance + 2);
        Assert.True(door.Manual);
    }

    [Fact]
    public void A_oneway_locked_door_lets_it_through_from_its_open_side_only()
    {
        var opens = new List<bool>();
        foreach (var (from, to) in new[] { (West, East), (East, West) })
        {
            var (world, walker, follower) = Walk(TwoRooms(), Door(DoorFlags.InitialLocked | DoorFlags.OneWay), from, to);
            var door = world.Doors.All[0];
            bool open = door.CanOpen(walker);
            opens.Add(open);
            var errors = new List<NavFailure>();
            world.Step();
            follower.Nav!.PathError += errors.Add;
            if (open)
            {
                RunUntil(world, () => follower.Finished, 900);
                Assert.InRange(Flat(walker, to), 0, PathFollower.ArriveDistance + 2);
                Assert.Empty(errors);
            }
            else
            {
                Assert.Equal((NavMoveState.Failed, NavFailure.NoRoute), (follower.Nav.State, follower.Nav.LastFailure));
                RunUntil(world, () => follower.Finished, 600);   // four errors skip the point
                Assert.InRange(Flat(walker, from), 0, 1);
            }
        }
        Assert.Equal(1, opens.Count(o => o));   // one side is the open side
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/NavAvoidanceTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav's local avoidance of other characters (ruling "Avoidance"; Review Focus 3).</summary>
public class NavAvoidanceTests
{
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>A long open room: x 0..116, z 0..44.</summary>
    private static LevelNavigation Hall() => NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray());

    /// <summary>
    /// Two rooms (x 0..44 and 52..96, z 0..44) joined by a ghost doorway 12 wide at x 48 (z 14..26): too narrow for two to
    /// pass in it; walls beside it ringed by near-wall cells.
    /// </summary>
    private static LevelNavigation Doorway()
    {
        var rows = new List<string>();
        for (int r = 0; r < 12; r++)
            rows.Add(r is >= 4 and <= 6 ? "............|............" : "...........,=,...........");
        return NavWorlds.FromMap(4, rows.ToArray());
    }

    private static CharacterPlacement Placement(uint id, string name, Vector3 at, CharacterTeam team = CharacterTeam.TCTF) =>
        SpawnTests.Placement(id, name, team: team) with { Position = at, Scripts = CharacterScripts.None };

    /// <summary>The named character follows a run to <paramref name="to"/> alone.</summary>
    private static PathFollower Send(LevelWorld world, string name, Vector3 to)
    {
        var c = world.Characters.Find(BslValue.Of(name))!;
        var follower = new PathFollower(Path(name, 1, PathFollowerTests.Mode(PathMovementMode.Run), new PathPoint(P.MoveToPoint, Point: to)),
            world.Data.Objects.Flags);
        c.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return follower;
    }

    private static Fighter Of(LevelWorld world, string name) => world.Characters.Find(BslValue.Of(name))!.Fighter;

    private static int RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return i;
            world.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void A_standing_character_on_the_segment_is_side_stepped()
    {
        var goal = new Vector3(110, 0, 20);
        var world = NavWorlds.World(Hall(), Away, new[] { Placement(2, "walker", new Vector3(8, 0, 20)), Placement(3, "pal", Away + new Vector3(10, 0, 0)) });
        world.Scripts.Execute("ai2_passive pal 1");
        var walker = Of(world, "walker");
        var pal = Of(world, "pal");
        var follower = Send(world, "walker", goal);
        for (int i = 0; i < 5; i++) world.Step();
        pal.Controller.Teleport(new Vector3(60, 0, 20));   // on the planned straight line, after the plan: not in its grid search
        float closest = float.PositiveInfinity;
        RunUntil(world, () =>
        {
            closest = MathF.Min(closest, Vector2.Distance(walker.Ground, pal.Ground));
            Assert.NotEqual(NavMoveState.Yielding, follower.Nav!.State);
            return follower.Finished;
        }, 900);
        Assert.InRange(closest, 2 * walker.Controller.Shape.Radius, 9);   // round it, at about the side-step's distance
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
        Assert.InRange(Vector2.Distance(pal.Ground, new Vector2(60, 20)), 0, 1);   // not pushed aside
    }

    private static (LevelWorld World, PathFollower A, PathFollower B) HeadOn()
    {
        var world = NavWorlds.World(Doorway(), Away, new[]
        {
            Placement(2, "a", new Vector3(8, 0, 20)), Placement(3, "b", new Vector3(88, 0, 20)),
        });
        return (world, Send(world, "a", new Vector3(88, 0, 20)), Send(world, "b", new Vector3(8, 0, 20)));
    }

    [Fact]
    public void Two_ais_meeting_head_on_in_a_doorway_pass_within_60_ticks()
    {
        var (world, a, b) = HeadOn();
        var (fa, fb) = (Of(world, "a"), Of(world, "b"));
        Assert.True(fa.Id < fb.Id);
        int met = -1, passed = -1;
        bool yielded = false;
        RunUntil(world, () =>
        {
            float gap = fb.Position.X - fa.Position.X;
            if (met < 0 && gap < AvoidMeet) met = world.Tick;
            if (passed < 0 && gap < 0) passed = world.Tick;
            yielded |= b.Nav?.YieldingTo == fa;
            Assert.Null(a.Nav?.YieldingTo);   // the lower id never yields
            return a.Finished && b.Finished;
        }, 1500);
        Assert.InRange(passed - met, 0, NavMover.YieldTicks);
        Assert.True(yielded, "the higher id yields");
        // Both arrive (a run's stop slides up to about 10 units on).
        Assert.InRange(Flat(fa, new Vector3(88, 0, 20)), 0, 12);
        Assert.InRange(Flat(fb, new Vector3(8, 0, 20)), 0, 12);
    }

    /// <summary>When the two are this far apart along x, they have met (the look-ahead and both radii).</summary>
    private const float AvoidMeet = NavMover.AvoidLookahead;

    [Fact]
    public void A_blocked_corridor_replans_with_the_blocker_stamped()
    {
        // Two lanes (z 0..8 and z 20..28) round a wall ringed by near-wall cells; a friend steps into the first lane after the
        // walker planned its way along it.
        var nav = NavWorlds.FromMap(4,
            "..................",
            "..................",
            "..,,,,,,,,,,,,,,..",
            "..,############,..",
            "..,############,..",
            "..,,,,,,,,,,,,,,..",
            "..................",
            "..................");
        var goal = new Vector3(68, 0, 2);
        var world = NavWorlds.World(nav, Away, new[] { Placement(2, "walker", new Vector3(4, 0, 2)), Placement(3, "pal", Away + new Vector3(10, 0, 0)) });
        world.Scripts.Execute("ai2_passive pal 1");
        var walker = Of(world, "walker");
        var pal = Of(world, "pal");
        var follower = Send(world, "walker", goal);
        for (int i = 0; i < 5; i++) world.Step();
        pal.Controller.Teleport(new Vector3(36, 0, 4));   // across the lane: its stamp covers all three rows
        bool yielded = false, lower = false;
        int plans = 0;
        RunUntil(world, () =>
        {
            if (follower.Nav is { } m && !follower.Finished)
            {
                yielded |= m.YieldingTo == pal;
                plans = Math.Max(plans, m.Plans);
            }
            lower |= walker.Position.Z > 20;
            return follower.Finished;
        }, 1500);
        Assert.True(yielded);
        Assert.Equal(2, plans);
        Assert.True(lower, "round by the other lane");
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void The_combat_or_pursuit_target_is_not_avoided()
    {
        var world = NavWorlds.World(Hall(), Away, new[] { Placement(2, "walker", new Vector3(8, 0, 20)), Placement(3, "target", new Vector3(60, 0, 20), CharacterTeam.Syndicate) });
        world.Scripts.Execute("ai2_passive target 1");
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var target = Of(world, "target");
        var mover = new NavMover(world, walker.Fighter) { Ignore = target };
        var goal = new Vector3(110, 0, 20);
        walker.Brain = new DelegateBrain((_, _) => new CombatIntent(mover.Step(goal, 4, false, false)));
        float closest = float.PositiveInfinity;
        for (int i = 0; i < 200; i++)
        {
            world.Step();
            closest = MathF.Min(closest, Vector2.Distance(walker.Fighter.Ground, target.Ground));
            Assert.NotEqual(NavMoveState.Yielding, mover.State);
        }
        Assert.True(closest < 2 * walker.Fighter.Controller.Shape.Radius + 0.5f, $"{closest}: it closes in, as a fight does");
    }

    [Fact]
    public void Avoidance_is_deterministic()
    {
        var (one, _, _) = HeadOn();
        var (two, _, _) = HeadOn();
        for (int i = 0; i < 600; i++)
        {
            one.Step();
            two.Step();
            Assert.Equal(one.StateHash(), two.StateHash());
        }
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavDoorTests|FullyQualifiedName~NavAvoidanceTests"`
Expected: FAIL: the build stops with `error CS0117: 'NavMover' does not contain a definition for 'WaitPoint'` (and
`WaitingFor`, `YieldingTo`, `Ignore`, `DoorWaitTicks`, `YieldTicks`, `AvoidLookahead`, `NavFailure.DoorShut`, …).

- [ ] **Step 4: The overlay's per-character parts**

In `src/OniNextgen.Simulation/Nav/NavPlanner.cs`, replace:
```csharp
/// <summary>Why a plan failed (<see cref="NoProgress"/>: a walker made no progress on its route; added in Task 5).</summary>
public enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath, NoProgress }
```
with:
```csharp
/// <summary>
/// Why a plan failed (<see cref="NoProgress"/>: a walker made no progress on its route, added in Task 5;
/// <see cref="DoorShut"/>: the door on its way would not open for it, added in Task 6).
/// </summary>
public enum NavFailure { None, NoNavigation, StartOutside, GoalOutside, NoRoute, NoGridPath, NoProgress, DoorShut }
```

In `src/OniNextgen.Simulation/Nav/NavSystem.cs`, replace:
```csharp
    private readonly List<Stamp> _stamps = new();
    private readonly List<(int Room, GridCell Cell)> _stamped = new();
    private readonly List<PieceFootprint> _footprints = new();
    private readonly Dictionary<int, NavGrid> _patched = new();
```
with:
```csharp
    private readonly List<CellStamp> _stamps = new();
    private readonly List<PieceFootprint> _footprints = new();
    private readonly Dictionary<int, NavGrid> _patched = new();
    private readonly Dictionary<Fighter, List<DoorState>> _shunned = new();
    private readonly Dictionary<Fighter, Fighter> _targets = new();
```
and replace:
```csharp
    /// <summary>The characters' stamped cells of the last refresh (for the view).</summary>
    public IReadOnlyList<(int Room, GridCell Cell)> Stamped => _stamped;
```
with:
```csharp
    /// <summary>The characters' stamped cells (for the view).</summary>
    public IReadOnlyList<(int Room, GridCell Cell)> Stamped =>
        _stamps.Select(s => (s.Room, new GridCell(s.Cell % Graph.Rooms[s.Room].Grid!.Width, s.Cell / Graph.Rooms[s.Room].Grid!.Width))).ToList();
```
and replace:
```csharp
        hasher.Add(_stamps.Count);
```
with:
```csharp
        hasher.Add(_stamps.Count);
        foreach (var (who, doors) in _shunned)
        {
            hasher.Add(who.Id);
            foreach (var door in doors) hasher.Add(door.Id);
        }
        foreach (var (who, target) in _targets)
        {
            hasher.Add(who.Id);
            hasher.Add(target.Id);
        }
    }

    /// <summary>
    /// <paramref name="who"/> gave the door up (it would not open, or it waited too long; ruling "Doors on the move"): its
    /// routes leave the door's connections out until <see cref="Unshun"/> (added in Task 6).
    /// </summary>
    public void Shun(Fighter who, DoorState door)
    {
        if (!_shunned.TryGetValue(who, out var doors)) _shunned[who] = doors = new List<DoorState>();
        if (!doors.Contains(door)) doors.Add(door);
    }

    /// <summary>The doors <paramref name="who"/> gave up count again (a new path point).</summary>
    public void Unshun(Fighter who) => _shunned.Remove(who);

    /// <summary>
    /// Stamps <paramref name="who"/>'s cells now (until the next refresh), as a yielding walker re-plans with the
    /// character that blocked it (ruling "Avoidance"; added in Task 6).
    /// </summary>
    public void Stamp(Fighter who)
    {
        _stamps.RemoveAll(s => s.Who == who);
        StampCells(who);
    }

    /// <summary>The target a route follower closes in on (<see cref="NavMover.Ignore"/>): not stamped for it; null forgets it.</summary>
    public void SetTarget(Fighter who, Fighter? target)
    {
        if (target is null) _targets.Remove(who);
        else _targets[who] = target;
```
and replace:
```csharp
    public bool MayCross(int connection, Fighter? who) => NavPlanner.DoorLets(Graph, connection);
```
with:
```csharp
    public bool MayCross(int connection, Fighter? who) =>
        NavPlanner.DoorLets(Graph, connection)
        && !(who is not null && _shunned.TryGetValue(who, out var doors) && Graph.DoorOn(connection) is { } door && doors.Contains(door));
```
and replace:
```csharp
        _world.Characters.Of(who)?.Brain is ScriptedBrain brain ? brain.Ai.CombatTarget ?? brain.Ai.Focus?.Character : null;
```
with:
```csharp
        _targets.TryGetValue(who, out var target) ? target
        : _world.Characters.Of(who)?.Brain is ScriptedBrain brain ? brain.Ai.CombatTarget ?? brain.Ai.Focus?.Character : null;
```
and replace:
```csharp
    }

    private void DoorChanged(DoorState door) => Recheck(Graph.ConnectionsOf(door));
```
with:
```csharp
        _shunned.Remove(who);
        _targets.Remove(who);
    }

    private void DoorChanged(DoorState door) => Recheck(Graph.ConnectionsOf(door));
```
and replace:
```csharp
        _stamped.Clear();
        foreach (var f in _world.Combat.Fighters)
        {
            if (!f.Collides) continue;
            int room = RoomOf(f);
            if (room < 0 || Graph.Rooms[room].Grid is not { } grid) continue;
            float reach = f.Controller.Shape.Radius + StampMargin;
            var feet = f.Ground;
            if (!grid.TryCellAt(feet, out int cx, out int cz)) continue;
            int span = (int)MathF.Ceiling(reach / grid.CellSize);
            for (int z = Math.Max(0, cz - span); z <= Math.Min(grid.Depth - 1, cz + span); z++)
                for (int x = Math.Max(0, cx - span); x <= Math.Min(grid.Width - 1, cx + span); x++)
                {
                    if (Vector2.Distance(grid.CellCentre(x, z), feet) > reach) continue;
                    _stamps.Add(new Stamp(room, z * grid.Width + x, f, f.Intent.Move.Moving));
                    _stamped.Add((room, new GridCell(x, z)));
                }
        }
```
with:
```csharp
        foreach (var f in _world.Combat.Fighters)
            if (f.Collides) StampCells(f);
    }

    /// <summary>The cells of the character's located room within its radius + <see cref="StampMargin"/> of its feet.</summary>
    private void StampCells(Fighter f)
    {
        int room = RoomOf(f);
        if (room < 0 || Graph.Rooms[room].Grid is not { } grid) return;
        float reach = f.Controller.Shape.Radius + StampMargin;
        var feet = f.Ground;
        if (!grid.TryCellAt(feet, out int cx, out int cz)) return;
        int span = (int)MathF.Ceiling(reach / grid.CellSize);
        for (int z = Math.Max(0, cz - span); z <= Math.Min(grid.Depth - 1, cz + span); z++)
            for (int x = Math.Max(0, cx - span); x <= Math.Min(grid.Width - 1, cx + span); x++)
                if (Vector2.Distance(grid.CellCentre(x, z), feet) <= reach)
                    _stamps.Add(new CellStamp(room, z * grid.Width + x, f, f.Intent.Move.Moving));
```
and replace:
```csharp
    private readonly record struct Stamp(int Room, int Cell, Fighter Who, bool Moving);
```
with:
```csharp
    private readonly record struct CellStamp(int Room, int Cell, Fighter Who, bool Moving);
```

- [ ] **Step 5: Doors and other characters in the mover**

In `src/OniNextgen.Simulation/Nav/NavMover.cs`, replace:
```csharp

namespace OniNextgen.Simulation;
```
with:
```csharp
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;
```
and replace:
```csharp
/// </summary>
public sealed class NavMover
{
    public const float WaypointReach = 2f, OffRouteDistance = 12f, GoalMoveTolerance = 8f, ProgressDistance = 2f;
    public const int ProgressTicks = 60, MaxPathErrors = 4, WallRunTicks = 60, GoalReplanTicks = 20;
```
with:
```csharp
/// <para>Doors (ruling "Doors on the move"; ai.md §5 "Manual doors and AIs") [L]: walking a room whose exit has a door
/// that is <see cref="DoorState.Closed"/>, once the door's <see cref="WaitPoint"/> is within <see cref="AvoidLookahead"/>
/// (or it is within the door's activation radius) it goes there, walking the last <see cref="DoorApproach"/> units,
/// faces the door and stands until the door is no longer closed (proximity opens it; a Manual door it opens itself with
/// <see cref="Doors.Open"/> once within the radius, no use key); a door it may not open (locked or jammed meanwhile)
/// or a wait longer than <see cref="DoorWaitTicks"/> counts one path error and re-plans without that door
/// (<see cref="NavSystem.Shun"/>, until the next <see cref="Reset"/>). Other characters (ruling "Avoidance") [L]: a
/// living, colliding character within <see cref="AvoidLookahead"/> units ahead on its segment whose cylinder (both radii
/// + 1) the segment crosses and that stands or comes the other way (never <see cref="Ignore"/>, its target) is passed
/// beside: it steers to the point beside the blocker on its right, else on its left, whose offset from its own line is at
/// most <see cref="SideStep"/> and whose cells are passable and free; with neither, the character with the higher
/// <see cref="Fighter.Id"/> (or anyone facing a standing blocker) yields: it backs away from a coming blocker (stands
/// before a standing one) for up to <see cref="YieldTicks"/> ticks, then re-plans with the blocker stamped
/// (<see cref="NavSystem.Stamp"/>); the lower id walks on.</para>
/// </summary>
public sealed class NavMover
{
    public const float WaypointReach = 2f, OffRouteDistance = 12f, GoalMoveTolerance = 8f, ProgressDistance = 2f;
    public const int ProgressTicks = 60, MaxPathErrors = 4, WallRunTicks = 60, GoalReplanTicks = 20;
    public const int DoorWaitTicks = 240, YieldTicks = 60;
    public const float AvoidLookahead = 20f, SideStep = 8f;

    /// <summary>The last stretch to a door's wait point is walked (Oni units).</summary>
    public const float DoorApproach = 10f;
```
and replace:
```csharp
    private bool _wallLogged, _moved;
```
with:
```csharp
    private bool _wallLogged, _moved, _replan;
    private int _waitFrom, _yieldFrom;
    private Fighter? _ignore;
```
and replace:
```csharp
    public event Action<NavFailure>? PathError;
```
with:
```csharp
    /// <summary>The closed door it waits at (null: none).</summary>
    public DoorState? WaitingFor { get; private set; }

    /// <summary>The character it yields to (null: none).</summary>
    public Fighter? YieldingTo { get; private set; }

    /// <summary>Its combat or pursuit target: never avoided (the fight closes in) nor stamped for its searches.</summary>
    public Fighter? Ignore
    {
        get => _ignore;
        set
        {
            _ignore = value;
            _world.Nav.SetTarget(_self, value);
        }
    }

    public event Action<NavFailure>? PathError;
```
and replace:
```csharp
        float distance = Vector2.Distance(ground, target);
```
with:
```csharp
        if (AtDoor(tick, ground, walk, crouch) is { } door) return door;
        if (Around(tick, ground, target, walk, crouch) is { } around) return around;
        float distance = Vector2.Distance(ground, target);
```
and replace:
```csharp
        _refined = false;
        _goalRoom = -1;
```
with:
```csharp
        WaitingFor = null;
        YieldingTo = null;
        _replan = false;
        _world.Nav.Unshun(_self);
        _refined = false;
        _goalRoom = -1;
```
and replace:
```csharp
    }

    /// <summary>Re-plan triggers (a)–(c); a small goal move within its room only moves the route's end.</summary>
```
with:
```csharp
        hasher.Add(WaitingFor?.Id ?? -1);
        hasher.Add(YieldingTo?.Id ?? -1);
        hasher.Add(_waitFrom);
        hasher.Add(_yieldFrom);
    }

    /// <summary>
    /// Where to wait for <paramref name="door"/> on <paramref name="connection"/> (ruling "Doors on the move"): on the
    /// character's side of the door plane, in line with the connection's midpoint, as far from the plane as half the
    /// thickness of the door's quads + its radius + 1 (<see cref="DoorState.InDoorway"/>'s margin) + 2, inside the
    /// door's activation radius; at the character's height.
    /// </summary>
    public static Vector3 WaitPoint(DoorState door, NavConnection connection, Fighter self)
    {
        var normal = Vector3.Normalize(door.Normal with { Y = 0 });
        var at = door.Door.Object.Position;
        float half = 0;
        if (door.BoundsMin is { } min && door.BoundsMax is { } max)
        {
            var extent = (max - min) / 2;
            half = MathF.Abs(extent.X * normal.X) + MathF.Abs(extent.Z * normal.Z);
        }
        float distance = MathF.Min(half + self.Controller.Shape.Radius + 3, MathF.Sqrt(door.Door.Object.SquaredActivationRadius) - 1);
        float side = Vector3.Dot(normal, self.Position - at) < 0 ? -1 : 1;
        var mid = connection.Midpoint;
        float off = Vector3.Dot(normal, mid - at);   // the midpoint's own offset from the plane (0 for a door in its frame)
        var point = mid + normal * (side * distance - off);
        return point with { Y = self.Position.Y };
    }

    /// <summary>
    /// The door of the room's exit, while it is closed and near (its wait point within <see cref="AvoidLookahead"/>, or
    /// the walker within its activation radius): walk to the wait point (at a walk for the last
    /// <see cref="DoorApproach"/> units, so the stop does not slide into the door) until it is within
    /// <see cref="WaypointReach"/> of it or nearer the door plane than it, then stand facing the door; or give the door up.
    /// </summary>
    private MovementIntent? AtDoor(int tick, Vector2 ground, bool walk, bool crouch)
    {
        int exit = Route!.Legs[Leg].Exit;
        if (exit < 0 || _world.Nav.Graph.DoorOn(exit) is not { Closed: true } door)
        {
            WaitingFor = null;
            return null;
        }
        var wait = WaitPoint(door, _world.Nav.Graph.Connections[exit], _self);
        var to = new Vector2(wait.X, wait.Z) - ground;
        bool near = Vector3.DistanceSquared(_self.Position, door.Door.Object.Position) < door.Door.Object.SquaredActivationRadius;
        if (!near && to.Length() > AvoidLookahead)
        {
            WaitingFor = null;
            return null;
        }
        if (WaitingFor != door)
        {
            WaitingFor = door;
            _waitFrom = tick;
        }
        if (!door.CanOpen(_self) || tick - _waitFrom >= DoorWaitTicks)
        {
            Shun(door, tick);
            return Stand();
        }
        // Ruling "Manual doors": a Manual door on the route opens for an AI within its radius, no use key [L].
        if (near && door.Manual && door.Phase == DoorPhase.Closed) _world.Doors.Open(door, _self);
        State = NavMoveState.WaitingForDoor;
        ResetProgress();
        // There: within reach of the wait point, or already nearer the door plane than it (a stop slides on).
        var normal = Vector2.Normalize(new Vector2(door.Normal.X, door.Normal.Z));
        var at = new Vector2(door.Door.Object.Position.X, door.Door.Object.Position.Z);
        bool there = to.Length() <= WaypointReach
                     || MathF.Abs(Vector2.Dot(ground - at, normal)) < MathF.Abs(Vector2.Dot(new Vector2(wait.X, wait.Z) - at, normal));
        if (!there) return Go(to, walk || to.Length() < DoorApproach, crouch);
        var face = new Vector2(door.Door.Object.Position.X, door.Door.Object.Position.Z) - ground;
        _moved = false;
        return new MovementIntent(Vector2.Zero, Crouch: crouch, Face: face.LengthSquared() > 1e-6f ? Vector2.Normalize(face) : null);
    }

    /// <summary>A door it may not open, or waited at too long: one path error, and a route without it.</summary>
    private void Shun(DoorState door, int tick)
    {
        _world.Nav.Shun(_self, door);
        WaitingFor = null;
        Fail(NavFailure.DoorShut, tick);
        _retryAt = tick + 1;
    }

    /// <summary>Another character in the way: step round it, yield, or walk on (ruling "Avoidance").</summary>
    private MovementIntent? Around(int tick, Vector2 ground, Vector2 target, bool walk, bool crouch)
    {
        var ahead = target - ground;
        float length = ahead.Length();
        Fighter? blocker = null;
        float nearest = float.PositiveInfinity, lateral = 0, clearance = 0;
        if (length > 1e-4f)
        {
            var dir = ahead / length;
            var right = new Vector2(dir.Y, -dir.X);
            float look = MathF.Min(AvoidLookahead, length + _self.Controller.Shape.Radius);
            foreach (var f in _world.Combat.Fighters)
            {
                if (f == _self || f == Ignore || !f.Collides) continue;
                var rel = f.Ground - ground;
                float along = Vector2.Dot(rel, dir), side = Vector2.Dot(rel, right);
                float clear = f.Controller.Shape.Radius + _self.Controller.Shape.Radius + 1;
                if (along <= 0 || along > look || MathF.Abs(side) >= clear) continue;
                var move = f.Intent.Move;
                if (move.Moving && Vector2.Dot(move.Direction, dir) >= 0) continue;   // going our way: followed, not avoided
                if (along >= nearest) continue;
                (blocker, nearest, lateral, clearance) = (f, along, side, clear);
            }
            if (blocker is not null)
            {
                foreach (float s in new[] { 1f, -1f })
                {
                    float offset = lateral + s * clearance;
                    if (MathF.Abs(offset) > SideStep + 1e-3f) continue;
                    var beside = ground + dir * nearest + right * offset;
                    if (!Free(beside, blocker, clearance) || !Free((ground + beside) / 2, blocker, clearance)) continue;
                    YieldingTo = null;
                    State = NavMoveState.Walking;
                    return Go(beside - ground, walk, crouch);
                }
                if (!blocker.Intent.Move.Moving || blocker.Id < _self.Id) return Yield(tick, ground, dir, blocker, crouch);
            }
        }
        YieldingTo = null;
        return null;
    }

    /// <summary>Yields to <paramref name="blocker"/>: backs away from a coming one, stands before a standing one; then re-plans with it stamped.</summary>
    private MovementIntent Yield(int tick, Vector2 ground, Vector2 dir, Fighter blocker, bool crouch)
    {
        if (YieldingTo != blocker)
        {
            YieldingTo = blocker;
            _yieldFrom = tick;
        }
        State = NavMoveState.Yielding;
        ResetProgress();
        if (tick - _yieldFrom >= YieldTicks)
        {
            _world.Nav.Stamp(blocker);
            YieldingTo = null;
            _replan = true;
            return Stand();
        }
        if (!blocker.Intent.Move.Moving || !Free(ground - dir * WaypointReach * 2, blocker, 0)) return Stand();
        _moved = true;
        return new MovementIntent(-dir, Walk: true, Crouch: crouch, Face: dir);
    }

    /// <summary>Whether a point is on a passable cell of its room's grid and no character but <paramref name="blocker"/> stands within <paramref name="clearance"/> of it.</summary>
    private bool Free(Vector2 point, Fighter blocker, float clearance)
    {
        var nav = _world.Nav;
        int room = Route!.Legs[Leg].Room;
        if ((nav.GridFor(room) ?? nav.Graph.Rooms[room].Grid) is { } grid)
        {
            if (!grid.TryCellAt(point, out int x, out int z) || grid[x, z] is NavCellType.Impassable or NavCellType.Danger) return false;
        }
        foreach (var f in _world.Combat.Fighters)
            if (f != _self && f != blocker && f.Collides
                && Vector2.Distance(f.Ground, point) < f.Controller.Shape.Radius + _self.Controller.Shape.Radius + 1) return false;
        return true;
    }

    /// <summary>Re-plan triggers (a)–(c); a small goal move within its room only moves the route's end.</summary>
```
and replace:
```csharp
        if (goal == _goal) return false;
```
with:
```csharp
        if (_replan) return true;   // after a yield: with the blocker stamped
        if (goal == _goal) return false;
```
and replace:
```csharp
        _goalRoom = route.Legs[^1].Room;
```
with:
```csharp
        _replan = false;
        _goalRoom = route.Legs[^1].Room;
```

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`, replace:
```csharp
        var move = _errand.Step(_world, self);
```
with:
```csharp
        // Ruling "Avoidance": the one it chases is never stepped round nor stamped for its searches.
        if (_errand.Nav is { } mover) mover.Ignore = Ai.CombatTarget ?? Ai.Focus?.Character;
        var move = _errand.Step(_world, self);
```

- [ ] **Step 6: The docs**

In `docs/formats/ai.md`, replace:
```markdown
**What 5a lacks.** Straight lines with wall sliding and a 120-tick unstick skip (37% of level 1's and 52% of
```
with:
```markdown
**Doors and other characters on the move (5b-2, `NavMover`) [L].** Doors: approaching a crossing whose door is closed
(its wait point within 20 units, or within the door's activation radius), the walker goes to the door's wait point
(on its side, in line with the connection's midpoint, half the door quads' thickness + its radius + 3 from the door
plane, capped at the activation radius − 1), walking the last 10 units, and stands facing the door until it is no
longer closed (proximity opens it; a Manual door it opens itself within the radius); a door it may no longer open (a
lock or jam meanwhile) or a wait over 240 ticks is one path error (`DoorShut`) and the walker re-plans without that
door (`NavSystem.Shun`, until its next path point). A lock seen by the overlay re-plans first (the version), so a
locked door with another way round costs no error; without one the plan fails (`NoRoute`). Avoidance: §9 "local
steering" as built; a yielding walker re-plans with the blocker stamped at once (`NavSystem.Stamp`); its combat or
pursuit target (`NavMover.Ignore`, set by the pursuit errand) is neither avoided nor stamped for it.

**What 5a lacks.** Straight lines with wall sliding and a 120-tick unstick skip (37% of level 1's and 52% of
```
and replace:
```markdown
- How the original turns the head vs the body for glances and scans (the turn rates are class rotation speed ×
```
with:
```markdown
  As built (5b-2, `NavMover`, ours where [L] is silent): steering straight at the next smoothed waypoint, reached within
  2 units or once passed; a character standing or coming the other way within 20 units ahead whose cylinder (both radii
  + 1) the segment crosses is passed beside it, on the right if that point (at most 8 units off the walker's line) and
  the way to it are on passable, unoccupied cells, else on the left; with neither, the higher id (or anyone facing a
  standing character) yields: it backs away from a coming one (stands before a standing one) for up to 60 ticks, then
  re-plans with the blocker stamped; the lower id walks on. Characters going the same way are followed, not avoided.
  "Walked through only by friends who are idle" [L] is read as: idle friends may be pushed aside by `CombatWorld`'s
  separation; routes do not go through them (they are stamped).
- How the original turns the head vs the body for glances and scans (the turn rates are class rotation speed ×
```

In `docs/formats/level-objects.md` §2.6, replace:
```markdown
- **Lock/unlock** set or clear the Locked flag (and play `door_lock`/`door_unlock` once); they do not close an open door
```
with:
```markdown
- **AIs on a route (5b-2, `NavMover`) [L].** An AI walking a route whose next crossing has a door that is closed
  walks to the door's wait point (on its side, in line with the doorway, half the door's thickness + its radius + 3
  units from the door plane, inside the activation radius; the last 10 units at a walk so its stop does not slide into
  the panel), faces the door and stands until the door is no longer closed; proximity opens an automatic door, and the
  AI opens a Manual door itself once within the radius (no use key, no facing test; locks, jams and the OneWay side
  still apply). A door that becomes one it may not open, or a wait over 240 ticks, counts a path error and the AI
  re-plans without that door until its next path point. R-DoorClear keeps the door open while the AI is in the doorway.
- **Lock/unlock** set or clear the Locked flag (and play `door_lock`/`door_unlock` once); they do not close an open door
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Nav"`
Expected: PASS (NavDoorTests 8, NavAvoidanceTests 5; NavMoverTests and NavOverlayTests unchanged and passing).

- [ ] **Step 8: Run the whole suite, build the game and run the checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1462 passed and 229 skipped without the data; 1691 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

Run, each from the repository root: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: all exit 0: walk 30 `ok` lines; duel 12 lines; range 22 lines; script-check every level of both sets
`errors=0` with only the allow-listed stubs; playthrough `stages 16/16 level 2 opening reached at tick 38801` on
both sets; ai-check level 1 `stages 6/6 finished at tick 6806`, level 2 `stages 4/4 finished at tick 5711` (AE) /
`5709` (vanilla). Levels 1–2 print (both sets unless named): playthrough `nopath Alarm_Bay4_Striker_2
Alarm_Bay4_Striker_2 #1`; ai-check that, `nopath Bay1_Thug_1 pursuit #1` and level 2 `nopath hall_striker_2
hall_ambush_1 #1`; script-check level 2 vanilla `nopath partner_cop_1 partner_1 #1`; no `wallrun` and no `unstick`
anywhere in levels 1–2. Every one of them is `NoRoute` with the level's locked doors on the only way at that moment
(level 1 room 33 → 45 and room 8 → 80 behind door 16; level 2 room 32 → 34 and room 3 → 6): the original fails there
too. Later levels (AE): `nopath A_N1 patrol_01 #1`, `#4`, `D_N25 patrol_25 #2`, `#4`, `#6`, `#7`, `E_SuperNinja
pursuit #1`, `IntroNinja patrol_00 #3`, `#4`, `unstick A_N8 pursuit #1`, `sbg_ninja patrol_72 #0`, `#1` (notes for later
milestones).

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/Nav/NavMover.cs src/OniNextgen.Simulation/Nav/NavSystem.cs \
  src/OniNextgen.Simulation/Nav/NavPlanner.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  docs/formats/ai.md docs/formats/level-objects.md \
  tests/OniNextgen.Formats.Tests/Simulation/NavDoorTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/NavAvoidanceTests.cs \
  tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs
git commit -m "Task 6: Doors and other characters on the move" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 7: Hearing and pursuit by path distance

Swap 5b-1's interim straight-line hearing for the original's clear-line-or-room-graph-path rule, and the pursuit checks'
straight distances for path distances with the original's "no route" semantics; amend the ai-check door stages and add
the unlocked-door chase stage.

Measured and ruled while building this task (the Rulings "Hearing by path" and "Pursuit distance by path": "Measured in
Task 7" / "Amended in Task 7"; ai.md §2.2, §2.3, §2.4):
- **Hearing [L].** The original first rejects by the straight distance to the hearer's feet (radius × acuity), then
  hears with a clear sight line from the noise to the eye, else asks a room-graph path from the noise to the eye
  (starting from the hearer's room) bounded by the same distance. `AiHearing.Reach` does exactly that: with a clear
  line it returns the straight distance to the feet, else the field's path length to the eye. **Ours:** the line starts
  `AiHearing.LineLift` (2 units) above the noise, because most noises lie at a character's feet, on the floor, which a
  segment starting on it hits at once (box worlds and Godot rays alike).
- **The hearer's room** is an argument (`room`): the field answers by room (`NavSoundField.DistanceTo(point, room)`),
  so `Reach`/`Hear` take the hearer's located room (`NavSystem.RoomOf`, hinted). This is the one amendment to the
  skeleton's signatures.
- **One field per noise.** `AiSystem` builds a noise's `NavSoundField` the first time an AI within its straight reach
  asks (limit: radius × the largest acuity of the level's AIs) and keeps it for the tick; AIs beyond the straight reach
  never cost a search.
- **Pursuit [L].** Before and after the first glance the original asks a path from where the AI stands to the contact,
  bounded by the pursuit distance: no path, no pursuit. After the look-around and for new knowledge it asks an
  unbounded path back to where the AI left its job: pursue if it is shorter **or there is none**. `AiBrain.PathDistance`
  (wired by `ScriptedBrain` when the level has navigation) gives those lengths; the job check passes
  `float.PositiveInfinity`.
- **The ai-check's level 2 door stage swaps its roles.** `nookleft_thug_1` (the 5b-1 guard) has CMBT 6, pursuit
  distance 0: it always pursues, and the original's rule makes a shot behind the locked door a pursuit that ends in a
  path error where it stands (measured: `nopath nookleft_thug_1 pursuit #1`). The stage now uses `tech_thug_1` (CMBT 0,
  pursuit distance 200) as the guard west of door 2 at flag 22 and `nookleft_thug_1` as the dummy. A second noise about
  the glanced-at contact (the bullet's impact near the door) would also send a guard there (new knowledge is measured
  from the job [L]); in the amended stages Konoko fires away from the door, so only the gunfire is heard.
- **The door world of the AI scenarios gets navigation** (`AiWorlds.TwoRoomsWithDoor` returns it; `AiWorlds.World`
  takes it), built by a new `NavWorlds.FromMap(cell, origin, rows)` overload (the map's row 0, column 0 at `origin`).
- **`NavMoverTests.A_pursuit_errand_with_no_route_ends_as_arrived_where_it_stands`** started its pursuit behind a door
  locked from the start; with this task that is a glance, not a pursuit. It now locks the door right after the pursuit
  started (the errand's plan then fails, as before).

**Files:**
- Modify: `src/OniNextgen.Simulation/Ai/AiHearing.cs` (`Reach`/`Hear` by line or path, `LineLift`; the interim rule kept
  for no field), `src/OniNextgen.Simulation/Ai/AiSystem.cs` (one `NavSoundField` per noise, the hearer's room),
  `src/OniNextgen.Simulation/Ai/AiBrain.cs` (`PathDistance` hook in `DesirePursuit`),
  `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (wires the hook), `scripts/ai-scenarios/level1.txt`,
  `scripts/ai-scenarios/level2.txt` (door stages: `glance` then `job`; new stage: door closed but unlocked →
  `pursuit`, then `combat` through the door), `docs/formats/ai.md` (§2.2, §2.3, §2.4)
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/AiHearingTests.cs`,
  `tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs`,
  `tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs`,
  `tests/OniNextgen.Formats.Tests/Simulation/NavMoverTests.cs` (the pursuit test locks its door after the pursuit
  starts), `tests/OniNextgen.Formats.Tests/Support/AiWorlds.cs` (`TwoRoomsWithDoor` gains a matching
  `LevelNavigation`; `World(…, navigation)`), `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`
  (`FromMap(cell, origin, rows)`)

**Interfaces:**
- Consumes: Tasks 3–6 (`NavSystem.SoundField`, `PathDistance`, `RoomOf`, `Available`; `NavSoundField.DistanceTo`;
  `NavGraph.ConnectionsOf`), `AiNoise`, `AiVision.Eye`, `ICollisionWorld.CastSight`, `DoorClass`,
  `CombatProfile.PursuitDistance`.
- Produces:
  - `AiHearing.Reach(AiNoise noise, Fighter hearer, float limit, ICollisionWorld collision, NavSoundField? field, int room, IReadOnlyList<DoorState> doors)` → `float?` (null: not within `limit`; field null: the 5b-1 interim rule); `AiHearing.Hear(AiNoise noise, Fighter hearer, float acuity, ICollisionWorld collision, NavSoundField? field, int room, IReadOnlyList<DoorState> doors)` (same result shape as 5b-1); `const float AiHearing.LineLift = 2f`. (Amended in Task 7: `room`, the hearer's located room, and `LineLift`.)
  - `AiBrain.PathDistance` (`Func<Vector3, Vector3, float, float?>?`; null: straight lines, as 5b-1).
  - Test support: `NavWorlds.FromMap(float cell, Vector2 origin, params string[] rows)`;
    `AiWorlds.TwoRoomsWithDoor(door, z)` → `(Collision, Pieces, Faces, Navigation)`;
    `AiWorlds.World(…, LevelNavigation? navigation = null)`.

Shell setup as in Task 1.

- [ ] **Step 1: Navigation for the AI scenario worlds**

In `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`, replace:
```csharp
    public static LevelNavigation FromMap(float cell, params string[] rows)
    {
        int depth = rows.Length, width = rows.Max(r => r.Length);
```
with:
```csharp
    public static LevelNavigation FromMap(float cell, params string[] rows) => FromMap(cell, Vector2.Zero, rows);

    /// <summary>
    /// <see cref="FromMap(float, string[])"/> with row 0, column 0 at (x, z) = <paramref name="origin"/> (added in Task 7).
    /// </summary>
    public static LevelNavigation FromMap(float cell, Vector2 origin, params string[] rows)
    {
        float ox = origin.X, oz = origin.Y;
        int depth = rows.Length, width = rows.Max(r => r.Length);
```
replace:
```csharp
            Vector3 edgeA = s.AlongZ ? new(first.C * cell, 0, first.R * cell - half) : new(first.C * cell - half, 0, first.R * cell);
            Vector3 edgeB = s.AlongZ ? new(last.C * cell, 0, last.R * cell + half) : new(last.C * cell + half, 0, last.R * cell);
```
with:
```csharp
            Vector3 edgeA = s.AlongZ ? new(ox + first.C * cell, 0, oz + first.R * cell - half) : new(ox + first.C * cell - half, 0, oz + first.R * cell);
            Vector3 edgeB = s.AlongZ ? new(ox + last.C * cell, 0, oz + last.R * cell + half) : new(ox + last.C * cell + half, 0, oz + last.R * cell);
```
replace:
```csharp
            float boxMinX = mine.Any(s => s.C < minC) ? (minC - 1) * cell : minC * cell - half;
            float boxMaxX = mine.Any(s => s.C > maxC) ? (maxC + 1) * cell : maxC * cell + half;
            float boxMinZ = mine.Any(s => s.R < minR) ? (minR - 1) * cell : minR * cell - half;
            float boxMaxZ = mine.Any(s => s.R > maxR) ? (maxR + 1) * cell : maxR * cell + half;
```
with:
```csharp
            float boxMinX = ox + (mine.Any(s => s.C < minC) ? (minC - 1) * cell : minC * cell - half);
            float boxMaxX = ox + (mine.Any(s => s.C > maxC) ? (maxC + 1) * cell : maxC * cell + half);
            float boxMinZ = oz + (mine.Any(s => s.R < minR) ? (minR - 1) * cell : minR * cell - half);
            float boxMaxZ = oz + (mine.Any(s => s.R > maxR) ? (maxR + 1) * cell : maxR * cell + half);
```
and replace:
```csharp
            var grid = new NavGrid(gw, gd, cell, new Vector2(gMinC * cell, gMinR * cell), types);
```
with:
```csharp
            var grid = new NavGrid(gw, gd, cell, new Vector2(ox + gMinC * cell, oz + gMinR * cell), types);
```

In `tests/OniNextgen.Formats.Tests/Support/AiWorlds.cs`, replace:
```csharp
    /// collision triangles, so hearing finds its panel (<see cref="DoorState.Crosses"/>).
    /// </summary>
    public static (BoxCollisionWorld Collision, LevelPieces Pieces, LevelCollision Faces) TwoRoomsWithDoor(LevelDoor door, float z)
    {
```
with:
```csharp
    /// collision triangles, so hearing finds its panel (<see cref="DoorState.Crosses"/>); and the matching navigation
    /// (added in Task 7): two rooms of 4-unit cells over x −100..100, z <paramref name="z"/> − 200 .. z + 200, a row of
    /// near-wall cells along each side of the wall, the doorway a door-frame connection.
    /// </summary>
    public static (BoxCollisionWorld Collision, LevelPieces Pieces, LevelCollision Faces, LevelNavigation Navigation) TwoRoomsWithDoor(
        LevelDoor door, float z)
    {
```
replace:
```csharp
        return (collision, new LevelPieces(new[] { new LevelPiece(key, new[] { 0 }, null, true) }), faces);
```
with:
```csharp
        var rows = new List<string>();
        for (int r = 0; r <= 100; r++)
            rows.Add(r == 50 ? new string('=', 23) + new string('D', 5) + new string('=', 23)
                : r is 49 or 51 ? new string(',', 51) : new string('.', 51));
        var navigation = NavWorlds.FromMap(4, new Vector2(-100, z - 200), rows.ToArray());
        return (collision, new LevelPieces(new[] { new LevelPiece(key, new[] { 0 }, null, true) }), faces, navigation);
```
replace:
```csharp
    /// <summary>A started level world on <paramref name="collision"/>: Konoko (her real class) at the origin facing +Z, the guards spawned.</summary>
    public static LevelWorld World(AiClasses classes, BoxCollisionWorld collision, IReadOnlyList<CharacterPlacement> guards,
        string main = "", IReadOnlyList<LevelDoor>? doors = null, LevelPieces? pieces = null, LevelCollision? faces = null)
    {
```
with:
```csharp
    /// <summary>
    /// A started level world on <paramref name="collision"/> (with <paramref name="navigation"/>, added in Task 7; none:
    /// the straight 5a movers and the interim hearing): Konoko (her real class) at the origin facing +Z, the guards spawned.
    /// </summary>
    public static LevelWorld World(AiClasses classes, BoxCollisionWorld collision, IReadOnlyList<CharacterPlacement> guards,
        string main = "", IReadOnlyList<LevelDoor>? doors = null, LevelPieces? pieces = null, LevelCollision? faces = null,
        LevelNavigation? navigation = null)
    {
```
and in its body replace `            combatProfiles: classes.CombatProfiles);` with `            combatProfiles: classes.CombatProfiles, navigation: navigation);`.

- [ ] **Step 2: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Simulation/AiHearingTests.cs`: first replace every `AiHearing.Hear(` with `Hear(` and
every `AiHearing.Reach(` with `Reach(` (the 5b-1 tests now call the interim helpers added below). Then replace the class
comment:
```csharp
/// <summary>
/// R-Hearing with the interim rule (ruling "Interim hearing", ai.md §2.2): range × acuity from the noise to the feet,
/// closed doors on the way to the eye, contact strength and place, the 6-in-240 promotion of unimportant noises.
/// </summary>
```
with:
```csharp
/// <summary>
/// R-Hearing (ai.md §2.2): with navigation (ruling "Hearing by path") a clear line or the room-graph path from the noise
/// to the eye within range × acuity, closed doors on the path per their class beyond them; without it the interim rule
/// (ruling "Interim hearing": range × acuity from the noise to the feet, closed doors on the way to the eye, walls do not
/// block); contact strength and place, the 6-in-240 promotion of unimportant noises.
/// </summary>
```
insert after the line `    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);` (and its blank line):
```csharp
    /// <summary>The interim rule: no navigation, no field (walls do not block; the line is not tested).</summary>
    private static IReadOnlyList<HeardNoise> Hear(AiNoise noise, Fighter hearer, float acuity, IReadOnlyList<DoorState> doors) =>
        AiHearing.Hear(noise, hearer, acuity, BoxCollisionWorld.Flat(), null, -1, doors);

    /// <summary>The interim rule's distance, unbounded.</summary>
    private static float? Reach(AiNoise noise, Fighter hearer, IReadOnlyList<DoorState> doors) =>
        AiHearing.Reach(noise, hearer, float.PositiveInfinity, BoxCollisionWorld.Flat(), null, -1, doors);

    /// <summary>
    /// A world over <paramref name="nav"/> (its walls and <paramref name="doors"/>, panels 16 wide) with a guard at
    /// <paramref name="guard"/> facing −X; the player far away, outside every room.
    /// </summary>
    private static (LevelWorld World, Fighter Guard) NavWorld(LevelNavigation nav, Vector3 guard, params LevelDoor[] doors)
    {
        var world = NavWorlds.World(nav, new Vector3(-400, 0, -400), doors: doors, doorHalfWidth: 8);
        var g = world.Combat.Spawn(CombatDriver.Konoko, guard, -MathF.PI / 2, Idle, Teams.Syndicate);
        world.Step();
        return (world, g);
    }

    /// <summary>The rule with navigation: the noise's sound field (bounded by <paramref name="limit"/>) and the hearer's room.</summary>
    private static float? Reach(LevelWorld world, AiNoise noise, Fighter hearer, float limit) =>
        AiHearing.Reach(noise, hearer, limit, world.Combat.Level, world.Nav.SoundField(noise, limit), world.Nav.RoomOf(hearer), world.Doors.All);

    private static IReadOnlyList<HeardNoise> Hear(LevelWorld world, AiNoise noise, Fighter hearer) =>
        AiHearing.Hear(noise, hearer, 1, world.Combat.Level, world.Nav.SoundField(noise, noise.Radius), world.Nav.RoomOf(hearer), world.Doors.All);

    [Fact]
    public void A_noise_with_a_clear_line_is_heard_at_its_straight_distance()
    {
        // One room: the line from the noise to the eye is clear, so the reach is the straight distance to the feet.
        var (world, g) = NavWorld(NavWorlds.FromMap(4, ".........", ".........", ".........", "........."), new Vector3(34, 0, 8));
        var noise = Noise(AiSoundType.Unimportant, new Vector3(4, 0, 8), 50);
        Assert.Null(world.Combat.Level.CastSight(noise.Position + new Vector3(0, AiHearing.LineLift, 0), AiVision.Eye(g)));
        Assert.Equal(30f, Reach(world, noise, g, 50));
        Assert.Equal(30f, Reach(world, noise, g, 30));
        Assert.Null(Reach(world, noise, g, 29));
        Assert.Single(Hear(world, noise, g));
        Assert.Empty(Hear(world, noise with { Radius = 29 }, g));
    }

    [Fact]
    public void A_fight_behind_a_solid_wall_is_heard_only_if_the_way_round_is_within_the_radius()
    {
        // A wall (x 46..50, z −2..30) between the noise and the guard, 16 units apart; the way round is the ghost doorway
        // at z 30..42 (midpoint (48, 0, 36)): noise → doorway → eye, about 64 units.
        var nav = NavWorlds.FromMap(4,
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "............|............",
            "............|............",
            "............|............");
        var (world, g) = NavWorld(nav, new Vector3(56, 0, 8));
        var at = new Vector3(40, 0, 8);
        var doorway = new Vector3(48, 0, 36);
        float round = Vector3.Distance(at, doorway) + Vector3.Distance(doorway, AiVision.Eye(g));
        Assert.InRange(round, 60, 68);
        Assert.NotNull(world.Combat.Level.CastSight(at + new Vector3(0, AiHearing.LineLift, 0), AiVision.Eye(g)));

        var loud = Noise(AiSoundType.Melee, at, 80);
        Assert.Equal(round, Reach(world, loud, g, 80)!.Value, 3);
        Assert.Single(Hear(world, loud, g));
        var quiet = Noise(AiSoundType.Melee, at, 50);
        Assert.Null(Reach(world, quiet, g, 50));
        Assert.Empty(Hear(world, quiet, g));
        Assert.Equal(16f, Reach(quiet, g, world.Doors.All));   // the interim rule heard it through the wall
    }

    [Fact]
    public void A_closed_door_passes_gunfire_only_at_double_path_length()
    {
        // Two rooms and door 1 in the frame at x 48 (midpoint (48, 0, 6); activation radius 5: nobody opens it). The noise
        // 12 units before the door, the guard 16 beyond it: through the closed door the path beyond the door counts
        // double (measured in Task 3), and only gunfire passes; open, the line is clear.
        var nav = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var (world, g) = NavWorld(nav, new Vector3(64, 0, 6), NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5));
        var door = world.Doors.All[0];
        Assert.True(door.Closed);
        var at = new Vector3(36, 0, 6);
        var mid = new Vector3(48, 0, 6);
        float beyond = Vector3.Distance(mid, AiVision.Eye(g));
        Assert.Equal(12 + 2 * beyond, Reach(world, Noise(AiSoundType.Gunshot, at, 300), g, 300)!.Value, 3);
        Assert.Null(Reach(world, Noise(AiSoundType.Gunshot, at, 300), g, 12 + 2 * beyond - 1));
        foreach (var type in new[] { AiSoundType.Unimportant, AiSoundType.Interesting, AiSoundType.Danger, AiSoundType.Melee })
            Assert.Empty(Hear(world, Noise(type, at, 1000), g));
        Assert.Equal(56f, Reach(Noise(AiSoundType.Gunshot, at, 300), g, world.Doors.All));   // the interim rule: 28 × 2

        world.Scripts.Execute("door_open 1");
        for (int i = 0; i < 60 && door.Phase != DoorPhase.Open; i++) world.Step();
        Assert.False(door.Closed);
        Assert.Equal(28f, Reach(world, Noise(AiSoundType.Melee, at, 150), g, 150));
    }

    [Fact]
    public void A_door_on_no_connection_does_not_change_hearing()
    {
        // A closed door in the middle of one room (on no connection): it blocks the line, but the path inside the room is
        // the straight way to the eye, so melee is heard there; the interim rule (any closed door crossed) stopped it.
        var nav = NavWorlds.FromMap(4, ".........................", ".........................", ".........................",
            ".........................", ".........................");
        var (world, g) = NavWorld(nav, new Vector3(64, 0, 8), NavWorlds.Door(1, new Vector3(48, 0, 8), yaw: 90, radius: 5));
        Assert.Empty(world.Nav.Graph.ConnectionsOf(world.Doors.All[0]));
        Assert.True(world.Doors.All[0].Closed);
        var noise = Noise(AiSoundType.Melee, new Vector3(36, 0, 8), 150);
        Assert.NotNull(world.Combat.Level.CastSight(noise.Position + new Vector3(0, AiHearing.LineLift, 0), AiVision.Eye(g)));
        Assert.Equal(Vector3.Distance(noise.Position, AiVision.Eye(g)), Reach(world, noise, g, 150)!.Value, 3);
        Assert.Single(Hear(world, noise, g));
        Assert.Null(Reach(noise, g, world.Doors.All));
    }
```
and replace:
```csharp
    [Fact]
    public void Walls_do_not_block_in_5b_1()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 9), new Vector3(50, 60, 11));
        var (_, k, g) = Pair(20, wall);
        Assert.NotNull(wall.Cast(AiVision.Eye(k), AiVision.Eye(g)));
        Assert.Single(Hear(Noise(AiSoundType.Unimportant, k.Position, 25, k), g, 1, NoDoors));
    }
```
with:
```csharp
    [Fact]
    public void Without_navigation_the_interim_rule_holds()
    {
        // No field: walls do not block (the 5b-1 interim rule; levels without navigation keep it).
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 9), new Vector3(50, 60, 11));
        var (_, k, g) = Pair(20, wall);
        Assert.NotNull(wall.Cast(AiVision.Eye(k), AiVision.Eye(g)));
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Unimportant, k.Position, 25, k), g, 1, wall, null, -1, NoDoors));
        Assert.Equal(20f, AiHearing.Reach(Noise(AiSoundType.Unimportant, k.Position, 25, k), g, 25, wall, null, -1, NoDoors));
    }
```

In `tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs`, add before the class's closing brace (after `Brain_state_is_in_the_hash`):
```csharp

    // Ruling "Pursuit distance by path" [L]: the checks ask the body's route lengths (AiBrain.PathDistance; a fake here).

    [Fact]
    public void A_gunshot_with_no_route_to_it_glances_and_returns_to_the_job()
    {
        // 100 units away by line, but no route (a locked door): a glance of 120 ticks, the check again, the job.
        var (brain, guard, konoko, _) = Setup();
        var asked = new List<(Vector3 From, Vector3 To, float Limit)>();
        brain.PathDistance = (from, to, limit) =>
        {
            asked.Add((from, to, limit));
            return null;
        };
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, 120, CharacterAlert.High), (brain.State, brain.Delay, brain.Alert.Level));
        Assert.Equal((Vector3.Zero, konoko.Position, 200f), asked[0]);
        Run(brain, guard, 120);
        Assert.Equal((AiState.Job, CharacterAlert.High), (brain.State, brain.Alert.Level));
        Assert.Equal(2, asked.Count);   // the initial check and the one after the glance
    }

    [Fact]
    public void A_gunshot_within_the_pursuit_distance_by_path_goes_there_at_once()
    {
        // A route of 150 (straight 100) is within 200: at once.
        var (brain, guard, konoko, _) = Setup();
        brain.PathDistance = (from, to, limit) => Vector3.Distance(from, to) * 1.5f is var d && d <= limit ? d : null;
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
        Assert.Equal(konoko.Position, brain.Think(guard, false, false).MoveTo);
    }

    [Fact]
    public void A_contact_close_by_line_but_far_by_path_is_not_pursued()
    {
        // 100 by line but 300 round the wall: a glance, then (still 300) the job; by line alone it would have gone.
        var (brain, guard, konoko, _) = Setup();
        brain.PathDistance = (from, to, limit) => Vector3.Distance(from, to) * 3 is var d && d <= limit ? d : null;
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, CharacterPursuit.Glance), (brain.State, brain.Mode));
        Run(brain, guard, 120);
        Assert.Equal(AiState.Job, brain.State);

        var (straight, guard2, konoko2, _) = Setup();
        straight.Hear(Heard(AiSoundType.Gunshot, konoko2), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (straight.State, straight.Mode));
    }

    [Fact]
    public void After_the_look_around_no_route_back_keeps_pursuing()
    {
        // [L]: after the look-around the leash is the route back to where it left its job: no route back pursues on (the
        // CHAR's Look for a strong contact at high alert), a route back of 250 (beyond 200) forgets and returns.
        foreach (float? back in new float?[] { null, 250 })
        {
            var (brain, guard, konoko, _) = Setup();
            brain.PathDistance = (from, to, limit) => to == Vector3.Zero ? back : Vector3.Distance(from, to);
            brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
            guard.Controller.Teleport(konoko.Position);
            Arrive(brain, guard);
            Run(brain, guard, AiBrain.LookAroundTicks);
            if (back is null) Assert.Equal((AiState.Pursuit, CharacterPursuit.Look), (brain.State, brain.Mode));
            else Assert.Equal(AiState.Job, brain.State);
        }
    }

    [Fact]
    public void Pursuit_distance_0_and_forced_targets_still_always_pursue()
    {
        // No route anywhere: pursuit distance 0 still goes at once, and so does a forced target's pursuit once it is out
        // of sight (D9).
        var (always, _, konoko, _) = Setup(Profile(pursuitDistance: 0));
        always.PathDistance = (_, _, _) => null;
        always.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (always.State, always.Mode));

        var (brain, guard, target, _) = Setup();
        brain.PathDistance = (_, _, _) => null;
        brain.Force(target);
        Run(brain, guard, 100);
        var hiding = new Vector3(80, 0, -40);
        target.Controller.Teleport(hiding);
        Run(brain, guard, 180);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
        Assert.Equal(hiding, brain.Think(guard, false, false).MoveTo);
    }
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs`, replace the whole test
`A_shot_in_the_next_room_draws_it_through_the_closed_door_but_running_and_fighting_do_not` (from its
`[RealDataFact(RealData.AeVar, RealData.VanillaVar)]` line to the blank line before
`It_investigates_a_shot_looks_around_600_ticks_and_returns_to_its_job_when_the_contact_is_forgotten`'s attribute) with:
```csharp
    /// <summary>
    /// The door scenario's world: a wall at z 100 with door 1 in its doorway (activation radius 30) and the matching
    /// navigation (<see cref="AiWorlds.TwoRoomsWithDoor"/>); the guard at (0, 0, <paramref name="guardZ"/>) with its back
    /// to the door; <paramref name="main"/> runs after the spawn.
    /// </summary>
    private static (LevelWorld World, ScriptedBrain Guard) DoorWorld(AiClasses classes, float guardZ, string main)
    {
        var door = DoorTests.Door(1, z: 100);
        var (collision, pieces, faces, navigation) = AiWorlds.TwoRoomsWithDoor(door, 100);
        var world = AiWorlds.World(classes, collision, new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, guardZ), 0) },
            main, new[] { door }, pieces, faces, navigation);
        Assert.True(world.Nav.Available);
        return (world, AiWorlds.Brain(world, "guard"));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Running_and_fighting_behind_the_closed_door_are_still_not_heard()
    {
        // The guard 30 units behind the door, its back to it; Konoko runs back and forth between z 50 and 90 (footsteps
        // 80: within reach but for the door) and makes melee and danger noises. Through the closed (locked) door no path
        // passes them and the door blocks the line; with the door open the line is clear.
        foreach (var (set, classes) in Sets())
        foreach (bool open in new[] { false, true })
        {
            var (world, guard) = DoorWorld(classes, 130, open ? "" : "door_lock 1");
            if (open)
            {
                world.Scripts.Execute("door_open 1");
                for (int i = 0; i < 120; i++) world.Step();
            }
            Assert.Equal(!open, world.Doors.All[0].Closed);
            int heardAt = -1;
            for (int i = 0; i < 600 && heardAt < 0; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, i / 60 % 2 == 0 ? 90 : 50));
                if (i % 100 == 50) world.Scripts.Execute("ai2_debug_makesound melee 150");
                if (i % 100 == 75) world.Scripts.Execute("ai2_debug_makesound danger 150");
                if (guard.Ai.Knowledge.Top is not null) heardAt = world.Tick;
            }
            output.WriteLine($"{set} door {(open ? "open" : "closed")}: heard at {heardAt}; {Trace(guard)}");
            if (open) Assert.True(heardAt > 0);
            else Assert.Equal((-1, AiState.Job, AiAwareness.Unaware), (heardAt, guard.State, guard.Awareness));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_shot_behind_a_locked_door_draws_a_glance_but_no_pursuit()
    {
        // Ruling "Pursuit distance by path" [L]: the shot passes the closed door (at double length beyond it) and is heard,
        // but no route leads through the locked door: a glance, then the job; the guard never comes to the door.
        foreach (var (set, classes) in Sets())
        {
            var (world, guard) = DoorWorld(classes, 130, "door_lock 1");
            for (int i = 0; i < 60; i++) AiWorlds.StepToward(world, new Vector3(0, 0, 60));
            world.PlayerBrain.Input = AiWorlds.Move(Vector2.Zero);
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            Assert.Equal((AiState.Glance, CharacterAlert.High, ContactKind.GunshotSound),
                (guard.State, guard.Ai.Alert.Level, guard.Ai.Knowledge.Top!.Kind));
            var body = guard.Character.Fighter;
            int back = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < 600 && back < 0; i++)
            {
                world.Step();
                Assert.NotEqual(AiState.Pursuit, guard.State);
                nearest = MathF.Min(nearest, body.Position.Z);
                if (guard.State == AiState.Job) back = i + 1;
            }
            output.WriteLine($"{set}: back on the job {back} ticks after the shot, nearest z {nearest:F1}; {Trace(guard)}");
            Assert.InRange(back, AiBrain.GlanceTicks(ContactKind.GunshotSound), 300);
            Assert.InRange(nearest, 125, 135);
            Assert.Empty(world.Brains.PathErrors);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_shot_in_the_next_room_draws_it_through_the_closed_unlocked_door()
    {
        // The door closed but unlocked; the guard 40 units behind it (outside its activation radius), Konoko 60 before it.
        // The shot is heard through the door; a route exists, so the guard (startled first) runs to the door, it opens as
        // the guard comes near, the guard comes through and fights her.
        foreach (var (set, classes) in Sets())
        {
            var (world, guard) = DoorWorld(classes, 140, "chr_invincible 0 1");
            for (int i = 0; i < 60; i++) AiWorlds.StepToward(world, new Vector3(0, 0, 40));
            world.PlayerBrain.Input = AiWorlds.Move(Vector2.Zero);
            var door = world.Doors.All[0];
            Assert.True(door.Closed);
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High, "startle"),
                (guard.State, guard.Ai.Mode, guard.Ai.Alert.Level, guard.Activity));
            var body = guard.Character.Fighter;
            int opened = -1, through = -1, fought = -1;
            for (int i = 0; i < 900 && (through < 0 || fought < 0); i++)
            {
                world.Step();
                if (opened < 0 && !door.Closed) opened = i + 1;
                if (through < 0 && body.Position.Z < 100) through = i + 1;
                if (guard.State == AiState.Combat) fought = i + 1;
            }
            output.WriteLine($"{set}: door open after {opened}, guard through after {through}, combat after {fought}; {Trace(guard)}");
            Assert.True(opened > 0 && through > opened && fought > opened, $"{set}: opened {opened} through {through} fought {fought}");
            Assert.Equal(AiState.Combat, guard.State);
            Assert.Empty(world.Brains.PathErrors);
            Assert.Empty(world.Brains.WallRuns);
            Assert.Empty(world.Brains.Unsticks);
        }
    }
```

In `tests/OniNextgen.Formats.Tests/Simulation/NavMoverTests.cs`, in `A_pursuit_errand_with_no_route_ends_as_arrived_where_it_stands`, replace:
```csharp
        // Two rooms with door 1 locked between them; the guard in room 0 hears a gunshot of Konoko's in room 1.
```
with:
```csharp
        // Two rooms with door 1 between them; the guard in room 0 hears a gunshot of Konoko's in room 1 and pursues (a
        // route exists); then the door is locked before it moves (Task 7: with the door locked already, no route means
        // no pursuit at all, ruling "Pursuit distance by path").
```
replace:
```csharp
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 8), DoorFlags.InitialLocked, yaw: 90) });
```
with:
```csharp
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 8), yaw: 90) });
```
and replace:
```csharp
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        RunUntil(world, () => world.Brains.PathErrors.Count > 0, 120);
```
with:
```csharp
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Ai.Mode));
        world.Scripts.Execute("door_lock 1");
        RunUntil(world, () => world.Brains.PathErrors.Count > 0, 120);
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet build tests/OniNextgen.Formats.Tests`
Expected: FAIL to compile: `No overload for method 'Hear' takes 7 arguments`, `No overload for method 'Reach' takes 7
arguments`, `'AiHearing' does not contain a definition for 'LineLift'`, `'AiBrain' does not contain a definition for
'PathDistance'`.

- [ ] **Step 4: Hearing by line or path**

In `src/OniNextgen.Simulation/Ai/AiHearing.cs`, replace everything from the class comment `/// <summary>` /
`/// R-Hearing with the interim rule (ruling "Interim hearing", …` through the end of `public static class AiHearing`
(the line before `/// <summary>` / `/// R-Hearing's promotion of unimportant noises, …`) with:
```csharp
/// <summary>
/// R-Hearing (ai.md §2.2 [L]; ruling "Hearing by path"). A noise reaches a hearer when the straight distance from the
/// noise to its feet is at most the noise's radius × the hearer's acuity (the cheap reject) and either the sight line
/// from the noise to its eye is clear (<see cref="ICollisionWorld.CastSight"/>: walls and closed door pieces stop it,
/// glass does not; the line starts <see cref="LineLift"/> above the noise, ours) or the room-graph path from the noise to
/// its eye (<see cref="NavSoundField"/>, one search per noise for every hearer, from the hearer's located room) is at
/// most that long; a closed door on a connection passes only the types its class lets through and lengthens the path
/// beyond it by the class's distance factor (every door class of levels 1–4: gunshots only, at double length), a door on
/// no connection changes nothing. Without navigation (no field) the 5b-1 interim rule holds: the straight distance to
/// the feet, multiplied by the distance factor of every closed door (<see cref="DoorState.Closed"/>) the segment from
/// the noise to the eye crosses (a door that does not let the type through stops it), walls do not block. A heard noise
/// posts up to two contacts [L]: on its cause at the cause's place (definite for a melee or gunshot noise within
/// <see cref="AiKnowledge.DefiniteSoundDistance"/> of the hearer's eye, else strong; anonymous at the noise when it has no
/// cause or the cause left the world), and a strong one on its second character (the victim) at the victim's place. The
/// hearer never posts a contact on itself, and nobody on a dead character [L]. Which of these contacts the AI then
/// cares about (hostility, ignore-player, the 6-in-240 promotion of unimportant noises, <see cref="UnimportantCounter"/>)
/// is the AI system's business.
/// </summary>
public static class AiHearing
{
    /// <summary>
    /// The clear-line test starts this far above the noise (Oni units; ours): most noises lie at a character's feet, on
    /// the floor, which the line must not hit.
    /// </summary>
    public const float LineLift = 2f;

    /// <summary>The contact kind of a noise type.</summary>
    public static ContactKind KindOf(AiSoundType type) => type switch
    {
        AiSoundType.Unimportant => ContactKind.UnimportantSound,
        AiSoundType.Interesting => ContactKind.InterestingSound,
        AiSoundType.Danger => ContactKind.DangerSound,
        AiSoundType.Melee => ContactKind.MeleeSound,
        _ => ContactKind.GunshotSound,
    };

    /// <summary>
    /// The noise's effective distance to <paramref name="hearer"/>, null when it does not reach it within
    /// <paramref name="limit"/>: with a clear line the straight distance to its feet, else the path distance from
    /// <paramref name="field"/> to its eye in <paramref name="room"/> (its located room). Without a field, the interim
    /// rule: the straight distance times the factor of each closed door between the noise and its eye.
    /// </summary>
    public static float? Reach(AiNoise noise, Fighter hearer, float limit, ICollisionWorld collision, NavSoundField? field, int room,
        IReadOnlyList<DoorState> doors)
    {
        float distance = Vector3.Distance(noise.Position, hearer.Position);
        if (distance > limit) return null;
        var eye = AiVision.Eye(hearer);
        if (field is not null)
        {
            if (collision.CastSight(noise.Position + new Vector3(0, LineLift, 0), eye) is null) return distance;
            return field.DistanceTo(eye, room) is { } path && path <= limit ? path : null;
        }
        foreach (var door in doors)
        {
            if (!door.Closed || !door.Crosses(noise.Position, eye)) continue;
            if (door.Door.Class is not { } doorClass || !doorClass.Passes(noise.Type)) return null;
            if (doorClass.AiSoundDistanceFactor is not { } factor) return null;
            distance *= factor;
        }
        return distance <= limit ? distance : null;
    }

    /// <summary>
    /// The contacts <paramref name="hearer"/> (of acuity <paramref name="acuity"/>, in <paramref name="room"/>) gets from
    /// the noise, cause first; empty when unheard (<see cref="Reach"/> within radius × acuity).
    /// </summary>
    public static IReadOnlyList<HeardNoise> Hear(AiNoise noise, Fighter hearer, float acuity, ICollisionWorld collision, NavSoundField? field,
        int room, IReadOnlyList<DoorState> doors)
    {
        bool cause = noise.Cause != hearer && noise.Cause is not { Alive: false };
        bool victim = noise.Victim is { Alive: true } v && v != hearer && v != noise.Cause;
        if (!cause && !victim) return Array.Empty<HeardNoise>();
        if (Reach(noise, hearer, noise.Radius * acuity, collision, field, room, doors) is null) return Array.Empty<HeardNoise>();

        var kind = KindOf(noise.Type);
        var heard = new HeardNoise[(cause ? 1 : 0) + (victim ? 1 : 0)];
        int n = 0;
        if (cause)
        {
            bool close = noise.Type is AiSoundType.Melee or AiSoundType.Gunshot
                         && Vector3.Distance(noise.Position, AiVision.Eye(hearer)) < AiKnowledge.DefiniteSoundDistance;
            heard[n++] = new HeardNoise(noise, kind, close ? ContactStrength.Definite : ContactStrength.Strong,
                noise.Cause?.Position ?? noise.Position, noise.Cause);
        }
        if (victim) heard[n] = new HeardNoise(noise, kind, ContactStrength.Strong, noise.Victim!.Position, noise.Victim);
        return heard;
    }
}
```

In `src/OniNextgen.Simulation/Ai/AiSystem.cs`, add `using System.Numerics;` as the first line, replace in the class
comment:
```csharp
/// (<see cref="AiHearing.Hear"/> with its class's acuity and the level's doors), in emission order, about characters
```
with:
```csharp
/// (<see cref="AiHearing.Hear"/> with its class's acuity: by a clear line or the noise's room-graph sound field, one per
/// noise shared by every hearer; the interim door rule without navigation), in emission order, about characters
```
insert after the line `    private readonly List<(ScriptCharacter Character, string Function, string Origin)> _scripts = new();`:
```csharp
    private readonly Dictionary<int, NavSoundField> _fields = new();
    private int _fieldsTick = -1;
    private float _acuity;
```
and replace:
```csharp
    private void Hear(ScriptedBrain brain, Fighter self, int count, int ticks)
    {
        var ai = brain.Ai;
        float acuity = ai.Profile.Class.EarshotRadius;
        foreach (var noise in _world.Noise.Heard)
        foreach (var heard in AiHearing.Hear(noise, self, acuity, _world.Doors.All))
        {
```
with:
```csharp
    private void Hear(ScriptedBrain brain, Fighter self, int count, int ticks)
    {
        var ai = brain.Ai;
        float acuity = ai.Profile.Class.EarshotRadius;
        var noises = _world.Noise.Heard;
        int room = -1;
        for (int i = 0; i < noises.Count; i++)
        {
            var noise = noises[i];
            NavSoundField? field = null;
            if (_world.Nav.Available)
            {
                // Within the cheap reject only: the noise's field (searched once for every hearer) and the hearer's room.
                if (Vector3.Distance(noise.Position, self.Position) > noise.Radius * acuity) continue;
                field = Field(i, noise);
                if (room < 0) room = _world.Nav.RoomOf(self);
            }
            Hear(brain, self, AiHearing.Hear(noise, self, acuity, _world.Combat.Level, field, room, _world.Doors.All), count, ticks);
        }
    }

    /// <summary>
    /// The sound field of the tick's noise <paramref name="index"/> (ruling "Hearing by path"): one bounded search per
    /// noise, limit = its radius × the largest acuity of the level's AIs, made the first time a hearer needs it.
    /// </summary>
    private NavSoundField Field(int index, AiNoise noise)
    {
        if (_fieldsTick != _world.Tick)
        {
            _fieldsTick = _world.Tick;
            _fields.Clear();
            _acuity = Ais.Select(a => a.Brain.Ai.Profile.Class.EarshotRadius).DefaultIfEmpty(1).Max();
        }
        if (!_fields.TryGetValue(index, out var field)) _fields[index] = field = _world.Nav.SoundField(noise, noise.Radius * _acuity);
        return field;
    }

    private void Hear(ScriptedBrain brain, Fighter self, IReadOnlyList<HeardNoise> contacts, int count, int ticks)
    {
        var ai = brain.Ai;
        foreach (var heard in contacts)
        {
```
(The rest of the old loop body, from `bool hostile = heard.About …` to the end of the method, stays as it is.)

- [ ] **Step 5: Pursuit by path**

In `src/OniNextgen.Simulation/Ai/AiBrain.cs`, in the class comment replace:
```csharp
/// job [L]; knowledge about a lesser contact changes nothing (our fix). Reaching the contact (within <see cref="ArriveDistance"/>) starts a <see cref="LookAroundTicks"/> look-around;
```
with:
```csharp
/// job [L]; knowledge about a lesser contact changes nothing (our fix). These distances are route lengths on the room
/// graph (<see cref="PathDistance"/>, 5b-2): no route to the contact means no pursuit, no route back to the job does not
/// stop one [L]. Reaching the contact (within <see cref="ArriveDistance"/>) starts a <see cref="LookAroundTicks"/> look-around;
```
insert after the `CanPlay` property (`    public Func<AnimationType, bool>? CanPlay { get; set; }`):
```csharp

    /// <summary>
    /// The route length from a point to another for its body, at most the limit (null: no route within it; ruling
    /// "Pursuit distance by path", <see cref="NavSystem.PathDistance"/>); null: straight lines (no navigation, 5b-1).
    /// </summary>
    public Func<Vector3, Vector3, float, float?>? PathDistance { get; set; }
```
and replace `DesirePursuit` with its comment:
```csharp
    /// <summary>Whether it would pursue its focus [L]: alert at least the investigate level and within the pursuit distance.</summary>
    private bool DesirePursuit(Check check)
    {
        if (Focus is { Priority: ContactPriority.Forced }) return true;   // the script's order stands
        if (Alert.Level < Profile.InvestigateAlert) return false;
        float limit = Profile.Combat.PursuitDistance;
        if (limit <= 0) return true;   // pursuit distance 0: always
        // 5b-1: straight-line distances (5b-2: path distances). After arriving, or for new knowledge while glancing or
        // pursuing, measured from where it left its job [L]; before, from where it stands to the contact.
        if (check is Check.PostArrival or Check.ChangeTarget) return _jobLocation is not { } job || Vector3.Distance(Here, job) < limit;
        return Focus is { } f && Vector3.Distance(Here, f.LastKnown) < limit;
    }
```
with:
```csharp
    /// <summary>
    /// Whether it would pursue its focus [L]: alert at least the investigate level and within the pursuit distance (by
    /// <see cref="PathDistance"/> when it has one).
    /// </summary>
    private bool DesirePursuit(Check check)
    {
        if (Focus is { Priority: ContactPriority.Forced }) return true;   // the script's order stands
        if (Alert.Level < Profile.InvestigateAlert) return false;
        float limit = Profile.Combat.PursuitDistance;
        if (limit <= 0) return true;   // pursuit distance 0: always
        // [L] After arriving, or for new knowledge while glancing or pursuing: from where it stands back to where it left
        // its job, and no route back pursues too; before: from where it stands to the contact, only along a route.
        // Path distances on the room graph (5b-2); straight lines without navigation (5b-1).
        if (check is Check.PostArrival or Check.ChangeTarget)
        {
            if (_jobLocation is not { } job) return true;
            if (PathDistance is null) return Vector3.Distance(Here, job) < limit;
            return PathDistance(Here, job, float.PositiveInfinity) is not { } back || back < limit;
        }
        if (Focus is not { } f) return false;
        if (PathDistance is null) return Vector3.Distance(Here, f.LastKnown) < limit;
        return PathDistance(Here, f.LastKnown, limit) is { } way && way < limit;
    }
```

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`, in the class comment replace:
```csharp
/// path error ends where the AI stands as if arrived (logged as <c>nopath</c>); skipped points and wall runs are logged.
/// </summary>
```
with:
```csharp
/// path error ends where the AI stands as if arrived (logged as <c>nopath</c>); skipped points and wall runs are logged;
/// the AI's pursuit checks measure route lengths (<see cref="AiBrain.PathDistance"/>).
/// </summary>
```
and in the constructor replace:
```csharp
            Body = character.Fighter, StartAlarm = StartAlarm, Speak = Say, CanPlay = CanPlay,
        };
```
with:
```csharp
            Body = character.Fighter, StartAlarm = StartAlarm, Speak = Say, CanPlay = CanPlay,
            // Ruling "Pursuit distance by path": route lengths with its own door rules; straight lines without navigation.
            PathDistance = world.Nav.Available ? (from, to, limit) => world.Nav.PathDistance(from, to, limit, character.Fighter) : null,
        };
```

- [ ] **Step 6: The ai-check's door stages**

In `scripts/ai-scenarios/level1.txt`, replace the header comment (the lines before `stage sneak: …`) with:
```text
# Level 1 (EnvWarehouse) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13; the door stages amended in
# 5b-2, Task 7), run from save point 4 (past the training; nobody is spawned yet). Our own step file in the playthrough
# language (OniNextgen.Simulation.Playthrough): it names only the level's identifiers (characters, flags, doors,
# consoles, functions) and points in Oni units. Console lines set each scenario up: a guard is spawned at its placement
# (or moved to a flag) and kept standing on its job with the movement mode "stop" (it still perceives, turns and
# pursues: its errands run); Konoko is invincible.
```
and replace the two stages `stage gunshot behind the door` and `stage the investigation ends` (up to the blank line
before `stage alarm console`) with:
```text
stage gunshot behind the door
# gunfire (radius 300) passes the closed door, the path beyond it at double length: heard; but no route leads through
# the locked door (milestone 5b-2, ruling "Pursuit distance by path"): a glance, no pursuit
console chr_giveweapon 0 w1_tap
input wait:30t,fire:3t,wait:10t
wait aware Bay1_Thug_1 glance within 300

stage the glance ends
wait aware Bay1_Thug_1 job within 600    # the 120-tick glance, then (still no route) back to its job

stage chase through the closed unlocked door
console door_unlock 16
input wait:30t,fire:3t,wait:10t
wait aware Bay1_Thug_1 pursuit within 300
wait aware Bay1_Thug_1 combat within 900 # it runs to door 16, the door opens as it comes, it fights her
console chr_delete Bay1_Thug_1
console chr_delete Bay2_Thug_1
```
In `scripts/ai-scenarios/level2.txt`, replace the header comment (the lines before `stage opening`) with:
```text
# Level 2 (manplant) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13; the door stages amended in 5b-2,
# Task 7), run from the level's start. Our own step file in the playthrough language (OniNextgen.Simulation.Playthrough):
# it names only the level's identifiers (characters, flags, doors) and uses console lines as setup, as level1.txt does.
```
and replace the stages `stage door: fighting behind a closed door in the opening rooms` and `stage gunshot behind the
door` (up to the blank line before `stage alarm groups 1 and 2`) with:
```text
stage door: fighting behind a closed door in the opening rooms
console door_lock 2
# the guard: west of door 2 at flag 22 (CMBT 0, pursuit distance 200; since 5b-2 the guard of 5b-1, nookleft_thug_1, is
# the dummy: its CMBT 6 has pursuit distance 0, so it always pursues, and behind the locked door that ends in a path error)
console ai2_spawn tech_thug_1
console chr_teleport tech_thug_1 22
console ai2_setmovementmode tech_thug_1 stop
# the dummy: east of the door at its placement, passive and invincible
console ai2_spawn nookleft_thug_1
console ai2_setmovementmode nookleft_thug_1 stop
console ai2_passive nookleft_thug_1 1
console chr_invincible nookleft_thug_1 1
# the hits are about 100 units from the guard, the line crosses door 2
goto character nookleft_thug_1
wait ticks 30
hold tech_thug_1 unaware for 600
input forward:5t,punch:3t,wait:30t,punch:3t,wait:30t,kick:3t,wait:60t,punch:3t,wait:30t,kick:3t,wait:60t
wait ticks 400

stage gunshot behind the door
# she draws her pistol (holstered at the start); gunfire passes the closed door (double beyond it), but no route leads
# through the locked door (milestone 5b-2, ruling "Pursuit distance by path"): a glance, then the job
console chr_forceholster 0 0 1
input wait:60t,fire:3t,wait:10t
wait aware tech_thug_1 glance within 300
wait aware tech_thug_1 job within 600

stage chase through the closed unlocked door
console door_unlock 2
input wait:30t,fire:3t,wait:10t
wait aware tech_thug_1 pursuit within 300
wait aware tech_thug_1 combat within 900   # it runs to door 2, the door opens as it comes, it fights her
console chr_delete nookleft_thug_1
console chr_delete tech_thug_1
```

- [ ] **Step 7: The docs**

In `docs/formats/ai.md` §2.2, replace the first line of the 5b-1 paragraph:
```markdown
Hearing as built (5b-1, `AiHearing`, interim until 5b-2's path distance): a noise reaches an AI when the straight
```
with:
```markdown
Hearing as built (5b-2, `AiHearing`, `AiSystem`, `NavSoundField`) [L]: a noise reaches an AI when the straight
distance from the noise to its feet is at most radius × acuity and either the sight line from the noise (2 units above
it, ours: most noises lie on the floor) to its eye is clear (`CastSight`: walls and closed door pieces stop it, glass
does not) or the room-graph path from the noise to its eye, from the AI's located room, is at most that long. A closed
door on a connection passes only the types its class lets through and multiplies the path beyond its connection's
midpoint by its distance factor (2 for every class of levels 1–4, gunshots only); open doors, frames without a door
and doors on no connection change nothing; walls block (a fight behind a solid wall is heard only around it within the
radius). One bounded search per noise (limit: its radius × the largest acuity of the level's AIs), made when the first
AI within its straight reach asks, answers every hearer of that tick. With a clear line the reach is the straight
distance to the feet, else the path length (the original's two branches [L]).

Hearing as built in 5b-1 (`AiHearing`'s interim rule, kept for levels without navigation): a noise reaches an AI when the straight
```
In §2.3, replace:
```markdown
ticks and forgotten 4,500 ticks later (strong 900 + weak 3,600; the decay pauses on the way).
```
with:
```markdown
ticks and forgotten 4,500 ticks later (strong 900 + weak 3,600; the decay pauses on the way). With navigation (5b-2,
two rooms and a door): a shot behind the locked door draws a 120-tick glance and the job; with the door closed but
unlocked the guard 40 units behind it runs to it, the door opens 103 ticks after the shot and the guard comes through
and fights her 17 ticks later.
```
and replace:
```markdown
machine. Glances and looks turn the body (no separate head, §9). The pursuit's checks use straight-line distances:
before the glance and after it from where the AI stands to the contact, after the look-around and for new knowledge
during a glance or pursuit from where it left its job (5b-2: path distances). New knowledge
```
with:
```markdown
machine. Glances and looks turn the body (no separate head, §9). The pursuit's checks (5b-2, `AiBrain.PathDistance`,
route lengths over the room graph with the AI's own door rules [L]; straight lines on a level without navigation):
before the glance and after it from where the AI stands to the contact, pursuing only if a route shorter than the
pursuit distance exists (no route, e.g. behind a locked door: a glance and back to the job); after the look-around and
for new knowledge during a glance or pursuit from where it stands back to where it left its job, pursuing if that route
is shorter **or there is no route back** [L]. A pursuit distance of 0 and a forced target still always pursue; such a
pursuit with no route ends where the AI stands (a path error, ruling "Path errors"), as does a second noise about the
glanced-at contact (new knowledge: measured from the job, so it pursues) when the contact cannot be reached. New knowledge
```
In §2.4, replace:
```markdown
- **Hearing** (5b-1 only): straight distance to the feet, closed doors on the segment to the eye per their class
  (§2.2); 5b-2 swaps in path distance.
```
with:
```markdown
- **Hearing** (5b-1; since 5b-2 only on levels without navigation): straight distance to the feet, closed doors on
  the segment to the eye per their class (§2.2); 5b-2 hears by a clear line or the room-graph path (§2.2).
```
and replace:
```markdown
  heard (with the door open the guard comes at the first punch), a pistol shot there is, the guard pursues, cannot
  pass the door and is back on its job about 4,700 ticks later; console 6 runs the level's alarm cutscene. In level 2,
  fists behind closed door 2 are not heard and a shot is; group 1's ambusher ignores the alarm while locked into its
  path; the level's own `backup_2` alerts `backup_thug_2`.
```
with:
```markdown
  heard (with the door open the guard comes at the first punch), a pistol shot there is, the guard pursues, cannot
  pass the door and is back on its job about 4,700 ticks later; console 6 runs the level's alarm cutscene. In level 2,
  fists behind closed door 2 are not heard and a shot is; group 1's ambusher ignores the alarm while locked into its
  path; the level's own `backup_2` alerts `backup_thug_2`. Amended in 5b-2 (Task 7): the shot behind locked door 16
  (level 1) or 2 (level 2) draws a glance and the guard is back on its job 120 ticks later (no route through the door);
  unlocked but still closed, a second shot sends it to the door, the door opens as it comes and it fights Konoko. In
  level 2 the guard is now `tech_thug_1` west of door 2 (CMBT 0, pursuit distance 200) and `nookleft_thug_1` the dummy:
  its CMBT 6 has pursuit distance 0, so it always pursues and behind the locked door ends in a path error.
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiHearingTests|FullyQualifiedName~AiBrainTests|FullyQualifiedName~NavMoverTests"`
Expected: PASS, 62 tests (AiHearingTests: the four new tests and the renamed `Without_navigation_the_interim_rule_holds`; AiBrainTests:
the five new tests; NavMoverTests 13).
Run: `dotnet test --filter "FullyQualifiedName~AiScenarioTests"`
Expected: PASS, 10 tests; the output shows (both sets) `door open after 103, guard through after 120, combat after 120`
and `back on the job 120 ticks after the shot, nearest z 130.0`.

- [ ] **Step 9: Run the whole suite, build the game and run the checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1471 passed and 231 skipped without the data; 1702 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

Run, each from the repository root: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: all exit 0: walk 30 `ok` lines; duel 12; range 22; script-check every level of both sets `errors=0` with only
the allow-listed stubs; playthrough `stages 16/16 level 2 opening reached at tick 38801` on both sets; ai-check level 1
`stages 7/7 finished at tick 2442` (both sets; was 6806: the guard no longer waits out a 4,500-tick forgetting),
level 2 `stages 5/5 finished at tick 5949` (AE) / `5947` (vanilla). Levels 1–2 print: playthrough and ai-check
`nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`; ai-check level 2 `nopath hall_striker_2 hall_ambush_1 #1`;
script-check level 2 vanilla `nopath partner_cop_1 partner_1 #1`. `nopath Bay1_Thug_1 pursuit #1` is gone (a glance
now). No `wallrun` or `unstick` in levels 1–2. Later levels (AE) as in Task 6, except that `unstick A_N8 pursuit #1`
is gone.

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiHearing.cs src/OniNextgen.Simulation/Ai/AiSystem.cs \
  src/OniNextgen.Simulation/Ai/AiBrain.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  scripts/ai-scenarios/level1.txt scripts/ai-scenarios/level2.txt docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiHearingTests.cs tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs tests/OniNextgen.Formats.Tests/Simulation/NavMoverTests.cs \
  tests/OniNextgen.Formats.Tests/Support/AiWorlds.cs tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs
git commit -m "Task 7: Hearing and pursuit by path distance" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 8: Script users of navigation

`ai2_movetoflag` for AIs and for the player under `ai2_takecontrol`; alarm runs and FindAlarm on Nav with the console
chosen by path distance; a path error gives an alarm run up; the patrol's 4-error skip (the CHAR NoPath script stays
unrun, as in the original).

Measured and ruled while building this task (the Rulings "`ai2_movetoflag`", "Alarm runs" and "Path errors": "Measured
in Task 8" / "Amended in Task 8"; ai.md §3.1, §4.4, §5, §6):
- **`ai2_movetoflag` [L].** dump_docs: `[ai_name:string | script_id:int] flag_id:int [setfacing:string{"setfacing"} | ]`.
  The original sets the character's path destination to the flag (stop there; with `setfacing` turn to the flag's
  rotation). For an AI ours is `ai2_dopath` with a one-point path `movetoflag <id>` (MoveToFlag, or MoveAndFaceFlag with
  `setfacing`), so it returns to its job afterwards (an idle AI stays at the flag, as in the original). For the player it
  needs `ai2_takecontrol 1`: without it the original prints a console line and does nothing (ours: a warning); with it
  `LevelWorld.MovePlayerTo` gives her a `PathFollower` of her own that drives her through `Fighter.Driver` (so her
  controls are bypassed, as the takeover's zeroed input already is) until it finishes; `ai2_takecontrol 0`, a respawn or
  a new order drops it; while a film or console holds her (another driver) the order is dropped. Her skips and wall runs
  are logged under her name. A missing flag is a missing object (house rule; the original reports a script error).
- **The alarm console by path [L].** The original's search (`ai2_doalarm` without an id and FindAlarm) takes the
  nearest ready alarm console by route length **within the CMBT's alarm search distance** (`CombatAlarm.SearchDistance`:
  300; 1000 in CMBT 2), skipping consoles without a route. `ScriptedBrains.NearestAlarm` does that (equal lengths: the
  nearer by line, then object order; without navigation: straight distance within the limit). Every level script names
  its console, so the choice matters for FindAlarm.
- **A path error gives an alarm run up** (the ruling's "Open for Task 8"): at the run's first path error the brain logs
  `nopath <character> alarm <id> #1`, ends the run and goes back to its job; the console is not used. (Before, a point
  skipped after four errors finished the path and counted as arrival.)
- **The CHAR NoPath script is never run (amended) [L].** The original runs it from a pending-script flag once per life,
  next to the alarm and combat scripts, but no code ever raises that flag; no character of levels 1–4 has one (level
  9's `sniper1` names `hurt_sniper1`). We follow the original; the skeleton's "run once per skip" is dropped and its
  test renamed.
- **No stub-list edits.** Registering `ai2_movetoflag` replaces its stub (`CommandStubs` keeps every name the data
  uses); `ScriptCheck.AllowedStubs` never held it. `BasicCommands.cs`, `ScriptCheck.cs` and `ScriptCheckTests.cs` are
  unchanged.

**Files:**
- Modify: `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (`MoveToFlag`, `FlagPath`; `ScriptedBrains` registers
  `ai2_movetoflag`; `NearestAlarm` for `ai2_doalarm` and `StartAlarm`; a path error ends the run),
  `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`PlayerErrand`, `MovePlayerTo`, `DropPlayerErrand`; a respawn drops
  it), `src/OniNextgen.Simulation/Level/CharacterOverrides.cs` (`ai2_takecontrol 0` drops it; hashed),
  `docs/formats/ai.md` (§3.1, §4.4, §5, §6), `docs/formats/bsl.md` (command row), `docs/formats/scripted-characters.md`
  (§16)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/NavCommandTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs`,
  `tests/OniNextgen.Formats.Tests/Simulation/CommandStubTests.cs`, `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`
  (`World(…, consoles)`)

**Interfaces:**
- Consumes: Tasks 4–7 (`NavSystem.PathDistance`/`Available`, `PathFollower` with `Nav`, `PathSkipped`, `WallRun`,
  `NavMoveState.Failed`), `ScriptedBrains.Register`/`ReportPathError`/`ReportWallRun`, `CommandContext` (`Arg`, `Int`,
  `Str`, `Has`, `Missing`, `Warn`), `FlagObject`, `PathPointType.MoveToFlag`/`MoveAndFaceFlag`, `Consoles` (`All`,
  `IsAlarm`, `Ready`, `Console.Marker`, `WithId`), `CombatProfile.Alarm.SearchDistance`, `LevelWorld.TakeControl`,
  `Fighter.Driver`, `DelegateBrain`, `ScriptCharacters.Of`.
- Produces: `ScriptedBrain.MoveToFlag(FlagObject flag, bool face)`; `internal static PatrolPath ScriptedBrain.FlagPath(FlagObject flag, bool face)`;
  `PathFollower? LevelWorld.PlayerErrand`; `void LevelWorld.MovePlayerTo(FlagObject flag, bool face)`;
  `internal void LevelWorld.DropPlayerErrand()`; `ConsoleState? ScriptedBrains.NearestAlarm(Fighter who)`; command
  `ai2_movetoflag [ai_name:string | script_id:int] flag_id:int [setfacing:string{"setfacing"} | ]`; test support
  `NavWorlds.World(…, IReadOnlyList<LevelConsole>? consoles = null)`.

Shell setup as in Task 1.

- [ ] **Step 1: Consoles in the navigation test worlds**

In `tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs`, replace:
```csharp
    /// <paramref name="boxes"/> as further static geometry (steps, walls the grids do not know; added in Task 5).
```
with:
```csharp
    /// <paramref name="boxes"/> as further static geometry (steps, walls the grids do not know; added in Task 5), and
    /// <paramref name="consoles"/> (added in Task 8).
```
replace:
```csharp
        LevelWorldOptions? options = null, float doorHalfWidth = 10, IReadOnlyList<Box>? boxes = null)
```
with:
```csharp
        LevelWorldOptions? options = null, float doorHalfWidth = 10, IReadOnlyList<Box>? boxes = null,
        IReadOnlyList<LevelConsole>? consoles = null)
```
and replace `            objects: LevelWorlds.Objects(doors: doors, flags: flags),` with `            objects: LevelWorlds.Objects(doors: doors, flags: flags, consoles: consoles),`.

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/NavCommandTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The script users of navigation (ruling "<c>ai2_movetoflag</c>", "Path errors"; ai.md §3.1 [L]): <c>ai2_movetoflag</c>
/// for AIs and, under <c>ai2_takecontrol</c>, for the player; the patrol's 4-error skip.
/// </summary>
public class NavCommandTests
{
    /// <summary>Where the player waits: outside every room, far from everything.</summary>
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44) and room 1 (x 52..96), a wall at x 48 (z −2..30, ringed by near-wall
    /// cells) and a ghost doorway below it at z 30..42: the straight line from (8, 8) to (88, 8) runs into the wall.
    /// </summary>
    private static LevelNavigation WallAndGap() => NavWorlds.FromMap(4,
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "............|............",
        "............|............",
        "............|............");

    /// <summary>Flag 1 in room 1 at (88, 0, 8) facing 90°; flag 2 in room 0 at (16, 0, 8).</summary>
    private static readonly FlagObject[] Flags = { Flag(1, 88, 8, facing: 90), Flag(2, 16, 8) };

    /// <summary>
    /// The walker (team TCTF, no CHAR scripts but <paramref name="scripts"/>) at (8, 0, 8) in room 0; its job, when
    /// <paramref name="job"/> is given, is that path (patrol id 5).
    /// </summary>
    private static (LevelWorld World, ScriptedBrain Brain) World(PatrolPath? job = null, Vector3? player = null,
        CharacterScripts? scripts = null, string main = "", LevelNavigation? nav = null)
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with
        {
            Position = new Vector3(8, 0, 8), Scripts = scripts ?? CharacterScripts.None,
            Job = job is null ? CharacterJob.None : CharacterJob.Patrol, PatrolId = job?.PatrolId ?? 0,
        };
        var world = NavWorlds.World(nav ?? WallAndGap(), player ?? Away, new[] { walker }, flags: Flags,
            characters: Paths(job is null ? Array.Empty<PatrolPath>() : new[] { job }), main: main);
        return (world, AiWorlds.Brain(world, "walker"));
    }

    private static int RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return i;
            world.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void Ai2_movetoflag_routes_an_ai_to_the_flag_and_returns_it_to_its_job()
    {
        // Its job: walk to flag 2 and stand. Sent to flag 1 behind the wall, it goes round through the doorway, arrives,
        // and the job starts again from its first point.
        var (world, brain) = World(Path("post", 5, new PathPoint(P.MoveToFlag, Flag: 2)));
        var self = brain.Character.Fighter;
        RunUntil(world, () => brain.Current is null, 300);   // at flag 2 the job is done: it stands
        Assert.True(world.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        world.Step();
        Assert.Equal(("movetoflag 1", "path movetoflag 1 #0"), (brain.Current!.Path.Name, brain.Activity));
        float deepest = 0;
        RunUntil(world, () =>
        {
            deepest = MathF.Max(deepest, self.Position.Z);
            return brain.Current?.Path.Name == "post";
        }, 900);
        Assert.InRange(Flat(self, Flags[0].Position), 0, PathFollower.ArriveDistance + 3);
        Assert.InRange(deepest, 28, 44);   // round through the doorway at z 30..42
        RunUntil(world, () => Flat(self, Flags[1].Position) < PathFollower.ArriveDistance + 3, 900);
        Assert.Equal((0, 0, 0), (world.Brains.PathErrors.Count, world.Brains.WallRuns.Count, world.Brains.Unsticks.Count));
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_movetoflag_with_setfacing_turns_to_the_flags_facing()
    {
        // [L] "setfacing": on arrival it turns to the flag's facing (90°: +X); without it it keeps the facing it arrived with.
        foreach (bool face in new[] { false, true })
        {
            var (world, brain) = World();
            var self = brain.Character.Fighter;
            Assert.True(world.Scripts.Execute(face ? "ai2_movetoflag walker 1 setfacing" : "ai2_movetoflag walker 1").Ok);
            world.Step();
            Assert.Equal(face ? P.MoveAndFaceFlag : P.MoveToFlag, brain.Current!.Path.Points[0].Type);
            RunUntil(world, () => brain.Current is null, 900);
            Assert.InRange(Flat(self, Flags[0].Position), 0, PathFollower.ArriveDistance + 3);
            if (face) Assert.Equal(MathF.PI / 2, self.Facing, 2);
        }
    }

    [Fact]
    public void Ai2_movetoflag_on_the_player_drives_her_only_under_takecontrol()
    {
        // [L] Without ai2_takecontrol 1 the order is refused (a console line); under it the player follows a route of
        // her own to the flag, and her controls do nothing meanwhile; on arrival the errand ends (the takeover stays).
        var (world, _) = World(player: new Vector3(8, 0, 20));
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        var konoko = world.Player!;
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 1").Ok);
        Assert.Null(world.PlayerErrand);
        Assert.Contains(lines, l => l.Contains("ai2_takecontrol", StringComparison.Ordinal));
        for (int i = 0; i < 30; i++) world.Step();
        Assert.InRange(Flat(konoko, new Vector3(8, 0, 20)), 0, 1);

        Assert.True(world.Scripts.Execute("ai2_takecontrol 1").Ok);
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 1").Ok);
        Assert.NotNull(world.PlayerErrand);
        float deepest = 0;
        RunUntil(world, () =>
        {
            world.PlayerBrain.Input = new PlayerInput(1, 0, 0);   // pressed forward: ignored under the takeover
            deepest = MathF.Max(deepest, konoko.Position.Z);
            return world.PlayerErrand is null;
        }, 900);
        Assert.InRange(Flat(konoko, Flags[0].Position), 0, PathFollower.ArriveDistance + 3);
        Assert.InRange(deepest, 28, 44);
        Assert.Null(konoko.Driver);
        Assert.True(world.TakeControl);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Takecontrol_off_drops_the_player_errand()
    {
        var (world, _) = World(player: new Vector3(8, 0, 20));
        world.Scripts.Execute("ai2_takecontrol 1");
        world.Scripts.Execute("ai2_movetoflag 0 1");
        for (int i = 0; i < 20; i++) world.Step();
        var konoko = world.Player!;
        Assert.NotNull(konoko.Driver);
        Assert.True(world.Scripts.Execute("ai2_takecontrol 0").Ok);
        Assert.Null(world.PlayerErrand);
        Assert.Null(konoko.Driver);
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        for (int i = 0; i < 60; i++) world.Step();
        var at = konoko.Position;
        for (int i = 0; i < 30; i++) world.Step();
        Assert.InRange(Vector3.Distance(at, konoko.Position), 0, 0.5f);   // she stands: nothing drives her any more
    }

    [Fact]
    public void A_missing_flag_is_a_missing_object_warning()
    {
        var (world, brain) = World();
        Assert.True(world.Scripts.Execute("ai2_movetoflag walker 77").Ok);
        Assert.Equal((1, 0), (world.Log.MissingObjects.GetValueOrDefault("flag 77"), world.Log.Errors));
        Assert.Null(brain.Current);
        world.Scripts.Execute("ai2_takecontrol 1");
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 77").Ok);
        Assert.Null(world.PlayerErrand);
        Assert.True(world.Scripts.Execute("ai2_movetoflag nobody 1").Ok);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Four_path_errors_skip_a_patrol_point_with_a_nopath_line_and_no_nopath_script()
    {
        // Flag 1 lies in a room without a way in (the seam is all wall): four failed plans skip the point, logged once.
        // The CHAR's NoPath script ("lost", a function the level lacks) is never run: the original has the runner but
        // nothing ever asks for it [L].
        var island = NavWorlds.FromMap(4,
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........");
        var job = Path("patrol", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2));
        var (world, brain) = World(job, scripts: CharacterScripts.None with { NoPath = "lost" }, nav: island);
        RunUntil(world, () => brain.Current?.Index == 1, 600);
        Assert.Equal(new[] { "nopath walker patrol #0" }, world.Brains.PathErrors);
        Assert.DoesNotContain(world.Log.MissingObjects.Keys, k => k.Contains("lost", StringComparison.Ordinal));   // run, it would be missing
        Assert.Empty(world.Brains.Unsticks);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs`, replace the class comment's line:
```csharp
/// cause and runs their alarm scripts once; sources are <c>ai2_tripalarm</c> and a console's ActivateAlarm event.
```
with:
```csharp
/// cause and runs their alarm scripts once; sources are <c>ai2_tripalarm</c> and a console's ActivateAlarm event. The
/// alarm runs on navigation (5b-2): the console chosen by path, a path error giving the run up.
```
and add before the class's closing brace (after `An_alerted_ai_pursues_the_alarm_cause_by_the_usual_rules`):
```csharp

    // R-Alarm on navigation (5b-2, ruling "Alarm runs" [L]): the console without an id is the nearest ready alarm console
    // by path distance within the CMBT's alarm search distance (300 for the built-in profile); a path error gives the
    // run up.

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44), room 1 (x 52..96), a wall at x 48 (z −2..30, ringed by near-wall cells)
    /// and a ghost doorway below it at z 30..42 (<paramref name="gap"/>: else the seam is all wall, room 1 unreachable).
    /// </summary>
    private static LevelNavigation Rooms(bool gap = true)
    {
        var rows = Enumerable.Repeat("...........,=,...........", 8).ToList();
        rows.AddRange(Enumerable.Repeat(gap ? "............|............" : "...........,=,...........", 3));
        return NavWorlds.FromMap(4, rows.ToArray());
    }

    /// <summary>
    /// The runner (team TCTF, the built-in combat profile) at <paramref name="at"/> in a world over <paramref name="nav"/>
    /// with <paramref name="consoles"/>; Konoko far away, outside every room.
    /// </summary>
    private static (LevelWorld World, ScriptedBrain Runner) Runner(LevelNavigation nav, Vector3 at, IReadOnlyList<LevelConsole> consoles,
        IReadOnlyList<LevelDoor>? doors = null)
    {
        var runner = SpawnTests.Placement(2, "runner", team: CharacterTeam.TCTF) with { Position = at, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(nav, new Vector3(-400, 0, -400), new[] { runner }, doors, consoles: consoles, doorHalfWidth: 8);
        return (world, Brain(world, "runner"));
    }

    /// <summary>Alarm console 4 behind the wall (in room 1, near by line) and 5 in the runner's room (farther by line).</summary>
    private static LevelConsole[] TwoConsoles() => new[]
    {
        ConsoleTests.Facing(7000, 4, 60, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
        ConsoleTests.Facing(7001, 5, 8, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
    };

    [Fact]
    public void Doalarm_without_an_id_runs_to_the_nearest_ready_console_by_path_not_by_line()
    {
        var at = new Vector3(36, 0, 8);
        var consoles = TwoConsoles();
        Assert.True(Vector3.Distance(at, consoles[0].Marker) < Vector3.Distance(at, consoles[1].Marker));   // 4 is nearer by line
        var (world, runner) = Runner(Rooms(), at, consoles);
        Assert.True(world.Scripts.Execute("ai2_doalarm runner").Ok);
        Assert.Equal((5, true), (runner.Alarm!.Id, runner.Ai.AlarmRunning));
        world.Step();
        Assert.Equal((AiState.Alarm, "path alarm 5 #1"), (runner.State, runner.Activity));
        Assert.Same(runner.Alarm, world.Brains.NearestAlarm(runner.Character.Fighter));
    }

    [Fact]
    public void An_unreachable_console_is_skipped()
    {
        // Room 1 without a way in: console 4 there is skipped though nearer by line; alone, no console is found.
        var at = new Vector3(36, 0, 8);
        var (world, runner) = Runner(Rooms(gap: false), at, TwoConsoles());
        world.Scripts.Execute("ai2_doalarm runner");
        Assert.Equal(5, runner.Alarm!.Id);
        var (alone, lone) = Runner(Rooms(gap: false), at, TwoConsoles()[..1]);
        alone.Scripts.Execute("ai2_doalarm runner");
        Assert.Null(lone.Alarm);
        Assert.Null(alone.Brains.NearestAlarm(lone.Character.Fighter));

        // Beyond the profile's alarm search distance (300) by path: not found either [L].
        var hall = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 100), 4).ToArray());
        var far = new[] { ConsoleTests.Facing(7000, 4, 380, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true) };
        var (distant, walker) = Runner(hall, new Vector3(8, 0, 6), far);
        Assert.Equal(300f, walker.Ai.Profile.Combat.Alarm.SearchDistance);
        Assert.Null(distant.Brains.NearestAlarm(walker.Character.Fighter));
        var (near, close) = Runner(hall, new Vector3(100, 0, 6), far);
        Assert.Equal(4, near.Brains.NearestAlarm(close.Character.Fighter)!.Id);
    }

    [Fact]
    public void A_path_error_gives_the_alarm_run_up()
    {
        // Console 6 behind door 1 (open way when ordered); the door locks as the run starts: no other way, so the plan
        // fails, the run is given up (logged), the console is not used and the runner is back on its job (idle here).
        var nav = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var console = ConsoleTests.Facing(7000, 6, 88, 10, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = Runner(nav, new Vector3(8, 0, 6), new[] { console },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5) });
        Assert.True(world.Scripts.Execute("ai2_doalarm runner 6").Ok);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        world.Scripts.Execute("door_lock 1");
        for (int i = 0; i < 30 && runner.Alarm is not null; i++) world.Step();
        Assert.Equal(new[] { "nopath runner alarm 6 #1" }, world.Brains.PathErrors);
        Assert.Equal((null, false), (runner.Alarm, runner.Ai.AlarmRunning));
        world.Step();
        Assert.Equal(AiState.Job, runner.State);   // its next think
        Assert.True(world.Consoles.WithId(6).Single().Ready);
        Assert.True(runner.Character.Fighter.Position.X < 48);
        Assert.Empty(world.Brains.Unsticks);
    }

    [Fact]
    public void Find_alarm_uses_the_same_choice()
    {
        var (world, runner) = Runner(Rooms(), new Vector3(36, 0, 8), TwoConsoles());
        Assert.True(runner.Ai.StartAlarm!());
        Assert.Equal((5, true), (runner.Alarm!.Id, runner.Ai.AlarmRunning));
        world.Step();
        Assert.Equal("path alarm 5 #1", runner.Activity);
    }
```

In `tests/OniNextgen.Formats.Tests/Simulation/CommandStubTests.cs`, in `Every_command_name_the_data_uses_is_registered`
replace the first three lines of the expected list:
```csharp
                "ai2_allpassive", "ai2_attack", "ai2_doalarm", "ai2_dopath", "ai2_lookatchar", "ai2_makeignoreplayer",
                "ai2_passive", "ai2_setalert", "ai2_setjobstate", "ai2_setmovementmode", "ai2_spawn", "ai2_takecontrol",
                "ai2_tripalarm", "begin_cutscene",
```
with:
```csharp
                "ai2_allpassive", "ai2_attack", "ai2_doalarm", "ai2_dopath", "ai2_lookatchar", "ai2_makeignoreplayer",
                "ai2_movetoflag", "ai2_passive", "ai2_setalert", "ai2_setjobstate", "ai2_setmovementmode", "ai2_spawn",
                "ai2_takecontrol", "ai2_tripalarm", "begin_cutscene",
```
and add after `Ai2_tripalarm_setalert_lookatchar_are_no_longer_stubs`:
```csharp

    [Fact]
    public void Ai2_movetoflag_is_no_longer_a_stub()
    {
        // Task 8 registers it with the original's signature (dump_docs [L]).
        var world = LevelWorlds.Box();
        var command = world.Commands.Find("ai2_movetoflag")!;
        Assert.Equal((CommandKind.Implemented, "[ai_name:string | script_id:int] flag_id:int [setfacing:string{\"setfacing\"} | ]"),
            (command.Kind, command.Signature.ToString()));
    }
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet build tests/OniNextgen.Formats.Tests`
Expected: FAIL to compile: `'LevelWorld' does not contain a definition for 'PlayerErrand'`, `'ScriptedBrains' does not
contain a definition for 'NearestAlarm'`.

- [ ] **Step 4: `ai2_movetoflag`, the alarm console by path, and the run's path error**

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`, in the `ScriptedBrain` class comment replace:
```csharp
/// the AI's pursuit checks measure route lengths (<see cref="AiBrain.PathDistance"/>).
/// </summary>
public sealed class ScriptedBrain
```
with:
```csharp
/// the AI's pursuit checks measure route lengths (<see cref="AiBrain.PathDistance"/>); <c>ai2_movetoflag</c> is a
/// one-point errand like <c>ai2_dopath</c>; an alarm run goes to the console chosen by route length
/// (<see cref="ScriptedBrains.NearestAlarm"/>) and is given up at its first path error.
/// </summary>
public sealed class ScriptedBrain
```
insert before the comment of `DoAlarm` (`    /// <summary>` / `    /// R-Alarm: replaces the current state with a run …`):
```csharp
    /// <summary>
    /// <c>ai2_movetoflag</c> [L]: replaces the current state with a route to <paramref name="flag"/> (path
    /// <c>movetoflag &lt;id&gt;</c>: one MoveToFlag point, or MoveAndFaceFlag with <paramref name="face"/>, turning to the
    /// flag's facing on arrival), as <see cref="DoPath"/> does: once there it returns to its job.
    /// </summary>
    public void MoveToFlag(FlagObject flag, bool face) => DoPath(FlagPath(flag, face));

    /// <summary>The one-point path of <c>ai2_movetoflag</c> (an AI's or the player's).</summary>
    internal static PatrolPath FlagPath(FlagObject flag, bool face) =>
        new(0, $"movetoflag {flag.FlagId}", -1, false,
            new[] { new PathPoint(face ? PathPointType.MoveAndFaceFlag : PathPointType.MoveToFlag, Flag: flag.FlagId) });
```
in `Follow`, replace:
```csharp
        var move = Current.Step(_world, self);
        if (Current.Finished && Alarm is { } alarm)
```
with:
```csharp
        var move = Current.Step(_world, self);
        if (Alarm is not null && Current.Nav is { State: NavMoveState.Failed })
        {
            // Ruling "Path errors": an alarm run with a path error is given up (logged); back to the job.
            _world.Brains.ReportPathError(Character, Current.Path, Current.Index);
            EndAlarm();
            StartJob();
            Activity = Current?.Activity ?? "idle";
            return CombatIntent.None;
        }
        if (Current.Finished && Alarm is { } alarm)
```
replace the start of `StartAlarm`:
```csharp
    /// <summary>FindAlarm: a run to the nearest ready alarm console, as <c>ai2_doalarm</c> without one (false: none).</summary>
    private bool StartAlarm()
    {
        var at = Character.Fighter.Position;
        if (_world.Consoles.All.Where(k => k.IsAlarm && k.Ready).MinBy(k => Vector3.DistanceSquared(k.Console.Marker, at)) is not { } console)
            return false;
```
with:
```csharp
    /// <summary>FindAlarm: a run to the nearest ready alarm console, as <c>ai2_doalarm</c> without one (false: none).</summary>
    private bool StartAlarm()
    {
        if (_world.Brains.NearestAlarm(Character.Fighter) is not { } console) return false;
```
In the `ScriptedBrains` class comment replace:
```csharp
/// The scripted brains' commands and bookkeeping (R-Path, R-Alarm): <c>ai2_dopath</c>, <c>ai2_doalarm</c>,
/// <c>ai2_setjobstate</c>, <c>ai2_setmovementmode</c>, <c>ai2_makeignoreplayer</c>, <c>ai2_passive</c> (and its names
/// <c>chr_neutral</c>, <c>chr_freeze</c>), <c>ai2_allpassive</c> and <c>ai2_attack</c> (<see cref="AiBrain.Force"/>).
/// Commands on a character without a scripted brain (the player) do nothing, as most <c>ai2_*</c> commands ignore her
/// [L]. A revived
```
with:
```csharp
/// The scripted brains' commands and bookkeeping (R-Path, R-Alarm): <c>ai2_dopath</c>, <c>ai2_doalarm</c>,
/// <c>ai2_movetoflag</c>, <c>ai2_setjobstate</c>, <c>ai2_setmovementmode</c>, <c>ai2_makeignoreplayer</c>,
/// <c>ai2_passive</c> (and its names <c>chr_neutral</c>, <c>chr_freeze</c>), <c>ai2_allpassive</c> and <c>ai2_attack</c>
/// (<see cref="AiBrain.Force"/>). Commands on a character without a scripted brain (the player) do nothing, as most
/// <c>ai2_*</c> commands ignore her [L]; <c>ai2_movetoflag</c> moves her under <c>ai2_takecontrol 1</c>
/// (<see cref="LevelWorld.MovePlayerTo"/>). A revived
```
in the `ai2_doalarm` handler replace:
```csharp
                // The nearest ready alarm console [L]; none: nothing happens.
                console = _world.Consoles.All.Where(k => k.IsAlarm && k.Ready)
                    .MinBy(k => Vector3.DistanceSquared(k.Console.Marker, ch.Fighter.Position));
```
with:
```csharp
                // The nearest ready alarm console by route [L]; none: nothing happens.
                console = NearestAlarm(ch.Fighter);
```
insert before `        commands.Register("ai2_attack", …`:
```csharp
        // [L] dump_docs: an AI is sent along a route to the flag (an errand, as ai2_dopath); the player only under
        // ai2_takecontrol 1 (else a console line and nothing); "setfacing" turns it to the flag's facing on arrival.
        commands.Register("ai2_movetoflag", $"{Who} flag_id:int [setfacing:string{{\"setfacing\"}} | ]", c =>
        {
            if (_world.Characters.Find(c.Arg(0)) is not { } ch)
            {
                c.Missing("character", c.Str(0));
                return CommandResult.Done();
            }
            if (!_world.Data.Objects.Flags.TryGetValue(c.Int(1), out var flag))
            {
                c.Missing("flag", c.Int(1).ToString(CultureInfo.InvariantCulture));
                return CommandResult.Done();
            }
            bool face = c.Has(2) && c.Str(2) == "setfacing";
            if (ch.Brain is ScriptedBrain brain) brain.MoveToFlag(flag, face);
            else if (ch.Fighter == _world.Player)
            {
                if (_world.TakeControl) _world.MovePlayerTo(flag, face);
                else c.Warn("cannot move player character without first using ai2_takecontrol 1");
            }
            return CommandResult.Done();
        });
```
and insert before `    /// <summary>The ruling "Routes": a skipped point is logged and kept.</summary>`:
```csharp
    /// <summary>
    /// R-Alarm (ruling "Alarm runs" [L]): the nearest ready alarm console for <paramref name="who"/> by route length
    /// within its combat profile's alarm search distance (the built-in profile's for a character without one); consoles
    /// without a route, or beyond it, are skipped; equal lengths go to the nearer by line, then to the first in object
    /// order. Without navigation: by straight distance within the search distance. Null: none.
    /// </summary>
    public ConsoleState? NearestAlarm(Fighter who)
    {
        float limit = (_world.Characters.Of(who)?.Brain as ScriptedBrain)?.Ai.Profile.Combat.Alarm.SearchDistance
                      ?? CombatProfile.BuiltIn.Alarm.SearchDistance;
        ConsoleState? best = null;
        float bestPath = float.PositiveInfinity, bestLine = float.PositiveInfinity;
        foreach (var console in _world.Consoles.All)
        {
            if (!console.IsAlarm || !console.Ready) continue;
            float line = Vector3.Distance(who.Position, console.Console.Marker);
            float? path = _world.Nav.Available ? _world.Nav.PathDistance(who.Position, console.Console.Marker, limit, who)
                : line <= limit ? line : null;
            if (path is not { } d || d > bestPath || d == bestPath && line >= bestLine) continue;
            (best, bestPath, bestLine) = (console, d, line);
        }
        return best;
    }
```

- [ ] **Step 5: The player's errand**

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, insert after `    private Fighter? _star;`:
```csharp
    private IBrain? _errandDriver;
```
insert after `    public bool TakeControl { get; set; }`:
```csharp

    /// <summary>
    /// <c>ai2_movetoflag</c> on the player under <c>ai2_takecontrol 1</c> [L]: her route to a flag (a path follower with a
    /// route follower of its own) that drives her (<see cref="Fighter.Driver"/>) while set; it ends on arrival (or when
    /// the point is skipped after its path errors), with <c>ai2_takecontrol 0</c> or a new order. Null: none.
    /// </summary>
    public PathFollower? PlayerErrand { get; private set; }

    /// <summary>
    /// Sends the player along a route to <paramref name="flag"/> (turning to its facing there with
    /// <paramref name="face"/>), replacing an errand she has; while another driver holds her (a film, a console) the
    /// order is dropped. The script command checks <see cref="TakeControl"/>.
    /// </summary>
    public void MovePlayerTo(FlagObject flag, bool face)
    {
        DropPlayerErrand();
        if (Player is not { } player || player.Driver is not null) return;
        var errand = new PathFollower(ScriptedBrain.FlagPath(flag, face), Data.Objects.Flags);
        if (Characters.Of(player) is { } character)
        {
            errand.PathSkipped += (path, index) => Brains.ReportPathError(character, path, index);
            errand.WallRun += () => Brains.ReportWallRun(character, errand.Activity);
        }
        PlayerErrand = errand;
        player.Driver = _errandDriver ??= new DelegateBrain((_, self) => PlayerErrandIntent(self));
    }

    /// <summary>Ends the player's errand (<c>ai2_takecontrol 0</c>, a respawn); she stands until her controls move her.</summary>
    internal void DropPlayerErrand()
    {
        PlayerErrand = null;
        if (Player is { } player && _errandDriver is not null && player.Driver == _errandDriver) player.Driver = null;
    }

    private CombatIntent PlayerErrandIntent(Fighter self)
    {
        if (PlayerErrand is not { } errand) return CombatIntent.None;
        var move = errand.Step(this, self);
        if (errand.Finished) DropPlayerErrand();
        return new CombatIntent(move);
    }
```
and make `DropPlayerErrand();` the first statement of `RespawnPlayer()`.

In `src/OniNextgen.Simulation/Level/CharacterOverrides.cs`, in the class comment replace:
```csharp
/// 0 = the player); <c>ai2_takecontrol 1</c> ignores the player's input until <c>ai2_takecontrol 0</c>.</item>
```
with:
```csharp
/// 0 = the player); <c>ai2_takecontrol 1</c> ignores the player's input until <c>ai2_takecontrol 0</c>, which also ends
/// her <c>ai2_movetoflag</c> errand (<see cref="LevelWorld.PlayerErrand"/>).</item>
```
replace:
```csharp
            _world.TakeControl = c.Int(0) != 0;
            return CommandResult.Done();
```
with:
```csharp
            _world.TakeControl = c.Int(0) != 0;
            if (!_world.TakeControl) _world.DropPlayerErrand();   // her ai2_movetoflag errand ends with the takeover
            return CommandResult.Done();
```
and in `Hash` insert after `        hasher.Add(_world.TakeControl ? 1 : 0);`:
```csharp
        hasher.Add(_world.PlayerErrand?.Index ?? -1);
        _world.PlayerErrand?.Nav?.Hash(hasher);
```

- [ ] **Step 6: The docs**

In `docs/formats/ai.md` §3.1, replace the rows:
```markdown
| `ai2_doalarm c [id]` | 6 | 2 | 1 | 0 | alarm state (§4.4) | stand-in (run straight, use console) |
```
with:
```markdown
| `ai2_doalarm c [id]` | 6 | 2 | 1 | 0 | alarm state (§4.4) | stand-in: a routed run, the console by path (5b-2, §4.4); the alarm state proper is 5b-4 |
```
and:
```markdown
| `ai2_movetoflag c flag [setfacing]` | 0 | 0 | 2 | 1 | path to the flag (used on the player under `ai2_takecontrol`) | **stub** |
```
with:
```markdown
| `ai2_movetoflag c flag [setfacing]` | 0 | 0 | 2 | 1 | path to the flag (used on the player under `ai2_takecontrol`) | done (5b-2: a routed one-point errand; the player under the takeover) |
```
add after the paragraph ending `` `ai2_lookatme`, `ai2_neutralbehavior` are used only in later levels.``:
```markdown
`ai2_movetoflag` as built (5b-2) [L]: dump_docs gives `[ai_name:string | script_id:int] flag_id:int
[setfacing:string{"setfacing"} | ]`; the original sets the character's path destination to the flag (stopping there,
turning to the flag's facing with `setfacing`). For an AI ours replaces its current state with a one-point errand
(`movetoflag <id>`: MoveToFlag, or MoveAndFaceFlag with `setfacing`) routed like `ai2_dopath`, after which it returns
to its job (an idle AI stays at the flag, as in the original). For the player it needs `ai2_takecontrol 1` (else the
original's console line and nothing): a route of her own drives her (`LevelWorld.PlayerErrand`, through
`Fighter.Driver`) until she arrives; `ai2_takecontrol 0` or a new order ends it. A missing flag is a missing object
(the original reports a script error). Levels 3 and 4 use it on the player in cutscenes (`ai2_movetoflag 0 <flag>`)
and level 3 once on an AI.
```
In §4.4, add after the paragraph ending `towards the cause) and runs its alarm script.`:
```markdown
As built (5b-2, `ScriptedBrains.NearestAlarm`, `ScriptedBrain.DoAlarm`) [L]: the console of `ai2_doalarm` without an id
(every level's script gives one) and of the lost behaviour FindAlarm is the ready alarm console nearest by route length
within the CMBT's alarm search distance (300; 1000 in CMBT 2); consoles without a route or beyond it are
skipped, equal lengths go to the nearer by line. The run (run mode, then the console's marker) is routed like any
errand; a path error gives it up (logged `nopath <character> alarm <id> #1`, back to the job, the console unused); the
1,200-tick give-up stays. Re-paths, ignoring and fighting back on the way are 5b-4.
```
In §5 replace:
```markdown
counts a path error; repeated errors run the no-path script and (patrol) skip the point after 4 failures. The same
```
with:
```markdown
counts a path error; (patrol) four errors skip the point. The CHAR no-path script is never run: the engine has a
runner for it (once per life, like the alarm and combat scripts) but nothing ever asks for it [L]; no character of
levels 1–4 has one (level 9's `sniper1` names `hurt_sniper1`), and ours does not run it either. The same
```
In §6 replace `  attack, takecontrol, active/inactive, tripalarm, setalert, lookatchar (5b-1). Stubs: movetoflag and the rest.` with:
```markdown
  attack, takecontrol, active/inactive, tripalarm, setalert, lookatchar (5b-1), movetoflag (5b-2). Stubs: the rest.
```
In `docs/formats/bsl.md`, add after the `ai2_takecontrol` row of the levels 1–2 command table:
```markdown
| `ai2_movetoflag` | 0 | 0 | `chr flag_id [setfacing]` | route to a flag (the player only under `ai2_takecontrol 1`) | AI (5b-2) | | ai.md §3.1 |
```
In `docs/formats/scripted-characters.md` §16, replace:
```markdown
  once); the fourth on one point skips it (`nopath <character> <path> #<point>`); a pursuit errand ends at its first
  (as if arrived, logged the same way).
```
with:
```markdown
  once); the fourth on one point skips it (`nopath <character> <path> #<point>`); a pursuit errand ends at its first
  (as if arrived, logged the same way), an alarm run too (given up, back to the job; 5b-2 Task 8).
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavCommandTests|FullyQualifiedName~AlarmTests|FullyQualifiedName~CommandStubTests"`
Expected: PASS, 26 tests (NavCommandTests 6, AlarmTests 10, CommandStubTests 10).

- [ ] **Step 8: Run the whole suite, build the game and run the checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1482 passed and 231 skipped without the data; 1713 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

Run, each from the repository root: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: all exit 0, the same lines as after Task 7: walk 30 `ok`; duel 12; range 22; script-check every level of
both sets `errors=0` with only the allow-listed stubs (levels 3 and 4 `errors=0`; their `ai2_movetoflag` lines lie in
cutscenes the check's 10,800 ticks do not reach, so no stub or error is reported either way; level 3's hash differs
from Task 7's); playthrough `stages 16/16 level 2 opening reached at tick 38801` on both sets; ai-check level 1 `7/7`
at tick 2442, level 2 `5/5` at 5949 (AE) / 5947 (vanilla). Levels 1–2 print the Task 7 lines only (playthrough and
ai-check `nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`, ai-check `nopath hall_striker_2 hall_ambush_1 #1`,
script-check vanilla `nopath partner_cop_1 partner_1 #1`); no `wallrun`, no `unstick`; no alarm run gave up.

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/Level/ScriptedBrain.cs src/OniNextgen.Simulation/Level/LevelWorld.cs \
  src/OniNextgen.Simulation/Level/CharacterOverrides.cs docs/formats/ai.md docs/formats/bsl.md \
  docs/formats/scripted-characters.md tests/OniNextgen.Formats.Tests/Simulation/NavCommandTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs tests/OniNextgen.Formats.Tests/Simulation/CommandStubTests.cs \
  tests/OniNextgen.Formats.Tests/Support/NavWorlds.cs
git commit -m "Task 8: Script users of navigation" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 9: Debug views of routes and the live overlay

Draw what navigation does: routes, waypoints, door waits, yields and path errors in the F11 AI overlay and the character
labels; the live door/character overlay in the Shift+F9 nav view. Presentation only: nothing here is hashed or changes
the world.

Measured and ruled while building this task (the ruling "Debug views": "Amended in Task 9"):
- **The route line needs the world (amended).** `yield NAME` names the other character by its script name
  (`LevelWorld.NameOf`), so the skeleton's `CharacterLabel.Route(NavMover? mover)` becomes
  `CharacterLabel.Route(LevelWorld world, NavMover? mover)` → `string?` (null: no line). Lines: `route k/n` (the room
  being walked of the route's rooms, also once arrived), `plan` (its grid search waits for the budget), `wait door N`,
  `yield NAME`, `nopath <NavFailure>` (e.g. `nopath NoRoute`, while it stands before its next try) and `straight`.
- **Which mover (added).** `CharacterLabel.MoverOf(LevelWorld world, Fighter fighter)` → `NavMover?`: a scripted AI's
  pursuit errand, else its current path's mover; the player's `ai2_movetoflag` errand (`LevelWorld.PlayerErrand`); null
  for anyone else, before the first routed step, and **while the mover is not stepped** (a fight, a glance, a passive
  AI: its job path waits, and its last state would be stale). For that, `NavMover` gains two read-only members (added):
  `Vector3 Goal` (the goal it last planned for: where a failed route was to end) and `int SteppedAt` (the world tick of
  its last `Step`; a mover counts while `SteppedAt >= world.Tick - 1`).
- **Labels.** `CharacterLabel.Text` gains a fifth kind of line, `nav: <route line>`, for a living character with a busy
  mover; worlds without navigation have no mover, so every existing label test is unchanged. The F11 overlay's label
  (`AiDebugOverlay.Line`, now `Line(LevelWorld world, ScriptedBrain brain)`) adds the route line as its second line.
- **Drawing.** F11 draws each AI's route (and the player's errand) from its feet through the remaining grid waypoints
  of the room it walks (on that room's floor, small posts), each later room's crossing (posts) and the goal (a tall
  post), coloured by state: walking cyan, waiting for a door yellow, yielding orange, queued grey, a straight walk
  magenta (a line to the goal), a path error a red cross at the goal it could not reach. Shift+F9 in Play adds a
  `NavLiveView` (a child of the nav view's root, fed by `BuiltLevel.SyncNavigation` once per frame): every door
  connection's floor edge and post, green open, yellow closed but crossable (a route may open it), red not crossable
  (`NavSystem.MayCross(c, null)` false: locked, jammed, a OneWay lock's closed side), each direction drawn a unit
  towards its own room; and the characters' stamped cells (`NavSystem.Stamped`) as magenta crosses.
- **Measured (windowed, AE, level 1 from save point 4, `--ai-debug --nav-grid --labels`):** `Bay1_Thug_1` at flag 46,
  ignoring the player, sent by `ai2_movetoflag` to flag 47 through door 16 (unlocked by console): at tick 30 it stands
  at the wait point (`wait door 16`, the route yellow), at tick 50 the door is open and it walks (`route 1/2`, cyan), at
  tick 100 it is through (`route 2/2`); with door 16 left locked (as the level has it there) it stands `nopath
  NoRoute`, and door 16's connection post is red. Level 1 from save point 5, `--script-check=10 --settle=300`: 120 FPS
  with and without `--ai-debug --nav-grid`, the same state hash (`a451e0c12a8a20cb`).
- **Not done here:** a patrol's route around the warehouse crates is pictured in Task 11 (its "around the crates"
  stage names the flags).

**Files:**
- Modify: `src/OniNextgen.Simulation/Level/CharacterLabel.cs` (`Route`, `MoverOf`, the `nav:` line),
  `src/OniNextgen.Simulation/Nav/NavMover.cs` (`Goal`, `SteppedAt`; added), `game/src/AiDebugOverlay.cs` (routes, the
  label's route line), `game/src/NavGridView.cs` (`NavLiveView`), `game/src/LevelBuilder.cs`
  (`BuiltLevel.SyncNavigation`), `game/src/PlayMode.cs` (feeds it), `README.md` (what the overlays show),
  `docs/viewer-checklist.md` (+ milestone 5b-2 section)
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs`

**Interfaces:**
- Consumes: Tasks 4–8 (`NavMover.Route`, `Leg`, `Waypoints`, `Waypoint`, `State`, `WaitingFor`, `YieldingTo`,
  `LastFailure`; `NavRoute.Legs`/`Goal`, `NavLeg.Room`/`Crossing`; `NavGraph.FloorAt`, `Connections`, `Rooms`, `DoorOn`;
  `NavSystem.Available`, `MayCross`, `Stamped`; `ScriptedBrain.Errand`/`Current`; `LevelWorld.PlayerErrand`), the 5b-1
  overlay (`AiDebugOverlay`, F11, `--ai-debug`) and the nav view (Shift+F9, `--nav-grid`, `BuiltLevel`).
- Produces: `static string? CharacterLabel.Route(LevelWorld world, NavMover? mover)` (amended: takes the world);
  `static NavMover? CharacterLabel.MoverOf(LevelWorld world, Fighter fighter)` (added); `NavMover.Goal` (`Vector3`),
  `NavMover.SteppedAt` (`int`) (added); `static string AiDebugOverlay.Line(LevelWorld world, ScriptedBrain brain)` (was
  `Line(AiBrain)`), `static Color AiDebugOverlay.RouteColour(NavMoveState state)`; `sealed partial class NavLiveView :
  Node3D` with `void Sync(NavSystem? nav, int tick)` and the colours `Blocked`, `Closed`, `Open`, `Stamp`;
  `void BuiltLevel.SyncNavigation(NavSystem? nav, int tick)`. No new keys or flags.

Shell setup as in Task 1.

- [ ] **Step 1: Write the failing test**

In `tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs`, add `using OniNextgen.Formats.Domain;` after
`using System.Numerics;`, and add before the class's closing brace (after
`A_task_stalled_on_the_character_is_listed_with_its_function_and_labels_never_change_the_world`):
```csharp

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44) and room 1 (x 52..96), z 0..16, a door frame at x 48 (midpoint
    /// (48, 0, 6)) with door 1 in it (activation radius 12, so the walker waits for it to open); the walker at
    /// <paramref name="x"/> (default 8: in room 0), flag 1 at (88, 0, 6) in room 1.
    /// </summary>
    private static LevelWorld DoorWorld(DoorFlags flags = 0, float x = 8) => NavWorlds.World(NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............"), new Vector3(-400, 0, -400),
        new[] { SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(x, 0, 6), Scripts = CharacterScripts.None } },
        new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), flags, yaw: 90, radius: 12) },
        flags: new[] { Flag(1, 88, 6) }, doorHalfWidth: 8);

    private static string Nav(LevelWorld world, string name) =>
        CharacterLabel.Text(world, world.Characters.Find(BslValue.Of(name))!.Fighter).Split('\n').Single(l => l.StartsWith("nav: "));

    [Fact]
    public void Route_line_shows_leg_door_wait_yield_and_errors()
    {
        // Ruling "Debug views": a scripted AI's route following, as the label's nav line and the F11 overlay show it.
        var world = DoorWorld();
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        Assert.Null(CharacterLabel.Route(world, null));
        Assert.Null(CharacterLabel.MoverOf(world, walker.Fighter));   // no routed step yet: no nav line
        Assert.DoesNotContain("nav: ", CharacterLabel.Text(world, walker.Fighter));
        Assert.True(world.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        Run(world, 2);
        Assert.Equal("nav: route 1/2", Nav(world, "walker"));
        for (int i = 0; i < 600 && CharacterLabel.MoverOf(world, walker.Fighter)?.State != NavMoveState.WaitingForDoor; i++) world.Step();
        Assert.Equal("nav: wait door 1", Nav(world, "walker"));
        for (int i = 0; i < 600 && CharacterLabel.MoverOf(world, walker.Fighter)?.Leg != 1; i++) world.Step();
        Assert.Equal("nav: route 2/2", Nav(world, "walker"));

        // The door locked: no route (a path error; it stands before the next try).
        var locked = DoorWorld(DoorFlags.InitialLocked);
        Assert.True(locked.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        Run(locked, 2);
        Assert.Equal("nav: nopath NoRoute", Nav(locked, "walker"));

        // Outside every room it walks straight; passive, its path waits and the line goes.
        var outside = DoorWorld(x: -40);
        Assert.True(outside.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        Run(outside, 2);
        Assert.Equal("nav: straight", Nav(outside, "walker"));
        outside.Scripts.Execute("ai2_passive walker 1");
        Run(outside, 2);
        Assert.DoesNotContain("nav: ", CharacterLabel.Text(outside, outside.Characters.Find(BslValue.Of("walker"))!.Fighter));

        // Two meeting head-on in a doorway too narrow to pass in: the higher id yields to the other by name.
        var rows = Enumerable.Range(0, 12).Select(r => r is >= 4 and <= 6 ? "............|............" : "...........,=,...........").ToArray();
        CharacterPlacement Walker(uint id, string name, float x) =>
            SpawnTests.Placement(id, name, team: CharacterTeam.TCTF) with { Position = new Vector3(x, 0, 20), Scripts = CharacterScripts.None };
        var crowd = NavWorlds.World(NavWorlds.FromMap(4, rows), new Vector3(-400, 0, -400), new[] { Walker(2, "a", 8), Walker(3, "b", 88) },
            flags: new[] { Flag(1, 88, 20), Flag(2, 8, 20) });
        Assert.True(crowd.Scripts.Execute("ai2_movetoflag a 1").Ok);
        Assert.True(crowd.Scripts.Execute("ai2_movetoflag b 2").Ok);
        var b = crowd.Characters.Find(BslValue.Of("b"))!.Fighter;
        for (int i = 0; i < 600 && CharacterLabel.MoverOf(crowd, b)?.State != NavMoveState.Yielding; i++) crowd.Step();
        Assert.Equal("nav: yield a", Nav(crowd, "b"));
    }
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CharacterLabelTests"`
Expected: FAIL to compile: `error CS0117: 'CharacterLabel' does not contain a definition for 'Route'` (and `'MoverOf'`).

- [ ] **Step 3: The mover's goal and last step**

In `src/OniNextgen.Simulation/Nav/NavMover.cs`, insert after the line `    public Fighter? YieldingTo { get; private set; }`
(and its blank line keeps separating it from `Ignore`):
```csharp

    /// <summary>The goal it last planned for (where a failed route was to end; for the debug views).</summary>
    public Vector3 Goal => _goal;

    /// <summary>The world tick of its last <see cref="Step"/> (a mover not stepped for a tick is not moving its character).</summary>
    public int SteppedAt => _lastStep;
```

- [ ] **Step 4: The route line in the labels**

In `src/OniNextgen.Simulation/Level/CharacterLabel.cs`, replace the class summary's
```csharp
/// <c>dead</c>), what drives it now, a scripted AI's alert, state and top contact (5b-1), and every script task stalled
/// on it. Reading a label changes nothing in the world.
```
with
```csharp
/// <c>dead</c>), what drives it now, a scripted AI's alert, state and top contact (5b-1), its route (5b-2), and every
/// script task stalled on it. Reading a label changes nothing in the world.
```
replace `Text`'s summary lines
```csharp
    /// Four kinds of line: <c>name · Team[ · dead]</c>; the activity (<see cref="Activity"/>); for a living scripted AI
    /// <c>ai: </c><see cref="Ai"/>; one <c>waits: function (command name)</c> per stalled task whose command's first
```
with
```csharp
    /// Five kinds of line: <c>name · Team[ · dead]</c>; the activity (<see cref="Activity"/>); for a living scripted AI
    /// <c>ai: </c><see cref="Ai"/>; for a living character whose route following is busy (<see cref="MoverOf"/>)
    /// <c>nav: </c><see cref="Route"/>; one <c>waits: function (command name)</c> per stalled task whose command's first
```
insert after the line `            if (fighter.Alive && character.Brain is ScriptedBrain brain) lines.Add($"ai: {Ai(brain.Ai)}");`:
```csharp
            if (fighter.Alive && Route(world, MoverOf(world, fighter)) is { } route) lines.Add($"nav: {route}");
```
and insert after the `Ai` method (after the line `        (ai.Knowledge.Top?.Strength.ToString().ToLowerInvariant() ?? "-");`
and its blank line, before `Activity`'s summary):
```csharp
    /// <summary>
    /// The route line of a character's route following (rulings "Debug views", "Following"; null: none, or it is idle):
    /// <c>route 3/7</c> (the room being walked of the route's rooms; also once arrived), <c>plan</c> (its grid search
    /// waits for the budget), <c>wait door 16</c>, <c>yield NAME</c>, <c>nopath NoRoute</c> (the last plan's
    /// <see cref="NavFailure"/>, while it stands before the next try) or <c>straight</c> (no navigation here: the 5a
    /// mover).
    /// </summary>
    public static string? Route(LevelWorld world, NavMover? mover) => mover is null ? null : mover.State switch
    {
        NavMoveState.Walking or NavMoveState.Arrived when mover.Route is { } route => $"route {mover.Leg + 1}/{route.Legs.Count}",
        NavMoveState.Planning => "plan",
        NavMoveState.WaitingForDoor when mover.WaitingFor is { } door => $"wait door {door.Id}",
        NavMoveState.Yielding when mover.YieldingTo is { } other => $"yield {world.NameOf(other)}",
        NavMoveState.Failed => $"nopath {mover.LastFailure}",
        NavMoveState.Straight => "straight",
        _ => null,
    };

    /// <summary>
    /// The route following that moves <paramref name="fighter"/> now: a scripted AI's pursuit errand, else its path's;
    /// the player's <c>ai2_movetoflag</c> errand; null for anyone else, before its first routed step, and while it is
    /// not stepped (a fight, a glance, a passive AI: its path waits).
    /// </summary>
    public static NavMover? MoverOf(LevelWorld world, Fighter fighter)
    {
        var mover = world.Characters.Of(fighter)?.Brain switch
        {
            ScriptedBrain brain => brain.Errand?.Nav ?? brain.Current?.Nav,
            _ when fighter == world.Player => world.PlayerErrand?.Nav,
            _ => null,
        };
        return mover is not null && mover.SteppedAt >= world.Tick - 1 ? mover : null;
    }

```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CharacterLabelTests"`
Expected: PASS, 6 tests (the five 5a/5b-1 label tests unchanged: worlds without navigation have no mover).

- [ ] **Step 6: Routes in the F11 overlay**

In `game/src/AiDebugOverlay.cs`, replace the class summary's line
```csharp
/// clock</c>. Drawn through walls; presentation only (never hashed). The drawing is rebuilt once per world tick.
```
with
```csharp
/// clock</c>. Milestone 5b-2 (ruling "Debug views"): each AI's route (and the player's <c>ai2_movetoflag</c> errand)
/// from its feet through the rest of its room's grid waypoints (small posts) and the later rooms' crossings to the goal
/// (a tall post), coloured by its state (<see cref="RouteColour"/>); a path error is a red cross at the goal it could
/// not reach, a straight walk (no navigation there) a magenta line to it; the label's second line is
/// <see cref="CharacterLabel.Route"/> (<c>route 3/7</c>, <c>wait door 16</c>, <c>yield NAME</c>, <c>nopath …</c>).
/// Drawn through walls; presentation only (never hashed). The drawing is rebuilt once per world tick.
```
insert after the line `    private static readonly Color Central = new(0.3f, 1f, 0.35f, 0.9f), Peripheral = new(0.45f, 0.6f, 1f, 0.55f);`
and its blank line:
```csharp
    /// <summary>Oni units the route lines float above the floor.</summary>
    private const float RouteLift = 2f;

```
replace `            if (newTick) label.Text = Line(brain.Ai);` with `            if (newTick) label.Text = Line(world, brain);`,
replace
```csharp
    /// <summary>The label line: <c>high · pursuit · strong · 1234</c> (<see cref="CharacterLabel.Ai"/> and the AI's clock).</summary>
    public static string Line(AiBrain ai) => $"{CharacterLabel.Ai(ai)} · {ai.Clock}";
```
with
```csharp
    /// <summary>
    /// The label: <c>high · pursuit · strong · 1234</c> (<see cref="CharacterLabel.Ai"/> and the AI's clock), then its
    /// route line when it follows one (<see cref="CharacterLabel.Route"/>).
    /// </summary>
    public static string Line(LevelWorld world, ScriptedBrain brain)
    {
        string line = $"{CharacterLabel.Ai(brain.Ai)} · {brain.Ai.Clock}";
        return CharacterLabel.Route(world, CharacterLabel.MoverOf(world, brain.Character.Fighter)) is { } route ? $"{line}\n{route}" : line;
    }

    /// <summary>
    /// A route's colour by its state: walking cyan, waiting for a door yellow, yielding orange, queued for the budget
    /// grey, failed red, walking straight magenta.
    /// </summary>
    public static Color RouteColour(NavMoveState state) => state switch
    {
        NavMoveState.WaitingForDoor => new Color(1f, 0.9f, 0.2f),
        NavMoveState.Yielding => new Color(1f, 0.55f, 0.15f),
        NavMoveState.Planning => new Color(0.6f, 0.6f, 0.6f),
        NavMoveState.Failed => new Color(1f, 0.15f, 0.15f),
        NavMoveState.Straight => new Color(1f, 0.3f, 1f),
        _ => new Color(0.3f, 0.95f, 1f),
    };
```
in `Draw`, replace
```csharp
            vertices += Cone(eye, heading, cone, peripheral: false);
        }
```
with
```csharp
            vertices += Cone(eye, heading, cone, peripheral: false);
            vertices += Route(world, fighter);
        }
        if (world.Player is { } player) vertices += Route(world, player);   // her ai2_movetoflag errand
```
and insert before `    /// <summary>A cone's outline in the horizontal plane: from the eye out along the reach at each angle and back.</summary>`:
```csharp
    /// <summary>
    /// The route of <paramref name="fighter"/>'s mover (<see cref="CharacterLabel.MoverOf"/>): feet → the remaining grid
    /// waypoints of the room being walked (on its floor) → each later room's crossing → the goal; a path error's cross,
    /// a straight walk's line. Returns the vertices added.
    /// </summary>
    private int Route(LevelWorld world, Fighter fighter)
    {
        if (CharacterLabel.MoverOf(world, fighter) is not { } mover) return 0;
        var colour = RouteColour(mover.State);
        var feet = fighter.Position + new NVector3(0, RouteLift, 0);
        var goal = mover.Goal + new NVector3(0, RouteLift, 0);
        switch (mover.State)
        {
            case NavMoveState.Failed:
                Line(goal + new NVector3(-4, 0, -4), goal + new NVector3(4, 0, 4), colour);
                Line(goal + new NVector3(-4, 0, 4), goal + new NVector3(4, 0, -4), colour);
                Line(goal, goal + new NVector3(0, 12, 0), colour);
                return 6;
            case NavMoveState.Straight:
                Line(feet, goal, colour);
                return 2;
        }
        if (mover.Route is not { } route) return 0;
        int count = 0;
        var previous = feet;
        if (mover.Leg < route.Legs.Count)
        {
            var room = world.Nav.Graph.Rooms[route.Legs[mover.Leg].Room];
            for (int i = mover.Waypoint; i < mover.Waypoints.Count; i++)
            {
                var w = mover.Waypoints[i];
                var point = new NVector3(w.X, NavGraph.FloorAt(room, w) + RouteLift, w.Y);
                Line(previous, point, colour);
                Line(point, point + new NVector3(0, 3, 0), colour);
                previous = point;
                count += 4;
            }
        }
        // The current room's crossing is its last waypoint while some are left; the last room's "crossing" is the goal.
        for (int leg = mover.Waypoint < mover.Waypoints.Count ? mover.Leg + 1 : mover.Leg; leg < route.Legs.Count - 1; leg++)
        {
            var crossing = route.Legs[leg].Crossing + new NVector3(0, RouteLift, 0);
            Line(previous, crossing, colour);
            Line(crossing, crossing + new NVector3(0, 6, 0), colour);
            previous = crossing;
            count += 4;
        }
        var end = route.Goal + new NVector3(0, RouteLift, 0);
        Line(previous, end, colour);
        Line(end, end + new NVector3(0, 12, 0), colour);
        return count + 4;
    }

```

- [ ] **Step 7: The live overlay in the Shift+F9 view**

In `game/src/NavGridView.cs`, add `using OniNextgen.Simulation;` after `using OniNextgen.Formats.Domain;`; replace the
class summary's last line
```csharp
/// stair rooms are drawn on their stair plane.
```
with
```csharp
/// stair rooms are drawn on their stair plane. In Play a <see cref="NavLiveView"/> child adds the live overlay
/// (milestone 5b-2: the door connections' state and the cells characters stamp).
```
insert after the line `        if (ConnectionMesh(navigation) is { } lines) root.AddChild(new MeshInstance3D { Mesh = lines, Name = "Connections" });`:
```csharp
        root.AddChild(new NavLiveView { Name = "Live" });
```
and append after the closing brace of `NavGridView` (end of file):
```csharp

/// <summary>
/// The live part of the Shift+F9 view in Play (ruling "Debug views"; <see cref="NavSystem"/>'s overlay): every door
/// connection's floor edge with a post, coloured by what a route may do there now — red: no route crosses it (locked,
/// jammed, or the locked side of a OneWay door), yellow: closed but a route may open it, green: open — each direction
/// drawn a unit towards its own room, so a OneWay lock shows both colours; and the cells the characters stamp for
/// planning (<see cref="NavSystem.Stamped"/>) as magenta crosses. Redrawn once per world tick while the view is shown;
/// presentation only.
/// </summary>
public sealed partial class NavLiveView : Node3D
{
    public static readonly Color Blocked = new(1f, 0.15f, 0.15f), Closed = new(1f, 0.9f, 0.2f), Open = new(0.3f, 1f, 0.4f),
        Stamp = new(1f, 0.3f, 1f);

    private ImmediateMesh _mesh = null!;
    private int _tick = -1;

    public override void _Ready()
    {
        _mesh = new ImmediateMesh();
        AddChild(new MeshInstance3D
        {
            Name = "Live lines", Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
            },
        });
    }

    /// <summary>Draws <paramref name="nav"/>'s live state at <paramref name="tick"/> (null or without navigation: nothing).</summary>
    public void Sync(NavSystem? nav, int tick)
    {
        if (_mesh is null) return;
        if (nav is not { Available: true })
        {
            if (_tick != -1) _mesh.ClearSurfaces();
            _tick = -1;
            return;
        }
        if (tick == _tick) return;
        _tick = tick;
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        int vertices = 0;
        var graph = nav.Graph;
        var lift = new SysVector3(0, 3, 0);
        for (int c = 0; c < graph.Connections.Count; c++)
        {
            if (graph.DoorOn(c) is not { } door) continue;
            var colour = !nav.MayCross(c, null) ? Blocked : door.Closed ? Closed : Open;
            var connection = graph.Connections[c];
            var room = graph.Rooms[connection.From];
            var toward = (room.Min + room.Max) / 2 - connection.Midpoint;
            toward.Y = 0;
            toward = toward.LengthSquared() > 1e-6f ? SysVector3.Normalize(toward) : SysVector3.Zero;
            Line(connection.EdgeA + lift + toward, connection.EdgeB + lift + toward, colour);
            Line(connection.Midpoint + lift + toward, connection.Midpoint + toward + new SysVector3(0, 20, 0), colour);
            vertices += 4;
        }
        foreach (var (index, cell) in nav.Stamped)
        {
            var room = graph.Rooms[index];
            if (room.Grid is not { } grid) continue;
            var centre = grid.CellCentre(cell.X, cell.Z);
            float half = grid.CellSize * 0.4f, y = NavGridView.FloorY(room, centre) + 1.2f;
            Line(new SysVector3(centre.X - half, y, centre.Y - half), new SysVector3(centre.X + half, y, centre.Y + half), Stamp);
            Line(new SysVector3(centre.X - half, y, centre.Y + half), new SysVector3(centre.X + half, y, centre.Y - half), Stamp);
            vertices += 4;
        }
        if (vertices == 0) Line(SysVector3.Zero, SysVector3.Zero, Colors.Transparent);   // a surface needs a vertex
        _mesh.SurfaceEnd();
    }

    private void Line(SysVector3 from, SysVector3 to, Color colour)
    {
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(Engine(from));
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(Engine(to));
    }

    private static Vector3 Engine(SysVector3 p)
    {
        var e = OniSpace.ToEngine(p);
        return new Vector3(e.X, e.Y, e.Z);
    }
}
```

In `game/src/LevelBuilder.cs`, insert before the closing brace of `BuiltLevel` (after `SetNavigationVisible`):
```csharp

    /// <summary>Play feeds the Shift+F9 view's live overlay (<see cref="NavLiveView"/>) once per frame; null clears it.</summary>
    public void SyncNavigation(NavSystem? nav, int tick)
    {
        if (_navigationView?.GetNodeOrNull<NavLiveView>("Live") is not { } live) return;
        live.Sync(_navigationView.Visible ? nav : null, tick);
    }
```

In `game/src/PlayMode.cs`, insert after the line `        _aiDebug.Sync(null, 1);` (in the method that ends Play):
```csharp
        _built?.SyncNavigation(null, -1);
```
and after the line `        _aiDebug.Sync(world, alpha);` (in the render method, before `RenderSkipFade(world);`):
```csharp
        _built?.SyncNavigation(world.Nav, world.Tick);   // the Shift+F9 view's live overlay (milestone 5b-2)
```

- [ ] **Step 8: The docs**

In `README.md`, replace
```markdown
  floor) and the room connections (white ghost, cyan door frame, blue stairs; a post at each midpoint).
```
with
```markdown
  floor) and the room connections (white ghost, cyan door frame, blue stairs; a post at each midpoint). In Play the
  view adds the live navigation overlay (milestone 5b-2): each door connection green (open), yellow (closed, a route
  may open it) or red (no route crosses it: locked, jammed, a OneWay door's locked side), each direction drawn a unit
  towards its own room, and magenta crosses on the cells the characters stamp for the AIs' route planning.
```
and replace
```markdown
    contact`). F11: the AI debug overlay (each AI's vision cones, central green and peripheral blue; the rings of the
    noises AIs could hear in the last second, coloured by type; under each AI its alert, state, top contact and clock).
```
with
```markdown
    contact`, and for anyone following a route `nav: route 2/5`, `plan`, `wait door 16`, `yield NAME`, `nopath
    NoRoute` or `straight`). F11: the AI debug overlay (each AI's vision cones, central green and peripheral blue; the
    rings of the noises AIs could hear in the last second, coloured by type; under each AI its alert, state, top
    contact and clock, then its route line; milestone 5b-2: each AI's route from its feet through its grid waypoints
    and the rooms' crossings to the goal, cyan while walking, yellow waiting for a door, orange yielding, grey queued
    for the search budget, magenta walking straight, and a red cross at a goal it found no route to).
```

Append to `docs/viewer-checklist.md` (a blank line, then):
```markdown
# Viewer checklist: milestone 5b-2 (navigation)

Judgments made by Claude from windowed `--screenshot` runs and the checks, pending user review. Screenshots stay
outside the repository. Rules: docs/formats/ai.md §5 (as built in 5b-2), §7 R-Nav.

## Moments
- Debug views (Task 9, level 1 from save point 4 with `--ai-debug --nav-grid --labels`; `Bay1_Thug_1` at flag 46
  ignoring the player, sent by `ai2_movetoflag` to flag 47 beyond door 16): with the door unlocked, at tick 30 it
  stands at the door's wait point, its route yellow, `wait door 16` under its feet and on its label; by tick 50 the
  door slides open and the route turns cyan, `route 1/2`; at tick 100 it is through, `route 2/2`. With the door locked
  (as the level has it there) the guard stands with `nopath NoRoute` (its red cross marks flag 47 behind the wall);
  the Shift+F9 view shows door 16's connection post red beside the doorway and the characters' stamped cells as
  magenta crosses round their feet.
- Frame rate with both overlays on (level 1, save point 5, `--script-check=10 --settle=300`): 120 FPS, the same state
  hash as without them (presentation only).
```

- [ ] **Step 9: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1483 passed and 231 skipped without the data; 1714 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 10: Look at it (windowed, screenshots outside the repository)**

```bash
shot() { name=$1; shift; ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --play --from-save=4 --ai-debug \
  --nav-grid --labels --no-overlay "--exec=1:ai2_spawn Bay1_Thug_1" "--exec=2:chr_teleport Bay1_Thug_1 46" \
  "--exec=2:ai2_makeignoreplayer Bay1_Thug_1 1" "--exec=3:chr_teleport 0 46" "--exec=10:ai2_movetoflag Bay1_Thug_1 47" \
  --orbit=0,-30,8 --settle=1 "$@" --screenshot="$SHOTS/$name.png" > "$SHOTS/$name.log" 2>&1 || echo "FAILED: $name"; }
shot door30 "--exec=5:door_unlock 16" --input=wait:30t
shot door50 "--exec=5:door_unlock 16" --input=wait:50t
shot door100 "--exec=5:door_unlock 16" --input=wait:100t --orbit=180,-30,8
shot locked --input=wait:60t
for a in "" "--ai-debug --nav-grid"; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --play --level=1 --from-save=5 --script-check=10 --settle=300 $a 2>&1 | grep '^script level'
done
```
Expected (open the PNGs; the guard and Konoko both start at flag 46, just west of door 16): `door30` the guard at the
door with a yellow route and `wait door 16` (label and overlay line); `door50` the door sliding open, the route cyan,
`route 1/2`; `door100` the guard beyond the door, `route 2/2`; `locked` the guard standing, `nopath NoRoute`, door
16's connection post red, magenta crosses round both characters' feet; the grid cells and connection lines of the nav
view under everything. Both script-check lines `errors=0`, the same hash (`a451e0c12a8a20cb`) and `fps=` at least 60
(measured: 120 each, the display's rate). If FPS < 60 coincides with other Godot processes' load, re-run once later
and report both numbers.

- [ ] **Step 11: The checks**

Run, each from the repository root: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: all exit 0 with exactly Task 8's lines (presentation only: walk 30 `ok`; duel 12; range 22; script-check
every level `errors=0` with the same hashes; playthrough `stages 16/16 level 2 opening reached at tick 38801` on both
sets; ai-check level 1 `7/7` at tick 2442, level 2 `5/5` at 5949 (AE) / 5947 (vanilla); the same `nopath` lines).

- [ ] **Step 12: Commit**

```bash
git add src/OniNextgen.Simulation/Level/CharacterLabel.cs src/OniNextgen.Simulation/Nav/NavMover.cs \
  game/src/AiDebugOverlay.cs game/src/NavGridView.cs game/src/LevelBuilder.cs game/src/PlayMode.cs README.md \
  docs/viewer-checklist.md tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs
git commit -m "Task 9: Debug views of routes and the live overlay" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 10: Frame budget, determinism and documentation

Measure the navigation cost on the heaviest levels and keep (or retune) the budget, prove retry/restart determinism
with AIs mid-route, and write the as-built documentation. No production code changes: the budget stays 6,000 cells.

Measured and ruled while building this task (the rulings "Budget" and "Deterministic 60 Hz world": "Measured in Task
10"; ai.md §5 "As built (5b-2): cost and determinism"):
- **The budget stays 6,000 grid cells per tick.** Thirty walkers on a synthetic comb (one search ≈ 1,275 cells) asking
  in one tick are served in id order over five ticks (6, 7, 7, 6, 4 a tick; 6,325–6,874 cells spent in a full tick,
  one search past the budget at most). Level 3 (64 AIs, grids up to 26,562 cells), each AI sent to the placement
  farthest from it: at most 6,440 cells in a tick, 2 ticks over the budget, at most 6 queued.
- **Level 2's burst.** 38 AIs on a flat floor with the real navigation all sent across the level at once (after a
  warm-up: the JIT's first burst costs about 11 ms, once): the 38 graph plans take 0.5–0.8 ms together, the brains'
  phase (`Combat.Think`, timed from the end of the Perception phase to the end of the Scripts phase) a median of
  0.34–0.37 ms; its worst tick (the burst itself) 2.9–5.5 ms run alone while seven or eight foreign headless Godot
  processes each used a core, and over 100 ms inside the parallel test suite. **Amended:** the skeleton's "worst ≤ 3 ms"
  is not asserted (wall-clock worst cases follow the machine's load); the test asserts the median (< 1 ms) and that the
  budget is overrun by less than one search (measured: 64 cells). Graph searches stay unbudgeted (0.5–0.8 ms for 38).
- **Determinism.** Levels 1 (save point 5) and 2 with scripts and every placement spawned hash alike over 3,000 ticks
  in two runs while 36 / 23 AIs walk routes (the 5b-1 test, renamed and extended). A retry while one AI waits at a
  closed door, others walk and the rest are queued equals a fresh load at that save point for 600 ticks.
- **FPS.** Windowed `--play --level=N --from-save=K --script-check=10 --settle=300` (level 1 from save point 5):
  AE 120 / 120 / 120 / 120, vanilla 120 / 119 / 120 / 120 (levels 1–4).
- These tests pin Tasks 4–8's behaviour, so they pass on first run; a failure is a regression to fix, not a missing
  feature.

**Files:**
- Modify: `docs/formats/ai.md` (§5 "As built (5b-2): cost and determinism", §6 what our code has, §7 R-Nav as built),
  `docs/formats/scripted-characters.md` (§14), `README.md` (the script-check prints `nopath`/`wallrun`).
  `src/OniNextgen.Simulation/Nav/NavSystem.cs` is unchanged (the budget constant stays).
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs`,
  `tests/OniNextgen.Formats.Tests/Simulation/NavOverlayTests.cs` (`Comb`, internal: also used by `CheckpointTests`),
  `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`,
  `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`

**Interfaces:**
- Consumes: everything above; `LevelWorld.StateHash`, `Checkpoints`, `LevelWorldOptions.SavePoint`/`Checkpoints`,
  `JsonCheckpointStore`, `NavSystem.Queue`/`BudgetLeft`/`ExpansionsPerTick`, `NavPlanner.RefineExpanded`,
  `CharacterLabel.MoverOf` (Task 9), `ScriptedBrain.DoPath`/`IgnorePlayer`.
- Produces: no new production types (the budget constant unchanged); test support `internal static LevelNavigation
  NavOverlayTests.Comb()`.

Shell setup as in Task 1.

- [ ] **Step 1: The thirty requests**

In `tests/OniNextgen.Formats.Tests/Simulation/NavOverlayTests.cs`, add `using Xunit.Abstractions;` after
`using OniNextgen.Simulation;`, change `public class NavOverlayTests` to `public class NavOverlayTests(ITestOutputHelper output)`,
insert after the line `    private static Fighter Of(LevelWorld world, string name) => world.Characters.Find(BslValue.Of(name))!.Fighter;`
(and its blank line):
```csharp
    /// <summary>
    /// A hall of 4-unit cells (room 0: x 0..236, z 0..156) split by a wall along z 80 from x 0 to x 212, ringed by
    /// near-wall cells: a walk from below the wall to above it goes round its east end, and its search fills most of the
    /// hall first (well over a thousand cells). A door frame at x 240 (z −2..14, midpoint (240, 0, 6)) leads to room 1
    /// (x 244..288). Added in Task 10 (also <see cref="CheckpointTests"/>).
    /// </summary>
    internal static LevelNavigation Comb()
    {
        var rows = new string[40];
        for (int r = 0; r < rows.Length; r++)
        {
            var row = new char[73];
            for (int c = 0; c < 60; c++)
                row[c] = r == 20 ? (c < 54 ? '#' : c == 54 ? ',' : '.') : (r is 19 or 21) && c <= 54 ? ',' : '.';
            row[60] = r < 4 ? 'D' : '=';
            for (int c = 61; c < 73; c++) row[c] = '.';
            rows[r] = new string(row);
        }
        return NavWorlds.FromMap(4, rows);
    }

```
and add before the class's closing brace (after `Overlay_state_is_in_the_hash`):
```csharp

    [Fact]
    public void Thirty_requests_in_one_tick_are_served_in_order_within_the_budget()
    {
        // Review Focus 3: thirty walkers below the wall of the comb all ask for their room's grid search in their first
        // tick; each search costs over a thousand cells, so the budget serves a few per tick, in id order (one request
        // tick), overrunning it by one search at most; every request is served within a few ticks; two runs agree.
        var (world, _) = Thirty();
        var w0 = Of(world, "w0");
        var plan = world.Nav.Planner.Plan(w0.Position, w0.Position with { Z = 40 }, w0);
        Assert.Equal(NavSearchStatus.Found, world.Nav.Planner.Refine(plan.Route!, 0, w0.Position, w0, world.Nav.Search, new List<Vector2>()));
        int one = world.Nav.Planner.RefineExpanded;
        Assert.True(one > 1000, $"one search {one} cells");

        var (served, spent, hash) = Serve();
        Assert.DoesNotContain(-1, served);
        for (int i = 1; i < served.Length; i++) Assert.True(served[i] >= served[i - 1], $"w{i} served before w{i - 1}");
        int largest = Comb().Rooms.Max(r => r.Grid!.Cells.Length);
        Assert.All(spent, s => Assert.InRange(s, 0, NavSystem.ExpansionsPerTick + largest - 1));   // one search past the budget at most
        Assert.All(spent.Take(served.Max()), s => Assert.True(s >= NavSystem.ExpansionsPerTick, $"a tick spent only {s} while some waited"));
        output.WriteLine($"one search {one} cells; served at ticks {string.Join(' ', served)}; spent per tick {string.Join(' ', spent)}");
        Assert.InRange(served.Max(), 3, 12);
        var again = Serve();
        Assert.Equal(served, again.Served);
        Assert.Equal(spent, again.Spent);
        Assert.Equal(hash, again.Hash);
    }

    /// <summary>The comb with thirty walkers (ids 2–31) below its wall, each following a run to the point above the wall (z 40) alone.</summary>
    private static (LevelWorld World, PathFollower[] Followers) Thirty()
    {
        var walkers = Enumerable.Range(0, 30)
            .Select(i => Guard((uint)(2 + i), $"w{i}", 8 + i % 10 * 16, 112 + i / 10 * 16, CharacterTeam.TCTF) with { Scripts = CharacterScripts.None })
            .ToArray();
        var world = NavWorlds.World(Comb(), new Vector3(-400, 0, -400), walkers);
        var followers = walkers.Select(w =>
        {
            var c = world.Characters.Find(BslValue.Of(w.Name))!;
            var follower = new PathFollower(PathFollowerTests.Path(w.Name, 1, new PathPoint(PathPointType.MoveToPoint, Point: w.Position with { Z = 40 })),
                world.Data.Objects.Flags);
            c.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
            return follower;
        }).ToArray();
        return (world, followers);
    }

    /// <summary>Steps <see cref="Thirty"/> until every search is served: per walker the tick (0: the first) its search was served, per tick the cells spent, and the final hash.</summary>
    private static (int[] Served, List<int> Spent, ulong Hash) Serve()
    {
        var (world, followers) = Thirty();
        var served = Enumerable.Repeat(-1, followers.Length).ToArray();
        var spent = new List<int>();
        for (int t = 0; t < 60 && served.Contains(-1); t++)
        {
            world.Step();
            spent.Add(NavSystem.ExpansionsPerTick - world.Nav.BudgetLeft);
            for (int i = 0; i < followers.Length; i++)
                if (served[i] < 0 && followers[i].Nav is { Waypoints.Count: > 0 })
                    served[i] = t;
        }
        return (served, spent, world.StateHash());
    }
```

- [ ] **Step 2: The retry while AIs walk routes**

In `tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs`, insert before `    [Fact]` of
`Health_is_scaled_when_the_maximum_differs`:
```csharp
    /// <summary>
    /// The comb (<see cref="NavOverlayTests.Comb"/>) with door 1 in its frame (activation radius 12): the porter at
    /// (216, 0, 6) and twelve walkers (w0–w11) below the wall, all TCTF, Konoko far outside every room. Main saves point 1
    /// (from point 0) with the porter sent through the door to flag 1 (276, 0, 6) at once and the walkers sent above the
    /// wall to flag 2 (100, 0, 40) at tick 28, so that the save, a tick later, finds the porter at the closed door,
    /// some walkers on their routes and the rest queued for the search budget; or it restores point 1.
    /// </summary>
    private static LevelWorld NavRetryLevel(ICheckpointStore store, int savePoint)
    {
        var porter = SpawnTests.Placement(2, "porter", team: CharacterTeam.TCTF) with { Position = new Vector3(216, 0, 6), Scripts = CharacterScripts.None };
        var walkers = Enumerable.Range(0, 12).Select(i => SpawnTests.Placement((uint)(3 + i), $"w{i}", team: CharacterTeam.TCTF) with
        {
            Position = new Vector3(8 + i % 6 * 24, 0, 116 + i / 6 * 24), Scripts = CharacterScripts.None,
        });
        string send = string.Concat(Enumerable.Range(0, 12).Select(i => $"ai2_movetoflag w{i} 2\n"));
        string main = "if (save_point eq 1)\n{\nrestore_game\n}\nif (save_point eq 0)\n{\nai2_movetoflag porter 1\nsleep 28\n" + send +
                      "sleep 1\nsave_game 1 autosave\n}";
        return NavWorlds.World(NavOverlayTests.Comb(), new Vector3(-400, 0, -400), new[] { porter }.Concat(walkers).ToList(),
            new[] { NavWorlds.Door(1, new Vector3(240, 0, 6), yaw: 90, radius: 12) },
            flags: new[] { PathFollowerTests.Flag(1, 276, 6), PathFollowerTests.Flag(2, 100, 40) }, main: main,
            options: new LevelWorldOptions { SavePoint = savePoint, Checkpoints = store }, doorHalfWidth: 8);
    }

    [Fact]
    public void Retry_while_ais_walk_routes_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 5 (5b-2): the level saves while one AI waits at a closed door, others walk their routes and the rest
        // wait for the search budget; a retry from that save point and a fresh load from a copy of the store start with no
        // route, no wait and no queue, and stay hash-equal tick for tick while the old world goes on beside them.
        var store = new JsonCheckpointStore();
        var first = NavRetryLevel(store, 0);
        int saved = -1;
        for (int i = 0; i < 60 && saved < 0; i++)
        {
            first.Step();
            if (store.Latest(1) == 1) saved = first.Tick;
        }
        Assert.True(saved > 0, "saved");
        var porter = CharacterLabel.MoverOf(first, first.Characters.Find(BslValue.Of("porter"))!.Fighter);
        Assert.Equal(NavMoveState.WaitingForDoor, porter?.State);
        var walkers = Enumerable.Range(0, 12).Select(i => first.Characters.Find(BslValue.Of($"w{i}"))!.Fighter).ToList();
        Assert.Contains(walkers, w => CharacterLabel.MoverOf(first, w) is { State: NavMoveState.Walking, Route: not null });
        Assert.NotEmpty(first.Nav.Queue);

        var retry = NavRetryLevel(store, 1);
        var fresh = NavRetryLevel(JsonCheckpointStore.Parse(store.ToJson()), 1);
        retry.Step();
        fresh.Step();
        Assert.Empty(retry.Nav.Queue);
        Assert.All(retry.Ai.Ais, a => Assert.Null(CharacterLabel.MoverOf(retry, a.Character.Fighter)));
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Equal(0, retry.Log.Errors);
        Assert.Equal(0, first.Log.Errors);
    }

```

- [ ] **Step 3: Run the synthetic tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~NavOverlayTests|FullyQualifiedName~CheckpointTests" --logger "console;verbosity=detailed"`
Expected: PASS (they pin Tasks 4–8; if one fails, the budget, queue or reset code has regressed: fix it there); the
output shows `one search 1275 cells; served at ticks 0 0 0 0 0 0 1 1 1 1 1 1 1 2 2 2 2 2 2 2 3 3 3 3 3 3 4 4 4 4; spent
per tick 6325 6711 6413 6874 3382`.

- [ ] **Step 4: The real-data cost tests**

In `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs`, add before the class's closing brace (after
`Script_switched_pieces_on_grids_are_listed`):
```csharp

    /// <summary>
    /// Level <paramref name="level"/> started without scripts (every door unlocked) on a flat floor with its real
    /// navigation, every placement spawned, Konoko invincible, and a <see cref="ThinkClock"/> added last.
    /// </summary>
    private static (LevelWorld World, ThinkClock Clock) Crowd(GameData data, int level)
    {
        var loaded = LevelDataLoader.Load(data, level, Armory.Load(data));
        var floor = BoxCollisionWorld.Flat(loaded.Player!.Placement.Position.Y);
        var world = new LevelWorld(loaded, floor, floor, new LevelWorldOptions { Scripts = false });
        var clock = new ThinkClock();
        world.Add(clock);
        world.Start();
        world.Player!.Invincible = true;
        foreach (var p in loaded.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
        return (world, clock);
    }

    /// <summary>Sends every AI, ignoring the player, on a run (<c>ai2_dopath</c>) to <paramref name="goal"/>'s point for it.</summary>
    private static void SendAll(LevelWorld world, Func<int, Vector3> goal)
    {
        var ais = world.Ai.Ais.ToList();
        for (int i = 0; i < ais.Count; i++)
        {
            ais[i].Brain.IgnorePlayer = true;
            ais[i].Brain.DoPath(Simulation.PathFollowerTests.Path($"across{i}", 900 + i, Simulation.PathFollowerTests.Mode(PathMovementMode.Run),
                new PathPoint(PathPointType.MoveToPoint, Point: goal(i))));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Navigation_of_level_2_with_all_ais_routing_costs_under_1_ms_median_per_tick()
    {
        // Ruling "Budget", Review Focus 3: level 2's 38 AIs on a flat floor with the level's real navigation. Warm-up (the
        // JIT compiles the route code on its first burst: that tick alone costs about 11 ms): 60 ticks of their jobs, each
        // sent 7 places on, 60 more ticks. Then each is sent across the level to the placement of the AI 19 places on and
        // the brains' phase (Combat.Think: decisions, route following, the grid searches within the budget) is timed from
        // the end of the Perception phase to the end of the Scripts phase by a system added last; the whole tick too.
        // 600 ticks. The worst tick is the burst itself (38 plans and a budget's worth of cells).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var (world, clock) = Crowd(data, 2);
            for (int tick = 0; tick < 60; tick++) world.Step();
            var ais = world.Ai.Ais.ToList();
            SendAll(world, i => ais[(i + 7) % ais.Count].Character.Placement!.Position);
            for (int tick = 0; tick < 60; tick++) world.Step();
            // The unbudgeted part of a burst: every AI's room-graph plan across the level, timed alone (warm).
            var plans = System.Diagnostics.Stopwatch.StartNew();
            for (int round = 0; round < 10; round++)
                for (int i = 0; i < ais.Count; i++)
                    world.Nav.Planner.Plan(ais[i].Character.Fighter.Position, ais[(i + ais.Count / 2) % ais.Count].Character.Placement!.Position,
                        ais[i].Character.Fighter);
            double planMs = plans.Elapsed.TotalMilliseconds / 10;
            SendAll(world, i => ais[(i + ais.Count / 2) % ais.Count].Character.Placement!.Position);
            clock.Ticks.Clear();
            var whole = new List<double>();
            int queued = 0, overrun = 0;
            for (int tick = 0; tick < 600; tick++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                world.Step();
                whole.Add(watch.Elapsed.TotalMilliseconds);
                queued = Math.Max(queued, world.Nav.Queue.Count());
                overrun = Math.Min(overrun, world.Nav.BudgetLeft);
            }
            var think = clock.Ticks.Order().ToList();
            whole.Sort();
            double median = think[think.Count / 2], worst = think[^1];
            int routed = ais.Count(a => a.Brain.Current?.Nav is { Plans: > 0 });
            output.WriteLine($"{set}: {ais.Count} AIs, {routed} routed; their {ais.Count} graph plans {planMs:0.000} ms together; think median {median:0.000} ms, worst {worst:0.000} ms; " +
                             $"whole tick median {whole[whole.Count / 2]:0.000} ms, worst {whole[^1]:0.000} ms; queue at most {queued}, " +
                             $"budget overrun at most {-overrun} cells; " +
                             string.Join(", ", ais.GroupBy(a => a.Brain.Current?.Nav?.State).OrderBy(g => g.Key).Select(g => $"{g.Key?.ToString() ?? "no path"}×{g.Count()}")));
            Assert.Equal(38, ais.Count);
            Assert.True(median < 1, $"{set}: think median {median:0.000} ms per tick");
            // The worst tick is recorded, not asserted: wall-clock worst cases follow the machine's load (measured in Task 10:
            // 2.9–5.5 ms run alone under foreign load, over 100 ms inside the parallel test suite). The cells are bounded.
            Assert.InRange(-overrun, 0, world.Nav.Graph.Rooms.Max(r => r.Grid?.Cells.Length ?? 0) - 1);
            Assert.Equal(0, world.Log.Errors);
            world.Data.Dispose();
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_3_longest_routes_stay_within_the_budget()
    {
        // Ruling "Budget": level 3 (the largest grids, up to 26,562 cells) with every placement spawned on a flat floor;
        // after 60 ticks each AI is sent to the placement farthest from it. Every tick spends at most the budget plus one
        // search (bounded by its room); the expansions per tick and the queue are recorded.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var (world, clock) = Crowd(data, 3);
            for (int tick = 0; tick < 60; tick++) world.Step();
            var ais = world.Ai.Ais.ToList();
            SendAll(world, i => ais.Select(a => a.Character.Placement!.Position)
                .MaxBy(p => Vector3.Distance(p, ais[i].Character.Placement!.Position)));
            int largest = world.Nav.Graph.Rooms.Max(r => r.Grid?.Cells.Length ?? 0);
            clock.Ticks.Clear();
            var spent = new List<int>();
            int queued = 0, waiting = 0;
            for (int tick = 0; tick < 600; tick++)
            {
                world.Step();
                spent.Add(NavSystem.ExpansionsPerTick - world.Nav.BudgetLeft);
                int count = world.Nav.Queue.Count();
                queued = Math.Max(queued, count);
                if (count > 0) waiting++;
            }
            var think = clock.Ticks.Order().ToList();
            var busy = spent.Where(s => s > 0).Order().ToList();
            output.WriteLine($"{set}: {ais.Count} AIs; largest grid {largest} cells; cells per tick: total {spent.Sum()}, " +
                             $"{busy.Count} ticks searched, median of those {(busy.Count > 0 ? busy[busy.Count / 2] : 0)}, max {spent.Max()}, " +
                             $"{spent.Count(s => s > NavSystem.ExpansionsPerTick)} ticks over the budget; queue at most {queued}, " +
                             $"{waiting} ticks with a queue; think median {think[think.Count / 2]:0.000} ms, worst {think[^1]:0.000} ms");
            Assert.All(spent, s => Assert.InRange(s, 0, NavSystem.ExpansionsPerTick + largest - 1));
            Assert.Equal(0, world.Log.Errors);
            world.Data.Dispose();
        }
    }

    /// <summary>Times the brains: added last, it runs at the end of the Perception phase and of the Scripts phase (Combat.Think lies between).</summary>
    private sealed class ThinkClock : ILevelSystem
    {
        private readonly System.Diagnostics.Stopwatch _watch = new();

        /// <summary>Each tick's brains in milliseconds.</summary>
        public List<double> Ticks { get; } = new();

        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase == LevelPhase.Perception) _watch.Restart();
            else if (phase == LevelPhase.Scripts) Ticks.Add(_watch.Elapsed.TotalMilliseconds);
        }

        public void Hash(StateHasher hasher) { }
    }
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`, rename
`Level_1_and_2_state_hash_is_reproducible_with_ais_over_3000_ticks` to
`Level_1_and_2_state_hash_is_reproducible_with_ais_routing_over_3000_ticks`, replace its first comment
```csharp
        // Determinism (spec §3): level 1 from save point 5 and level 2 from its start, scripts running, every placement
        // spawned on a flat floor, Konoko (invincible) running a square through them: two runs hash alike every tick.
```
with
```csharp
        // Determinism (spec §3; 5b-2 ruling "Deterministic 60 Hz world"): level 1 from save point 5 and level 2 from its
        // start, scripts running, every placement spawned on a flat floor with the level's real navigation, Konoko
        // (invincible) running a square through them: the AIs route (jobs, pursuits, alarm runs) and two runs hash alike
        // every tick (the hash covers every mover's route state, the overlay and the search queue).
```
insert after the line `                var (a, b) = (Busy(level, savePoint), Busy(level, savePoint));`:
```csharp
                var routed = new HashSet<Fighter>();
                int most = 0;
```
insert after the line `                    Assert.Equal(a.StateHash(), b.StateHash());` (inside the tick loop):
```csharp
                    var now = a.Ai.Ais.Select(x => x.Character.Fighter).Where(f => CharacterLabel.MoverOf(a, f) is { Route: not null }).ToList();
                    routed.UnionWith(now);
                    most = Math.Max(most, now.Count);
```
and replace
```csharp
                output.WriteLine($"{set} level {number}: {a.Ai.Ais.Count()} AIs after 3000 ticks: {string.Join(", ", states)}; hash {a.StateHash():x16}");
                Assert.Equal(0, a.Log.Errors);
```
with
```csharp
                output.WriteLine($"{set} level {number}: {a.Ai.Ais.Count()} AIs after 3000 ticks: {string.Join(", ", states)}; " +
                                 $"{routed.Count} walked a route, at most {most} at once; overlay version {a.Nav.Version}; hash {a.StateHash():x16}");
                Assert.True(a.Nav.Available);
                Assert.NotEmpty(routed);
                Assert.Equal(0, a.Log.Errors);
```

- [ ] **Step 5: Run the real-data tests (machine as idle as you can make it; other projects' processes are left alone)**

Run: `dotnet test --filter "FullyQualifiedName~NavRealDataTests.Navigation_of_level_2|FullyQualifiedName~NavRealDataTests.Level_3_longest|FullyQualifiedName~AiRealDataTests.Level_1_and_2_state_hash" --logger "console;verbosity=detailed"`
Expected: PASS, 3 tests; the output (both sets alike except the timings and the level 2 hashes):
`ae level 1: 61 AIs after 3000 ticks: Job×25, Combat×33, Panic×3; 36 walked a route, at most 36 at once; overlay version 4; hash 91978b5106922742`
(vanilla the same hash), `ae level 2: 39 AIs after 3000 ticks: Job×35, Combat×4; 23 walked a route, …; overlay version 0;
hash 262ebf3c1873cd71` (vanilla `b8f5be8a35517aac`); level 2's line `38 AIs, 11 routed; their 38 graph plans ≈0.5–0.8 ms
together; think median ≈0.35 ms, worst ≈3–6 ms; …; queue at most 4, budget overrun at most 64 cells; no path×27,
Walking×9, WaitingForDoor×1, Straight×1`; level 3's `64 AIs; largest grid 26562 cells; cells per tick: total 24679, 42 ticks
searched, median of those 105, max 6440, 2 ticks over the budget; queue at most 6, 2 ticks with a queue; think median
≈0.63 ms, …`. Record the timings in ai.md (Step 6) if they differ much.

- [ ] **Step 6: The docs**

In `docs/formats/ai.md` §5, insert before the paragraph starting `**What 5a lacks.** Straight lines`:
```markdown
**As built (5b-2): cost and determinism [D] (`NavRealDataTests`, `NavOverlayTests`, `CheckpointTests`,
`AiRealDataTests`).** The budget stays 6,000 grid cells per tick. Thirty walkers asking in one tick for searches of
about 1,275 cells each are served in id order over five ticks (6, 7, 7, 6, 4 a tick; 6,325–6,874 cells spent in a full
tick: one search past the budget at most). Level 2's 38 AIs on a flat floor with the real navigation, all sent across
the level at once (after a warm-up: the JIT's first burst costs about 11 ms once): their 38 graph plans take 0.5–0.8 ms
together, the brains' phase a median of 0.34–0.37 ms per tick and at worst 2.9–5.5 ms on the burst tick (run alone,
under heavy foreign CPU load; inside the parallel test suite the worst exceeds 100 ms, so the test asserts the median,
under 1 ms, and the cells, not the worst);
at most 4 requests queue and the budget is overrun by at most 64 cells. Level 3 (64 AIs, grids up to 26,562 cells),
each sent to the placement farthest from it: at most 6,440 cells in a tick, 2 ticks over the budget, at most 6
queued, brains' phase median 0.63–0.64 ms. Levels 1 (save point 5) and 2 with scripts and every placement spawned on a
flat floor hash alike over 3,000 ticks in two runs while 36 and 23 AIs walk routes. A retry while one AI waits at a
closed door, others walk routes and the rest are queued equals a fresh load at that save point for 600 ticks.
Windowed `--script-check=10 --settle=300` with scripts and AI: levels 1–4 at 120 / 120 / 120 / 120 FPS (AE) and 120 /
119 / 120 / 120 (vanilla).

```
replace `## 6. What our code has today (5b-1, \`src/OniNextgen.Simulation\`)` with
`## 6. What our code has today (5b-2, \`src/OniNextgen.Simulation\`)`; replace
```markdown
- `Level/PathFollower.cs`: PATR semantics, straight movement, unstick.
```
with
```markdown
- `Level/PathFollower.cs`: PATR semantics; since 5b-2 every move steps a `NavMover`; the straight 5a mover with its
  unstick rule only where there is no navigation (or the start lies outside every room).
- `Nav/` (5b-2, §5): `NavGraph` (rooms, connections, door links), `NavLocator` (BSP room location), `RoomGridSearch`
  (A* over one grid, smoothing), `NavPlanner` (routes, path distances, sound fields), `NavSystem` (`LevelWorld.Nav`:
  overlay, budget, queue) and `NavMover` (following, doors, avoidance, path errors); hearing and pursuit use path
  distances; `ai2_movetoflag`, alarm runs and FindAlarm route; the F11 overlay and Shift+F9 view draw routes and the
  live overlay.
```
replace `- Not read: MELE, AKVA grids/AKAA. Read but unused:` with `- Not read: MELE. Read but unused:` (the rest of
the line and the next unchanged); and in §7 replace
```markdown
- **R-Nav:** two-level path finding (BNV graph with door rules → per-room grid A* with the cell costs, dynamic
  character/door overlay at 20-tick refresh) and local avoidance; no jumps. Path-distance queries serve hearing and
  pursuit limits. R-Move's straight-line unstick stays as the last-resort fallback, logged.
```
with
```markdown
- **R-Nav (as built in 5b-2, §5):** two-level path finding: a route over the room graph (rooms located by their BSP;
  doors the character may not open refused, the OneWay side judged from the source room) refined lazily room by room
  by A* over the room's grid with the cell costs (impassable cells only on a retry), smoothed by grid rays; a dynamic
  overlay of doors (live), characters (stamps every 20 ticks) and switched pieces; a budget of 6,000 grid cells per
  tick served in (request tick, id) order; following with waypoints, door waits, local avoidance and re-plans by the
  four triggers; four path errors skip a point (`nopath`), a pursuit or alarm run ends at its first. Path distances
  serve hearing and pursuit limits and the alarm console choice. No jumps. The straight 5a mover with its unstick rule
  only without navigation or from outside every room, logged.
```

In `docs/formats/scripted-characters.md` §14, insert after the bullet ending `straight lines at all.` (the last bullet
before `## 15.`):
```markdown

Since milestone 5b-2 every such leg is routed (R-Move (5b-2), §16; ai.md §5): with every door open each leg of these
paths has a route (level 1 37 legs, 15 across rooms; level 2 46 and 23; `NavRealDataTests`), the 5a unstick set is gone
from the checks, and the straight mover with its unstick rule remains only for levels without navigation and for a
start outside every room.
```

In `README.md` (the `scripts/script-check.sh` bullet), replace
```markdown
  hash) and the path points scripted characters skipped as stuck; it fails on any interpreter error, and in levels 1
  and 2 on unknown commands and on stubs outside the frozen allow-list (`cm_jello`). AE's bundled mods (levels 12 and
```
with
```markdown
  hash), the path points scripted characters skipped as stuck (`unstick`: the straight 5a mover, used only without
  navigation or from outside every room) and, since milestone 5b-2, their navigation path errors (`nopath CHARACTER
  PATH #POINT`: a point skipped after four, a pursuit or alarm run ended by one) and wall runs (`wallrun CHARACTER
  ACTIVITY`); it fails on any interpreter error, and in levels 1 and 2 on unknown commands and on stubs outside the frozen allow-list (`cm_jello`). AE's bundled mods (levels 12 and
```

- [ ] **Step 7: Run the whole suite, build the game, measure the frame rate**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1485 passed and 233 skipped without the data; 1718 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

Run (windowed):
```bash
for set in AE VANILLA; do var="ONI_DATA_$set"; for l in 1 2 3 4; do s=0; [ $l = 1 ] && s=5
  echo "$set $(ONI_DATA="${!var}" godot-mono --path game -- --play --level=$l --from-save=$s --script-check=10 --settle=300 2>&1 | grep '^script level')"
done; done
```
Expected: eight lines, `errors=0`, `fps=` at least 60 (measured: AE 120/120/120/120, vanilla 120/119/120/120). If FPS < 60
coincides with other Godot processes' load, re-run once later and report both numbers. The walk, duel, range, script,
playthrough and ai checks are unaffected (no production code changed); Task 11 runs them all.

- [ ] **Step 8: Commit**

```bash
git add README.md docs/formats/ai.md docs/formats/scripted-characters.md \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs tests/OniNextgen.Formats.Tests/Simulation/NavOverlayTests.cs
git commit -m "Task 10: Frame budget, determinism and documentation" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 11: The navigation scenario check and the final verification

Prove the player-visible result on the real levels: new ai-check stages on levels 1–2 (enemies route around crates,
walk up stairs, run an alarm, walk the 5a unstick legs; the chase through a door and the stop at a locked one are
Task 7's stages), the ai-check and the playthrough check failing on `unstick`/`nopath`/`wallrun` lines in levels 1–2
outside a documented allow-list, and the final run of every check.

Measured and ruled while building this task (the rulings "Wall runs" and "The playthrough stays green": "Measured in
Task 11"; ai.md §5 "As built (5b-2): the checks"):
- **A step was needed:** `wait route CHARACTER done|nopath [within TICKS]` in `Playthrough` (done: the scripted AI walks
  no order any more: no path but its job, no pursuit errand, no alarm run, and no `nopath` line named it since the
  wait began; nopath: such a line came). `hold … moving` was not needed (the checks fail on any `wallrun` line).
- **The remaining level 1–2 lines, decided one by one (prefer honesty):**
  - `nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1` (playthrough and ai-check, both sets): **allow-listed with its
    reason.** The level's `alarm_trig` cutscene spawns the striker while door 73 is still locked (the level unlocks it
    only in `unlock5` / `unlock_alarm`); its job's first point lies beyond that door, so the point has no route and is
    skipped after four path errors before the level sends the striker at Konoko (`ai2_attack`). The original's
    planner refuses locked doors the same way [L]; the playthrough follows the level's own flow, so no staging can
    honestly avoid it.
  - `nopath hall_striker_2 hall_ambush_1 #1` (ai-check level 2): **staged away.** The level spawns `hall_striker_2`
    right after `door_unlock 11` (its ambush path leads through door 11); the 5b-1 alarm stage spawned it without the
    unlock. The stage now unlocks door 11 first, as the level does.
  - `nopath partner_cop_1 partner_1 #1` (script-check, vanilla level 2; and, once the cops are released, the new
    ai-check stage): door 3 (locked from the start, opened by the level's `door_1` when Konoko gets there) guards the
    one-way wide ghost from room 3 to room 4, so the cop's job leg from room 3 back to flag 22 has no route. The
    ai-check stage unlocks door 3 as `door_1` would; the script-check (an unattended run that never reaches `door_1`)
    only prints it (it has no navigation allow-list; recorded here and in ai.md).
  - The allow-lists therefore start with one line each (ai-check and playthrough check), in the scripts, with the
    reason.
- **The stages (identifiers only).** Level 1, from save point 4: *around the crates* (`Final_Thug_1` from flag 51 to
  flag 52, one room, 139 units apart, the straight line through a crate stack: about 180 units walked; flags 11 → 104
  were rejected: flag 11 stands in the designers' impassable marks on a crate top), *up the stairs* (`Final_Thug_2`
  from flag 68, 50 up, through stair rooms to flag 70, 100 up), *alarm run* (`Bay6_Striker_1b` from its placement
  through 13 rooms and doors 110 and 88 to alarm console 9; the console must be activated first, and `open_warehouse`
  runs about 830 ticks after the order). Level 2: *the partner cops' paths* (the fights over first: `backup_thug_2` and
  `hall_striker_2` deleted, door 3 unlocked, the cops released, then `ai2_movetoflag` to each point flag of `partner_1`
  (#1 flag 22, #2 flag 113) and `partner_2` (#1 flag 21, #2 flag 26) in turn; they walk, their paths' mode: the leg to
  flag 113 crosses six rooms and needs up to about 1,500 ticks, hence `within 3600`).
- **Measured:** ai-check level 1 `10/10` at tick 5318 (was 7/7 at 2442), level 2 `6/6` at tick 10826 (AE and vanilla;
  was 5/5 at 5949/5947); playthrough unchanged (`16/16`, level 2 opening at tick 38801, no cheat); script-check every
  level `errors=0`, levels 1–2 print only vanilla level 2's `nopath partner_cop_1 partner_1 #1`.

**Files:**
- Modify: `src/OniNextgen.Simulation/Level/Playthrough.cs` (`wait route`), `scripts/ai-scenarios/level1.txt` (three
  stages), `scripts/ai-scenarios/level2.txt` (door 11 before `hall_striker_2`; the partner cops' stage),
  `scripts/ai-check.sh` and `scripts/playthrough-check.sh` (fail on navigation lines outside the allow-list),
  `docs/formats/ai.md` (§5 "As built (5b-2): the checks"), `docs/viewer-checklist.md` (stages, the feel-test rows,
  findings), `README.md` (the ai-check). `scripts/playthroughs/level1.txt` unchanged (no cheat needed).
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs`

**Interfaces:**
- Consumes: Tasks 1–10; the playthrough runner (`goto`, `console`, `input`, `wait aware`, `wait function`, `wait
  active`, `hold`), `ScriptedBrains.PathErrors`, `ScriptedBrain.Errand`/`Alarm`/`Current`/`OnJob`.
- Produces: the step `wait route CHARACTER done|nopath [within TICKS]` and `static readonly IReadOnlyList<string>
  Playthrough.RouteKeywords` (`done`, `nopath`); the scenario stages above; the scripts' `allowed` lists.

Shell setup as in Task 1.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs`, insert before the `[Theory]` whose first
`[InlineData]` is `("wait aware guard sleepy", …)`:
```csharp
    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44) and room 1 (x 52..96), z 0..16, a door frame at x 48 with door 1 in it;
    /// the guard (TCTF; Konoko is far outside every room) at (8, 0, 6), flag 1 at (88, 0, 6) beyond the door, flag 2 at
    /// (16, 0, 6) back in room 0.
    /// </summary>
    private static LevelWorld RouteWorld()
    {
        var guard = SpawnTests.Placement(2, "guard", team: CharacterTeam.TCTF) with { Position = new Vector3(8, 0, 6), Scripts = CharacterScripts.None };
        return NavWorlds.World(NavWorlds.FromMap(4,
                "............D............",
                "............D............",
                "............D............",
                "............D............"), new Vector3(-400, 0, -400), new[] { guard },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 12) },
            flags: new[] { PathFollowerTests.Flag(1, 88, 6), PathFollowerTests.Flag(2, 16, 6) }, doorHalfWidth: 8);
    }

    [Fact]
    public void Wait_route_waits_for_an_order_to_be_walked_or_to_end_in_a_path_error()
    {
        // Milestone 5b-2: done once the order is walked (through the door), nopath once the order ends in a path error
        // (the door locked behind it: no route back, four errors skip the point).
        var run = Playthrough.Parse("stage through\nconsole ai2_movetoflag guard 1\nwait route guard done within 900\n" +
                                    "stage locked\nconsole door_lock 1\nconsole ai2_movetoflag guard 2\nwait route guard nopath within 600");
        var world = RouteWorld();
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
        Assert.Equal(new[] { "nopath guard movetoflag 2 #0" }, world.Brains.PathErrors);

        // A path error is not done: the wait times out.
        var never = Playthrough.Parse("console door_lock 1\nconsole ai2_movetoflag guard 1\nwait route guard done within 400");
        Drive(never, RouteWorld());
        Assert.Equal("line 3 (start): wait route guard done: timed out after 400 ticks at level 1 tick 400", never.Status);
    }

```
and add two cases at the top of that `[Theory]`'s `[InlineData]` list (right after `[Theory]`):
```csharp
    [InlineData("wait route guard soon", "playthrough line 1: unknown route keyword 'soon' (known: done, nopath)")]
    [InlineData("wait route guard", "playthrough line 1: wait route needs a character and a keyword")]
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlaythroughTests"`
Expected: FAIL: `Wait_route_waits_for_an_order_to_be_walked_or_to_end_in_a_path_error` (`playthrough line 2: unknown
wait condition 'route guard done within 900'`) and the two new `Unknown_keyword_is_a_parse_error` cases (the same
"unknown wait condition" message instead of theirs).

- [ ] **Step 3: The `wait route` step**

In `src/OniNextgen.Simulation/Level/Playthrough.cs`, replace in the class summary
```csharp
/// <see cref="AwareKeywords"/>; false while the character is gone, dead or not a scripted AI).</item>
```
with
```csharp
/// <see cref="AwareKeywords"/>; false while the character is gone, dead or not a scripted AI), <c>route CHARACTER
/// done</c> (milestone 5b-2: the scripted AI walks no order any more: no path but its job, no pursuit errand, no alarm
/// run, and no <c>nopath</c> line for it since the wait began) and <c>route CHARACTER nopath</c> (a <c>nopath</c> line for
/// it since the wait began).</item>
```
replace
```csharp
        "enabled", "active", "aware",
    };
```
with
```csharp
        "enabled", "active", "aware", "route",
    };

    /// <summary>The keywords of <c>wait route</c> (milestone 5b-2, the ai-check's navigation stages).</summary>
    public static readonly IReadOnlyList<string> RouteKeywords = new[] { "done", "nopath" };
```
replace `    private int _index, _stepTicks, _ticks, _errors, _since;` with
`    private int _index, _stepTicks, _ticks, _errors, _since, _pathErrorsBefore;`; in `Wait`, replace
```csharp
        int argc = words[1] switch { "modal" or "nomodal" or "input" or "skippable" => 0, "aware" => 2, _ => 1 };
        if (words[1] == "aware" && words.Length < 4) throw new FormatException("wait aware needs a character and a keyword");
        if (words.Length < 2 + argc) throw new FormatException($"wait {words[1]} needs a value");
        if (words[1] == "aware") Keyword(words[3]);
```
with
```csharp
        int argc = words[1] switch { "modal" or "nomodal" or "input" or "skippable" => 0, "aware" or "route" => 2, _ => 1 };
        if (words[1] is "aware" or "route" && words.Length < 4) throw new FormatException($"wait {words[1]} needs a character and a keyword");
        if (words.Length < 2 + argc) throw new FormatException($"wait {words[1]} needs a value");
        if (words[1] == "aware") Keyword(words[3]);
        if (words[1] == "route" && !RouteKeywords.Contains(words[3]))
            throw new FormatException($"unknown route keyword '{words[3]}' (known: {string.Join(", ", RouteKeywords)})");
```
in `Met`, insert after
```csharp
            case "aware":
                return Aware(world, value, step.Args[2]);
```
the lines
```csharp
            case "route":
                if (_stepTicks == 0) _pathErrorsBefore = world.Brains.PathErrors.Count;
                return Route(world, value, step.Args[2]);
```
and insert before `    /// <summary>What a broken hold reports: awareness, state and alert, or that the character is gone.</summary>`:
```csharp
    /// <summary>
    /// <c>wait route</c>: <c>nopath</c> once a <c>nopath</c> line names the character since the wait began; <c>done</c>
    /// while its scripted AI walks no order (only its job or nothing, no errand, no alarm run) and no such line came.
    /// </summary>
    private bool Route(LevelWorld world, string name, string keyword)
    {
        bool failed = world.Brains.PathErrors.Skip(_pathErrorsBefore).Any(l => l.StartsWith($"nopath {name} ", StringComparison.Ordinal));
        if (keyword == "nopath") return failed;
        return !failed && Brain(world, name) is { Errand: null, Alarm: null } brain && (brain.Current is null || brain.OnJob);
    }

```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlaythroughTests"`
Expected: PASS, 25 tests.

- [ ] **Step 5: The navigation stages**

In `scripts/ai-scenarios/level1.txt`, replace the header (the first six lines, up to `# pursues: its errands run);
Konoko is invincible.`) with
```text
# Level 1 (EnvWarehouse) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13; the door stages amended in
# 5b-2, Task 7; the navigation stages added in 5b-2, Task 11), run from save point 4 (past the training; nobody is
# spawned yet). Our own step file in the playthrough language (OniNextgen.Simulation.Playthrough): it names only the
# level's identifiers (characters, flags, doors, consoles, functions) and points in Oni units. Console lines set each
# scenario up: a guard is spawned at its placement (or moved to a flag) and kept standing on its job with the movement
# mode "stop" (it still perceives, turns and pursues: its errands run); Konoko is invincible.
```
insert before the line `stage alarm console`:
```text
stage around the crates
# Milestone 5b-2: a guard sent from flag 51 to flag 52 (one room, 139 units apart), whose straight line runs into a
# crate stack (the 5a mover ran into such stacks and was skipped by the unstick rule), walks round it on its route (about
# 180 units): done, no unstick, no wall run
console ai2_spawn Final_Thug_1
console ai2_makeignoreplayer Final_Thug_1 1
console chr_teleport Final_Thug_1 51
console ai2_movetoflag Final_Thug_1 52
wait route Final_Thug_1 done within 900
console chr_delete Final_Thug_1

stage up the stairs
# from flag 68 (50 units up) through stair rooms to flag 70 (100 units up); the straight line crosses walls
console ai2_spawn Final_Thug_2
console ai2_makeignoreplayer Final_Thug_2 1
console chr_teleport Final_Thug_2 68
console ai2_movetoflag Final_Thug_2 70
wait route Final_Thug_2 done within 1800
console chr_delete Final_Thug_2

```
and append at the end of the file (a blank line, then):
```text
stage alarm run
# Milestone 5b-2: a striker runs (ai2_doalarm) from its placement near flag 99 up through 13 rooms and doors 110 and 88
# to the alarm console 9 (activated first: an inactive console is no alarm) and uses it: the console's event
# (open_warehouse) runs
console console_activate 9
wait active 9 within 5
console ai2_spawn Bay6_Striker_1b
console ai2_makeignoreplayer Bay6_Striker_1b 1
console ai2_doalarm Bay6_Striker_1b 9
wait function open_warehouse within 2400
wait route Bay6_Striker_1b done within 60
```

In `scripts/ai-scenarios/level2.txt`, replace the header's first three lines
```text
# Level 2 (manplant) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13; the door stages amended in 5b-2,
# Task 7), run from the level's start. Our own step file in the playthrough language (OniNextgen.Simulation.Playthrough):
# it names only the level's identifiers (characters, flags, doors) and uses console lines as setup, as level1.txt does.
```
with
```text
# Level 2 (manplant) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13; the door stages amended in 5b-2,
# Task 7; the navigation stage added and the alarm stage's door 11 unlocked in 5b-2, Task 11), run from the level's
# start. Our own step file in the playthrough language (OniNextgen.Simulation.Playthrough): it names only the level's
# identifiers (characters, flags, doors) and uses console lines as setup, as level1.txt does.
```
replace the line `console ai2_spawn hall_striker_2` (in the stage `alarm groups 1 and 2`) with
```text
# The level spawns it right after unlocking door 11 (its ambush path leads through the door); so does this stage
# (5b-2: behind the locked door its first point had no route, a path error)
console door_unlock 11
console ai2_spawn hall_striker_2
```
and append at the end of the file (a blank line, then):
```text
stage the partner cops' paths
# Milestone 5b-2: the partner cops walk the legs of their job paths that 5a skipped as stuck (partner_1 #1 to flag 22
# and #2 to flag 113; partner_2 #1 to flag 21 and #2 to flag 26) as moves to those flags from where they stand: done,
# no unstick, no wall run. The fights are over first; the cops stop standing by. They walk (their paths' movement
# mode): the route to flag 113 crosses six rooms.
console chr_delete backup_thug_2
console chr_delete hall_striker_2
# The level unlocks door 3 (door_1) when Konoko gets there; while it is locked the one-way ghost from room 3 to room 4
# that it guards has no route, so the cops' job leg back to flag 22 would end in a path error (the script-check's
# `nopath partner_cop_1 partner_1 #1`, as in the original): unlocked here as the level would
console door_unlock 3
console ai2_passive partner_cop_1 0
console ai2_passive partner_cop_2 0
console ai2_movetoflag partner_cop_1 22
wait route partner_cop_1 done within 3600
console ai2_movetoflag partner_cop_1 113
wait route partner_cop_1 done within 3600
console ai2_movetoflag partner_cop_2 21
wait route partner_cop_2 done within 3600
console ai2_movetoflag partner_cop_2 26
wait route partner_cop_2 done within 3600
```

- [ ] **Step 6: The checks fail on navigation lines outside the allow-list**

In `scripts/ai-check.sh`, replace the header line
```bash
# error, only allow-listed stubs, 60+ FPS with a window) and no exception or ERROR line. AI_HEADLESS=1 runs headless;
```
with
```bash
# error, only allow-listed stubs, 60+ FPS with a window), no exception or ERROR line, and no unstick, nopath or wallrun
# line outside the allow-list below (milestone 5b-2, Task 11). AI_HEADLESS=1 runs headless;
```
insert after the line `status=0`:
```bash
# The navigation lines the levels' own flow causes, as in the original (milestone 5b-2, Task 11; ai.md §5 "As built
# (5b-2): the checks"), one per line. Level 1: the alarm cutscene (alarm_trig) spawns Alarm_Bay4_Striker_2 while door 73
# is still locked (the level unlocks it in unlock5 / unlock_alarm, later); its job's first point lies beyond the door, so
# that point has no route and is skipped after four path errors before the level sends it at Konoko (ai2_attack).
allowed="nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1"
```
and replace
```bash
      echo "[$set] $shown$note"
      echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u | sed "s/^/[$set]   /" || true
```
with
```bash
      echo "[$set] $shown$note"
      nav="$(echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u || true)"
      [ -n "$nav" ] && echo "$nav" | sed "s/^/[$set]   /"
      stray="$(echo "$nav" | grep -vxF "$allowed" | grep . || true)"
      if [ -n "$stray" ]; then
        echo "[$set] ai level $level FAILED: navigation lines outside the allow-list"
        echo "$stray" | sed "s/^/[$set]   /"
        status=1
      fi
```

In `scripts/playthrough-check.sh`, replace the header line
```bash
# stage done, no script error, only allow-listed stubs, 60+ FPS with a window) and no exception or ERROR line.
```
with
```bash
# stage done, no script error, only allow-listed stubs, 60+ FPS with a window), no exception or ERROR line, and no
# unstick, nopath or wallrun line outside the allow-list below (milestone 5b-2, Task 11).
```
insert after the line `status=0`:
```bash
# The navigation lines the level's own flow causes, as in the original (milestone 5b-2, Task 11; ai.md §5 "As built
# (5b-2): the checks"), one per line: the alarm cutscene (alarm_trig) spawns Alarm_Bay4_Striker_2 while door 73 is
# still locked (unlock5 / unlock_alarm open it later); its job's first point lies beyond the door, so that point has no route
# and is skipped after four path errors before the level sends it at Konoko (ai2_attack).
allowed="nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1"
```
and replace
```bash
    echo "$out" | grep -E '^playthrough skip ' | sed "s/^/[$set]   /" || true
    echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u | sed "s/^/[$set]   /" || true
```
with
```bash
    echo "$out" | grep -E '^playthrough skip ' | sed "s/^/[$set]   /" || true
    nav="$(echo "$out" | grep -E '^(unstick|nopath|wallrun) ' | sort -u || true)"
    [ -n "$nav" ] && echo "$nav" | sed "s/^/[$set]   /"
    stray="$(echo "$nav" | grep -vxF "$allowed" | grep . || true)"
    if [ -n "$stray" ]; then
      echo "[$set] playthrough FAILED: navigation lines outside the allow-list"
      echo "$stray" | sed "s/^/[$set]   /"
      status=1
    fi
```
Check: `bash -n scripts/ai-check.sh && bash -n scripts/playthrough-check.sh` prints nothing.

- [ ] **Step 7: The docs**

In `docs/formats/ai.md` §5, insert before the paragraph starting `**What 5a lacks.** Straight lines` (after Task 10's
"cost and determinism" paragraph):
```markdown
**As built (5b-2): the checks [D] (`scripts/ai-check.sh`, `scripts/playthrough-check.sh`).** The ai-check's scenario
files gain navigation stages, checked with the step `wait route CHARACTER done|nopath` (done: the AI walks no order any
more and no `nopath` line named it since the wait began). Level 1: *around the crates* (`Final_Thug_1` from flag 51 to
flag 52, one room, 139 units apart with a crate stack between: about 180 units walked), *up the stairs*
(`Final_Thug_2` from flag 68 through stair rooms to flag 70, 50 units higher), *alarm run* (`Bay6_Striker_1b` runs from
its placement through 13 rooms and doors 110 and 88 to alarm console 9, activated first, and uses it: `open_warehouse`
runs about 830 ticks later); the 5b-1/Task 7 stages already chase through door 16 unlocked and stop at it locked.
Level 2: the alarm stage now unlocks door 11 before spawning `hall_striker_2`, as the level does (its ambush path leads
through the door; behind it locked, the first point had no route); *the partner cops' paths* walks the legs 5a skipped
as stuck (`partner_1` #1 to flag 22 and #2 to flag 113, `partner_2` #1 to flag 21 and #2 to flag 26, at a walk: the
route to flag 113 crosses six rooms) after unlocking door 3 as the level's `door_1` would (locked, it closes the
one-way ghost from room 3 to room 4 and the cops' job leg back to flag 22 has no route). Both checks fail on any
`unstick`, `nopath` or `wallrun` line outside an allow-list kept in the script with its reason; each holds one line,
`nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`: the alarm cutscene (`alarm_trig`) spawns that striker while door
73 is still locked (the level unlocks it in `unlock5` / `unlock_alarm`), its job's first point lies beyond the door,
so the point is skipped after four path errors before the level sends it at Konoko, as the original would. The
script-check only prints its lines: levels 1–2 print none but vanilla level 2's `nopath partner_cop_1 partner_1 #1`
(the same door 3: the unattended run never reaches `door_1`).

```

In `README.md` (the `scripts/ai-check.sh` bullet), replace
```markdown
  closed door is not heard but a shot is (the guard investigates, then gives up), console 6's alarm in level 1 and the
  alarm groups of level 2. One line per level and set (4: `ai level N SET: stages S/S finished at tick T …`); it fails on
  a stage that does not complete, any script error, a stub outside the allow-list and, windowed, under 60 FPS.
```
with
```markdown
  closed door is not heard but a shot is (the guard investigates, then gives up), console 6's alarm in level 1 and the
  alarm groups of level 2; since milestone 5b-2 also the navigation stages (`wait route CHARACTER done|nopath`): a
  guard round a crate stack, one up a staircase, an alarm run to console 9 in level 1, the partner cops' path legs in
  level 2, a chase through a closed unlocked door and none through a locked one. It and the playthrough check fail on
  any `unstick`, `nopath` or `wallrun` line outside the allow-list in the script (one line each, with its reason). One
  line per level and set (4: `ai level N SET: stages S/S finished at tick T …`); it fails on a stage that does not
  complete, any script error, a stub outside the allow-list and, windowed, under 60 FPS.
```

Append to `docs/viewer-checklist.md` (it ends with Task 9's milestone 5b-2 "Moments"; continue that section):
```markdown
- The ai-check's navigation stages (Task 11; ai.md §5 "the checks"): a guard round level 1's crate stack (flags 51 →
  52), one up a staircase (flags 68 → 70), an alarm run to console 9 that uses it, level 2's partner cops walking
  their path legs; both sets, headless and windowed, with no `unstick`, `nopath` or `wallrun` line but the one
  allow-listed alarm-cutscene line of level 1.

## Pending the user (needs a person at the keyboard)
- The feel test of level 1 (spec §1 Done-when 5): watch the warehouse patrols walk round the crates and up the stairs
  (F11 shows their routes), fire a shot behind a closed door and see the guard come through it, lock a door and see it
  stop and give up, run past several enemies so they chase you through rooms, trip the bay 4 alarm. Then level 2's
  opening rooms with the partner cops.

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| A patrol stuck at a crate or a pillar | Task 2/5 · `Nav/RoomGridSearch.cs`, `Nav/NavMover.cs` · `NavMoverTests.A_patrol_walks_around_a_crate_to_its_point_without_unstick`, ai-check stage "around the crates" |
| An enemy running at a wall (`wallrun` in the log) | Task 5 · `Nav/NavMover.cs` (re-plans, wall runs) · `NavMoverTests.Sixty_ticks_of_moving_into_a_wall_log_one_wallrun` |
| An enemy pushing a closed door, or hesitating long at one | Task 6 · `Nav/NavMover.cs` (`AtDoor`, `WaitPoint`) · `NavDoorTests` |
| An enemy that does not follow through an open (or closed, unlocked) door | Task 6/7 · `Nav/NavMover.cs`, `Ai/AiBrain.cs` (pursuit by path) · `AiScenarioTests`, ai-check stage "chase through the closed unlocked door" |
| An enemy that walks through a locked door, or chases forever behind one | Task 3/7 · `Nav/NavPlanner.cs` (`DoorLets`), `Ai/AiBrain.cs` · `NavPlannerTests.A_locked_door_is_no_edge_and_a_closed_unlocked_one_is`, ai-check stage "the glance ends" |
| A crowd jammed in a doorway | Task 6 · `Nav/NavMover.cs` (avoidance) · `NavAvoidanceTests.Two_ais_meeting_head_on_in_a_doorway_pass_within_60_ticks` |
| An enemy that never climbs a staircase | Task 2/5 · stair bands, `NavLocator` · `NavRealDataTests.Every_stair_room_of_levels_1_to_4_has_a_path_between_its_outlets`, ai-check stage "up the stairs" |
| A stutter when many enemies start chasing | Task 4/10 · `Nav/NavSystem.cs` (budget) · `NavOverlayTests.Thirty_requests_in_one_tick_are_served_in_order_within_the_budget`, `NavRealDataTests.Navigation_of_level_2_with_all_ais_routing_costs_under_1_ms_median_per_tick` |
| Heard through a solid wall, or not heard round a corner | Task 7 · `Ai/AiHearing.cs` · `AiHearingTests` |
| A retry that plays differently | Task 10 · `LevelWorld.StateHash` · `CheckpointTests.Retry_while_ais_walk_routes_equals_a_fresh_load_at_that_save_point` |
| FPS < 60 | Task 10 · `Nav/NavSystem.cs` (`ExpansionsPerTick`) · windowed `--settle=300` runs (Findings) |

## Findings
- Frame rate, windowed `--play --level=N --from-save=K --script-check=10 --settle=300` (scripts and AI running; level 1
  from save point 5): AE 120 / 120 / 120 / 120 FPS, vanilla 120 / 119 / 120 / 120 (levels 1–4; 120 Hz display), while
  seven or eight foreign headless Godot processes each used a core.
- Under that load the brains' worst tick when all 38 AIs of level 2 are sent across the level at once is 2.9–5.5 ms
  (the 38 graph plans 0.5–0.8 ms of it); the median is 0.34–0.37 ms.
- Windowed checks (Task 11, the same load): walk 30 `ok` at 118–120 FPS; playthrough 117 (AE) / 88 (vanilla); ai-check
  119 / 96 (level 1) and 119 / 115 (level 2); script-check level 1 at 120. The duel check failed one duel per run, twice
  (level 11 against ninja_easy_1, "k4_F lost no health", once AE, once vanilla; alone it passed 3 of 3): a windowed duel
  runs in real time, so its outcome varies; the duel runs without scripts or navigation and Tasks 9–11 change no
  simulation. The range check's heavy-fire runs fell to 10–21 FPS for 120+ frames (18 and then 21 of 22 passed), the
  5b-1 finding under foreign load; re-run both on an idle machine.
```

- [ ] **Step 8: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1488 passed and 233 skipped without the data; 1721 passed, none skipped, with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 9: The final verification: every check, headless and windowed**

Run, each from the repository root, headless first: `WALK_HEADLESS=1 bash scripts/walk-check.sh`,
`DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`,
`SCRIPT_HEADLESS=1 bash scripts/script-check.sh`; then the same six windowed (without the `*_HEADLESS` variables).
Expected, all exit 0:
- walk 30 `ok` lines; duel 12; range 22;
- playthrough, both sets: `stages 16/16 level 2 opening reached at tick 38801 errors=0 stubs=cm_jello …`, the four skip
  lines, and only `nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1` (allow-listed); no `unstick` (the 5a set
  `Alarm_Bay4_Striker_1/2` is gone), no `wallrun`; no cheat in `scripts/playthroughs/level1.txt`;
- ai-check: `ai level 1 ae: stages 10/10 finished at tick 5318 errors=0 stubs=- missing=-` (vanilla the same) with only
  the allow-listed line; `ai level 2 ae: stages 6/6 finished at tick 10826 errors=0 stubs=- missing=character 1003`
  (vanilla the same) with no navigation line;
- script-check: every level of both sets `errors=0` with only the allow-listed stubs; levels 1–2 print only vanilla
  level 2's `nopath partner_cop_1 partner_1 #1` (door 3; see the ruling); later levels' lines are notes for later
  milestones (as after Task 8, e.g. AE `nopath A_N1 patrol_01 #1`, `unstick sbg_ninja patrol_72 #0`);
- windowed: every `fps=` at least 60 (measured under foreign load: walk 118–120, playthrough 117 / 88, ai-check 119 / 96
  and 119 / 115, script-check level 1 120). Measured caveats, both in checks that use no scripts and no navigation
  (Tasks 9–11 change no simulation): the windowed duel check failed one duel per run in two runs (level 11 vs
  ninja_easy_1, "k4_F lost no health": a windowed duel runs in real time and its outcome varies; alone it passed 3 of
  3), and the windowed range check's heavy-fire runs fell to 10–21 FPS for 120+ frames under the load (18, then 21 of
  22 passed: the 5b-1 finding). Re-run those two on an idle machine; both pass headless If FPS < 60 coincides with other Godot processes' load, re-run that
  check once later and report both numbers.

Then, windowed `--settle=300` in levels 1–4 with scripts and AI, both sets (as in Task 10, Step 7): `fps=` at least 60.

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Simulation/Level/Playthrough.cs tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs \
  scripts/ai-scenarios/level1.txt scripts/ai-scenarios/level2.txt scripts/ai-check.sh scripts/playthrough-check.sh \
  docs/formats/ai.md docs/viewer-checklist.md README.md
git commit -m "Task 11: The navigation scenario check and the final verification" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

The user's feel test of level 1 (spec §1 Done-when 5) stays pending: `docs/viewer-checklist.md` "Pending the user" and
its table map what is seen to the owning task's file and test.

## Done when (spec §6, 5b-2)

*Done when:* zero unsticks on level 1–2 path legs; chase through doors works; checks green; user feel test.

From the spec's overall Done-when (§1) as they apply to 5b-2: every rule of ai.md §7 that 5b-2 owns (R-Nav; R-Hearing's path part) has tests against the oracles of ai.md §8 (AKVA counts and BNV 0 values, door/frame counts, the cell costs); walk, duel, range, script, playthrough and ai checks stay green; FPS ≥ 60 after `--settle=300` in levels 1–4; zero unstick skips on the level 1–2 path legs (the 5a unstick set is the first test set); the user has played level 1 and signed off the feel of 5b-2.
