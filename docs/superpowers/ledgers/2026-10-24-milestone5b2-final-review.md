# Final review: milestone 5b-2 (navigation), 55343c0..dbb5ada

Reviewer: whole-branch review, read-only, done in one pass. I read the core code in full: NavSystem, NavMover,
NavPlanner, the ScriptedBrain errand/alarm paths, PathFollower.Move/Retarget/ResetPoint, the AiSystem hearing hook,
AiBrain.DesirePursuit, CharacterLabel, and the game-side NavGridView/AiDebugOverlay. For the rest (scripts,
scenarios, CheckpointTests) I worked from the diffs. Per-task review findings are not repeated unless they combine
into something bigger. Focused tests run: `Nav|Checkpoint|PathFollower|AiHearing`, 136 passed, 18 real-data skipped
(no data env).

## Strengths

- **Clear layering.** Simulation has no `using Godot`, `Stopwatch`, `DateTime` or unseeded `Random`, and the wall
  clock appears only in NavRealDataTests. The game layer only reads navigation: `Graph`, `MayCross(c, null)`,
  `Stamped`, and mover properties through `CharacterLabel.MoverOf`.
- **Deterministic budget and queue.** The budget is counted in cell expansions. Requests are ordered by
  (request tick, id) and only the head is granted, so at most one search runs past the budget
  (NavSystem.cs:200-228). Piece polling iterates in a fixed order, A*/graph ties break by index, and every mover's
  route state plus the overlay are hashed (NavSystem.cs:138, NavMover.cs:224, ScriptedBrain.cs:524).
- **Retry and checkpoints.** A retry builds a fresh `LevelWorld` (Main.cs:113 → PlayMode.cs:299), so all nav state
  (queue, hints, shuns, targets, routes) starts empty. `Retry_while_ais_walk_routes_equals_a_fresh_load_at_that_save_point`
  pins this for 600 ticks with a door wait, live routes and a queue in flight.
- **Door handling holds together.** A lock or unlock bumps the version at once, and the rooms on both sides re-plan
  before `AtDoor` runs (`MustReplan` comes first in `Step`), so a lock with a way round costs no error. A jam is
  caught live by `CanOpen` in `AtDoor` and turned into `DoorShut`. `Closed` includes the blocking frames of a moving
  door, so an AI does not walk into a half-open panel. Manual doors open within the radius as ruled. The wait point
  is capped inside the activation radius.
- **Pursuit and hearing match the original.** `DesirePursuit` matches the original's check exactly: I verified [L]
  the "no route back pursues" asymmetry and that pursuit distance 0 means always. Hearing keeps the 5b-1 interim rule
  when there is no navigation and uses one sound field per noise.
- **Honest allow-lists.** The single allowed line (`nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`) is
  explained by the level's own flow. I confirmed in the user's data that `alarm_trig` spawns the striker and that
  `door_unlock 73` happens only in `unlock5`/`unlock_alarm`. The level 2 staging changes (`door_unlock 11`,
  `door_unlock 3`) mirror what the level itself does before those spawns, and each one is commented.
- **No leaked material in the repo.** The added lines contain no leak file names, no original identifiers, no
  file:line citations and no BSL text. The only "AK*" tokens are template tags.

## The three questions

### (a) `RoomOf` writes hashed hints. Can a non-simulation caller change the hash?

**Not today.** Every caller of `RoomOf` is inside the simulation step: AiSystem.cs:211 (hearing), NavMover.cs:444
(plan) and NavSystem.cs:343 (stamps). The game layer never calls it, and neither do `CharacterLabel.Route`/`MoverOf`
or `AiDebugOverlay`/`NavLiveView`. `PathDistance`/`SoundField` locate without a hint and touch only planner scratch
arrays, which are not hashed.

**The hazard is latent.** `RoomOf` is `public`, a debug view that called it would change `_hints` and with it the
hash, and the hint is also a tie-breaker in the locator, so behaviour could change too. Its order of insertion also
feeds the hashed dictionary order.

**Fix (Minor):** make `RoomOf` `internal`, or add a side-effect-free `PeekRoomOf` for views and say in its doc that
it is the only one views may use.

### (b) A pursuer re-runs its room's grid search every tick while its goal moves a little

**The cost is bounded by the design.** A re-search goes through `TryReserve`/`Release`. In a tick, all characters
together spend at most `ExpansionsPerTick` (6,000) plus one search, and one search is at most the room's grid
(L1 16,940, L2 3,400, L3 26,562 cells). So a pursuer cannot push the frame past what one long route already costs.
Task 10 measured FPS of 119-120 on levels 1-4 with this code. The pursuer re-asks with a new request tick, so it
queues behind older requests and cannot starve them.

**It fires more often than the plan text suggests.** `MoveEnd` keeps the cheap path only when the ray to the new
goal passes with `maxCost = 1` (NavMover.cs:434). A goal on any near-wall cell (cost 2), or behind a border ring,
therefore re-searches every tick. The smoothing rule accepts cells up to the raw path's own maximum cost; this check
does not.

**What it does to behaviour (cost is fine):**
- Each re-search resets `Waypoint`, `_from` and the progress counter (NavMover.cs:483-485), so the no-progress
  re-plan (d) can never fire during such a chase.
- Under contention, the pursuer stands in `Planning` on the ticks it waits in the queue, which shows as a stutter.

**Fix (Minor):**
- Use the cost of the cells already on the last leg's path, not 1, in the ray (or the same rule as smoothing).
- Limit re-searches of the last room to one per `GoalReplanTicks`, keeping the old waypoints in between.

### (c) Per-fighter nav state is not cleared when an errand is dropped

