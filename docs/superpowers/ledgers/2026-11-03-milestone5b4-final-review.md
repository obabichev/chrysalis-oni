# Final whole-branch review: m5b4-guns at 905597d

Paths are at 905597d. "Measured" means I ran it. Nothing in the worktree changed. Runs used copies from `git archive` in `scratchpad/demo/m5b4-guns/review-work/`, with probe tests added only there (`ReviewGunProbeTests.cs` and one probe in the copy of `NavRealDataTests.cs`). Timings were taken at load 7-12, with other check runs active.

## Verdict: fix first, small

No blocker. I found no way for the gun AI to make a level unwinnable or soft-locked.

Fix finding 1 (a dodge roll goes past its ledge probe) and finding 2 (two steps skip the ledge guard), about 10 lines in all. These are the unfinished parts of earlier findings M2 (review 5-8) and M5 (review 1-4). Then re-run the unit tests and the ai and range checks, and merge. The rest can follow on main.

## Findings

### Important

**1. A dodge roll travels about twice as far as its ledge probe.**
- Where: `src/OniNextgen.Simulation/Ai/Combat/FireDodge.cs:24` (`RollProbe = 15`), `:110`, `:116`. `docs/formats/ai.md:857` says "probed as far as it would go".
- Measured, flat floor, real classes, her w2 from 60 units: striker_easy_1 29.2, thug_wh_1 29.6 and striker_med_1 29.0 units sideways within 60 ticks of the dodge. The probe checks 15 + 3.5 (radius) = 18.5.
- Scenario: a striker 20-28 units from an unrailed edge is fired on, the ground check passes, and it rolls off. A fall above 45 units hurts and above 135 kills (40 health on this class). Its die script still runs, so this is no soft-lock, but it can land somewhere off the route, and an enemy rolling off a balcony looks wrong.
- Not reproduced at a real ledge: the distance is measured, the fall is read from the code.
- Fix: do not just raise the constant, because `Walkable` also refuses walls, and most corridors would then lose the dodge. Instead: `canRoll = hasAnimation && Walkable(30)`, and otherwise the sideways run with its existing probe. Add a ledge test at 25 units. Run the roll path on real classes, since the synthetic set has no roll.

### Minor

**2. Earlier finding M5 is only partly fixed: two gun-body steps skip the ledge guard.**
- Where: `src/OniNextgen.Simulation/Level/ScriptedBrain.cs:439-443` (shoot-back) and `:476` (make-sure) return `Gun.Hold` directly, without `GunAi.OnGround` or the route that `Shoot` uses (`:565-577`).
- Scenario: a w5 gunman (half minimum 35) kills an AI enemy at 25 units, then backs straight away for up to 90 ticks of make-sure, off a ledge. A w6 gunman whose target dies beyond 50 units walks straight ahead the same way.
- Reach: w5, w6, w9, so mostly later levels.
- Fix: pass both through `GunAi.OnGround`, as `Shoot` does.

