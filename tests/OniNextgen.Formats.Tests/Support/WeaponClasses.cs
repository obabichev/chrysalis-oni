using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using W = OniNextgen.Formats.Templates.WeaponFlags;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Synthetic weapon classes for the weapon tests, shaped like real ones (docs/formats/weapons.md §1.1): a w1-like
/// <see cref="Pistol"/>, a w2-like <see cref="Smg"/>, a w8-like <see cref="Rifle"/>, a w5-like <see cref="Superball"/>,
/// a w4-like <see cref="PhaseStream"/>, a w6-like <see cref="VanDeGraaff"/> and a w11-like <see cref="WaveMotion"/>, with
/// their real AI firing modes where the sparring tests need them (<see cref="Mode"/>). Every slot is a counting shell
/// (<see cref="Counter"/>): it counts the weapon events it gets in variables; a shot slot's Pulse also emits one
/// <see cref="Shot"/> bolt at 900 u/s along its +Y.
/// </summary>
public static class WeaponClasses
{
    /// <summary>The bolt every synthetic shot slot emits (<see cref="ParticleClasses.Bolt"/>: 15 u/tick, Chop on walls).</summary>
    public const string Shot = "shot";

    /// <summary>The counting variables of a slot shell and the events they count.</summary>
    public static readonly IReadOnlyList<(E Event, string Variable)> Counted = new[]
    {
        (E.Pulse, "pulses"), (E.Start, "starts"), (E.Stop, "stops"), (E.BackgroundFxStart, "fxon"),
        (E.BackgroundFxStop, "fxoff"), (E.DelayStart, "delayon"), (E.DelayStop, "delayoff"),
    };

    /// <summary>A slot whose particle +Y is the weapon's +X (the barrel) and +Z the weapon's +Z, at x = <paramref name="muzzle"/>.</summary>
    public static OnwcParticleSlot Slot(string className, float muzzle, ushort usedAmmo = 0, ushort shotDelay = 0,
        short triggeredBy = -1, ushort activeFrames = 0, ushort delayBeforeFiring = 0, float height = 0.6f) =>
        new(new Matrix4x4(0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, muzzle, 0, height, 1), className, usedAmmo, shotDelay, 0,
            activeFrames, triggeredBy, delayBeforeFiring);

    /// <summary>
    /// An AI firing mode along the barrel (weapons.md §1): prediction speed (u/s), MaxInaccuracyAngle (degrees), the
    /// shooting distances (the minimum a diameter, 0 = no maximum), the skill index, the fight timer, the projectile's
    /// speed and gravity for the lead, and the fire spread. The defaults are w1_tap's.
    /// </summary>
    public static OnwcFiringMode Mode(float predictionSpeed = 900, float maxInaccuracy = 10, float minDistance = 12,
        float maxDistance = 900, ushort skill = 1, uint fightTimer = 0, float projectileSpeed = 0, float projectileGravity = 0,
        float spreadWidth = 3, uint flags = 0) =>
        new(flags, Vector3.UnitX, Vector3.Zero, predictionSpeed, maxInaccuracy, 2.5f, 300, minDistance, maxDistance, skill,
            fightTimer, projectileSpeed, projectileGravity, 180, spreadWidth, 0.10471976f);

    /// <summary>A weapon class from its gameplay numbers; the HUD, laser and floor fields are plain, the AI mode w1's unless given.</summary>
    public static WeaponClass Make(string name, ushort maxShots, W flags, OnwcParticleSlot[] slots, int modes = 1,
        ushort releaseDelay = 0, ushort pauseBefore = 10, ushort pauseAfter = 25, float recoilBase = 0, float recoilMax = 0,
        float recoilReturn = 0.01745f, float recoilFiringReturn = 0.01745f, T recoil = T.AutopistolRecoil,
        T reload = T.ReloadPistol, float hoveringHeight = 0.5f, Vector3 handle = default, OnwcFiringMode? mode = null)
    {
        var firing = mode ?? Mode();
        var crosshair = new OnwcCrosshair(0, 0xFFFFFFFF, 1);
        return new WeaponClass
        {
            Data = new OnwcRecord(name, Vector3.Zero, Vector3.UnitX, 5000, 0xFFFF0000, crosshair, crosshair, crosshair, 0, 0, 0, 0,
                1, recoilBase, recoilMax, 1.05f, recoilReturn, recoilFiringReturn, recoil, reload, pauseAfter, maxShots,
                pauseBefore, releaseDelay, flags, Enumerable.Repeat(firing, modes).ToArray(), slots, "", 0, 0, Vector2.One,
                handle, hoveringHeight),
        };
    }

