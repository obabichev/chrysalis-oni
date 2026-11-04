using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// A weapon on its own, held at a fixed grip in a particle world (docs/formats/weapons.md §7 R-Fire, R-Recoil,
/// R-Magazine, R-Reload, §8 cadences; particles.md §2.4 R-WeaponParticles): its slots count the events they get.
/// </summary>
public class WeaponFiringTests
{
    /// <summary>The weapon's X (barrel) along world +Z, its Y (left) along +X, its Z up, the grip 10 units above the origin.</summary>
    private static readonly Matrix4x4 Grip = new(0, 0, 1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 10, 0, 1);

    private sealed class Range
    {
        public Range(WeaponClass weaponClass, int? magazine = null, bool infinite = false)
        {
            World = new CombatWorld(BoxCollisionWorld.Flat(), null, WeaponClasses.Library());
            Weapon = new Weapon(weaponClass, magazine ?? weaponClass.Data.MaxShots, infinite);
            Weapon.Attach(World.Particles, null);
            Weapon.SetLive(true);
        }

        public CombatWorld World { get; }
        public Weapon Weapon { get; }

        /// <summary>The ticks (0-based) on which the weapon fired.</summary>
        public List<int> ShotTicks { get; } = new();
        public List<int> StartTicks { get; } = new();
        public List<int> StopTicks { get; } = new();
        public List<int> DryTicks { get; } = new();
        public int Tick { get; private set; }

        /// <summary>Steps the weapon and the world <paramref name="ticks"/> times with the triggers <paramref name="input"/> gives per tick.</summary>
        public Range Run(int ticks, Func<int, WeaponInput> input)
        {
            for (int i = 0; i < ticks; i++, Tick++)
            {
                var t = Weapon.Step(input(Tick), Grip, null);
                if (t.Shots > 0) ShotTicks.Add(Tick);
                if (t.StartedFiring) StartTicks.Add(Tick);
                if (t.StoppedFiring) StopTicks.Add(Tick);
                if (t.Dry) DryTicks.Add(Tick);
                World.Step();
            }
            return this;
        }

        public Range Hold(int ticks) => Run(ticks, _ => new WeaponInput(true));
        public Range Wait(int ticks) => Run(ticks, _ => default);

        public float Count(int slot, string variable) => Weapon.SlotParticles[slot]!.Float(variable);
    }

    private static IEnumerable<int> Every(int step, int count) => Enumerable.Range(0, count).Select(i => i * step);

    [Fact]
    public void W1_held_fires_at_0_12_24_and_empties_after_10_shots_in_109_ticks()
    {
        var r = new Range(WeaponClasses.Pistol()).Hold(200);

        Assert.Equal(Every(12, 10), r.ShotTicks);
        Assert.Equal(0, r.Weapon.Magazine);
        Assert.True(r.Weapon.Empty);
        Assert.Equal(new[] { 108 }, r.StopTicks);   // the 10th shot empties it: firing stops on that tick
        Assert.Equal(10, r.World.Particles.Particles.Count(p => p.Class.Name == WeaponClasses.Shot));
        Assert.Empty(r.DryTicks);   // holding on an empty weapon is no new pull

        r.Wait(1).Hold(1);
        Assert.Equal(new[] { 201 }, r.DryTicks);
        Assert.Equal(10, r.Weapon.ShotsFired);
    }

    [Fact]
    public void W2_fires_every_5_ticks()
    {
        var r = new Range(WeaponClasses.Smg()).Hold(200);
        Assert.Equal(Every(5, 30), r.ShotTicks);
    }

    [Fact]
    public void W5_fires_once_per_press()
    {
        var r = new Range(WeaponClasses.Superball()).Hold(300);
        Assert.Equal(new[] { 0 }, r.ShotTicks);

        r.Wait(1).Hold(10).Wait(40).Hold(10);   // a pull at 301; one at 351 comes inside the 120-tick cooldown
        Assert.Equal(new[] { 0, 301 }, r.ShotTicks);
        r.Wait(70).Hold(1);   // the cooldown ended at 421
        Assert.Equal(new[] { 0, 301, 431 }, r.ShotTicks);
        Assert.Equal(1, r.Weapon.Magazine);
    }

    [Fact]
    public void W8_fires_2_shots_per_magazine()
    {
        var r = new Range(WeaponClasses.Rifle()).Hold(1000);
        Assert.Equal(new[] { 0, 300 }, r.ShotTicks);
        Assert.True(r.Weapon.Empty);
    }

