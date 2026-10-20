using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Placements, flags, paths, neutral behaviours, legacy setups and corpses against scripted-characters.md §17.</summary>
public class ScriptCharacterRealDataTests
{
    private static readonly OniNextgen.Formats.Domain.LoadOptions Strict = new() { Strict = true };

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 0.01f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Levels_1_and_2_have_the_surveyed_object_counts()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (var (level, chars, flags, paths, neutrals) in new[] { (1, 58, 146, 63, 32), (2, 39, 104, 40, 32) })
            {
                using var files = data.OpenLevel(level);
                var c = LevelCharacterDataLoader.Load(files, Strict);
                Assert.Empty(c.Issues);
                Assert.Equal(chars, PlacementLoader.Read(files.Level).Count);
                Assert.Equal(flags, LevelObjectLists.Read(files.Level).Flags.Count);
                Assert.Equal((paths, paths, neutrals), (c.PathsByName.Count, c.PathsById.Count, c.Neutrals.Count));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_path_and_neutral_of_every_level_decodes_exactly()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int paths = 0, neutrals = 0, minLength = int.MaxValue, maxLength = 0;
            var types = new Dictionary<PathPointType, int>();
            foreach (int level in data.LevelNumbers)
            {
                using var files = data.OpenLevel(level);
                var c = LevelCharacterDataLoader.Load(files, Strict);
                Assert.Empty(c.Issues);
                paths += c.PathsById.Count;
                neutrals += c.Neutrals.Count;
                foreach (var p in c.PathsById.Values.SelectMany(p => p.Points))
                    types[p.Type] = types.GetValueOrDefault(p.Type) + 1;
                if (files.Level.TryFind(LevelCharacterDataLoader.PathBinaryName, out int bina))
                    foreach (var o in Objc.Parse(Bina.ReadData(new InstanceRef(files.Level, bina)), "t").Objects)
                    {
                        minLength = Math.Min(minLength, o.Data.Length);
                        maxLength = Math.Max(maxLength, o.Data.Length);
                    }
            }

            Assert.Equal((994, 493, 76, 316), (paths, neutrals, minLength, maxLength));
            Assert.Equal(new Dictionary<PathPointType, int>
            {
                [PathPointType.Guard] = 978, [PathPointType.MovementMode] = 724, [PathPointType.MoveThroughFlag] = 525,
                [PathPointType.MoveToFlag] = 350, [PathPointType.MoveAndFaceFlag] = 315, [PathPointType.LoopFrom] = 312,
                [PathPointType.IgnorePlayer] = 293, [PathPointType.GlanceAtFlagFor] = 204, [PathPointType.Pause] = 173,
                [PathPointType.MoveNearFlag] = 149, [PathPointType.Scan] = 148, [PathPointType.Loop] = 129,
                [PathPointType.LookAtFlag] = 97, [PathPointType.WaitScript] = 50, [PathPointType.StopLooking] = 38,
                [PathPointType.FaceToFlagAndFire] = 34, [PathPointType.StopScanning] = 12, [PathPointType.StartScript] = 9,
                [PathPointType.FreeFacing] = 1,
            }, types);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_training_paths_dummy_and_neutral()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var c = LevelCharacterDataLoader.Load(files, Strict);

            var td3 = c.PathsByName["Train_TD_3"];
            Assert.Equal((7370u, 1, true), (td3.ObjectId, td3.PatrolId, td3.ReturnToNearest));
            Assert.Equal(new PathPoint[]
            {
                new(PathPointType.IgnorePlayer, Value: 1),
                new(PathPointType.MovementMode, Value: (int)PathMovementMode.Walk),
                new(PathPointType.Guard, Flag: 40, Frames: 600, Angle: 60),
                new(PathPointType.Guard, Flag: 41, Frames: 600, Angle: 60),
                new(PathPointType.LoopFrom, Value: 2),
            }, td3.Points);
            Assert.Equal(new PathPoint[]
            {
                new(PathPointType.Guard, Flag: 7024, Frames: 300, Angle: 30),
                new(PathPointType.MoveNearFlag, Flag: 7024, Distance: 20),
                new(PathPointType.Loop),
            }, c.PathsByName["patrol_train_throw2"].Points);
            Assert.Equal((9264u, 46), (c.PathsByName["patrol_train_throw2"].ObjectId, c.PathsByName["patrol_train_throw2"].PatrolId));
            var flash = c.PathsById[45];
            Assert.Equal((9259u, "patrol_dum_hit_flash"), (flash.ObjectId, flash.Name));
            Assert.Equal(new PathPoint[] { new(PathPointType.IgnorePlayer, Value: 1), new(PathPointType.MoveAndFaceFlag, Flag: 7023) },
                flash.Points);

            var dummy = PlacementLoader.Read(files.Level).Single(p => p.Id == 8693);
            Assert.Equal(("ninjabot", "dum_hit_flash", CharacterTeam.Syndicate, CharacterFlags.NotInitiallyPresent),
                (dummy.ClassName, dummy.Name, dummy.Team, dummy.Flags));
            Assert.Equal((10, CharacterJob.Patrol, 45, 3, 35, 0), (dummy.AdditionalHealth, dummy.Job, dummy.PatrolId,
                dummy.CombatId, dummy.MeleeId, dummy.NeutralId));
            Assert.Equal(new CharacterScripts("", "regen1", "", "", "hurt_dummy1", "", "", ""), dummy.Scripts);
            Near(new Vector3(-780.49f, -298.0f, -498.87f), dummy.Position);
            Assert.Equal(269.52f, dummy.FacingDegrees, 0.01f);

            var truck = c.Neutrals[18];
            Assert.Equal(("Talk_About_Truck", NeutralFlags.Uninterruptible), (truck.Name, truck.Flags));
            Assert.Equal((100f, 40f, 200f, 70f), (truck.TriggerRange, truck.TalkRange, truck.FollowRange, truck.EnemyRange));
            Assert.Equal(("civmale1_enemy", "gotoconsole", "none"), (truck.EnemySpeech, truck.AfterTalk, truck.RewardWeapon));
            Assert.Equal((0, 0, 0, 0), (truck.RewardClips, truck.RewardCells, truck.RewardHypos, truck.RewardOther));
            Assert.Equal(new NeutralLine(0, 202, 0, "c07_02_06civmale"), Assert.Single(truck.Lines));

            var levelObjects = LevelObjectLists.Read(files.Level);
            var flag = levelObjects.Flags.Single(f => f.FlagId == 7023);
            Near(new Vector3(-781.44f, -298.0f, -500.06f), flag.Position);
            Assert.Equal(221.01f, flag.Rotation.Y, 0.01f);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Legacy_setups_and_corpses_of_levels_1_and_2()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using (var files = data.OpenLevel(1))
            {
                var c = LevelCharacterDataLoader.Load(files, Strict);
                var player = Assert.Single(c.LegacySetups.Values);
                Assert.Equal((0, "konoko_generic", CharacterTeam.Konoko), (player.ScriptId, player.ClassName, player.Team));

                Assert.Equal((20, 19), (c.Corpses.Slots, c.Corpses.Dynamic));
                var corpse = Assert.Single(c.Corpses.Placed);
                Assert.Equal("generic_male_1", corpse.ClassName);
                Assert.Equal(set == "ae" ? "" : "lvl_1_Bay3_Cop_A_corpse.dat", corpse.Name);
                Near(new Vector3(419.58f, 51.55f, -627.26f), corpse.Position);
                // The pose decodes: 19 part matrices in level space, every row scaled by the class's 0.966.
                Assert.Equal(ScriptCharacterReaders.CorpseBones, corpse.BonePose!.Length);
                Near(new Vector3(421.1f, 50.4f, -623.2f), corpse.BonePose[18].Translation, 0.1f);
                Assert.All(corpse.BonePose, m =>
                {
                    Assert.Equal(0.966f, new Vector3(m.M11, m.M12, m.M13).Length(), 0.001f);
                    Assert.Equal(0.966f, new Vector3(m.M31, m.M32, m.M33).Length(), 0.001f);
                    Assert.True(Vector3.Distance(corpse.Position, m.Translation) < 12, $"part at {m.Translation}");
                });
            }
            using (var files = data.OpenLevel(2))
            {
                var c = LevelCharacterDataLoader.Load(files, Strict);
                Assert.Equal(new[] { 0, 1001, 1002, 1003, 1050, 1051, 1061, 1062, 1063, 1064 }, c.LegacySetups.Keys.OrderBy(k => k));
                var muro = c.LegacySetups[1050];
                Assert.Equal(("", 0, "muro_generic", CharacterTeam.TCTF, ""), (muro.Name, muro.FlagId, muro.ClassName, muro.Team, muro.Weapon));
                Assert.Equal(CharacterScripts.None, muro.Scripts);
                Assert.Equal(115, c.LegacySetups[1064].FlagId);

                Assert.Equal((20, 18), (c.Corpses.Slots, c.Corpses.Dynamic));
                Assert.Equal(new[] { "bd_4", "bd_5" }, c.Corpses.Placed.Select(p => p.ClassName));
            }
        }
    }
}
