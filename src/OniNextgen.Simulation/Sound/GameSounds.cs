using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>
/// The game's own sounds, cued deterministically from the world (sound.md §7 and its character sound rules; spec
/// §7.27; R-SndRng: every pick that needs chance is the sound player's, but for the shouts' roll below):
/// <list type="bullet">
/// <item>Character animations [L]: each frame a character's main animation or overlay reaches plays the TRAM's own
/// sounds of that frame; on its sound frame (that of a variant table's assignment to the TRAM by name, else frame 0) the
/// character's variant chain (its ONCC variant, then the parents up to <c>any</c>) is searched: the TRAM's assignment,
/// else the entry for its sound type (<see cref="SoundType"/>) with the exact modifier (else the last Any entry), else
/// the variant's <c>Any</c>-type entries the same way; Punch and Kick take the modifier from the animation's highest
/// damage (≥ 15 heavy, ≥ 10 medium, > 0 light).</item>
/// <item>Shouts (R-Shout): frame 0 of an animation whose TRAM names a super slot (heavy punches and kicks, the super ninja's
/// fireball) says the class's line by its chance, as a callout (one voice per speaker; skipped while a script's line
/// plays). The chance is rolled on this system's own numbers, which nothing else reads and no hash includes.</item>
/// <item>Footsteps [L]: a TRAM footstep frame of a character on the floor plays the class's animation impact for the
/// animation's family (<see cref="ImpactKind"/>; a sprint run uses the sprint impact) on the floor's material (the
/// texture under the feet) with the class's impact modifier, through the impact table (<see cref="ImpactData.Sounds"/>),
/// at the character's feet; its AI noises (<see cref="ImpactData.AiSounds"/>, R-Hearing) go to the level's
/// <see cref="AiNoiseChannel"/> with the character as cause (landings, the land animations' impacts, as such).</item>
/// <item>Pain [L, simplified]: damage to a living character queues its hurt sound for 7 ticks (light; medium while
/// knocked down; heavy while blown up; a second hit while queued raises the kind); after one plays, no other for
/// <see cref="PainGapTicks"/> ticks (ours: the class's pain timers are not read). Death plays the death sound at once
/// (the original's death-scream chance is not reproduced: it always plays).</item>
/// <item>Doors [L]: opening plays the class's open sound at the door, closing its close sound; a lock or unlock that
/// changes something plays the door-lock/unlock event sound at the door; a manual door that will not open plays the
/// door-fail event sound (door success and unlock are empty slots in the data).</item>
/// <item>Laser triggers: an active trigger hums its class's active ambient at the emitter; a broken beam plays the hit
/// impulse there.</item>
/// <item>Items (R-ItemSounds), the player's only, unpositioned: a used hypo plays the use-hypo event, a hypo key press
/// at (over) full health the health-full event (an empty slot in both data sets: silent), one without a hypo and a
/// power-up refused at the carry limit the inventory-fail event; a power-up taken its receive event (ammo, cell, hypo,
/// LSI; shield and cloak have none).</item>
/// <item>Conditions (R-HealthAmbient): while the living player's health is below <see cref="Presentation.HudDial.LowHealth"/>
/// of the maximum the low-health condition ambient loops, while it is above the maximum (a hypo overdose) the
/// over-health one, while she has a force shield or a phase cloak theirs, unpositioned, in slots <see cref="ConditionSlotBase"/> + condition.</item>
/// </list>
/// Particle sound actions and impact sounds come through <see cref="CombatWorld.Sounds"/>; script sounds are
/// <see cref="SoundState"/>'s.
/// </summary>
public sealed partial class GameSounds : ILevelSystem
{
    /// <summary>A hurt sound waits this many ticks (more hits meanwhile raise it) [L].</summary>
    public const int PainDelayTicks = 7;

    /// <summary>Ours: ticks after a hurt sound before the next may play.</summary>
    public const int PainGapTicks = 30;

    /// <summary>The variant-table type for an assignment to a TRAM by name, and the all-types entries.</summary>
    public const string AnimationEntry = "Animation", AnyEntry = "Any", AnyModifier = "Any";

    /// <summary>R-Shout's own random numbers: never the simulation's, so a shout cannot reshuffle a fight.</summary>
    private readonly Random _shoutRolls = new SimRandom(ShoutSeed);

