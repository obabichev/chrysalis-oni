using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Task 7's end: a level's real scripts, classes, profiles, kits and guns run on from a save, with a technique, a shot and a route live at a save
/// (spec §8.4). What it does not prove: the floor is flat (no level geometry, door collision or pieces, so a route's walls are not there), Konoko stands
/// still with no input, and no driver is live at a save. A played level is Task 9's check.
/// </summary>
public class AiStateRealDataTests(ITestOutputHelper output)
{
    /// <summary>How long a level may take to bring one thing about before the test says it could not.</summary>
    private const int Cap = 3000;

    /// <summary>A technique counts from this tick: on the first ticks everyone has only just chosen. A route does not wait: on level 12 they are over by then.</summary>
    private const int Settle = 30;

    /// <summary>
    /// Every story character of the level but the neutrals spawned, then placed on the flat floor in rings round Konoko (spawned where their placement says they would fall to
    /// their death), sent at her by <c>ai2_attack</c>. She is made to last and stands still.
    /// </summary>
    private static LevelWorld Fight(LevelData level, BoxCollisionWorld collision)
    {
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        // Not the neutrals: one walks up to her, takes a driver and holds it for ever, as she does not answer; a load drops a driver until Task 9 (see Drivers).
        foreach (var p in level.Placements.Where(p => !p.IsPlayer && !level.Characters.Neutrals.ContainsKey(p.NeutralId))) world.Characters.Spawn(p.Name, force: true);
        var her = world.Player!;
        her.SetHealth(100_000);
        world.Scripts.Execute("ai2_allpassive 0");
        int i = 0;
        foreach (var (c, brain) in world.Ai.Ais.ToList())
        {
            float radius = 24 + 14 * (i / 10), angle = (i % 10) * MathF.Tau / 10 + i / 10 * 0.3f;
            c.Fighter.Controller.Teleport(her.Position with { X = her.Position.X + radius * MathF.Sin(angle), Z = her.Position.Z + radius * MathF.Cos(angle) });
            brain.Passive = false;
            world.Scripts.Execute($"ai2_attack {c.Name} 0");
            i++;
        }
        return world;
    }

    /// <summary>
    /// Who has a driver at the save that a load drops until Task 9 links it (Fighter.Driver is pending): that fighter's brain then thinks where the driver would, and the
    /// worlds part (seen here on a neutral on the first tick after a load). A film's driver is linked by CharacterOverrides.VisitState, so it does not count.
    /// </summary>
    private static string Drivers(LevelWorld w) => string.Join(", ", w.Combat.Fighters.Where(f => f.Driver is not null && w.Overrides.Find(f)?.Film is null).Select(f => $"{w.NameOf(f)} ({f.Driver!.GetType().Name})"));

    private sealed class Tally
    {
        public int Hits;
    }

    private static bool InTechnique(LevelWorld w) => w.Tick >= Settle && w.Ai.Ais.Any(a => a.Character.Fighter.Alive && a.Brain.Melee.Current is not null);

    /// <summary>A living gunman that has fired, with its weapon firing or cooling at the save.</summary>
    private static bool Shooting(LevelWorld w) => w.Ai.Ais.Any(a => a.Character.Fighter.Alive && a.Brain.ShotsFired > 0 && a.Character.Fighter.Weapon is { Phase: WeaponPhase.Firing or WeaponPhase.Cooldown });

    /// <summary>A melee blow landed on the tick just stepped: last tick's list is what the next Perception reads.</summary>
    private static bool Struck(LevelWorld w) => w.Combat.Hits.Count > 0;

    private static bool OnRoute(LevelWorld w) => w.Ai.Ais.Any(a => a.Character.Fighter.Alive && (a.Brain.Errand ?? a.Brain.Current)?.Nav is { Route: not null, State: NavMoveState.Walking });

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_scripted_fight_on_a_real_level_runs_on_from_a_save()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 8, 12 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                float y = level.Player!.Placement.Position.Y;
                var world = Fight(level, BoxCollisionWorld.Flat(y));
                var fresh = () => new LevelWorld(level, BoxCollisionWorld.Flat(y), BoxCollisionWorld.Flat(y), new LevelWorldOptions { AutoDismissModals = true });
                int spawned = world.Ai.Ais.Count();
                var tally = new Tally();
                PlayerInput Count(LevelWorld w)
                {
                    if (ReferenceEquals(w, world)) tally.Hits += w.Combat.Hits.Count;
                    // A script may name a neutral at any time (level 8's lobby): hostile, it never takes a driver. Done alike in both worlds.
                    foreach (var (c, _) in w.Ai.Ais)
                        if (w.Neutrals.BehaviorOf(c) is not null && !Teams.Hostile(c.Fighter.Team, w.Player!.Team)) c.Fighter.Team = Teams.Syndicate;
                    return default;
                }
                var left = new Dictionary<string, Func<LevelWorld, bool>> { ["technique"] = InTechnique, ["shot"] = Shooting, ["route"] = OnRoute };
                while (left.Count > 0)
                {
                    bool Ready() => left.Values.Any(live => live(world)) && Drivers(world).Length == 0;
                    int waited = 0;
                    while (!Ready() && waited++ < Cap) TwinRun.Steps(world, 1, Count);
                    var ais = world.Ai.Ais.ToList();
                    var at = left.Where(e => e.Value(world)).Select(e => e.Key).ToList();
                    output.WriteLine($"{set} level {number}, tick {world.Tick} (waited {waited}), live: {string.Join(" ", at)}; {spawned} spawned, {ais.Count} there, {ais.Count(a => a.Character.Fighter.Alive)} alive, " +
                                     $"{ais.Count(a => a.Character.Fighter.Alive && a.Brain.Fighting)} fighting and alive, {ais.Count(a => a.Character.Fighter.Alive && a.Brain.Melee.Current is not null)} in a technique, " +
                                     $"{ais.Count(a => (a.Brain.Errand ?? a.Brain.Current)?.Nav?.Route is not null)} on a route, {ais.Sum(a => a.Brain.ShotsFired)} shots, {tally.Hits} melee hits, {world.GhostsNow().Count()} ghosts");
                    Assert.True(Ready(), $"{set} level {number}: no {string.Join(" or ", left.Keys)} without a driver in {Cap} ticks; driven: {Drivers(world)}");
                    foreach (string name in at) left.Remove(name);
                    TwinRun.CheckNow(world, fresh, Count, ticks: 200);
                }
                // A blow landing on the very tick of a save, if the level gives one soon: reported, not required (vanilla level 12 gave none in 3000 ticks).
                int forHit = 0;
                while (!(Struck(world) && Drivers(world).Length == 0) && forHit++ < Cap / 3) TwinRun.Steps(world, 1, Count);
                bool struck = Struck(world) && Drivers(world).Length == 0;
                output.WriteLine($"{set} level {number}, tick {world.Tick}: a melee hit at the save: {struck}");
                if (struck) TwinRun.CheckNow(world, fresh, Count, ticks: 200);
                output.WriteLine($"{set} level {number}: twin agreed to tick {world.Tick}, {world.Capture("test").ToBytes().Length / 1024} KB, {tally.Hits} melee hits");
            }
        }
    }
}
