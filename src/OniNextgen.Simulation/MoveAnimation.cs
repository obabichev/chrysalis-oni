using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What the movement and combat rules need of one animation (docs/formats/movement.md §1–2, combat.md,
/// throws-and-inputs.md): its lookup key, timing, atomic range, shortcuts, root motion and combat data (attack parts,
/// throw, self-damage, invulnerability, pauses, direct links). <see cref="Source"/> is the decoded animation used for
/// posing; unit tests leave it null.
/// </summary>
public sealed class MoveAnimation
{
    /// <summary>The TRAM name, e.g. TRAMKONOKOrun_lt.</summary>
    public required string Name { get; init; }
    public required AnimationType Type { get; init; }
    public required AnimationState FromState { get; init; }
    public required AnimationState ToState { get; init; }
    public AnimationVarient Varient { get; init; }

    /// <summary>The collection weight of the primary key (shortcut keys always weigh 100).</summary>
    public int Weight { get; init; } = 100;
    public required int FrameCount { get; init; }

    /// <summary>Frames in [AtomicStart, AtomicEnd] cannot be interrupted; "none" is stored as 1..0, "all" as 0..65535.</summary>
    public int AtomicStart { get; init; } = 1;
    public int AtomicEnd { get; init; }

    /// <summary>Blend length (frames) into whatever follows through a primary key; 0 = the default.</summary>
    public int EndInterpolation { get; init; }
    public IReadOnlyList<TramShortcut> Shortcuts { get; init; } = Array.Empty<TramShortcut>();

    /// <summary>Horizontal root move from frame f to f + 1 in the character frame (+Z forward, +X left), one per frame.</summary>
    public required Vector2[] Velocities { get; init; }

    /// <summary>Pelvis height above the floor point, one per frame.</summary>
    public required float[] Heights { get; init; }
    public AnimationFlags Flags { get; init; }
    public Animation? Source { get; init; }

    /// <summary>Attack parts: active frames [Start, End], damage, hit type and lengths (combat.md §1).</summary>
    public IReadOnlyList<TramAttack> Attacks { get; init; } = Array.Empty<TramAttack>();

    /// <summary>Damage the character takes at given frames of its own animation (throw targets, combat.md §8).</summary>
    public IReadOnlyList<TramSelfDamage> SelfDamage { get; init; } = Array.Empty<TramSelfDamage>();

    /// <summary>Throw pairing of a thrower's animation: victim offset and turn, range, the victim's animation type.</summary>
    public TramThrow? Throw { get; init; }

    /// <summary>Frames [InvulnerableStart, InvulnerableEnd] are invulnerable; (0, 0) means none (R-Inv).</summary>
    public int InvulnerableStart { get; init; }
    public int InvulnerableEnd { get; init; }

    /// <summary>Ticks after the animation without input (hard) or without a new attack (soft), unless a direct link follows (R-Pause).</summary>
    public int HardPause { get; init; }
    public int SoftPause { get; init; }

    /// <summary>Short names of the animations that may follow without a pause (combo links, R-ComboLink).</summary>
    public IReadOnlyList<string> DirectLinks { get; init; } = Array.Empty<string>();

    /// <summary>The first level where the move is available (vanilla's chapter unlocks; R-FirstLevel).</summary>
    public int FirstLevel { get; init; }

    /// <summary>Facing change (radians, + turns left) applied when the animation ends (e.g. the back get-up kick).</summary>
    public float FinalRotation { get; init; }

    /// <summary>The attack's farthest horizontal reach and its per-10° ring (combat.md §2; for the AI).</summary>
    public float MaxReach { get; init; }
    public IReadOnlyList<float> AttackRing { get; init; } = Array.Empty<float>();

    /// <summary>Floor-to-toe offset of the body per frame (position track; the flip tucks the feet up, R-FlipPhysics).</summary>
    public IReadOnlyList<float> ToeHeights { get; init; } = Array.Empty<float>();

    /// <summary>
    /// The frame at which the animation acts (a reload refills, a holster or draw moves the weapon, a pickup takes the
    /// item, a disarm steals the gun; docs/formats/weapons.md §3–4); −1 when it has none (0xFFFF in the data).
    /// </summary>
    public int ActionFrame { get; init; } = -1;

    /// <summary>The class vocalisation the animation says (TRAM 0x56, an <see cref="OnccVocalisations"/> slot; R-Shout); −1 none (0xFFFF in the data).</summary>
    public int Vocalization { get; init; } = -1;

    /// <summary>The type whose aiming screen bends this animation (weapons.md §3.2; None: no screen).</summary>
    public AnimationType AimingType { get; init; }

    /// <summary>An overlay's bones: used bones add the overlay's rotation, replaced bones take it (R-OverlayPose).</summary>
    public BoneMask UsedBones { get; init; }
    public BoneMask ReplacedBones { get; init; }

    /// <summary>The impulse sounds the TRAM plays at its frames (sound.md §7).</summary>
    public IReadOnlyList<TramSound> Sounds { get; init; } = Array.Empty<TramSound>();

    /// <summary>The TRAM's footstep frames (left, right or both feet; sound.md §7).</summary>
    public IReadOnlyList<TramFootstep> Footsteps { get; init; } = Array.Empty<TramFootstep>();

    /// <summary>The attack's named impact (TRAM 0x140, e.g. <c>konflash1</c>; "" = none), looked up in the class's ONIA (R-MeleeImpact).</summary>
    public string ImpactName { get; init; } = "";

    /// <summary>The class particles the animation attaches to bones over frame ranges (TRAM particle list, R-AnimParticles).</summary>
    public IReadOnlyList<TramParticle> Particles { get; init; } = Array.Empty<TramParticle>();

    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;

    public bool IsAtomicAt(int frame) => frame >= AtomicStart && frame <= AtomicEnd;

    public bool Has(AnimationFlags flag) => (Flags & flag) != 0;

    public bool IsAttack => Attacks.Count > 0;

    /// <summary>Overlays (recoil, reload, holster, draw, hit flinches) play on top of a base animation, never as one.</summary>
    public bool IsOverlay => Has(AnimationFlags.Overlay);

    /// <summary>Invulnerable by flag (whole animation) or inside the invulnerable frame range (combat.md §3 item 5).</summary>
    public bool IsInvulnerableAt(int frame) =>
        Has(AnimationFlags.Invulnerable)
        || (!(InvulnerableStart == 0 && InvulnerableEnd == 0) && frame >= InvulnerableStart && frame <= InvulnerableEnd);

    /// <summary>The floor-to-toe offset at a frame, 0 when the animation has no position track.</summary>
    public float ToeHeightAt(int frame) => ToeHeights.Count == 0 ? 0 : ToeHeights[Math.Clamp(frame, 0, ToeHeights.Count - 1)];

    /// <summary>The stored action frame of an animation without one.</summary>
    public const int NoActionFrame = 0xFFFF, NoVocalization = 0xFFFF;

    /// <param name="directLinks">Short names of the animation's direct links (the header stores raw links).</param>
    public static MoveAnimation FromAnimation(Animation animation, int weight, IReadOnlyList<string>? directLinks = null)
    {
        var h = animation.Header;
        return new MoveAnimation
        {
            Name = animation.Name,
            Type = h.Type,
            FromState = h.FromState,
            ToState = h.ToState,
            Varient = h.Varient,
            Weight = weight,
            FrameCount = animation.FrameCount,
            AtomicStart = h.AtomicStart,
            AtomicEnd = h.AtomicEnd,
            EndInterpolation = h.EndInterpolation,
            Shortcuts = animation.Gameplay.Shortcuts,
            Velocities = animation.Velocities,
            Heights = animation.Heights ?? new float[animation.FrameCount],
            Flags = h.Flags,
            Source = animation,
            Attacks = animation.Gameplay.Attacks,
            SelfDamage = animation.Gameplay.SelfDamage,
            Throw = animation.Gameplay.Throw,
            InvulnerableStart = h.InvulnerableStart,
            InvulnerableEnd = h.InvulnerableEnd,
            HardPause = h.HardPause,
            SoftPause = h.SoftPause,
            DirectLinks = directLinks ?? Array.Empty<string>(),
            FirstLevel = h.FirstLevel,
            FinalRotation = h.FinalRotation,
            MaxReach = h.AttackMaxReach,
            AttackRing = h.AttackRing,
            ToeHeights = animation.Gameplay.Positions.Select(p => p.YOffset).ToArray(),
            ActionFrame = h.ActionFrame == NoActionFrame ? -1 : h.ActionFrame,
            Vocalization = h.Vocalization == NoVocalization ? -1 : h.Vocalization,
            AimingType = h.AimingType,
            UsedBones = h.UsedBones,
            ReplacedBones = h.ReplacedBones,
            Sounds = animation.Gameplay.Sounds,
            Footsteps = animation.Gameplay.Footsteps,
            ImpactName = h.ImpactParticle,
            Particles = animation.Gameplay.Particles,
        };
    }

    public override string ToString() => ShortName;
}
