using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The range check's AI partner (5b-4 Task 9; ruling "The range check's gun-AI variant"): the nearest living hostile
/// within <see cref="SightRange"/>, fought by the CMBT profile's bands and behaviours (<see cref="CombatChoice"/>, every
/// <see cref="AiBrain.CombatCheckPeriod"/> ticks) with a gun body (line of fire on), a fire dodge from its class and a
/// melee body for Melee and no-gun modes (no gun search: the range has no guns lying about but the one at its feet, which it picks up). No perception, no scripts.
/// </summary>
public sealed class GunBrain : IBrain
{
    public const float SightRange = 600;

    private readonly Random _random;
    private readonly Dictionary<CombatMode, int> _modeTicks = new();
    private CombatRange? _band;
    private CombatMode _mode = CombatMode.Shoot;
    private Fighter? _target;
    private int _checkAt;

    public GunBrain(CombatProfile combat, MeleeKit? kit, int seed, DifficultyFactors difficulty)
    {
        Combat = combat;
        _random = new SimRandom(seed);
        Gun = new GunAi(new GunSettings(difficulty), _random) { LineOfFire = GunSafety.ClearShot };
        Melee = new MeleeAi(kit, new MeleeSettings(difficulty), new SimRandom(unchecked(seed * 31 + 1)));
    }

    public CombatProfile Combat { get; }
    public GunAi Gun { get; }
    public MeleeAi Melee { get; }
    public FireDodge? Dodge { get; private set; }
    public bool HoldFire { get; set; }
    public IReadOnlyDictionary<CombatMode, int> ModeTicks => _modeTicks;
    public string Activity { get; private set; } = "idle";

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        Gun.World ??= world;
        Dodge ??= new FireDodge(self.Setup.Ai, _random);
        Melee.Tokens ??= world.MeleeTokens;
        Melee.Ground ??= new MeleeGround(world.Level, null);
        if (Gun.PickUpInReach(world, self) is { } pickUp)   // a knockdown drops its gun at its feet (R-AIWeapon's next-to pickup)
        {
            Activity = Gun.Activity;
            return pickUp;
        }
        var target = world.Fighters.Where(f => f != self && f.Alive && Teams.Hostile(self.Team, f.Team)
                && Vector2.Distance(self.Ground, f.Ground) <= SightRange)
            .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();
        if (target is null)
        {
            Melee.Leave();
            Gun.EndGroup();
            Activity = "idle";
            return CombatIntent.None;
        }
        if (HoldFire)
        {
            Activity = "hold fire";
            return Gun.Stare(self, target);
        }
        bool usable = MeleeSwitch.UsableGun(self);
        if (Reactions.StanceOf(self.Controller) != Stance.Fallen && !MeleeAi.Attacking(self) && !self.Reloading
            && Dodge.Think(world, self, f => Teams.Hostile(self.Team, f.Team), _mode == CombatMode.Melee, usable, Melee.Ground, world.Tick) is { } dodge)
        {
            Activity = Dodge.Activity;
            return dodge;
        }
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (world.Tick >= _checkAt || target != _target)
        {
            if (target != _target) (_band, _target) = (null, target);
            _checkAt = world.Tick + AiBrain.CombatCheckPeriod;
            _band = CombatBands.Next(Combat, distance, _band);
            bool tooClose = usable && GunAi.TooClose(self, target, distance);
            var mode = CombatChoice.Choose(Combat, _band.Value, usable, tooClose, int.MaxValue);
            if (mode == CombatMode.Charge && _mode != CombatMode.Charge) Gun.BeginCharge(self);
            _mode = mode;
        }
        _modeTicks[_mode] = _modeTicks.GetValueOrDefault(_mode) + 1;
        bool canShoot = self.Armed && Reactions.StanceOf(self.Controller) != Stance.Fallen;   // the gun can go between checks
        CombatIntent? intent = !canShoot ? null : _mode switch
        {
            CombatMode.Shoot or CombatMode.RunForAlarm or CombatMode.BossAdvance => Gun.Hold(self, target, world.Tick),
            CombatMode.Charge when distance <= Gun.ChargeStop => Gun.Hold(self, target, world.Tick),
            CombatMode.Charge => Gun.Fire(self, target, world.Tick) is { } fire
                ? fire with { Move = new MovementIntent(Vector2.Normalize(target.Ground - self.Ground)) } : null,
            CombatMode.Stare => Gun.Stare(self, target),
            _ => null,
        };
        if (intent is { } shooting)
        {
            Melee.Leave();
            Activity = $"{_mode} · {Gun.Activity}";
            return GunAi.OnGround(self, shooting, Melee.Ground);
        }
        Gun.EndGroup();
        Activity = $"melee · {Melee.Activity}";
        return Melee.Think(world, self, target);
    }
}
