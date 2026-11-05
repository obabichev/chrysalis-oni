using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What made an AI noise (R-Hearing, ai.md §2.2).</summary>
public enum AiNoiseSource { Footstep, Landing, CrouchOrSlide, Taunt, MeleeHit, Throw, Gunfire, Impact, Shout, Door, Script, Projectile }

/// <summary>
/// A noise the AIs may hear (R-Hearing): its type, where it was made, its radius (the distance at which a hearer of
/// acuity 1 hears it; ai.md §2.2), the character that caused it and a second character it concerns (the victim of a
/// hit, a throw or a shot; null: none), the tick it was made in and what made it. Hearing places the contact at the
/// cause when there is one (ruling "Interim hearing").
/// </summary>
public readonly record struct AiNoise(AiSoundType Type, Vector3 Position, float Radius, Fighter? Cause, Fighter? Victim, int Tick,
    AiNoiseSource Source);

/// <summary>Where AI noises go (the level's <see cref="AiNoiseChannel"/>); the sink stamps the tick.</summary>
public interface IAiNoiseSink
{
    void Noise(AiNoise noise);
}

/// <summary>
/// The AI-noise channel (R-Hearing; ruling "Perception phase"): a level system, separate from audio, that collects every
/// AI noise of a tick in the order it was made and hands them to perception in the next tick's Perception phase
/// (<see cref="Heard"/>). Emitters [L]:
/// <list type="bullet">
/// <item>footsteps and landings: the impact-effect AI entries of the footstep's impact on the floor's material
/// (<see cref="GameSounds"/>, <c>ImpactData.AiSounds</c>);</item>
/// <item>particle impacts: their impact entry's AI sound, the particle's damage owner as the cause (<see cref="ParticleWorld.Noise"/>);</item>
/// <item>a door class with an AI sound (only <c>sbdoor04swing</c>: interesting 100) when the door starts opening or closing;</item>
/// <item><c>ai2_debug_makesound [type] [volume]</c> at the player's head height (default interesting, 1);</item>
/// <item>in the CharacterEvents phase, per fighter in fighter order: its gunfire (once per tick with a shot: the
/// firing mode's AI sound radius, gunshot, from its head height), a throw of it (melee 150 at the thrower, the thrower as
/// cause), and its roll, slide or taunt half-way through the animation (unimportant 60 / interesting 150, once per
/// animation); then the tick's melee hits and blocks (melee, 150 × <see cref="HitWeight"/>, at the victim, attacker as
/// cause); then for every shot that hurt a non-passive AI its shout (gunshot 120 at the victim, the shooter as cause
/// and the victim as the second character; the victim itself as cause when the shot has no owner).</item>
/// </list>
/// A noise whose cause or victim has left the world before the Perception phase keeps its position and loses the
/// character. <see cref="Recent"/> keeps the last <see cref="RecentTicks"/> ticks of noises for the debug overlay
/// (presentation only, not hashed).
/// </summary>
public sealed partial class AiNoiseChannel : ILevelSystem, IAiNoiseSink
{
    public const float CrouchOrSlideRadius = 60, TauntRadius = 150, MeleeHitRadius = 150, ThrowRadius = 150, ShoutRadius = 120,
        MediumHitWeight = 1.5f, HeavyHitWeight = 2f;

    /// <summary>How long <see cref="Recent"/> keeps a noise, in ticks.</summary>
    public const int RecentTicks = 60;

    /// <summary>A part's damage from which a melee hit is medium, and heavy (the impact modifier's split [L]).</summary>
    public const int MediumHitDamage = 10, HeavyHitDamage = 15;

    private readonly LevelWorld _world;
    private readonly List<AiNoise> _pending = new(), _heard = new(), _recent = new();
    // The animation (by the controller's transition count) whose half-way noise was made, and who threw each victim.
    private readonly Dictionary<Fighter, int> _halfway = new();
    private readonly Dictionary<Fighter, Fighter> _thrown = new();

