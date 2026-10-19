using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Armed animations on our own decoder, both data sets (docs/formats/weapons.md §3–4, §8).</summary>
public class ArmedAnimationRealDataTests
{
    /// <summary>konoko_generic of level 1 per data set.</summary>
    private static readonly Lazy<IReadOnlyList<(string Set, CombatClass Konoko)>> Konokos = new(() =>
        RealData.DataSets().Select(s =>
        {
            using var data = GameData.Open(s.Folder);
            return (s.Set, CombatClassLoader.LoadPlaced(data, 1).First(c => c.Name == "konoko_generic"));
        }).ToList());

    /// <summary>Every level of every data set with its placed classes (by name) and character placements.</summary>
    private static IEnumerable<(string Set, int Level, IReadOnlyDictionary<string, CombatClass> Classes,
        IReadOnlyList<CharacterPlacement> Placements, IReadOnlyDictionary<string, WeaponClass> Weapons)> Levels()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var weapons = WeaponCatalog.Load(data);
            foreach (int n in data.LevelNumbers)
            {
                IReadOnlyList<CharacterPlacement> placements;
                using (var files = data.OpenLevel(n)) placements = PlacementLoader.Read(files.Level);
                var classes = CombatClassLoader.LoadPlaced(data, n).ToDictionary(c => c.Name, StringComparer.Ordinal);
                yield return (set, n, classes, placements, weapons);
            }
        }
    }

    private static bool Has(MoveAnimation? a, AnimationVarient bit) => a is not null && (a.Varient & bit) != 0;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_throw_forward_punch_has_the_pistol_and_rifle_disarms()
    {
        foreach (var (set, konoko) in Konokos.Value)
        {
            var throws = konoko.Moves.Candidates(S.Standing, T.ThrowForwardPunch, AnimationVarient.Combat)
                .Select(c => (c.Animation.ShortName, c.Animation.Throw!.TargetType)).ToList();
            // The old merge rule kept only KONCOMthrow_fw_p (konoko_animations hid konokocore's group).
            Assert.Equal(new[]
            {
                ("KONCOMthrow_fw_p", T.Thrown1), ("KONPISthrow_fw_p", T.Thrown11), ("KONRIFthrow_fw_p", T.Thrown15),
            }, throws);
            var disarms = konoko.Moves.Animations.Where(a => a.Throw is { TargetType: >= T.Thrown11 and <= T.Thrown16 })
                .Select(a => a.ShortName).OrderBy(n => n, StringComparer.Ordinal);
            Assert.Equal(new[] { "KONPISthrow_bk", "KONPISthrow_fw_k", "KONPISthrow_fw_p", "KONRIFthrow_bk_p", "KONRIFthrow_fw_p" }, disarms);
            var target = konoko.Moves.Choose(S.Standing, T.Thrown11, AnimationVarient.RightPistol, new Random(1))!.Animation;
            Assert.Equal(("KONPISthrow_fw_p_tgt", S.FallenBack), (target.ShortName, target.ToState));
            Assert.Equal(97, konoko.Moves.Animations.Single(a => a.ShortName == "KONPISthrow_fw_p").ActionFrame);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_armed_placement_has_stand_run_recoil_and_reload()
    {
        var armed = new Dictionary<string, int>();
        foreach (var (set, level, classes, placements, weapons) in Levels())
        foreach (var p in placements.Where(p => p.HasWeapon))
        {
            var c = classes[p.ClassName];
            var weapon = weapons[p.Weapon].Data;
            var bit = WeaponVarients.For(weapons[p.Weapon].IsRifle, c.Shooter.LeftHanded);
            string where = $"{set} level {level} {p.ClassName} {p.Weapon}";
            var random = new Random(1);
            Assert.True(Has(c.Moves.Choose(S.Standing, T.Stand, bit, random)?.Animation, bit), $"{where}: stand");
            Assert.True(c.Moves.Animations.Any(a => a.Type == T.Run && Has(a, bit)), $"{where}: run");
            Assert.True(Has(c.Moves.ChooseOverlay(weapon.RecoilAnimation, S.Standing, bit, random), bit), $"{where}: recoil");
            Assert.True(Has(c.Moves.ChooseOverlay(weapon.ReloadAnimation, S.Standing, bit, random), bit), $"{where}: reload");
            armed[set] = armed.GetValueOrDefault(set) + 1;
        }
        Assert.All(armed.Values, n => Assert.Equal(348, n));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_has_holster_draw_pickup_hitoverlay_blownup_stun()
    {
        var checkedClasses = new HashSet<(string, string)>();
        var fullBodyHolsters = new Dictionary<string, int>();
        var ninjabots = new List<string>();
        foreach (var (set, _, classes, _, _) in Levels())
        foreach (var c in classes.Values)
        {
            if (!checkedClasses.Add((set, c.Name))) continue;
            var m = c.Moves;
            bool Overlay(T type) => m.Overlays.Any(o => o.Type == type);
            bool Base(T type) => m.Animations.Any(a => a.Type == type);
            var missing = new[] { T.Holster, T.DrawPistol, T.DrawRifle }.Where(t => !Overlay(t) && !Base(t))
                .Concat(new[] { T.PickupPistol, T.PickupRifle, T.Blownup, T.Stun }.Where(t => !Base(t)))
                .Concat(new[] { T.HitOverlay }.Where(t => !Overlay(t)));
            Assert.True(!missing.Any(), $"{set} {c.Name}: no {string.Join(", ", missing)}");
            // The striker family's holster and draw (STRPISholster, STRIKEdraw_pis, …) are full-body animations without
            // the Overlay flag; Konoko's and the others' are overlays (weapons.md §3.1).
            if (!Overlay(T.Holster)) fullBodyHolsters[set] = fullBodyHolsters.GetValueOrDefault(set) + 1;
            // ninjabot is left-handed but its collection (comguy's) has only right-hand stances; it is never placed armed.
            // Armed, it would need the mirrored varient (WeaponVarients.Mirror) to find a stance.
            if (c.Name == "ninjabot")
            {
                Assert.True(c.Shooter.LeftHanded);
                Assert.DoesNotContain(m.Animations, a => (a.Varient & (AnimationVarient.LeftPistol | AnimationVarient.LeftRifle)) != 0);
                Assert.True(Has(m.Choose(S.Standing, T.Stand, AnimationVarient.RightPistol, new Random(1))?.Animation, AnimationVarient.RightPistol));
                ninjabots.Add(set);
            }
        }
        Assert.Equal(RealData.DataSets().Select(s => s.Set), ninjabots);
        Assert.All(checkedClasses.GroupBy(x => x.Item1), g => Assert.True(g.Count() > 100, $"{g.Key}: {g.Count()} classes"));
        Assert.All(fullBodyHolsters.Values, n => Assert.Equal(22, n));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Overlay_action_frames()
    {
        foreach (var (set, konoko) in Konokos.Value)
        {
            var overlays = konoko.Moves.Overlays.ToDictionary(o => o.ShortName);
            Assert.Equal((50, 70), (overlays["KONPISreload_autopis_o"].ActionFrame, overlays["KONPISreload_autopis_o"].FrameCount));
            Assert.Equal((75, 100), (overlays["KONRIFreload_rifle_o"].ActionFrame, overlays["KONRIFreload_rifle_o"].FrameCount));
            Assert.Equal(13, overlays["KONPISholster"].ActionFrame);
            Assert.Equal(10, overlays["KONOKOdraw_pis"].ActionFrame);
            Assert.Equal(-1, overlays["KONPISrecoil_autopistol"].ActionFrame);
            var reload = overlays["KONPISreload_autopis_o"];
            Assert.Equal(BoneMask.Chest, reload.UsedBones);
            Assert.True(reload.ReplacedBones.Contains((int)Bone.RightFist) && reload.ReplacedBones.Contains((int)Bone.Head)
                        && !reload.ReplacedBones.Contains((int)Bone.Pelvis), set);
            Assert.Equal(BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist, overlays["KONPISrecoil_autopistol"].UsedBones);
            var random = new Random(1);
            Assert.Equal("KONPISholster", konoko.Moves.ChooseOverlay(T.Holster, S.Standing, AnimationVarient.RightPistol, random)!.ShortName);
            Assert.Equal("KONRIFholster", konoko.Moves.ChooseOverlay(T.Holster, S.Standing, AnimationVarient.RightRifle | AnimationVarient.Combat, random)!.ShortName);
            Assert.StartsWith("KONOKObullet_chest", konoko.Moves.ChooseOverlay(T.HitOverlay, S.RunningLeftDown, AnimationVarient.RightPistol, random)!.ShortName);
            Assert.Equal("KONRIFreload_scram_o", konoko.Moves.ChooseOverlay(T.ReloadScramCannon, S.RunningLeftDown, AnimationVarient.RightRifle, random)!.ShortName);
            Assert.Null(konoko.Moves.ChooseOverlay(T.ReloadPistol, S.RunningLeftDown, AnimationVarient.RightPistol, random));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_screens()
    {
        foreach (var (set, konoko) in Konokos.Value)
        {
            var screens = konoko.Screens.Screens;
            Assert.Equal(new[]
            {
                "KONPISrun_fire_arc", "KONPISss_lt_fire_arc", "KONPISss_rt_fire_arc", "KONPIScrouch_fire_arc", "KONPISstand_fire_arc",
                "KONOKOstand_fire_arc", "KONOKOcrouch_fire_arc", "KONRIFstand_fire_arc", "KONRIFcrouch_fire_arc",
                "STRRIFcrouch_r_fire_arc", "KONRIFrun_fire_arc", "STRPIScrouch_r_fire_arc", "KONCOMstand_fire_arc",
            }, screens.Select(s => s.Animation.Name[4..]));
            var pistol = screens.Single(s => s.Animation.Name == "TRAMKONPISstand_fire_arc");
            Assert.Equal((10, 3, 3, T.Anything, AnimationVarient.RightPistol), (pistol.Animation.FrameCount, pistol.Columns, pistol.Rows, pistol.Type, pistol.Varient));
            Assert.Equal((MathF.PI / 2, MathF.PI / 3), (pistol.LeftStep, pistol.UpStep));
            var rifle = screens.Single(s => s.Animation.Name == "TRAMKONRIFstand_fire_arc");
            Assert.Equal((16, 5, 3, 2), (rifle.Animation.FrameCount, rifle.Columns, rifle.Rows, rifle.LeftFrames));
            Assert.Equal(MathF.PI / 4, rifle.RightStep, 6);
            Assert.Equal(MathF.PI / 2, rifle.MaxRight, 5);
            Assert.Same(pistol, konoko.Screens.For(T.Stand, AnimationVarient.RightPistol | AnimationVarient.Combat));
            Assert.Equal("TRAMKONRIFrun_fire_arc", konoko.Screens.For(T.Run, AnimationVarient.RightRifle)!.Animation.Name);

            // The bent idles point the barrel (the weapon fist's X axis) where she aims (weapons.md §3.2, measured).
            foreach (var (idle, bit) in new[] { ("KONPISidle1", AnimationVarient.RightPistol), ("KONRIFidle1", AnimationVarient.RightRifle),
                         ("KONPISrun_lt", AnimationVarient.RightPistol) })
            {
                var animation = konoko.Moves.Animations.Single(a => a.ShortName == idle);
                var screen = konoko.Screens.For(animation.AimingType, bit)!;
                (float Yaw, float Pitch) Barrel(float yaw, float pitch)
                {
                    var pose = AimingScreens.Apply(CharacterPoser.Sample(animation, 0), screen, new AimAngles(yaw, pitch));
                    var x = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX, pose.World(konoko.Character.Body)[(int)Bone.RightFist].Rotation);
                    return (MathF.Atan2(x.X, x.Z) * 180 / MathF.PI, MathF.Asin(x.Y) * 180 / MathF.PI);
                }
                string where = $"{set} {idle}";
                var centre = Barrel(0, 0);
                Assert.True(MathF.Abs(centre.Yaw) < 1.5f && MathF.Abs(centre.Pitch) < 1.5f, $"{where}: centre {centre}");
                Assert.InRange(Barrel(MathF.PI / 4, 0).Yaw, 35, 55);
                Assert.InRange(Barrel(MathF.PI / 2, 0).Yaw, 80, 115);
                Assert.InRange(Barrel(-MathF.PI / 2, 0).Yaw, -115, -80);
                Assert.InRange(Barrel(0, MathF.PI / 3).Pitch, 58, 62);
                Assert.InRange(Barrel(0, -MathF.PI / 3).Pitch, -62, -58);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_armed_placement_has_a_stand_screen_for_its_hand()
    {
        var armed = new Dictionary<string, int>();
        foreach (var (set, level, classes, placements, weapons) in Levels())
        foreach (var p in placements.Where(p => p.HasWeapon))
        {
            var c = classes[p.ClassName];
            var bit = WeaponVarients.For(weapons[p.Weapon].IsRifle, c.Shooter.LeftHanded);
            var stand = c.Moves.Choose(S.Standing, T.Stand, bit, new Random(1))!.Animation;
            var screen = c.Screens.For(stand.AimingType, bit);
            string where = $"{set} level {level} {p.ClassName} {p.Weapon} {stand.ShortName}";
            Assert.True(stand.Has(AnimationFlags.DoAim) && !stand.Has(AnimationFlags.DontAim), $"{where}: not aimed");
            Assert.True(screen is not null && (screen.Varient & bit) != 0, $"{where}: screen {screen?.Animation.Name}");
            armed[set] = armed.GetValueOrDefault(set) + 1;
        }
        Assert.All(armed.Values, n => Assert.Equal(348, n));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void DropWeapon_flags()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var classes = CombatClassLoader.LoadPlaced(data, 1).ToDictionary(c => c.Name);
            MoveAnimation Find(string cls, string name) => classes[cls].Moves.Animations.Single(a => a.ShortName == name);
            Assert.True(Find("striker_easy_1", "STRIKEblownup1").Has(AnimationFlags.DropWeapon), set);
            Assert.True(Find("konoko_generic", "KONOKOknockdown1").Has(AnimationFlags.DropWeapon), set);
            Assert.False(Find("konoko_generic", "KONPISthrow_fw_p_tgt").Has(AnimationFlags.DropWeapon), set);
        }
    }
}