    private const int ShoutSeed = 0x0AC7;

    private readonly LevelWorld _world;
    private readonly Dictionary<string, SoundAnimationEntry> _assigned = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Fighter, Tracks> _tracks = new();
    private readonly Dictionary<LaserTriggerState, bool> _humming = new();
    private readonly Dictionary<TurretState, bool> _turretHum = new();
    private readonly bool[] _conditions = new bool[GameSettingsSounds.ConditionCount];

    /// <summary>The cue slot of condition ambient 0 (health low); the others follow.</summary>
    public const int ConditionSlotBase = 900;

    /// <summary>The condition ambients this system drives (sound.md §7: the game settings' condition slots).</summary>
    public const int HealthLowCondition = 0, HealthOverCondition = 1, ShieldCondition = 2, InvisCondition = 3;

    public GameSounds(LevelWorld world)
    {
        _world = world;
        foreach (var table in world.Data.GameSounds.Variants.Values)
            foreach (var e in table.Entries.Where(e => e.Type == AnimationEntry && e.Animation.Length > 0))
                _assigned.TryAdd(e.Animation, e);
        world.Doors.PhaseChanged += (door, phase) =>
        {
            if (door.Door.Class is not { } c) return;
            if (phase == DoorPhase.Opening) Sound.Impulse(c.OpenSound, door.Door.Object.Position);
            else if (phase == DoorPhase.Closing) Sound.Impulse(c.CloseSound, door.Door.Object.Position);
        };
        world.Doors.LockChanged += (door, locked) =>
            Sound.Event(locked ? GameSoundEvent.DoorLock : GameSoundEvent.DoorUnlock, door.Door.Object.Position);
        world.Doors.ManualUsed += (door, ok) =>
            Sound.Event(ok ? GameSoundEvent.DoorSuccess : GameSoundEvent.DoorFail, door.Door.Object.Position);
        world.System<LaserTriggers>().Tripped += laser =>
        {
            if (laser.Trigger.Class is { } c) Sound.Impulse(c.HitSound, laser.Transform.Translation);
        };
    }

