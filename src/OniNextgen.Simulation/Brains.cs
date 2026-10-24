using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// One tick of a fighter's input (spec §3.1): movement (directions in world axes), the punch and kick buttons (held
/// states; the fighter finds presses itself) and the target (AI brains), which the fighter keeps facing. Guard (for AI
/// brains) raises the block animation while held, so its block flag stops attacks from the front. The weapon's
/// triggers (fire1, fire2; held states), reload, pick up, holster/draw and drop (presses) and the point the weapon
/// aims at (world, Oni units; R-AimPoint) come with it (spec §7.2). Use (the use key: consoles, talk, manual doors;
/// served by the level, milestone 5a Task 23) and Hypo (R-Hypo) are held states like the others. Taunt (a press; the melee
/// AI's Taunt maneuver, the original's action key [L]) starts the class's taunt where its state has one.
/// </summary>
public readonly record struct CombatIntent(MovementIntent Move, bool Punch = false, bool Kick = false, Fighter? Target = null,
    bool Guard = false, bool Fire = false, bool AltFire = false, bool Reload = false, bool PickUp = false, bool Holster = false,
    bool Drop = false, Vector3? AimPoint = null, bool Use = false, bool Hypo = false, bool Taunt = false)
{
    public static readonly CombatIntent None = default;
}

/// <summary>Decides a fighter's input each tick (spec §3.1). Brains see the world as it was after the previous tick.</summary>
public interface IBrain
{
    CombatIntent Think(CombatWorld world, Fighter self);
}

/// <summary>A brain that does nothing: the fighter stands (and blocks only when its stance allows, combat.md §5).</summary>
public sealed class IdleBrain : IBrain
{
    public static readonly IdleBrain Instance = new();

    public CombatIntent Think(CombatWorld world, Fighter self) => CombatIntent.None;
}

/// <summary>A brain made of a function, for scripted fighters and tests.</summary>
public sealed class DelegateBrain(Func<CombatWorld, Fighter, CombatIntent> think) : IBrain
{
    public CombatIntent Think(CombatWorld world, Fighter self) => think(world, self);
}