    /// <summary>
    /// w1_tap: 10 rounds, a shot every 12 ticks while held, release delay 4, w1's recoil, a flash slot; named
    /// <paramref name="name"/> (w1_tap for the player's R-SemiAuto).
    /// </summary>
    public static WeaponClass Pistol(string name = "pistol") => Make(name, 10,
        W.RecoilAffectsAiming | W.Automatic | W.HasReleaseDelay | W.HasLaserSight,
        new[] { Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0), Slot("pistol_e02", 5.11f) },
        releaseDelay: 4, recoilBase: 0.0418879f, recoilMax: 0.2617994f, recoilReturn: 0.00383972f,
        recoilFiringReturn: 0.00174533f);

    /// <summary>w2_sap: 30 rounds every 5 ticks, release delay 2.</summary>
    public static WeaponClass Smg() => Make("smg", 30, W.Automatic | W.HasReleaseDelay,
        new[] { Slot("smg_e01", 2.57f, usedAmmo: 1, shotDelay: 5, triggeredBy: 0) }, releaseDelay: 2, pauseBefore: 13);

    /// <summary>w8_mbo: a two-handed rifle, 2 rounds, one shot every 300 ticks.</summary>
    public static WeaponClass Rifle() => Make("rifle", 2, W.TwoHanded | W.Automatic,
        new[] { Slot("rifle_e01", 9.01f, usedAmmo: 1, shotDelay: 300, triggeredBy: 0) }, pauseBefore: 15, pauseAfter: 33,
        recoil: T.MercuryBowRecoil, reload: T.ReloadMercuryBow);

    /// <summary>w5_sbg: not automatic, 4 balls, 120 ticks between them; the AI keeps 35 units away and leads 150 u/s balls.</summary>
    public static WeaponClass Superball() => Make("superball", 4, W.TwoHanded | W.Explosive,
        new[] { Slot("superball_e01", 6.22f, usedAmmo: 1, shotDelay: 120, triggeredBy: 0) }, pauseBefore: 25, pauseAfter: 35,
        recoil: T.SuperballRecoil, reload: T.ReloadSuperball,
        mode: Mode(150, 0, 70, 0, skill: 5, projectileSpeed: 150, projectileGravity: 0.5f, spreadWidth: 0, flags: 1));

    /// <summary>w4_psm: DrainAmmo, 300 rounds, a shot tick every 3 ticks, active for at least 30 ticks; KnockdownSwitcher.</summary>
    public static WeaponClass PhaseStream() => Make("stream", 300, W.UsesCells | W.KnockdownSwitcher | W.DrainAmmo,
        new[] { Slot("stream_e01", 3.27f, usedAmmo: 1, shotDelay: 3, triggeredBy: 0, activeFrames: 30) },
        recoil: T.PhaseStreamRecoil, reload: T.ReloadPhaseStream,
        mode: Mode(300, 0, 20, 180, skill: 4, fightTimer: 240, spreadWidth: 10));

    /// <summary>w6_vdg: 5 cells, one bolt every 200 ticks; StunSwitcher: the AI fights a stunned target hand to hand for 200 ticks.</summary>
    public static WeaponClass VanDeGraaff() => Make("vdg", 5, W.UsesCells | W.Automatic | W.StunSwitcher,
        new[] { Slot("vdg_e01", 3.3f, usedAmmo: 1, shotDelay: 200, triggeredBy: 0) }, pauseBefore: 13, pauseAfter: 30,
        recoil: T.VandegrafRecoil, reload: T.ReloadVandegraf, mode: Mode(1200, 0, 16, 50, skill: 6, fightTimer: 200, spreadWidth: 0));

    /// <summary>
    /// w11_ba1: fire1 waits 75 ticks, fires 3 rounds once and auto-releases after 120 ticks (shot delay 150), with a
    /// charge slot of the same mode; fire2 fires 1 round every 60 ticks; no reload, no holster.
    /// </summary>
    public static WeaponClass WaveMotion() => Make("wave", 20,
        W.NoHolster | W.UsesCells | W.TwoHanded | W.Explosive | W.SecondaryFire | W.BarabbasWeapon | W.Heavy | W.AutoRelease | W.NoFade,
        new[]
        {
            Slot("wave_e01", 15.72f, usedAmmo: 3, shotDelay: 150, triggeredBy: 0, activeFrames: 120, delayBeforeFiring: 75),
            Slot("wave_e02", 15.72f, triggeredBy: 0),
            Slot("wave_e03", 8.17f, usedAmmo: 1, shotDelay: 60, triggeredBy: 1),
        }, modes: 2, pauseBefore: 25, pauseAfter: 30, recoil: T.ScreamerRecoil, reload: T.ReloadScreamer);

    public static IReadOnlyList<WeaponClass> All() =>
        new[] { Pistol(), Smg(), Rifle(), Superball(), PhaseStream(), VanDeGraaff(), WaveMotion() };

    /// <summary>
    /// An immortal invisible slot shell that adds 1 to a variable per event it gets (<see cref="Counted"/>); with
    /// <paramref name="shot"/> its Pulse also emits one of that class at 900 u/s along its +Y.
    /// </summary>
    public static ParticleClassRecord Counter(string name, string? shot = null)
    {
        var b = New(name).Flags2(ParticleFlags2.Invisible);
        foreach (var (e, variable) in Counted) b.Var(variable, F(0)).On(e, A.AnimateLinear, new[] { variable }, F(60));
        if (shot is not null) b.Emit(Emitter(shot, speed: 900)).On(E.Pulse, A.EmitParticles, I(0), I(1));
        return b.Build();
    }

    /// <summary>The slot shells of every synthetic weapon (shot slots emit <see cref="Shot"/>) and the bolt.</summary>
    public static ParticleClassRecord[] Particles() =>
        All().SelectMany(w => w.Data.Slots).DistinctBy(s => s.ClassName)
            .Select(s => Counter(s.ClassName, s.IsShot ? Shot : null)).Append(Bolt(Shot)).ToArray();

    public static ParticleLibrary Library() => ParticleClasses.Library(Particles());

    /// <summary>An armory of the synthetic weapons and their particles.</summary>
    public static Armory Armory() => new(All().ToDictionary(w => w.Name), Library());
}