This is real, and it combines with Task 7. `NavSystem._shunned` and `_targets` are keyed by `Fighter`, not by mover:
- `_targets` is cleared only by `SetTarget(null)` or `Forget`.
- `_shunned` is cleared only by some mover's `Reset`, which `PathFollower.ResetPoint` calls on a new path point or on
  `Resume`, and then only if that follower already has a `Nav`.
- `ScriptedBrain.DropErrand` (ScriptedBrain.cs:353-357) clears neither.

**What follows (Important, low frequency):**

1. **A door the pursuit errand gave up stays given up for later movement.** That covers the job and the alarm run,
   and also later pursuit errands, because a new errand's mover is never `Reset` before its first step. It also
   covers pursuit decisions: `DesirePursuit` → `NavSystem.PathDistance(..., who)` → `MayCross(c, who)` includes the
   shuns (NavSystem.cs:258-260, ScriptedBrain.cs:59).
   - A guard whose job never routes (a Guard point, or movement mode `stop` as in the ai-check) never creates a job
     `Nav`, so nothing ever clears the shun.
   - Trigger: `DoorShut` during a chase. That is a jam seen by `AtDoor` before the next 20-tick refresh, or a 240-tick
     wait. Levels 1-2 use `door_jam`/`door_unjam` in their scripts (manplant, warehouse cutscenes), so it can happen
     in scope.
   - Effect: after the door is unjammed, that AI never again chases through it, and the pursuit check rules out
     routes through it for the rest of its life.
2. **A stale `_targets` entry wins over the brain's current target.** `TargetOf` prefers it (NavSystem.cs:285-287),
   so job and alarm routes skip the old target's stamps. In practice that is usually the player, and avoidance still
   handles it, so this part is cosmetic.
3. **Mover resets clear shuns across movers.** A job mover's `Reset` also clears shuns that a running errand made, and
   the reverse. This is harmless but shows the same keying problem.

**Fix (2 lines):** in `DropErrand`, call `_errand?.Nav?.Reset()` (which unshuns) and `Character.Fighter`'s
`SetTarget(null)` (or set `mover.Ignore = null`) before nulling. Better still, key shuns by mover, or clear them at
the start of every new errand/alarm run. A unit test would assert that after a pursuit ends at a jammed door that is
then unjammed, `PathDistance` from that AI through the door is non-null.

## Issues

### Critical

None.

### Important

1. **Per-fighter shun and target state outlive the pursuit errand** (ScriptedBrain.cs:353-357 with
   NavSystem.cs:170-177, 190-194, 258-260, 285-287; NavMover.cs:214). See (c) above. In levels 1-2, a door that
   jammed mid-chase stays excluded from that AI's routes and pursuit checks after it is unjammed. The fix is two
   lines.

### Minor

1. **The `RoomOf` side effect is public** (NavSystem.cs:231-236). See (a).
2. **`MoveEnd` sends a pursuer to a per-tick re-search** (NavMover.cs:430-435). It is driven by the `maxCost = 1` ray
   and disables progress detection. See (b).
3. **`NavMover.Reset` leaves state behind** (NavMover.cs:203-222). It does not clear `_waitFrom`/`_yieldFrom` (they
   are hashed) or `Ignore`/`SetTarget`. This is deterministic, but stale values enter the hash after a reset; clear
   them for hygiene.
4. **Two OneWay door judgements can disagree.** The planner judges a locked OneWay door from the source room's
   centre (`NavPlanner.DoorLets`), while `AtDoor` judges it from the fighter's position (`DoorState.CanOpen`). In a
   non-convex room they disagree and cost a `DoorShut` path error plus a shun. This is documented as [L]; it is noted
   here only because it feeds Important 1.
5. **A respawned player's old body keeps its entries.** `RespawnPlayer` removes the old body through
   `Combat.Remove`, which does not go through `ScriptCharacters.Removed`, so `NavSystem._hints` (and `_targets`) keep
   the old body. It stays hashed, but identically in fresh and retried worlds. Not verified that the player is
   outside `ScriptCharacters`; worth a check.

## Recommendations

- Fix Important 1 before merge (two lines and one unit test). The minors can be parked for 5b-3, which will
  re-touch pursuit and combat movement.
- Fold minors 2 and 3 into one "moving goal" pass when 5b-3 adds combat manoeuvring on navigation.

## Declined to judge

- **Pursuit errands end at their first path error**, including `NoProgress` after 60 ticks blocked by a crowd. Set
  aside because the ruling "Path errors" is explicit about it.
- **The partner-cop stage tests `ai2_movetoflag` from where the cops stand**, not their job legs from the legs'
  starts. Set aside because the plan's Task 11 brief defines the stage that way; it is weaker evidence than walking
  the job itself.
- **Combat state movement is still the straight sparring mover** (no `MoveTo`). Set aside because it is out of the
  5b-2 scope (5b-3).
- **The CHAR NoPath script is never run** (Amended in Task 8 [L]). I accepted the ruling and did not re-verify it in
  the leak.
- **Wall-clock assertions in NavRealDataTests** (median < 1 ms). Already parked in task-10-review.

## Assessment

**Ready to merge? With fixes.** The fix is Important 1, two lines plus a test.

**Reasoning:** The integration is sound. Determinism, the budget and fair queueing, retry equality, door handling,
the 5b-1 pursuit and hearing rules, layering and the allow-lists all hold up. The one cross-task defect is that
per-fighter shun and target state is never cleared when a pursuit errand ends. Since Task 7, that state also feeds
the pursuit decision's path distance, so a door jammed mid-chase in levels 1-2 can be refused by that AI for the rest
of its life.