    public AiNoiseChannel(LevelWorld world)
    {
        _world = world;
        world.Combat.Noise = this;
        world.Doors.PhaseChanged += (door, phase) =>
        {
            if (phase is not (DoorPhase.Opening or DoorPhase.Closing) || door.Door.Class is not { AiSoundType: { } type } c) return;
            Noise(new AiNoise(type, door.Door.Object.Position, c.AiSoundRadius, null, null, 0, AiNoiseSource.Door));
        };
    }

    /// <summary>The noises made since the previous Perception phase, in the order they were made (perception reads them).</summary>
    public IReadOnlyList<AiNoise> Heard => _heard;

    /// <summary>The noises of the last <see cref="RecentTicks"/> ticks (the debug overlay's rings; not hashed).</summary>
    public IReadOnlyList<AiNoise> Recent => _recent;

    /// <summary>Takes a noise for the next Perception phase, stamped with the current tick.</summary>
    public void Noise(AiNoise noise)
    {
        noise = noise with { Tick = _world.Tick };
        _pending.Add(noise);
        _recent.Add(noise);
    }

    /// <summary>A melee hit's loudness [L]: 1, or 1.5 from <see cref="MediumHitDamage"/>, or 2 from <see cref="HeavyHitDamage"/> (the part's damage).</summary>
    public static float HitWeight(HitEvent hit) =>
        hit.Part.Damage >= HeavyHitDamage ? HeavyHitWeight : hit.Part.Damage >= MediumHitDamage ? MediumHitWeight : 1;