    [Fact]
    public void Tap_of_1_tick_fires_1_shot_and_13_ticks_fire_2()
    {
        var tap = new Range(WeaponClasses.Pistol()).Hold(1).Wait(60);
        Assert.Equal(new[] { 0 }, tap.ShotTicks);
        Assert.Equal(new[] { 4 }, tap.StopTicks);   // ReleaseDelay 4: active on ticks 1–3 after the release

        var burst = new Range(WeaponClasses.Pistol()).Hold(13).Wait(60);
        Assert.Equal(new[] { 0, 12 }, burst.ShotTicks);
        Assert.Equal(new[] { 16 }, burst.StopTicks);

        var late = new Range(WeaponClasses.Pistol()).Hold(11).Wait(60);   // released at 11: the release delay still fires at 12
        Assert.Equal(new[] { 0, 12 }, late.ShotTicks);
    }

    [Fact]
    public void Phase_stream_drains_ammo_every_shot_tick_for_at_least_30_ticks()
    {
        var tap = new Range(WeaponClasses.PhaseStream()).Hold(1).Wait(60);
        Assert.Equal(Every(3, 10), tap.ShotTicks);
        Assert.Equal(290, tap.Weapon.Magazine);
        Assert.Equal(new[] { 0 }, tap.StartTicks);
        Assert.Equal(new[] { 30 }, tap.StopTicks);
        Assert.Equal((1f, 1f, 0f), (tap.Count(0, "starts"), tap.Count(0, "stops"), tap.Count(0, "pulses") - 10));

        var held = new Range(WeaponClasses.PhaseStream()).Hold(90).Wait(10);
        Assert.Equal(Every(3, 30), held.ShotTicks);
        Assert.Equal(new[] { 90 }, held.StopTicks);
        Assert.Equal(270, held.Weapon.Magazine);
    }

    [Fact]
    public void Wave_motion_waits_75_ticks_then_fires_and_auto_releases()
    {
        var r = new Range(WeaponClasses.WaveMotion());
        var charge = new List<int>();
        var beam = new List<int>();
        r.Run(400, t =>
        {
            if (t > 0 && r.Count(1, "starts") > 0 && charge.Count == 0) charge.Add(t - 1);
            if (t > 0 && r.Count(0, "starts") > 0 && beam.Count == 0) beam.Add(t - 1);
            return new WeaponInput(true);
        });

        Assert.Equal(new[] { 0 }, r.StartTicks);
        Assert.Equal(new[] { 0 }, charge);   // the charge slot (no delay) starts at the pull…
        Assert.Equal(new[] { 75 }, beam);    // …the shot slot after its DelayBeforeFiring
        Assert.Equal(new[] { 75 }, r.ShotTicks);
        Assert.Equal(17, r.Weapon.Magazine);
        Assert.Equal(new[] { 195 }, r.StopTicks);   // AutoRelease: ActiveFrames 120 after the first shot, though still held
        Assert.Equal((1f, 1f), (r.Count(0, "stops"), r.Count(1, "stops")));

        r.Wait(1).Hold(100);   // a new pull at 401 (the 150-tick cooldown ended at 225)
        Assert.Equal(new[] { 75, 476 }, r.ShotTicks);
        Assert.Equal(14, r.Weapon.Magazine);
    }

    [Fact]
    public void Pulse_goes_to_the_slots_of_the_firing_mode()
    {
        var pistol = new Range(WeaponClasses.Pistol()).Hold(30);
        Assert.Equal((3f, 3f), (pistol.Count(0, "pulses"), pistol.Count(1, "pulses")));   // the flash slot (TriggeredBy −1) too

        var wave = new Range(WeaponClasses.WaveMotion()).Run(70, t => new WeaponInput(false, AltFire: t is < 5 or >= 60));
        Assert.Equal(new[] { 0, 60 }, wave.ShotTicks);   // fire2: 1 round per pull, 60 ticks apart, no warm-up
        Assert.Equal((0f, 0f, 2f), (wave.Count(0, "pulses"), wave.Count(1, "pulses"), wave.Count(2, "pulses")));
        Assert.Equal(18, wave.Weapon.Magazine);
        Assert.Equal(2, wave.World.Particles.Particles.Count(p => p.Class.Name == WeaponClasses.Shot));

        var noSecondary = new Range(WeaponClasses.Pistol()).Run(30, _ => new WeaponInput(false, AltFire: true));
        Assert.Empty(noSecondary.ShotTicks);
    }

