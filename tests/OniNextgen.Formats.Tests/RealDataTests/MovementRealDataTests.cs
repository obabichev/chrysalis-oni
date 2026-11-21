using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The movement rules against the real collections (docs/formats/movement.md §9 oracles).</summary>
public class MovementRealDataTests
{
    /// <summary>Every (state, type) the controller asks for, by state group (CharacterController.WantedType, plus Fly from the ground).</summary>
    private static readonly (S[] States, T[] Types)[] Requests =
    {
        (new[] { S.Standing }, new[] { T.Jump, T.CrouchForward, T.Crouch, T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.WalkStart, T.RunStart, T.Fly }),
        (new[] { S.RunStart }, new[] { T.Jump, T.CrouchForward, T.Run, T.OneStepStop, T.Fly }),
        (new[] { S.RunningLeftDown, S.RunningRightDown }, new[] { T.Jump, T.CrouchForward, T.RunStop, T.CrouchRun, T.Walk, T.Run, T.Fly }),
        (new[] { S.WalkingLeftDown, S.WalkingRightDown }, new[] { T.WalkStop, T.Walk, T.Run, T.Fly }),
        (new[] { S.Crouch, S.CrouchStart }, new[] { T.Stand, T.Crouch, T.CrouchTurnLeft, T.CrouchTurnRight, T.CrouchWalk, T.CrouchRun, T.Fly }),
        (new[] { S.CrouchWalk, S.CrouchRunLeft, S.CrouchRunRight }, new[] { T.Run, T.Crouch, T.CrouchWalk, T.CrouchRun, T.Fly }),
        (new[] { S.RunSlide }, new[] { T.Crouch, T.Run, T.Stand, T.Fly }),
        (new[] { S.Flying, S.FlyingForward, S.Falling, S.FallingForward }, new[] { T.Fly, T.FallingFlail, T.Land, T.LandForward, T.LandHard }),
    };

    /// <summary>
    /// The holes, identical for every player class of both data sets and both varients, each with the rule that covers it:
    /// CrouchStart → the crouch continues to Crouch first (settle type at the animation's end); CrouchWalk + Run → settle
    /// into the crouch, stand, then run; CrouchWalk + Crouch → R-Hole-Type (crouch_idle); Flying* + LandHard → Land.
    /// </summary>
    private static readonly string[] DocumentedHoles =
    {
        "CrouchStart/CrouchTurnLeft", "CrouchStart/CrouchTurnRight", "CrouchStart/CrouchWalk", "CrouchStart/CrouchRun",
        "CrouchWalk/Run", "CrouchWalk/Crouch", "Flying/LandHard", "FlyingForward/LandHard",
    };

    private static PlayerSetup Konoko(string folder)
    {
        using var data = GameData.Open(folder);
        return PlayerLoader.Load(data, 1)!;
    }