    public void Register(CommandRegistry commands)
    {
        commands.Register("ai2_debug_makesound", "[sound_type:string | ] [volume:float | ]", MakeSound);
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Perception) Deliver();
        else if (phase == LevelPhase.CharacterEvents) Emit();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_pending.Count);
        foreach (var n in _pending) Hash(hasher, n);
        hasher.Add(_heard.Count);
        foreach (var n in _heard) Hash(hasher, n);
        foreach (var (f, transitions) in _halfway.OrderBy(p => p.Key.Id))
        {
            hasher.Add(f.Id);
            hasher.Add(transitions);
        }
        foreach (var (victim, thrower) in _thrown.OrderBy(p => p.Key.Id))
        {
            hasher.Add(victim.Id);
            hasher.Add(thrower.Id);
        }
    }

    private static void Hash(StateHasher hasher, AiNoise n)
    {
        hasher.Add((int)n.Type);
        hasher.Add(n.Position);
        hasher.Add(n.Radius);
        hasher.Add(n.Cause?.Id ?? 0);
        hasher.Add(n.Victim?.Id ?? 0);
        hasher.Add(n.Tick);
        hasher.Add((int)n.Source);
    }

    /// <summary>The Perception phase: the noises made since the last one become <see cref="Heard"/>; departed characters are dropped.</summary>
    private void Deliver()
    {
        var fighters = _world.Combat.Fighters;
        _heard.Clear();
        foreach (var n in _pending)
            _heard.Add(n with
            {
                Cause = n.Cause is { } c && fighters.Contains(c) ? c : null,
                Victim = n.Victim is { } v && fighters.Contains(v) ? v : null,
            });
        _pending.Clear();
        int now = _world.Tick;
        _recent.RemoveAll(n => now - n.Tick >= RecentTicks);
    }

    /// <summary>The CharacterEvents phase: the tick's gunfire, throws, half-way noises, melee hits and gun-hit shouts.</summary>
    private void Emit()
    {
        var combat = _world.Combat;
        foreach (var f in combat.Fighters)
        {
            Gunfire(f);
            Throw(f);
            Halfway(f);
        }
        foreach (var gone in _halfway.Keys.Where(f => !combat.Fighters.Contains(f)).ToList()) _halfway.Remove(gone);
        foreach (var gone in _thrown.Keys.Where(f => !combat.Fighters.Contains(f)).ToList()) _thrown.Remove(gone);
        foreach (var hit in combat.Hits)
        {
            if (hit.Outcome == HitOutcome.Thrown) continue;   // a throw's damage: the throw already made its noise
            Noise(new AiNoise(AiSoundType.Melee, hit.Victim.Position, MeleeHitRadius * HitWeight(hit), hit.Attacker, hit.Victim, 0,
                AiNoiseSource.MeleeHit));
        }
        foreach (var shot in combat.Shots)
        {
            // [L]: an AI hurt by gunfire warns its friends; the player and passive AIs do not shout.
            if (shot.Victim == _world.Player || shot.Victim.Brain is not ScriptedBrain { Passive: false } || _world.AiPassive) continue;
            Noise(new AiNoise(AiSoundType.Gunshot, shot.Victim.Position, ShoutRadius, shot.Owner ?? shot.Victim,
                shot.Owner is null ? null : shot.Victim, 0, AiNoiseSource.Shout));
        }
    }

    /// <summary>A shot this tick: the firing mode's AI sound radius, from the shooter's head height [L].</summary>
    private void Gunfire(Fighter f)
    {
        if (f.LastFire.Shots <= 0 || f.Weapon is not { } weapon) return;
        var modes = weapon.Class.Data.FiringModes;
        int mode = f.LastFire.Mode;
        if ((uint)mode >= (uint)modes.Count || modes[mode].AISoundRadius <= 0) return;
        Noise(new AiNoise(AiSoundType.Gunshot, Head(f), modes[mode].AISoundRadius, f, null, 0, AiNoiseSource.Gunfire));
    }

    /// <summary>A throw starts: a melee noise at the thrower [L].</summary>
    private void Throw(Fighter victim)
    {
        if (victim.ThrownBy is not { } thrower)
        {
            _thrown.Remove(victim);
            return;
        }
        if (_thrown.TryGetValue(victim, out var known) && known == thrower) return;
        _thrown[victim] = thrower;
        Noise(new AiNoise(AiSoundType.Melee, thrower.Position, ThrowRadius, thrower, victim, 0, AiNoiseSource.Throw));
    }

    /// <summary>A roll, slide or taunt reaching half its frames makes its noise once [L].</summary>
    private void Halfway(Fighter f)
    {
        var c = f.Controller;
        if (!f.Alive || HalfwayNoise(c.Animation.Type) is not var (type, radius, source)) return;
        if (c.Frame < c.Animation.FrameCount / 2 || _halfway.TryGetValue(f, out int done) && done == c.Transitions) return;
        _halfway[f] = c.Transitions;
        Noise(new AiNoise(type, f.Position, radius, f, null, 0, source));
    }

    /// <summary>The animation types that make a noise half-way through [L]: the crouch moves (rolls, Konoko's run slide) and slides, and taunts.</summary>
    private static (AiSoundType Type, float Radius, AiNoiseSource Source)? HalfwayNoise(T type) => type switch
    {
        T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Slide =>
            (AiSoundType.Unimportant, CrouchOrSlideRadius, AiNoiseSource.CrouchOrSlide),
        T.Taunt => (AiSoundType.Interesting, TauntRadius, AiNoiseSource.Taunt),
        _ => null,
    };

    /// <summary>The character's head height: the feet raised by the collision shape's top.</summary>
    private static Vector3 Head(Fighter f) => f.Position + new Vector3(0, f.Controller.Shape.Top, 0);

    /// <summary>
    /// <c>ai2_debug_makesound [type] [volume]</c> [L]: the player makes a noise at her head height; the type is
    /// <c>ignore</c> (unimportant), <c>interest…</c>, <c>danger</c>, <c>melee</c> or <c>gunshot</c> (default interesting),
    /// the volume its radius (default 1).
    /// </summary>
    private CommandResult MakeSound(CommandContext c)
    {
        var type = AiSoundType.Interesting;
        if (c.Has(0))
        {
            string name = c.Str(0);
            AiSoundType? parsed = name == "ignore" ? AiSoundType.Unimportant
                : name.StartsWith("interest", StringComparison.Ordinal) ? AiSoundType.Interesting
                : name == "danger" ? AiSoundType.Danger
                : name == "melee" ? AiSoundType.Melee
                : name == "gunshot" ? AiSoundType.Gunshot
                : null;
            if (parsed is not { } t)
            {
                c.Error($"unknown sound type '{name}'");
                return CommandResult.Done();
            }
            type = t;
        }
        float volume = c.Has(1) ? c.Float(1) : 1;
        if (_world.Player is { } player)
            Noise(new AiNoise(type, Head(player), volume, player, null, 0, AiNoiseSource.Script));
        return CommandResult.Done();
    }
}
