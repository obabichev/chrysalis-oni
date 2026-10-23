using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using static OniNextgen.Formats.Tests.Simulation.AiStartleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Panic (ruling "Panic"; ai.md §3): non-combatants cower instead of fighting or pursuing.</summary>
public class AiPanicTests
{
    private static readonly CombatProfile Civilian = CombatProfile.BuiltIn with { Panic = new CombatPanic(600, 600, 600, 600) };

    [Fact]
    public void A_non_combatant_panics_on_sight_for_600_to_900_ticks_and_returns_to_its_job()
    {
        // The built-in profile (as CMBT 0 [L]): sight 600, plus up to half of it again [L]; its alert does not change.
        var (brain, guard, konoko, _) = Speaker(nonCombatant: true);
        konoko.Controller.Teleport(new Vector3(0, 0, 50));
        brain.Think(guard, false, false);
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal((AiState.Panic, CharacterAlert.Low, AiAwareness.Alerted), (brain.State, brain.Alert.Level, brain.Awareness));
        Assert.InRange(brain.PanicUntil, 600, 900);
        var d = brain.Think(guard, false, false);
        Assert.Null(d.Fight);
        Assert.StartsWith("panic ", d.Activity);
        Run(brain, guard, brain.PanicUntil);
        Assert.Equal(AiState.Panic, brain.State);
        Run(brain, guard, 1);
        Assert.Equal(AiState.Job, brain.State);

        // Beyond its enemy range (100 without a NEUT) a sight does not frighten it; neither does a glimpse.
        var (far, guard2, konoko2, _) = Speaker(nonCombatant: true);
        konoko2.Controller.Teleport(new Vector3(0, 0, 150));
        far.Think(guard2, false, false);
        far.See(konoko2, Sighting.Sight, true);
        konoko2.Controller.Teleport(new Vector3(0, 0, 50));
        far.Think(guard2, false, false);
        far.See(konoko2, Sighting.Glimpse, true);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (far.State, far.Alert.Level));

        // Its cause leaving the world ends the panic 180 ticks later [L].
        var (gone, guard3, konoko3, _) = Speaker(nonCombatant: true);
        gone.Hurt(konoko3, melee: true);
        Run(gone, guard3, 10);
        gone.Forget(konoko3);
        Assert.Equal(gone.Clock + AiBrain.PanicStopTicks, gone.PanicUntil);
        Run(gone, guard3, AiBrain.PanicStopTicks + 1);
        Assert.Equal(AiState.Job, gone.State);
    }

    [Fact]
    public void A_non_combatant_profile_panics_600_for_every_cause()
    {
        foreach (var cause in new Action<AiBrain, Fighter>[]
        {
            (b, k) => b.See(k, Sighting.Sight, true),
            (b, k) => b.Hear(Heard(AiSoundType.Gunshot, k), true),
            (b, k) => b.Hear(Heard(AiSoundType.Melee, k), true),
            (b, k) => b.Hurt(k, melee: true),
            (b, k) => b.Hurt(k, melee: false),
        })
        {
            var (brain, guard, konoko, _) = Speaker(nonCombatant: true, combat: Civilian);
            konoko.Controller.Teleport(new Vector3(0, 0, 50));
            brain.Think(guard, false, false);
            cause(brain, konoko);
            Assert.Equal(AiState.Panic, brain.State);
            Assert.InRange(brain.PanicUntil, 600, 900);
        }
        foreach (var calm in new[] { AiSoundType.Unimportant, AiSoundType.Interesting, AiSoundType.Danger })
        {
            var (brain, guard, konoko, _) = Speaker(nonCombatant: true, combat: Civilian);
            konoko.Controller.Teleport(new Vector3(0, 0, 50));
            brain.Think(guard, false, false);
            brain.Hear(Heard(calm, konoko), true);
            Assert.Equal((AiState.Job, CharacterAlert.Low), (brain.State, brain.Alert.Level));
        }
    }

    [Fact]
    public void Panic_turns_away_plays_the_panic_varient_and_never_blocks()
    {
        // Two non-combatant Syndicate civilians 40 units in front of Konoko, facing her: "civilian" has the panic idle,
        // "calm" none (it crouches instead). Konoko is invincible and stands still.
        var plain = CombatDriver.Konoko;
        var calm = plain with
        {
            Name = "calm",
            Moves = new MovementSet(plain.Moves.Animations.Where(a => (a.Varient & AnimationVarient.Panic) == 0).Concat(plain.Moves.Overlays)),
        };
        CharacterPlacement Civilian(uint id, string name, string cls, float x) =>
            new(id, cls, name, "", new Vector3(x, 0, 40), 180, CharacterFlags.NotInitiallyPresent | CharacterFlags.NonCombatant,
                CharacterTeam.Syndicate);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn civilian\nai2_spawn calm\nchr_invincible 0 1\n}" },
            placements: new[] { LevelWorlds.Player(), Civilian(2, "civilian", LevelWorlds.PlayerClass, -15),
                Civilian(3, "calm", "calm", 15) },
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = plain, ["calm"] = calm }));
        world.Start();
        var civilian = world.Characters.Find(BslValue.Of("civilian"))!;
        var still = world.Characters.Find(BslValue.Of("calm"))!;
        var brain = (ScriptedBrain)civilian.Brain;
        for (int i = 0; i < 300; i++)
        {
            world.Step();
            Assert.False(brain.Fighting);
            Assert.NotEqual(AnimationType.Block, civilian.Fighter.Controller.Animation.Type);
        }
        Assert.Equal(AiState.Panic, brain.State);
        Assert.True(civilian.Fighter.Controller.PanicVarient);
        Assert.Equal("TRAMKONPANidle1", civilian.Fighter.Controller.Animation.Name);
        float away = MathF.Atan2(civilian.Fighter.Position.X - world.Player!.Position.X, civilian.Fighter.Position.Z - world.Player.Position.Z);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(civilian.Fighter.Facing - away, 2 * MathF.PI)), 0, 0.2f);
        Assert.Equal(AiState.Panic, ((ScriptedBrain)still.Brain).State);
        Assert.False(still.Fighter.Controller.PanicVarient);
        Assert.Equal(AnimationState.Crouch, still.Fighter.Controller.State);
    }

    [Fact]
    public void Panic_whimpers_every_1500_to_2000_ticks()
    {
        // Hurt again every 600 ticks, it panics on: the cower line 45 ticks in, then every 1500–2000 [L].
        var (brain, guard, konoko, said) = Speaker(nonCombatant: true);
        for (int i = 0; i < 8; i++)
        {
            brain.Hurt(konoko, melee: true);
            Run(brain, guard, 600);
        }
        Assert.Equal(AiState.Panic, brain.State);
        var ticks = said.Select(s => int.Parse(s["cower ".Length..])).ToList();
        Assert.All(said, s => Assert.StartsWith("cower ", s));
        Assert.Equal(AiBrain.CowerLineFirst, ticks[0]);
        Assert.InRange(ticks.Count, 3, 4);
        Assert.All(ticks.Zip(ticks.Skip(1)), p => Assert.InRange(p.Second - p.First, AiBrain.CowerLineMin, AiBrain.CowerLineMax - 1));
    }
}
