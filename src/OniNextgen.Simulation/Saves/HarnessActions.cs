using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>What the harness did to the world directly (spec §10, last row): one kind per way it reaches in.</summary>
public enum HarnessKind { Teleport, Face, Moved, SetHealth, Invincible, Unstoppable, Shot, Arm, Skip, Console, Dismiss }

/// <summary>
/// One change the harness made to the world at <paramref name="Tick"/> (before that tick ran). <paramref name="Fighter"/> is a
/// <see cref="Simulation.Fighter.Id"/> (0: none); <paramref name="At"/> a position or, for a shot, its direction;
/// <paramref name="Value"/> a facing, health, damage or flag (1: on); <paramref name="Text"/> a console line, a weapon, or for a
/// skip <c>request</c> or <c>modal</c> (a skip the world stopped at a modal screen without a tick).
/// </summary>
public readonly record struct HarnessAction(int Tick, HarnessKind Kind, int Fighter, Vector3 At, float Value, string? Text);

/// <summary>
/// The harness's hands (<see cref="ObjectiveDriver"/>, <see cref="FightSweep"/>, <see cref="Playthrough"/>): each method does
/// what the harness did directly before, and logs it on <paramref name="tape"/> when a check is taping, so a restored world can
/// be given the same (<see cref="Replay"/>). With no tape it only does it: a run without a check is as before.
/// </summary>
public sealed class HarnessActions(LevelWorld world, SaveTape? tape)
{
    /// <summary>The hands on a world, logging on its tape if a check set one.</summary>
    public static HarnessActions On(LevelWorld world) => new(world, world.Tape);

    private void Log(HarnessKind kind, Fighter? f = null, Vector3 at = default, float value = 0, string? text = null) =>
        tape?.Log(new HarnessAction(world.Tick, kind, f?.Id ?? 0, at, value, text));

    public void Teleport(Fighter f, Vector3 at)
    {
        f.Controller.Teleport(at);
        Log(HarnessKind.Teleport, f, at);
    }

    public void Face(Fighter f, float facing)
    {
        f.Controller.SetFacing(facing);
        Log(HarnessKind.Face, f, value: facing);
    }

    public void Moved(Fighter f)
    {
        f.Moved();
        Log(HarnessKind.Moved, f);
    }

    public void SetHealth(Fighter f, int health)
    {
        f.SetHealth(health);
        Log(HarnessKind.SetHealth, f, value: health);
    }

    /// <summary>Only a change is logged: the driver sets it before every tick.</summary>
    public void Invincible(Fighter f, bool on)
    {
        if (f.Invincible == on) return;
        f.Invincible = on;
        Log(HarnessKind.Invincible, f, value: on ? 1 : 0);
    }

    /// <summary>Only a change is logged: the driver sets it before every tick.</summary>
    public void Unstoppable(Fighter f, bool on)
    {
        if (f.Unstoppable == on) return;
        f.Unstoppable = on;
        Log(HarnessKind.Unstoppable, f, value: on ? 1 : 0);
    }

    /// <summary>The driver's kill: a shot of the player's (its owner), from her weapon, of <paramref name="damage"/> along <paramref name="direction"/>.</summary>
    public void Shot(Fighter victim, int damage, Vector3 direction)
    {
        victim.TakeShot(Damage(world, damage, direction));
        Log(HarnessKind.Shot, victim, direction, damage);
    }

    private static ShotDamage Damage(LevelWorld world, int damage, Vector3 direction) =>
        new(world.Player, "harness", damage, 0, 0, ParticleDamageType.Normal, direction, FromWeapon: true);

    /// <summary>The weapon of the data's armory, with no end of ammunition.</summary>
    public void Arm(Fighter f, string weapon)
    {
        f.Arm(world.Data.Armory.Create(weapon, infiniteAmmo: true));
        Log(HarnessKind.Arm, f, text: weapon);
    }

    /// <summary>Esc during a cutscene (<see cref="Cutscene.RequestSkip"/>); the ticks the skip then runs are taped as any.</summary>
    public bool Skip()
    {
        if (!world.Cutscene.RequestSkip()) return false;
        Log(HarnessKind.Skip, text: "request");
        return true;
    }

    /// <summary>A console line (a cheat), logged whether it worked or not: a failed line may have done part of its work.</summary>
    public (bool Ok, string? Error) Console(string line)
    {
        var result = world.Scripts.Execute(line);
        Log(HarnessKind.Console, text: line);
        return result;
    }

    public void Dismiss()
    {
        world.DismissModal();
        Log(HarnessKind.Dismiss);
    }

    /// <summary>Does <paramref name="a"/> to <paramref name="world"/> again, as it was done (the replay of a check's stretch).</summary>
    public static void Replay(LevelWorld world, HarnessAction a)
    {
        switch (a.Kind)
        {
            case HarnessKind.Teleport:
                FighterOf(world, a).Controller.Teleport(a.At);
                break;
            case HarnessKind.Face:
                FighterOf(world, a).Controller.SetFacing(a.Value);
                break;
            case HarnessKind.Moved:
                FighterOf(world, a).Moved();
                break;
            case HarnessKind.SetHealth:
                FighterOf(world, a).SetHealth((int)a.Value);
                break;
            case HarnessKind.Invincible:
                FighterOf(world, a).Invincible = a.Value != 0;
                break;
            case HarnessKind.Unstoppable:
                FighterOf(world, a).Unstoppable = a.Value != 0;
                break;
            case HarnessKind.Shot:
                FighterOf(world, a).TakeShot(Damage(world, (int)a.Value, a.At));
                break;
            case HarnessKind.Arm:
                FighterOf(world, a).Arm(world.Data.Armory.Create(a.Text!, infiniteAmmo: true));
                break;
            case HarnessKind.Skip when a.Text == "modal":
                world.Cutscene.StopSkipAtModal();
                break;
            case HarnessKind.Skip:
                world.Cutscene.RequestSkip();
                break;
            case HarnessKind.Console:
                world.Scripts.Execute(a.Text!);
                break;
            case HarnessKind.Dismiss:
                world.DismissModal();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(a), a.Kind, "an unknown harness action");
        }
    }

    private static Fighter FighterOf(LevelWorld world, HarnessAction a) =>
        world.Combat.Fighters.FirstOrDefault(f => f.Id == a.Fighter)
        ?? throw new InvalidOperationException($"tick {a.Tick}: the tape's {a.Kind} names fighter #{a.Fighter}, which this world does not have");
}
