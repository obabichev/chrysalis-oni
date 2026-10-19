using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Builds an ONWC instance payload (for <see cref="DatFileBuilder"/>) from a record, at the offsets of weapons.md §1.</summary>
public static class OnwcWriter
{
    public static byte[] Write(OnwcRecord r)
    {
        var w = new PayloadWriter().At(0x008)
            .Vector3(r.LaserOrigin.X, r.LaserOrigin.Y, r.LaserOrigin.Z)
            .Vector3(r.LaserDirection.X, r.LaserDirection.Y, r.LaserDirection.Z)
            .Single(r.LaserMaxLength).UInt32(r.LaserColor);
        foreach (var c in new[] { r.Normal, r.Locked, r.Tunnel }) w.Int32(c.Texture).UInt32(c.Color).Single(c.Scale);
        w.Int32(15).Single(10)
            .Int32(r.AmmoIcon).Int32(r.AmmoEmpty).Int32(r.AmmoFill).Int32(r.Geometry)
            .FixedString(r.Name, 32).Single(r.MouseSensitivity)
            .Single(r.RecoilBase).Single(r.RecoilMax).Single(r.RecoilFactor).Single(r.RecoilReturnSpeed)
            .Single(r.RecoilFiringReturnSpeed)
            .At(0x0C2).UInt16((ushort)r.RecoilAnimation).UInt16((ushort)r.ReloadAnimation).UInt16(r.PauseAfterReload)
            .UInt16(r.MaxShots).UInt16((ushort)r.Slots.Count).UInt16((ushort)r.FiringModes.Count)
            .UInt16(r.PauseBeforeReload).UInt16(r.ReleaseDelay)
            .At(0x0D4).UInt32((uint)r.Flags);
        for (int i = 0; i < r.FiringModes.Count; i++)
        {
            var m = r.FiringModes[i];
            w.At(0x0D8 + i * 0x80).UInt32(m.Flags)
                .At(0x0D8 + i * 0x80 + 0x34).Vector3(m.Direction.X, m.Direction.Y, m.Direction.Z)
                .Vector3(m.Origin.X, m.Origin.Y, m.Origin.Z)
                .Single(m.PredictionSpeed).Single(m.MaxInaccuracyAngle).Single(m.AimRadius).Single(m.AISoundRadius)
                .Single(m.MinShootingDistance).Single(m.MaxShootingDistance).UInt16(5).UInt16(m.SkillIndex)
                .UInt32(m.FightTimer).Single(m.ProjectileSpeed).Single(m.ProjectileGravity)
                .Single(m.SpreadLength).Single(m.SpreadWidth).Single(m.SpreadSkew);
        }
        for (int i = 0; i < r.Slots.Count; i++)
        {
            var s = r.Slots[i];
            var t = s.Transform;
            w.At(0x1D8 + i * 0x50)
                .Single(t.M11).Single(t.M12).Single(t.M13).Single(t.M21).Single(t.M22).Single(t.M23)
                .Single(t.M31).Single(t.M32).Single(t.M33).Single(t.M41).Single(t.M42).Single(t.M43)
                .FixedString(s.ClassName, 16).Int32(0)
                .UInt16(s.UsedAmmo).UInt16(s.ShotDelay).UInt16(s.RoughJusticeShotDelay).UInt16(s.ActiveFrames)
                .Int16(s.TriggeredBy).UInt16(s.DelayBeforeFiring);
        }
        return w.At(0x6D8).FixedString(r.EmptyWeaponSound, 32).Int32(0).Int32(r.Glow).Int32(r.GlowAmmo)
            .Vector2(r.GlowTextureScale.X, r.GlowTextureScale.Y)
            .Vector3(r.PickupHandleOffset.X, r.PickupHandleOffset.Y, r.PickupHandleOffset.Z)
            .Single(r.HoveringHeight).Int32(0).ToArray();
    }

    /// <summary>A pistol-like record with every field set to a distinct value (w1_tap's shape).</summary>
    public static OnwcRecord Sample() => new(
        Name: "w1_test", LaserOrigin: new Vector3(3.15f, 0.005f, 0.41f), LaserDirection: new Vector3(0.9986f, -0.0523f, 0),
        LaserMaxLength: 5000, LaserColor: 0xFFFF0000,
        Normal: new OnwcCrosshair(0x101, 0x00FFFFFF, 0.8f), Locked: new OnwcCrosshair(0x201, 0x00FFFFFE, 0.7f),
        Tunnel: new OnwcCrosshair(0, 0x00FFFFFD, 1), AmmoIcon: 0x301, AmmoEmpty: 0x401, AmmoFill: 0x501, Geometry: 0x601,
        MouseSensitivity: 0.9f, RecoilBase: 0.0418879f, RecoilMax: 0.2617994f, RecoilFactor: 5,
        RecoilReturnSpeed: 0.00383972f, RecoilFiringReturnSpeed: 0.00174533f,
        RecoilAnimation: AnimationType.AutopistolRecoil, ReloadAnimation: AnimationType.ReloadPistol,
        PauseAfterReload: 25, MaxShots: 10, PauseBeforeReload: 10, ReleaseDelay: 4,
        Flags: WeaponFlags.RecoilAffectsAiming | WeaponFlags.Automatic | WeaponFlags.HasReleaseDelay |
               WeaponFlags.HasLaserSight | WeaponFlags.ScaleCrosshair,
        FiringModes: new[]
        {
            new OnwcFiringMode(1, new Vector3(0.9986f, -0.0523f, 0), new Vector3(0.008f, 0.159f, 0.667f), 900, 10, 2.5f,
                300, 12, 900, 1, 240, 150, 0.5f, 180, 3, 0.1047f),
        },
        Slots: new[]
        {
            new OnwcParticleSlot(new Matrix4x4(0.05f, 0.99f, 0, 0, 0.99f, -0.05f, 0, 0, 0, 0, -1, 0, 3.37f, -0.02f, 0.67f, 1),
                "w1_test_e01", 1, 12, 4, 0, 0, 0),
            new OnwcParticleSlot(Matrix4x4.CreateTranslation(1.4f, -0.1f, 0.8f), "w1_test_e02", 0, 0, 0, 30, -1, 75),
        },
        EmptyWeaponSound: "weapon_empty", Glow: 0x701, GlowAmmo: 0x801, GlowTextureScale: new Vector2(0.6f, 0.6f),
        PickupHandleOffset: new Vector3(1.84f, 0.08f, 0.15f), HoveringHeight: -1.5f);
}
