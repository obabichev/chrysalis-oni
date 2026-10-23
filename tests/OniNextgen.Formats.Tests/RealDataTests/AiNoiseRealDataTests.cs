using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The AI-noise data of the impact effects, the weapons and the door classes (ai.md §2.2, §8), both data sets.</summary>
public class AiNoiseRealDataTests
{
    private static IEnumerable<(string Set, GameData Data, ImpactData Impacts)> Sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, data, ImpactDataLoader.Load(data.Globals));
        }
    }

    private static AiSoundSpec Spec(AiSoundType type, float radius) => new(type, radius);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Twenty_three_impact_entries_are_ai_hearable()
    {
        var lists = new List<string>();
        foreach (var (_, _, impacts) in Sets())
        {
            var t = impacts.Table;
            var hearable = t.Effects.Where(e => e.AiSound is not null)
                .Select(e => $"{t.Impacts[e.Impact]}/{t.Materials[e.Material]}/{e.Component}/{e.Modifier}: {e.AiSound}").ToList();
            Assert.Equal(23, hearable.Count);
            Assert.All(t.Effects.Where(e => e.AiSound is not null), e => Assert.Equal("", e.Sound));   // none is audible
            lists.Add(string.Join("\n", hearable));
        }
        Assert.Single(lists.Distinct());                                                     // AE = vanilla
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Footstep_radii_by_material()
    {
        foreach (var (_, _, impacts) in Sets())
        {
            foreach (var (impact, type, radii) in new[]
                     {
                         ("Footstep_Walk", AiSoundType.Unimportant, new[] { 25f, 20, 20 }),
                         ("Footstep_Shuffle", AiSoundType.Unimportant, new[] { 20f, 15, 15 }),
                         ("Footstep_Run", AiSoundType.Unimportant, new[] { 80f, 40, 60 }),
                         ("Footstep_RunSprint", AiSoundType.Interesting, new[] { 100f, 50, 70 }),
                     })
            {
                var materials = new[] { "Default", "Carpet", "Loose_Ground" };
                for (int i = 0; i < 3; i++)
                    Assert.Equal(new[] { Spec(type, radii[i]) }, impacts.AiSounds(impact, materials[i], ImpactModifier.Any));
            }
            // A material without an entry of its own falls back along its parents to Default.
            Assert.Equal(new[] { Spec(AiSoundType.Unimportant, 80) }, impacts.AiSounds("Footstep_Run", "Metal", ImpactModifier.Any));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Fall_is_interesting_150()
    {
        foreach (var (_, _, impacts) in Sets())
            Assert.Equal(new[] { Spec(AiSoundType.Interesting, 150) }, impacts.AiSounds("Fall", "Default", ImpactModifier.Any));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Melee_on_character_is_melee_150()
    {
        foreach (var (_, _, impacts) in Sets())
            foreach (var modifier in Enum.GetValues<ImpactModifier>())
                Assert.Equal(new[] { Spec(AiSoundType.Melee, 150) }, impacts.AiSounds("Melee", "Character", modifier));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Projectile_impacts_are_danger()
    {
        foreach (var (_, _, impacts) in Sets())
        {
            Assert.Equal(new[] { Spec(AiSoundType.Danger, 60) }, impacts.AiSounds("Bullet", "Default", ImpactModifier.Any));
            Assert.Equal(new[] { Spec(AiSoundType.Danger, 80) }, impacts.AiSounds("Energy", "Default", ImpactModifier.Any));
            Assert.Equal(new[] { Spec(AiSoundType.Danger, 150) }, impacts.AiSounds("Grenade", "Default", ImpactModifier.Any));
            // A pistol bullet on a wall: w1_tap → Bullet, the Projectile component's entry on Default.
            Assert.Contains(Spec(AiSoundType.Danger, 60), impacts.AiSounds("w1_tap", "Default", ImpactModifier.Light));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W3_phr_impacts_are_gunshot_150()
    {
        foreach (var (_, _, impacts) in Sets())
        {
            Assert.Contains(Spec(AiSoundType.Gunshot, 150), impacts.AiSounds("w3_phr", "Default", ImpactModifier.Heavy));
            Assert.Contains(Spec(AiSoundType.Gunshot, 150), impacts.AiSounds("w3_phr", "Character", ImpactModifier.Any));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Weapon_ai_radii()
    {
        foreach (var (_, data, _) in Sets())
        {
            foreach (var (weapon, primary, secondary) in new[]
                     {
                         ("w1_tap", 300f, 0f), ("w2_sap", 300, 0), ("w3_phr", 300, 0), ("w4_psm", 150, 0), ("w5_sbg", 300, 0),
                         ("w6_vdg", 150, 0), ("w7_scc", 300, 0), ("w8_mbo", 60, 0), ("w9_scr", 200, 0), ("w10_sni", 800, 0),
                         ("w11_ba1", 400, 800), ("w12_ba2", 400, 0),
                     })
            {
                Assert.True(data.Globals.TryFind("ONWC" + weapon, out int index), weapon);
                var modes = Onwc.Read(new InstanceRef(data.Globals, index)).FiringModes;
                Assert.Equal(primary, modes[0].AISoundRadius);
                if (modes.Count > 1) Assert.Equal(secondary, modes[1].AISoundRadius);
                else Assert.Equal(0f, secondary);
            }
        }
    }

    /// <summary>The door classes the level's doors use (level file first, then level0), by name.</summary>
    private static Dictionary<string, DoorClass> DoorClasses(GameData data, int level)
    {
        using var files = data.OpenLevel(level);
        return LevelObjectsLoader.Load(files, new OniNextgen.Formats.Domain.LoadOptions { Strict = true }).Doors
            .Select(d => d.Class).OfType<DoorClass>().DistinctBy(c => c.Name).ToDictionary(c => c.Name);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_to_4_door_class_passes_only_gunshot_at_attenuation_0_5()
    {
        foreach (var (_, data, _) in Sets())
        {
            var classes = new[] { 1, 2, 3, 4 }.SelectMany(n => DoorClasses(data, n).Values).DistinctBy(c => c.Name).ToList();
            Assert.Equal(21, classes.Count);
            Assert.All(classes, c =>
            {
                Assert.Equal((DoorSoundAllow.Gunfire, 0.5f, 2f), (c.AiSoundAllow, c.AiSoundAttenuation, c.AiSoundDistanceFactor!.Value));
                Assert.Equal(new[] { AiSoundType.Gunshot }, Enum.GetValues<AiSoundType>().Where(c.Passes));
            });
        }
    }

    /// <summary>Every DOOR class of level0 and of the level files: only <c>sbdoor04swing</c> makes an AI noise (interesting, 100).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Sbdoor04swing_makes_an_interesting_100_noise_and_no_other_door_class_makes_one()
    {
        foreach (var (_, data, _) in Sets())
        {
            var noisy = new SortedSet<string>(StringComparer.Ordinal);
            int classes = 0;
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                foreach (var d in files.Level.Instances.Where(d => d.Tag == ObjectClasses.DoorTag && !d.IsPlaceholder))
                {
                    var c = ObjectClasses.Door(files, d.Name![4..])!;
                    classes++;
                    if (c.AiSoundType is not null) noisy.Add($"{c.Name} {c.AiSoundType} {c.AiSoundRadius}");
                }
            }
            Assert.True(classes >= 48, $"{classes} door classes");
            Assert.Equal(new[] { "sbdoor04swing Interesting 100" }, noisy);
        }
    }

    /// <summary>
    /// Konoko runs (KONOKOrun_lt's footsteps) on the level 1 floor texture under her start (TR_FLR_03, material Hard):
    /// her class's run impact on it, through the real table's material chain, is an unimportant 80 (ai.md §2.2), heard as hers.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_running_on_level_1_floor_makes_80()
    {
        foreach (var (set, data, impacts) in Sets())
        {
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var start = level.Placements.Single(p => p.IsPlayer);
            string texture = FloorTexture(level.Level.ShotCollision, OniSpace.ToEngine(start.Position))!;
            Assert.Equal(("TR_FLR_03", "Hard"), (texture, impacts.MaterialOf(texture)));   // Hard → Solid → Default
            var floor = new BoxCollisionWorld().Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500), texture);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { Scripts = false, PlayerStart = (Vector3.Zero, 0) });
            world.Start();
            var konoko = world.Player!;
            var run = konoko.Moves.Find("KONOKOrun_lt")!;
            Assert.NotEmpty(run.Footsteps);
            konoko.Controller.PlayScripted(run, run.FrameCount, 0);
            var heard = new List<AiNoise>();
            for (int i = 0; i < run.FrameCount + 2; i++)
            {
                world.Step();
                heard.AddRange(world.Noise.Heard);
            }
            Assert.Equal(run.Footsteps.Count, heard.Count);
            Assert.All(heard, n =>
            {
                Assert.Equal((AiSoundType.Unimportant, 80f, AiNoiseSource.Footstep), (n.Type, n.Radius, n.Source));
                Assert.Same(konoko, n.Cause);
            });
        }
    }

    /// <summary>The texture of the highest shot triangle under <paramref name="feet"/> (engine metres), searching from 0.5 m above.</summary>
    private static string? FloorTexture(ShotCollision shots, Vector3 feet)
    {
        (float Y, string? Texture)? best = null;
        for (int i = 0; i < shots.Faces.Length; i += 3)
        {
            var (a, b, c) = (shots.Faces[i], shots.Faces[i + 1], shots.Faces[i + 2]);
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(d) < 1e-9f) continue;
            float u = ((b.Z - c.Z) * (feet.X - c.X) + (c.X - b.X) * (feet.Z - c.Z)) / d;
            float v = ((c.Z - a.Z) * (feet.X - c.X) + (a.X - c.X) * (feet.Z - c.Z)) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float y = u * a.Y + v * b.Y + (1 - u - v) * c.Y;
            if (y > feet.Y + 0.5f || best is { } top && top.Y >= y) continue;
            best = (y, shots.FaceTextures[i / 3]);
        }
        return best?.Texture;
    }
}