    [Fact]
    public void Start_and_Stop_follow_the_trigger()
    {
        var r = new Range(WeaponClasses.Pistol()).Hold(30).Wait(20);
        Assert.Equal(new[] { 0 }, r.StartTicks);
        Assert.Equal(new[] { 33 }, r.StopTicks);
        Assert.Equal(new[] { 0, 12, 24 }, r.ShotTicks);
        Assert.Equal((1f, 1f, 1f, 1f), (r.Count(0, "starts"), r.Count(1, "starts"), r.Count(0, "stops"), r.Count(1, "stops")));
        Assert.Equal(WeaponPhase.Ready, r.Weapon.Phase);

        r.Hold(1).Wait(10);
        Assert.Equal(new[] { 0, 50 }, r.StartTicks);
        Assert.Equal(new[] { 33, 54 }, r.StopTicks);
        Assert.Equal(2f, r.Count(0, "stops"));
    }

    [Fact]
    public void BackgroundFx_on_live_and_off_on_holster()
    {
        var r = new Range(WeaponClasses.Rifle());   // live from the start
        Assert.Equal((1f, 0f), (r.Count(0, "fxon"), r.Count(0, "fxoff")));
        Assert.True(r.Weapon.Live);

        r.Weapon.SetLive(false);   // holstered
        Assert.Equal((1f, 1f), (r.Count(0, "fxon"), r.Count(0, "fxoff")));
        r.Weapon.SetLive(false);
        Assert.Equal(1f, r.Count(0, "fxoff"));   // no change, no event
        r.Weapon.SetLive(true);   // drawn
        Assert.Equal(2f, r.Count(0, "fxon"));

        r.Hold(400);   // empty after two shots
        Assert.False(r.Weapon.Live);
        Assert.Equal(2f, r.Count(0, "fxoff"));
        Assert.Equal((2f, 1f), (r.Count(0, "delayon"), r.Count(0, "delayoff")));   // each shot's 300-tick cooldown; the second still runs

        Assert.True(r.Weapon.BeginReload());
        r.Wait(15);
        Assert.True(r.Weapon.ReloadPauseOver);
        r.Weapon.CompleteReload();   // reloaded with ammo: live again
        Assert.True(r.Weapon.Live);
        Assert.Equal(3f, r.Count(0, "fxon"));

        var slots = r.Weapon.SlotParticles.ToList();
        r.Weapon.Detach();   // dropped: off, then the slots are chopped
        Assert.All(slots, s => Assert.False(s!.Alive));
        Assert.All(r.Weapon.SlotParticles, Assert.Null);
        Assert.False(r.Weapon.Live);
    }

    [Fact]
    public void A_cooldown_ending_while_holstered_or_empty_sends_no_DelayStop()
    {
        // R-HolsteredFx: the Van de Graaff's DelayStop switches its arcs on (particles.md §2.4), so a holstered gun whose
        // cooldown ran out went on sparking at her fist.
        var r = new Range(WeaponClasses.Rifle());
        r.Hold(1);
        Assert.Equal((1f, 0f), (r.Count(0, "delayon"), r.Count(0, "delayoff")));
        r.Weapon.SetLive(false);
        r.Wait(400);
        Assert.Equal(0f, r.Count(0, "delayoff"));

        r.Weapon.SetLive(true);
        r.Hold(1);   // the last round: not live any more, the cooldown runs on an empty gun
        Assert.False(r.Weapon.Live);
        r.Wait(400);
        Assert.Equal(0f, r.Count(0, "delayoff"));
    }

    [Fact]
    public void Putting_an_empty_weapon_away_still_sends_BackgroundFxStop()
    {
        // R-HolsteredFx: a timer or effect its reload's DelayStart set going must not outlive the holster.
        var r = new Range(WeaponClasses.Rifle(), magazine: 0);
        Assert.False(r.Weapon.Live);
        r.Weapon.SetLive(false);
        Assert.Equal(1f, r.Count(0, "fxoff"));
        r.Weapon.SetLive(false);
        Assert.Equal(1f, r.Count(0, "fxoff"));   // no change, no event
        r.Weapon.SetLive(true);
        Assert.False(r.Weapon.Live);
        Assert.Equal(0f, r.Count(0, "fxon"));   // still empty
    }

    [Fact]
    public void A_weapon_attached_holstered_starts_with_its_effects_off()
    {
        var world = new CombatWorld(BoxCollisionWorld.Flat(), null, WeaponClasses.Library());
        var weapon = new Weapon(WeaponClasses.Rifle(), 2);
        weapon.Attach(world.Particles, null);
        weapon.SetLive(false);
        Assert.Equal(1f, weapon.SlotParticles[0]!.Float("fxoff"));
    }