    private SoundState Sound => _world.Sound;

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        var combat = _world.Combat;
        foreach (var f in combat.Fighters)
        {
            if (!_tracks.TryGetValue(f, out var t)) _tracks[f] = t = new Tracks();
            Animations(f, t);
            StepPain(f, t);
        }
        foreach (var gone in _tracks.Keys.Where(f => !combat.Fighters.Contains(f)).ToList()) _tracks.Remove(gone);
        foreach (var hit in combat.Hits) Hurt(hit.Victim, hit.Damage);
        foreach (var shot in combat.Shots) Hurt(shot.Victim, shot.Damage);
        foreach (var e in combat.CharacterEvents.Where(e => e.Kind == CharacterEventKind.Died)) Died(e.Fighter);
        foreach (var e in combat.ItemEvents)
            if (e.Fighter == _world.Player && ItemSound(e) is { } sound) Sound.Event(sound);
        if (_world.Player is { } player)
        {
            bool alive = player.Alive && player.MaxHealth > 0;
            Condition(HealthLowCondition, alive && player.Health < Presentation.HudDial.LowHealth * player.MaxHealth);
            Condition(HealthOverCondition, alive && player.Health > player.MaxHealth);
            Condition(ShieldCondition, alive && player.Inventory.Shields > 0);
            Condition(InvisCondition, alive && player.Inventory.Cloaks > 0);
        }
        int index = 0;
        foreach (var laser in _world.System<LaserTriggers>().All)
        {
            bool hum = laser.Active && laser.Trigger.Class is { ActiveSound.Length: > 0 };
            if (hum != _humming.GetValueOrDefault(laser))
            {
                string name = laser.Trigger.Class!.ActiveSound;
                if (hum) CueLaserHum(laser, index);
                else Sound.Cue(SoundCue.AmbientStop(name, SoundCue.LaserSlotBase + index));
                _humming[laser] = hum;
            }
            index++;
        }
        index = 0;
        foreach (var turret in _world.Turrets.All)
        {
            bool hum = turret.Active && turret.Class is { ActiveSound.Length: > 0 };
            if (hum != _turretHum.GetValueOrDefault(turret))
            {
                string name = turret.Class!.ActiveSound;
                if (hum) CueTurretHum(turret, index);
                else Sound.Cue(SoundCue.AmbientStop(name, SoundCue.TurretSlotBase + index));
                _turretHum[turret] = hum;
            }
            index++;
        }
    }

    public void Hash(StateHasher hasher)
    {
    }

    /// <summary>The game-settings event an item event plays (R-ItemSounds); null: none.</summary>
    public static GameSoundEvent? ItemSound(ItemEvent e) => e.Kind switch
    {
        ItemEventKind.HypoUsed => GameSoundEvent.UseHypo,
        ItemEventKind.HealthFull => GameSoundEvent.HealthFull,
        ItemEventKind.Refused => GameSoundEvent.InventoryFail,
        ItemEventKind.Received => e.PowerUp switch
        {
            PowerUpKind.Ammo => GameSoundEvent.ReceiveAmmo,
            PowerUpKind.EnergyCell => GameSoundEvent.ReceiveCell,
            PowerUpKind.Hypo => GameSoundEvent.ReceiveHypo,
            PowerUpKind.Lsi => GameSoundEvent.ReceiveLsi,
            _ => null,
        },
        _ => null,
    };

    /// <summary>Starts or stops a condition ambient when its state changes (R-HealthAmbient).</summary>
    private void Condition(int index, bool on)
    {
        if (_conditions[index] == on) return;
        _conditions[index] = on;
        string name = ConditionName(index);
        if (name.Length == 0) return;
        if (on) CueCondition(index);
        else Sound.Cue(SoundCue.AmbientStop(name, ConditionSlotBase + index));
    }

    private string ConditionName(int index)
    {
        var names = _world.Data.GameSounds.Events.Conditions;
        return index < names.Count ? names[index] : "";
    }

    private void CueCondition(int index) => Sound.Cue(SoundCue.AmbientStart(ConditionName(index), null, ConditionSlotBase + index));

    private void CueLaserHum(LaserTriggerState laser, int index) =>
        Sound.Cue(SoundCue.AmbientStart(laser.Trigger.Class!.ActiveSound, laser.Transform.Translation, SoundCue.LaserSlotBase + index));

    private void CueTurretHum(TurretState turret, int index) =>
        Sound.Cue(SoundCue.AmbientStart(turret.Class!.ActiveSound, turret.Transform.Translation, SoundCue.TurretSlotBase + index));

    /// <summary>After a restore: the hums and conditions on now cue their start once; the new sound player has no voices (spec §4.2).</summary>
    internal void Resync()
    {
        int index = 0;
        foreach (var laser in _world.System<LaserTriggers>().All)
        {
            if (_humming.GetValueOrDefault(laser)) CueLaserHum(laser, index);
            index++;
        }
        index = 0;
        foreach (var turret in _world.Turrets.All)
        {
            if (_turretHum.GetValueOrDefault(turret)) CueTurretHum(turret, index);
            index++;
        }
        for (int i = 0; i < _conditions.Length; i++)
            if (_conditions[i] && ConditionName(i).Length > 0) CueCondition(i);
    }

    /// <summary>
    /// The variant-table sound type of an animation type and its modifier (Any: from the damage), or null for types
    /// without one [L]: the families walk, run, slide, jump, stand, block, land, fly, kick, punch (a combo by its last
    /// blow), getting hit, knockdown, fall, startle, roll (crouched), holster, draw, the eight reloads, pickup, powerup
    /// and falling flail.
    /// </summary>
    public static (string Type, string Modifier)? SoundType(T type)
    {
        const string Any = AnyModifier, Crouch = "Crouch";
        return type switch
        {
            T.Walk or T.WalkSidestepLeft or T.WalkSidestepRight or T.WalkBackwards => ("Walk", Any),
            T.Run or T.RunBackwards or T.RunSidestepLeft or T.RunSidestepRight => ("Run", Any),
            T.Slide => ("Slide", Any),
            T.Jump or T.JumpForward or T.JumpBackward or T.JumpLeft or T.JumpRight => ("Jump", Any),
            T.Stand or T.Stance => ("Stand", Any),
            T.Block => ("Block", Any),
            T.Land or T.LandForward or T.LandRight or T.LandLeft or T.LandBack or T.LandHard or T.LandHardForward
                or T.LandHardRight or T.LandHardLeft or T.LandHardBack or T.LandDead => ("Land", Any),
            T.Fly => ("Fly", Any),
            T.Kick or T.KickForward or T.KickLeft or T.KickRight or T.KickBack or T.KickLow or T.Kick2 or T.Kick3 or T.Kick3Fw
                or T.KickHeavy or T.KickForwardHeavy or T.RunKick or T.RunBackKick or T.SidestepLeftKick or T.SidestepRightKick
                or T.ThrowForwardKick or T.ThrowBackwardKick or T.RunThrowForwardKick or T.RunThrowBackwardKick or T.GetupKickBack
                or T.PPK or T.PKK or T.KPK or T.PK or T.PPKK or T.PPKKK or T.PPKKKK or T.KfKf or T.KfKfKf or T.KlKl or T.KlKlKl
                or T.KrKr or T.KrKrKr or T.KbKb or T.KbKbKb or T.KdKd or T.KdKdKd => ("Kick", Any),
            T.Punch or T.PunchForward or T.PunchLeft or T.PunchRight or T.PunchBack or T.PunchLow or T.Punch2 or T.Punch3
                or T.Punch4 or T.PunchHeavy or T.PunchForwardHeavy or T.RunPunch or T.RunBackPunch or T.SidestepLeftPunch
                or T.SidestepRightPunch or T.ThrowForwardPunch or T.ThrowBackwardPunch or T.RunThrowForwardPunch
                or T.RunThrowBackwardPunch or T.PKP or T.KPP or T.KKP or T.KP or T.PfPf or T.PfPfPf or T.PlPl or T.PlPlPl
                or T.PrPr or T.PrPrPr or T.PbPb or T.PbPbPb or T.PdPd or T.PdPdPd => ("Punch", Any),
            T.HitOverlay or T.HitHead or T.HitBody or T.HitFoot or T.HitFallen or T.HitHeadBehind or T.HitBodyBehind
                or T.HitFootBehind or T.HitCrouchBehind or T.HitFootOuch or T.HitJewels => ("Getting Hit", Any),
            T.HitCrouch => ("Getting Hit", Crouch),
            T.KnockdownHead or T.KnockdownBody or T.KnockdownFoot or T.KnockdownHeadBehind or T.KnockdownBodyBehind
                or T.KnockdownFootBehind or T.KnockdownCrouchBehind => ("Knockdown", Any),
            T.Prone => ("Fall", Any),
            T.StartleLeft or T.StartleRight => ("Startle", Any),
            T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight => ("Roll", Crouch),
            T.Holster => ("Holster", Any),
            T.DrawPistol or T.DrawRifle => ("Draw Weapon", Any),
            T.ReloadPistol => ("Reload Pistol", Any),
            T.ReloadPhaseRifle => ("Reload Rifle", Any),
            T.ReloadPhaseStream => ("Reload Stream", Any),
            T.ReloadSuperball => ("Reload Superball", Any),
            T.ReloadVandegraf => ("Reload Vandegraf", Any),
            T.ReloadScramCannon => ("Reload Scram Cannon", Any),
            T.ReloadMercuryBow => ("Reload Mercury Bow", Any),
            T.ReloadScreamer => ("Reload Screamer", Any),
            T.PickupObject or T.PickupPistol or T.PickupRifle or T.PickupObjectMid or T.PickupPistolMid or T.PickupRifleMid => ("Pickup", Any),
            T.Powerup => ("Powerup", Any),
            T.FallingFlail => ("Falling Flail", Any),
            _ => null,
        };
    }

    /// <summary>
    /// The animation impact (the index into the class's 15 impact names: walk, run, crouch, slide, land, land hard,
    /// land dead, knockdown, thrown, standing turn, run start, single step, run stop, walk stop, sprint) a footstep of
    /// the type plays, or null [L]. Attacks land like jumps (some fly).
    /// </summary>
    public static int? ImpactKind(T type, bool sprint)
    {
        if (SoundType(type) is ("Kick" or "Punch", _)) return 4;
        return type switch
        {
            T.Walk or T.WalkStart or T.WalkSidestepLeft or T.WalkSidestepRight or T.WalkBackwards or T.WalkBackwardsStart
                or T.ConsoleWalk => 0,
            T.Run or T.RunBackwards or T.RunSidestepLeft or T.RunSidestepRight => sprint ? 14 : 1,
            T.CrouchRun or T.CrouchWalk or T.CrouchRunBackwards or T.CrouchWalkBackwards or T.CrouchRunSidestepLeft
                or T.CrouchRunSidestepRight or T.CrouchWalkSidestepLeft or T.CrouchWalkSidestepRight => 2,
            T.Slide => 3,
            T.Land or T.LandForward or T.LandRight or T.LandLeft or T.LandBack or T.Throw => 4,
            T.LandHard or T.LandHardForward or T.LandHardRight or T.LandHardLeft or T.LandHardBack => 5,
            T.LandDead => 6,
            T.Blownup or T.BlownupBehind or T.KnockdownHead or T.KnockdownBody or T.KnockdownFoot or T.KnockdownCrouch
                or T.KnockdownHeadBehind or T.KnockdownBodyBehind or T.KnockdownFootBehind or T.KnockdownCrouchBehind => 7,
            >= T.Thrown1 and <= T.Thrown6 or >= T.Thrown7 and <= T.Thrown12 or >= T.Thrown13 and <= T.Thrown17 => 8,
            T.StandingTurnLeft or T.StandingTurnRight => 9,
            T.RunStart or T.RunBackwardsStart or T.RunSidestepLeftStart or T.RunSidestepRightStart => 10,
            T.OneStepStop => 11,
            T.RunStop => 12,
            T.WalkStop => 13,
            _ => null,
        };
    }

    /// <summary>The impulse the variant chain gives the animation on its sound frame (null: none) [L].</summary>
    public string? VariantSound(Fighter fighter, MoveAnimation animation)
    {
        if (_assigned.TryGetValue(animation.ShortName, out var assigned)) return assigned.Impulse;
        if (SoundType(animation.Type) is not var (type, modifier)) return null;
        if (modifier == AnyModifier && type is "Punch" or "Kick")
        {
            int damage = animation.Attacks.Count == 0 ? 0 : animation.Attacks.Max(a => (int)a.Damage);
            modifier = damage >= 15 ? "Heavy Damage" : damage >= 10 ? "Medium Damage" : damage > 0 ? "Light Damage" : AnyModifier;
        }
        if (!_world.Data.GameSounds.Classes.TryGetValue(fighter.Setup.Name, out var sounds)) return null;
        foreach (var table in _world.Data.GameSounds.VariantChain(sounds.Variant))
            if ((Search(table, type, modifier) ?? Search(table, AnyEntry, modifier)) is { } impulse) return impulse;
        return null;
    }

    /// <summary>The table's entry of the type: the exact modifier's, else the last Any one [L].</summary>
    private static string? Search(SoundAnimationTable table, string type, string modifier)
    {
        string? found = null;
        foreach (var e in table.Entries)
        {
            if (e.Type != type || e.Modifier != AnyModifier && e.Modifier != modifier) continue;
            found = e.Impulse;
            if (e.Modifier == modifier) break;
        }
        return found;
    }

    /// <summary>Every frame reached since the last tick, of the main animation and the overlays.</summary>
    private void Animations(Fighter f, Tracks t)
    {
        var c = f.Controller;
        int frame = c.PoseFrame;
        int from = c.Transitions != t.Transitions || frame < t.Frame ? 0 : t.Frame + 1;
        for (int i = from; i <= frame; i++) Frame(f, c.Animation, i, main: true);
        t.Transitions = c.Transitions;
        t.Frame = frame;
        foreach (var slot in Enum.GetValues<OverlaySlot>())
        {
            var overlay = c.Overlay(slot);
            var (last, lastFrame) = t.Overlays[(int)slot];
            if (overlay.Animation is { } a)
            {
                int start = a != last || overlay.Frame < lastFrame ? 0 : lastFrame + 1;
                for (int i = start; i <= overlay.Frame; i++) Frame(f, a, i, main: false);
            }
            t.Overlays[(int)slot] = (overlay.Animation, overlay.Frame);
        }
    }

    private void Frame(Fighter f, MoveAnimation animation, int frame, bool main)
    {
        foreach (var s in animation.Sounds)
            if (s.Frame == frame) Sound.Impulse(s.Name, f.Position);
        int soundFrame = _assigned.TryGetValue(animation.ShortName, out var assigned) ? assigned.Frame : 0;
        if (frame == soundFrame && VariantSound(f, animation) is { } impulse) Sound.Impulse(impulse, f.Position);
        if (frame == 0) Shout(f, animation);
        if (!main || !f.Controller.OnFloor) return;
        foreach (var step in animation.Footsteps)
            if (step.Frame == frame) Footstep(f, animation);
    }

    /// <summary>
    /// R-Shout: the animation's super slot, by the class's chance. The other slots the data uses are taunts: the AI's taunt
    /// technique says those itself, on its own numbers (R-Callouts).
    /// </summary>
    private void Shout(Fighter f, MoveAnimation animation)
    {
        if (animation.Vocalization is < (int)AiVocalisation.SuperPunch or >= Oncc.VocalisationCount) return;
        var slot = (AiVocalisation)animation.Vocalization;
        var lines = f.Setup.Ai.Vocalisations;
        if (lines.Line(slot).Length > 0 && _shoutRolls.Next(100) < lines.Chance(slot)) Sound.Callout(lines.Line(slot), f.Position, f);
    }

    private void Footstep(Fighter f, MoveAnimation animation)
    {
        bool sprint = (animation.Varient & AnimationVarient.Sprint) != 0;
        if (ImpactKind(animation.Type, sprint) is not { } kind
            || !_world.Data.GameSounds.Classes.TryGetValue(f.Setup.Name, out var sounds) || kind >= sounds.AnimationImpacts.Count)
            return;
        var impacts = (_world.Data.Particles ?? _world.Data.Armory.Particles).Impacts;
        string? texture = _world.Combat.Level.Cast(f.Position + new Vector3(0, 4, 0), f.Position - new Vector3(0, 8, 0))?.Texture;
        var modifier = Enum.TryParse<ImpactModifier>(sounds.ImpactModifier, true, out var m) ? m : ImpactModifier.Any;
        string impact = sounds.AnimationImpacts[kind], material = impacts.MaterialOf(texture);
        foreach (var sound in impacts.Sounds(impact, material, modifier))
            Sound.Impulse(sound, f.Position);
        var source = kind is 4 or 5 or 6 ? AiNoiseSource.Landing : AiNoiseSource.Footstep;
        foreach (var noise in impacts.AiSounds(impact, material, modifier))
            _world.Noise.Noise(new AiNoise(noise.Type, f.Position, noise.Radius, f, null, 0, source));
    }

    private void Hurt(Fighter victim, int damage)
    {
        if (damage <= 0 || !victim.Alive) return;
        if (!_tracks.TryGetValue(victim, out var t)) _tracks[victim] = t = new Tracks();
        if (t.PainQuiet > 0) return;
        int kind = victim.Controller.Animation.Type switch
        {
            T.Blownup or T.BlownupBehind => 2,
            T.LandDead or T.KnockdownHead or T.KnockdownBody or T.KnockdownFoot or T.KnockdownHeadBehind or T.KnockdownBodyBehind
                or T.KnockdownFootBehind => 1,
            _ => 0,
        };
        if (t.PainLeft > 0) t.PainKind = Math.Max(t.PainKind, kind);
        else (t.PainLeft, t.PainKind) = (PainDelayTicks, kind);
    }

    private void StepPain(Fighter f, Tracks t)
    {
        if (t.PainQuiet > 0) t.PainQuiet--;
        if (t.PainLeft <= 0 || --t.PainLeft > 0) return;
        if (!f.Alive || !_world.Data.GameSounds.Classes.TryGetValue(f.Setup.Name, out var sounds)) return;
        Sound.Impulse(t.PainKind switch { 2 => sounds.HurtHeavy, 1 => sounds.HurtMedium, _ => sounds.HurtLight }, f.Position);
        t.PainQuiet = PainGapTicks;
    }

    private void Died(Fighter f)
    {
        if (_tracks.TryGetValue(f, out var t)) t.PainLeft = 0;
        if (_world.Data.GameSounds.Classes.TryGetValue(f.Setup.Name, out var sounds)) Sound.Impulse(sounds.Death, f.Position);
    }

    /// <summary>What was heard of a fighter: its animations' frames and its pain queue.</summary>
    private sealed partial class Tracks
    {
        public int Transitions = -1, Frame = -1, PainLeft, PainKind, PainQuiet;
        public readonly (MoveAnimation? Animation, int Frame)[] Overlays = new (MoveAnimation?, int)[2];
    }
}