**3. A gun run re-plans its whole route every tick during lost contact (a side effect of the fix for review 5-8's I5).**
- Where: `ScriptedBrain.cs:424` drops the errand, because the "lost contact" decision has neither MoveTo nor Fight. `:449` then calls `NoGun`, and `GoTo` (`:851`) builds a new `PathFollower` and `NavMover`, which plan again.
- Scenario: for up to 180 ticks a blinded runner does one unbudgeted room-graph plan and one grid search per tick. If the tick's budget is used up it stands, re-queued each tick with a newer request tick. The test `Losing_sight_on_its_run_keeps_the_run_and_the_one_roll` does not see this.
- Read from the code, not measured.
- Fix at `:424`: `&& !(decision.State == AiState.Combat && Search.Item is not null)`.

**4. Decision: a cloaked Konoko is still found by D9.**
- Where: `src/OniNextgen.Simulation/Ai/AiBrain.cs:981`, new in this branch (main's `LostContact` left LastKnown alone). The interaction appears with main's R-Cloak.
- Scenario: she cloaks mid-fight and the trigger is released at once (correct). 180 ticks later the AI is sent to her true position, once.
- Original: ai.md's D9 has no cloak exception; I could not check this against the original.
- Modern: skip the update while she is `Unseen`, so the AI goes to where it last saw her. Recommended: modern, one condition.

**5. Decision: Barabus stops fighting hand to hand at 10-30 units.**
- Where: `src/OniNextgen.Simulation/Ai/Combat/CombatChoice.cs:31`, with the `_ => Shoot` fallback.
- CMBT 9's short band is 30 and its behaviour BarabasMelee. w11's minimum of 20 makes `tooClose` true only under 10. On main the ShortRange switch gave melee in the whole band.
- Scenario: the level 3 opening fight and level 8: she closes to 20 units and he fires the cannon. He is the only character affected: the other ShortRange, MediumRange and AlwaysMelee profiles are unarmed or unused.
- This follows the plan's interim rule ("boss behaviours hold and fire") but is a player-visible change from main.
- Recommended: return `CombatMode.Melee` for the three boss `*Melee` behaviours, keeping the interim log line.

**6. The reason given for the 5000-health striker is wrong (`scripts/ai-scenarios/level3.txt:30`, ledger Task 11).** See section 7 below. No real defect is hidden, but correct the comment and the checklist's expectation.

**7. The 1 ms budget test is a hard wall-clock assertion.** `tests/OniNextgen.Formats.Tests/RealDataTests/NavRealDataTests.cs:651`. See section 4 below. Make it the best of 3 attempts, or run it only in a sequential check.

**8. Process.**
- The ledger's final checks are at 7f58f5b. 905597d then merged 71 main files, including shields, cloak and the hit-flash changes.
- I ran `dotnet test` on an archive of 905597d: 2332 passed with real data (my probes excluded).
- Logs in `scratchpad/demo/m5b4-guns/final/` show walk, duel, range, script and playthrough being re-run at the head; I did not read them as results. Merge only once those are green.
- Done-when 5 (FPS of at least 60 after `--settle=300` in levels 1-4) has not been run, and Done-when 6 (the user's feel test) is pending.

**9. Already on main: shots a force shield fully absorbs post no contact.** `src/OniNextgen.Simulation/Ai/AiSystem.cs:154,161` require damage above 0. A shielded AI (16 placements on levels 8, 9, 10, 14, 19) that she shoots from behind does not learn who hit it until the shield is gone, though her gunfire noise can still reach it. Low priority, not a gun-branch defect.

## Earlier findings, checked in the code

| Finding | Status |
|---|---|
| 1-4: I1, I2, I3, M1, M2, M3, M4 | Fixed |
| 1-4: M5 | Partly: `Shoot` is guarded, shoot-back and make-sure are not (finding 2) |
| 1-4: M6 | Pins present (sampled, not all read) |
| 5-8: I1, I2, I3, I4, M1, M3, M6, M7, M8, M9, M10, M11 | Fixed |
| 5-8: I5 | Fixed, with the side effect in finding 3 |
| 5-8: M2 | Partly: the run's probe follows its speed, the roll's does not (finding 1) |
| 5-8: M4, M5 | Not fixed, as ledgered. CMBT 10 has no placement, confirmed from the character data. M4 is at most 4 ticks |

## 1. Interactions with main's merged work

- **Path lock: sound.** A locked idle AI stays in Job and `NotifyCasual` returns early (`AiBrain.cs:672`). `free` is false while locked, so no dodge or shoot-back. A forced target is the only way out, as ruled. An alarm run, `ai2_dopath` and a revive clear `_lockKept`.
- **Cloak.** The trigger is released the same tick. Finding 4 is the one real leak. A non-focus definite contact on a cloaked character can be chosen by `SwitchTarget` for one tick. Negligible.
- **Shields and boss shields.** AI guns go through the same `Shielded` path as anyone's, and a boss shield always leaves at least 1 damage. A force-shielded target that takes nothing counts as "not hurt", so after 150 ticks a nearer contact may take over. Reasonable.
- **`chr_weapon_immune`.** A gunman will fire at an immune target for as long as it fights it. No shot event, no harm. The vat bots are the only users.
- **`chr_unstoppable`.** It never drops its gun. Fine.
- **Fall damage.**
  - Retreat: safe. It uses `Walkable` over the leg, then a nav route, and nav has no drops.
  - Dodge run: safe by its probe.
  - Roll: findings 1 and 2.
  - Falling to death is acceptable as a rare event: the die script runs. It should not be the common result of a dodge.
- **`ai2_followme`.** `FollowMe` resets the dodge and run. The leader is a friend of her followers, so the line of fire holds. Combat and return work as before.
- **Griffin.** Level 13: Syndicate, Unkillable, w6, CMBT 0. Level 19: Konoko's team, CMBT 16. Both go through the ordinary body; friend-safe fire protects her in level 19.
- **Neutrals.**
  - Syndicate → Neutral is hostile by the table, so strikers shoot scientists, as on main.
  - A neutral gunman (level 4's `alamo_thug_1`) does not count her as a friend and can fire through her. That is the [L] friend rule as written.
- **RogueKonoko.** The player's team comes from the placement (11, 13, 14, also 10 and 18). TCTF ↔ RogueKonoko is hostile and SecurityGuard → RogueKonoko is hostile. Same-team AIs (level 13's ghosts) treat her as a friend. By table and code this is correct. Those levels' runs in the levels check were errors=0, but no gunfight there was watched.

## 2. Soft-locks, story beats, level 1

Nothing found.

- **Script waits.** The level scripts have no wait on a death except die scripts and counters, which fire whoever does the killing. The other waits are `chr_wait_animtype` and level 19's `chr_wait_health Muro`.
- **Taking a required gun.** The only script waits on a weapon pickup are level 1's lessons. Those weapons are spawned by `weapon_spawn` after the block lesson; the room's droids are on her team and are not hostile. An AI cannot take them.
- **Retreat (CMBT 7).** Only level 8's 8 atrium fighters use it among the combatants. They run at most 1000 units in a straight line from where they began, can be shot, and fight when cornered. The TCTF `check_death` counter has no waiter. In a big room such a chase can last long, since a loop stays within the 1000. Not a lock.
- **Gun runs.** They end at 600 ticks or on a path error.
- **Level 1.**
  - `dum_train_shoot` and `dum_train_shoot2` are on team Konoko, so she is no threat to them and they neither dodge nor react.
  - `dum_train_block` (ninjabot, 40 % gun roll) fights before any weapon exists; the first is spawned after its lesson.
  - The ignoring dummies do not perceive her.
- **Cutscenes.** `AllPassive` stops brains and releases the trigger. `begin_cutscene` sets it. Scenes built from `input 0` + `letterbox` (level 1's alarm) do not, but armed AIs already fired during those on main, and such scenes guard with `ai2_makeignoreplayer` (new events only). Not new.
- **Unwinnable by killing allies.**
  - Kerr (level 14): `kerr_died` loses the level, and he is hostile to TCTF. He is passive and could be shot on main too. Not new.
  - Level 19's and level 8's counters only spawn the next wave.
- **`sniper1`'s out-of-ammo script** now runs, and it walks off when dry. That is the data's intent.

Limit: this comes from reading scripts plus the existing checks, whose legs use cheats. No run played a level through a real gunfight.

## 3. Fairness and difficulty

Applied as ai.md says: (BestAimingAngle + group error) × 1.2 / 1 / 0.6, and not the emitter cone.

**But that factor barely changes what the player feels.** Measured, one striker_easy_1 with w2_sap, standing target, 20 seeds × 900 ticks, flat floor, damage per second:

| Range | Easy | Normal | Hard |
|---|---|---|---|
| 33 | 21.2 | 21.2 | 20.6 |
| 60 | 15.2 | 15.7 | 15.8 |
| 100 | 10.2 | 10.1 | 10.4 |
| 150 | 6.0 | 6.9 | 7.0 |
| 300 | 1.6 | 1.6 | 1.5 |

- w2's emitter cone (4° + 1° × 3) dominates. Multiplying `self.Inaccuracy` by the factor as well was tried and changes little (Hard +1-3 %, Easy −5 % at 33), so I do not recommend it.
- What actually separates the difficulties: Easy's 1.3 × her health (12.3 s against 9.4 s at 33 units); Hard's 1.25 × enemy health and its class upgrades (not measured).
- `The_difficulty_scales_the_aim_and_harder_hits_more` (`GunScenarioTests.cs:50`) holds at its 150 units, but the order flips at 33 and 300. Say so in ai.md, so that nobody expects Hard to shoot straighter.

The flat 9.4 s agrees with the ledger's 8.8 s in level 3. Against that:
- A striker has 40 health and w1 does 8-10, so it needs 5 hits, about 50 ticks at full cadence (measured).
- A standing target is the worst case, and range drops the damage fast.

I see no defect. Whether 200 health feels right is the user's call, and I could not compare with the original. Sustained w2 also knocks her down and takes her gun (ledger and `level3.txt`), which is a line to add to the feel test.

## 4. Performance

- **Budget test, median think in ms, Debug, 3 runs each, load about 10:** main 0.38-0.40 (AE) / 0.32-0.35 (vanilla); branch 0.69-0.72 / 0.56-0.57. The gun AI adds about 0.3 ms even with nobody firing (about 8 µs per AI per tick). That is why the margin shrank.
- **Is it flaky by design?** Yes. It is a wall-clock median asserted as a hard failure, running in the parallel suite, and the ledger's load dependence (0.90 at load 13, one failure in 5 at load 60-90) is what that gives. It passed inside my full run. It should not fail the suite on a loaded machine: use the best of 3 attempts, or a sequential check. It also measures no gunfire, since every AI ignores the player.
- **Probe of a real firefight (Release, every placement spawned, hostile, flat floor), whole-tick median / p95 / worst in ms, branch (main):**
  - L2: 3.6-3.9 / 5.1-5.7 / 11-17 (3.6-3.8 / 6.0-6.2 / 9-12)
  - L8: 2.4-2.5 / 7.3 / 20-30 (3.1 / 5.8-6.5 / 11-23)
  - L19: 0.7 / 1.5 / 2.6-2.7 (0.7 / 1.4-1.5 / 4.6-5.0; few in combat)
- This is well inside 16.6 ms, with no rendering and no real collision. The worst ticks are noisy at this load. L8 spawned 62 AIs.
- Optional: a once-per-tick list of firing fighters would remove most of the idle cost in `FireDodge.Threat`.

## 5. The implementer's concerns

- **A knockdown costs the gun, with a 30 % roll to recover it: original per the docs.** DropWeapon on every standing knockdown is data (`weapons.md`), and GoForGunChance once per combat is [L] (`ai.md` §4.1). RunPickupChance adds a little. Main's scripted AIs never re-armed at all, so this is an improvement. Keep it; if the feel test finds gunmen too easy, the modern option is to always take a gun at its feet.
- **Konoko lying behind a crate is not seen: consistent with the rule.** All three target points come from the low capsule, and the sight ray is blocked (`AiVision`). I could not confirm it against the original. It lasts seconds, and in combat the lost-contact delay and D9 bring the AI to her. Not a defect.
- **Friendly-fire strays beyond the cap: original.** The [L] rule is 4 units and 8 high, and shots hit everyone. Our cone margin is stricter than the original. A friend walking into a shot in flight is the same. Keep it.

## 6. Determinism and save/load

Sound. A retry reloads the level, and only the player's continue is saved, so no gun state crosses a checkpoint. `Retry_mid_firefight_equals_a_fresh_load_at_that_save_point` covers it. A revive clears the run, dodge, knowledge and out-of-ammo flag; a stale `_firing` or `WildShotDue` is cleared by the first non-fight tick. Gun draws come from one seeded generator in fixed order, and removal-only dictionary walks do not affect order. Weak spot, as ledgered: no test proves Search, Dodge or the claims reach the hash, though by reading they do.

## 7. Test scenario changes

- **Striker with 5000 health: the stated reason is wrong, no defect is hidden.**
  - Her pistol needs 5 hits on 40 health, at least 48 ticks, so it cannot kill inside the 20 react ticks.
  - I ran the stage at real health (AE only). The shooting step began at tick 966, her first hit came at about 984, and it died at about 1119, with 0 dodges. It was reloading from about 990 to 1050, and dodges are ruled out during a reload, so the threat clock did not run. The scripted aimer then paused 72 ticks between shots, which is past the 30-tick memory.
  - `wait gun dodged` also reads false on a dead character, which is what made the stage fail.
  - So a dodge can be rare against a tapped pistol at real health. Against held w2 from a brain aiming by aim point it is reliable (40/40 at tick 21, flat floor). Correct `level3.txt:30` and soften the checklist's "they roll out of your bursts" for pistols.
- **Recep removed from the L2 hall: fine.** She has no die script, and walking into a shot in flight is the original rule. Crossing friends stay covered on real classes (`A_gunman_never_shoots_through_its_friend`) and by level 3's crossfire.
- **Charge stage ending dry: fine.** 15 rounds is the data's 50 % magazine. A charge reaching its stop is pinned on real classes with an infinite gun (63 units), not in a real level. Small gap.

## Could not verify

- The original engine's behaviour (the leaked source is not available); [L] claims are taken from the docs.
- Windowed FPS, and the feel test.
- A fall from a real ledge in a real level.
- Gunfights in levels 8-19 beyond reading the code and the existing levels-check lines.
- My probes ran on AE only, except the budget test.