    [Fact]
    public void Recoil_climbs_by_base_and_returns()
    {
        const float b = 0.0418879f, firing = 0.00174533f, back = 0.00383972f;
        var r = new Range(WeaponClasses.Pistol());
        r.Hold(1);
        Assert.Equal(b, r.Weapon.Recoil, 5);
        r.Hold(11);
        Assert.Equal(b - 11 * firing, r.Weapon.Recoil, 5);
        r.Hold(97);   // the 10th shot at 108
        Assert.Equal(10 * b - 108 * firing, r.Weapon.Recoil, 4);
        Assert.InRange(r.Weapon.Recoil, 0.2f, 0.25f);

        r.Wait(10);   // empty: no longer firing, back at ReturnSpeed
        Assert.Equal(10 * b - 108 * firing - 10 * back, r.Weapon.Recoil, 4);
        r.Wait(60);
        Assert.Equal(0, r.Weapon.Recoil);

        var m = r.Weapon.SlotWorld(0, Grip, null);
        Assert.Equal(Vector3.UnitZ, new Vector3(m.M21, m.M22, m.M23), new Vector3Comparer(1e-5f));   // no recoil: along the barrel
    }

    [Fact]
    public void Early_reload_wastes_the_rest()
    {
        var r = new Range(WeaponClasses.Pistol()).Hold(80).Wait(10);   // 7 shots: 3 left
        Assert.Equal(3, r.Weapon.Magazine);
        Assert.False(r.Weapon.CanReload(0));
        Assert.True(r.Weapon.CanReload(1));

        Assert.True(r.Weapon.BeginReload());
        Assert.Equal(WeaponPhase.ReloadPause, r.Weapon.Phase);
        Assert.False(r.Weapon.BeginReload());
        r.Hold(9);
        Assert.False(r.Weapon.ReloadPauseOver);
        r.Hold(1);   // PauseBeforeReload 10
        Assert.True(r.Weapon.ReloadPauseOver);
        Assert.DoesNotContain(r.ShotTicks, t => t >= 90);   // no fire while reloading
        r.Weapon.CompleteReload();
        Assert.Equal(10, r.Weapon.Magazine);   // not 13
        Assert.Equal(WeaponPhase.AfterReload, r.Weapon.Phase);

        r.Hold(24);
        Assert.DoesNotContain(r.ShotTicks, t => t >= 90);
        r.Hold(1);   // PauseAfterReload 25: fires on the 25th tick
        Assert.Equal(124, r.ShotTicks.Last());
        Assert.Equal((9f, 8f), (r.Count(0, "delayon"), r.Count(0, "delayoff")));   // 7 cooldowns, the reload, the new shot's

        var cancelled = new Range(WeaponClasses.Pistol(), magazine: 4);
        Assert.True(cancelled.Weapon.BeginReload());
        cancelled.Wait(12);
        cancelled.Weapon.CancelReload();   // a hit before the action frame: magazine unchanged
        Assert.Equal((4, WeaponPhase.Ready), (cancelled.Weapon.Magazine, cancelled.Weapon.Phase));
        Assert.False(new Range(WeaponClasses.Pistol()).Weapon.CanReload(3));   // full
        Assert.False(new Range(WeaponClasses.WaveMotion(), magazine: 2).Weapon.CanReload(3));   // BarabbasWeapon: never
    }

    [Fact]
    public void Placed_weapon_starts_full_and_character_weapon_from_ammo_percentage()
    {
        var pistol = WeaponClasses.Pistol().Data;
        var wave = WeaponClasses.WaveMotion().Data;
        Assert.Equal(new[] { 10, 5, 2, 0 }, new uint[] { 100, 50, 25, 0 }.Select(p => Weapon.StartingMagazine(pistol, p)));
        Assert.Equal(new[] { 20, 9, 3 }, new uint[] { 100, 50, 25 }.Select(p => Weapon.StartingMagazine(wave, p)));   // multiples of 3, full at 100

        var armory = WeaponClasses.Armory();
        Assert.Equal(10, armory.Create("pistol").Magazine);
        Assert.Equal(5, armory.Create("pistol", 50).Magazine);
        Assert.Throws<ArgumentException>(() => armory.Create("w99_none"));

        var infinite = new Range(WeaponClasses.Pistol(), magazine: 0, infinite: true).Hold(250);
        Assert.Equal(21, infinite.ShotTicks.Count);
        Assert.Equal(0, infinite.Weapon.Magazine);
        Assert.False(infinite.Weapon.Empty);
    }
}