    private static string? Pick(MovementSet set, S state, T type, AnimationVarient varient = AnimationVarient.None) =>
        set.Choose(state, type, varient, new Random(1))?.Animation.ShortName;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_player_class_has_every_requested_move_or_a_documented_fallback()
    {
        int classes = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in data.LevelNumbers)
            {
                var player = PlayerLoader.Load(data, level);
                Assert.True(player is not null, $"{set} level {level}: no player start");
                Assert.Equal(AirPhysics.Konoko, player!.Air);
                foreach (var varient in new[] { AnimationVarient.None, AnimationVarient.Sprint })
                {
                    var holes = Requests.SelectMany(r => r.States.SelectMany(s => r.Types.Select(t => (s, t))))
                        .Where(p => player.Moves.Choose(p.s, p.t, varient, new Random(1)) is null)
                        .Select(p => $"{p.s}/{p.t}").ToList();
                    Assert.True(DocumentedHoles.SequenceEqual(holes),
                        $"{set} level {level} {player.Character.ClassName} {varient}: holes {string.Join(", ", holes)}");
                }
                Assert.Equal("KONOKOcrouch_idle", player.Moves.ChooseIgnoringState(T.Crouch, AnimationVarient.None, new Random(1))!.Animation.ShortName);
                // R-CutsceneStand: whatever the varient (combat mode, a weapon, sprint, panic), the Stand from any state
                // is a standing loop, never the Combat lying loops (fallen_back/_front, also Stand loops); Crouch alike.
                var random = new Random(1);
                foreach (var varient in new[] { AnimationVarient.None, AnimationVarient.Combat, AnimationVarient.Sprint | AnimationVarient.Combat,
                             AnimationVarient.Combat | AnimationVarient.RightPistol, AnimationVarient.Combat | AnimationVarient.RightRifle,
                             AnimationVarient.Panic | AnimationVarient.Combat })
                for (int i = 0; i < 50; i++)
                {
                    Assert.Equal(S.Standing, player.Moves.ChooseIgnoringState(T.Stand, varient, random)!.Animation.ToState);
                    Assert.Equal(S.Crouch, player.Moves.ChooseIgnoringState(T.Crouch, varient, random)!.Animation.ToState);
                }
                classes++;
            }
        }
        Assert.Equal(28, classes);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_lookups_match_the_survey_oracles()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var moves = Konoko(folder).Moves;
            Assert.Equal("KONOKOrun1stepa", Pick(moves, S.Standing, T.RunStart));
            Assert.Equal("KONOKOrunstart", Pick(moves, S.RunStart, T.Run));
            Assert.Equal("KONOKOrun_rt", Pick(moves, S.RunningRightDown, T.Run));
            Assert.Equal("KONOKOrun_lt", Pick(moves, S.RunningLeftDown, T.Run));
            Assert.Equal("KONOKOrun1stepb", Pick(moves, S.RunStart, T.OneStepStop));
            var stop = moves.Choose(S.RunningLeftDown, T.RunStop, AnimationVarient.None, new Random(1))!;
            Assert.Equal(("KONOKOrunstop", (int?)10, false), (stop.Animation.ShortName, stop.ShortcutLength, stop.ReplaceAtomic));
            var walkToRun = moves.Choose(S.WalkingRightDown, T.Run, AnimationVarient.None, new Random(1))!;
            Assert.Equal(("KONOKOrun_rt", (int?)15, true), (walkToRun.Animation.ShortName, walkToRun.ShortcutLength, walkToRun.ReplaceAtomic));
            Assert.Equal("KONOKOwalk_stop_lt", Pick(moves, S.WalkingLeftDown, T.WalkStop));
            Assert.Equal("KONOKOwalk_stop_rt", Pick(moves, S.WalkingRightDown, T.WalkStop));
            var jump = moves.Choose(S.RunStart, T.Jump, AnimationVarient.None, new Random(1))!;
            Assert.Equal(("KONOKOjump_fw_start", true), (jump.Animation.ShortName, jump.ReplaceAtomic));
            foreach (var state in new[] { S.Standing, S.RunningLeftDown, S.WalkingRightDown, S.Crouch, S.CrouchRunLeft })
                Assert.Equal("KONOKOjump_idle", Pick(moves, state, T.Fly));
            Assert.Equal("KONOKOjump_fw_idle", Pick(moves, S.FlyingForward, T.Fly));
            Assert.Equal("KONOKOjump_fw_land_fw", Pick(moves, S.FlyingForward, T.LandForward));
            Assert.Equal(S.RunningLeftDown, moves.Animations.First(a => a.ShortName == "KONOKOjump_fw_land_fw").ToState);
            Assert.Null(Pick(moves, S.Flying, T.LandHard));
            Assert.Equal("KONCOMjump_land_hd", Pick(moves, S.Falling, T.LandHard));
            Assert.Equal("KONCOMcrouch_fw", Pick(moves, S.RunningLeftDown, T.CrouchForward));
            Assert.Equal("KONOKOrun_slide", Pick(moves, S.RunningLeftDown, T.CrouchForward, AnimationVarient.Sprint));
            Assert.Equal(new[] { "KONOKOidle1", "KONOKOidle2" },
                moves.Candidates(S.Standing, T.Stand, AnimationVarient.None).Select(c => c.Animation.ShortName).OrderBy(n => n));
            Assert.Null(Pick(moves, S.CrouchWalk, T.Crouch));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_distances_match_the_survey()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            var moves = Konoko(folder).Moves;
            float Distance(string name) => moves.Animations.First(a => a.ShortName == name).Velocities.Sum(v => v.Y);   // forward
            int Frames(string name) => moves.Animations.First(a => a.ShortName == name).FrameCount;
            Assert.Equal(16.8f, Distance("KONOKOrun_lt"), 1);
            Assert.Equal(19, Frames("KONOKOrun_lt"));
            Assert.Equal(38.3f, Distance("KONOKOrun_slide"), 1);
            Assert.Equal(30.8f, Distance("KONCOMcrouch_fw"), 1);
            Assert.Equal(13.5f, Distance("KONOKOrun1stepa") + Distance("KONOKOrunstart"), 1);
            Assert.Equal(30, Frames("KONOKOrun1stepa") + Frames("KONOKOrunstart"));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_runs_jumps_lands_and_stops_on_a_flat_floor()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var player = Konoko(folder);
            var d = new ControllerDriver(player.Moves, BoxCollisionWorld.Flat(), settings: player.Settings);
            d.Idle(60).Run(Move(North), 180);
            Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt", "KONOKOrun_lt" },
                d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
            Assert.InRange(d.Controller.Velocity.Length(), 0.8f, 1.0f);
            d.Run(Move(North, jump: true), 1);
            Assert.Equal("KONOKOjump_fw_start", d.Controller.Animation.ShortName);
            d.RunUntil(Move(North), c => c.OnFloor && c.Animation.Type == T.LandForward);
            Assert.Equal("KONOKOjump_fw_land_fw", d.Controller.Animation.ShortName);
            d.Idle(120);
            Assert.True(d.Controller.OnFloor, set);
            Assert.Equal(0f, d.Controller.Position.Y);
            Assert.Equal(S.Standing, d.Controller.State);
            Assert.Equal(MovementMode.Standing, d.Controller.Mode);
        }
    }
}
