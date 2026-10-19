using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Play (milestone 3 spec §3.4, milestone 4 spec §3.2): a <see cref="CombatWorld"/> in a loaded level, with Konoko under
/// the player's brain (keyboard and mouse, or an <see cref="InputScript"/>) and any sparring partners. The world steps
/// once per physics tick (60 Hz); rendering interpolates between the last two ticks. A scripted run also records a
/// <see cref="WalkCheck"/> of the player. Milestone 4b: the data set's <see cref="Armory"/> runs the world's particles,
/// the level's placed weapons and power-ups lie in it, the player and the partners carry their starting weapons; the
/// player aims along the camera's centre ray and the <see cref="WeaponHud"/> shows her crosshair, laser and ammo.
/// </summary>
public partial class PlayMode : Node3D
{
    /// <summary>The orbit point, in metres above the feet (above the pelvis), times the body scale.</summary>
    public const float CameraTargetHeight = 1.45f;

    /// <summary>When the spring arm is shorter than this (metres), the camera is inside Konoko and she is hidden.</summary>
    public const float HideWithin = 0.6f;

    /// <summary>How far below the placement the spawn looks for a floor, in units.</summary>
    public const float SpawnSearch = 50f;

    /// <summary>Physics ticks to wait for the level's static body before giving up on the floor (she then falls).</summary>
    private const int SpawnTicks = 10;

    private readonly PlayerBrain _brain = new();
    private readonly List<FighterView> _views = new();
    private readonly Dictionary<Character, CharacterAssets> _assets = new();
    private readonly Dictionary<string, CombatClass> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<WorldItem, ItemView> _items = new();
    private IReadOnlyList<CharacterPlacement> _placements = Array.Empty<CharacterPlacement>();
    private WeaponAssets _weaponAssets = new(Armory.Empty);
    private ParticleView? _particles;
    private PlayCamera _camera = null!;
    private PlayerSetup? _setup;
    private CombatWorld? _world;
    private GodotCollisionWorld? _level;
    private Fighter? _player;
    private Dictionary<OniTexture, ImageTexture> _textures = new();
    private float[]? _spawn;
    private InputScript? _script;
    private int _scriptTick;
    private int _spawnTicks;
    private bool _placed, _lit;
    private bool _fireClicked, _altFireClicked, _punchClicked, _kickClicked;
    private WeaponHud? _hud;
    private string? _pendingDuel;
    private Fighter? _duelPartner;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    /// <summary>Raised when the duel's partner cannot be spawned (unknown class, no room in front of Konoko).</summary>
    public event Action<string>? DuelFailed;

    /// <summary>The duel check of a scripted duel (<c>--duel</c> with <c>--input</c>), once its partner stands.</summary>
    public DuelCheck? Duel { get; private set; }

    public bool Active => _player is not null;

    /// <summary>The sparring partners' class list and settings (the level's placed classes).</summary>
    public SparringRoster Roster { get; private set; } = new(Array.Empty<string>());

    /// <summary>Raised when the roster's selection or settings change (the sparring panel follows it).</summary>
    public event Action? RosterChanged;

    /// <summary>True while a settings panel needs the free mouse: world clicks neither take it back nor punch or kick.</summary>
    public bool MouseFree { get; set; }

    /// <summary>The world freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    public CombatWorld? World => _world;

    /// <summary>The data set's weapons, particle classes and impact tables (<see cref="Armory.Empty"/> until set).</summary>
    public Armory Armory => _weaponAssets.Armory;
    public WeaponAssets WeaponAssets => _weaponAssets;
    public Fighter? Player => _player;
    public PlayerBrain Brain => _brain;
    public CharacterController? Controller => _player?.Controller;
    public PlayerSetup? Setup => _setup;
    public PlayCamera Camera => _camera;
    public WalkCheck? Check { get; private set; }
    public InputScript? Script => _script;

    /// <summary>R-FlipPhysics option for the player (<c>--flip-lift</c>): a flip restarts the jump-hold lift once per jump.</summary>
    public bool FlipLift { get; set; }

    /// <summary>Scripted mouse look: this much mouse motion (pixels) every rendered frame (<c>--look</c>), or null.</summary>
    public Vector2? ScriptedLook { get; set; }

    public override void _Ready()
    {
        _camera = new PlayCamera { Name = "PlayCamera" };
        AddChild(_camera);
        _hud = new WeaponHud(this);
    }

    /// <summary>Quitting during Play frees the fighters and the collision world's shapes before Godot checks for leaks.</summary>
    public override void _ExitTree() => Stop();

    /// <summary>
    /// The data set's armory with its Godot assets, and the level's character placements (the partners' starting
    /// weapons); call before <see cref="Start"/>, which builds the world on the armory's particle library.
    /// </summary>
    public void SetArmory(WeaponAssets assets, IReadOnlyList<CharacterPlacement> placements)
    {
        _weaponAssets = assets;
        _placements = placements;
    }

    /// <summary>
    /// Spawns the player at the level's player start, or at <paramref name="spawn"/> (x, y, z in Oni units, facing in degrees).
    /// <paramref name="orbit"/>: yaw relative to her facing, pitch (degrees), distance (m).
    /// </summary>
    public void Start(PlayerSetup setup, Dictionary<OniTexture, ImageTexture> textures, InputScript? script, float[]? orbit = null,
        float[]? spawn = null, ShotCollision? shots = null)
    {
        Stop();
        _setup = setup;
        _textures = textures;
        _spawn = spawn;
        _level = new GodotCollisionWorld(this) { Shots = shots ?? ShotCollision.Empty };
        _camera.IgnoreBody(_level.Body);
        _world = new CombatWorld(_level, null, Armory.Particles);
        LevelItems.Populate(_world, setup.Weapons, setup.PowerUps, Armory);
        _particles = new ParticleView(_world.Particles, _weaponAssets, this);
        SpawnPlayer();
        _script = script;
        _scriptTick = 0;
        Check = script is null ? null : new WalkCheck(expectJump: script.Text.Contains("jump", StringComparison.Ordinal));
        Paused = false;
        _camera.Reset(Target(_player!.Position), _player.Facing);
        if (orbit is [var yaw, var pitch, var distance])
            _camera.Orbit(_camera.Yaw + Mathf.DegToRad(yaw), Mathf.DegToRad(pitch), distance);
        _camera.Current = true;
        Render(1, 0);
    }

    /// <summary>The classes a sparring partner can be (the level's placed classes, loaded with their animations).</summary>
    public void SetClasses(IReadOnlyList<CombatClass> classes)
    {
        _classes.Clear();
        foreach (var c in classes) _classes[c.Name] = c;
        Roster = new SparringRoster(classes.Select(c => c.Name).ToList(), _setup?.Character.ClassName, PartnerWeapons(Armory));
        RosterChanged?.Invoke();
    }

    /// <summary>
    /// The weapons a partner can be given: the armory's real ones (spec §7.1: not w10_sni, never used, nor w12_ba2, the
    /// Wave Motion Cannon's beam), in weapon number order.
    /// </summary>
    public static IReadOnlyList<string> PartnerWeapons(Armory armory) => armory.Weapons.Keys
        .Where(n => n is not ("w10_sni" or "w12_ba2"))
        .OrderBy(Number).ThenBy(n => n, StringComparer.Ordinal)
        .ToList();

    /// <summary>The weapon number of a class name (w11_ba1 → 11).</summary>
    private static int Number(string name) =>
        int.TryParse(name.AsSpan(1, Math.Max(name.IndexOf('_') - 1, 0)), out int number) ? number : int.MaxValue;

    /// <summary>The spare clips or cells a partner given a weapon by name gets (R-AIWeapon reloads with them).</summary>
    public const int PartnerSpares = 2;

    /// <summary>
    /// G: a sparring partner of the roster's class in front of Konoko (or where there is room), facing her, on the other
    /// team, armed by <paramref name="weapon"/> (else the roster's choice): null is the class's starting weapon in this
    /// level, <see cref="SparringRoster.NoWeapon"/> unarmed. Null when there is no class or no room.
    /// </summary>
    public Fighter? SpawnPartner(string? className = null, string? weapon = null)
    {
        if (_world is null || _player is null) return null;
        if ((className ?? Roster.Selected) is not { } name || !_classes.TryGetValue(name, out var combatClass)) return null;
        if (SparringRoster.SpawnPoint(_world, _player) is not { } spot) return null;
        var to = _player.Ground - new System.Numerics.Vector2(spot.X, spot.Z);
        var settings = Roster.NextSettings();
        var partner = AddFighter(combatClass, spot, MathF.Atan2(to.X, to.Y), new SparringBrain(settings), team: 1);
        ArmPartner(partner, weapon ?? settings.Weapon);
        return partner;
    }

    /// <summary>
    /// A partner's weapon (milestone 4b spec §3.2): null = the weapon, magazine and spares of the first placement of its
    /// class in this level that carries one (unarmed when none does); <see cref="SparringRoster.NoWeapon"/> = unarmed;
    /// a weapon name = that weapon, full, with <see cref="PartnerSpares"/> spares of its kind.
    /// </summary>
    private void ArmPartner(Fighter partner, string? weapon)
    {
        if (weapon is null)
        {
            if (_placements.FirstOrDefault(p => p.ClassName == partner.Name && p.HasWeapon && Armory.Find(p.Weapon) is not null)
                is { } placement)
                Armory.Equip(partner, placement, player: false);
        }
        else if (weapon != SparringRoster.NoWeapon && Armory.Find(weapon) is { } weaponClass)
        {
            partner.Arm(Armory.Create(weapon));
            partner.Inventory.Uncapped = true;
            if (weaponClass.UsesCells) partner.Inventory.Cells = PartnerSpares;
            else partner.Inventory.Clips = PartnerSpares;
        }
    }

    /// <summary>X: removes every sparring partner (and the bodies of the dead).</summary>
    public void ClearPartners()
    {
        if (_world is null) return;
        foreach (var f in _world.Fighters.Where(f => f != _player).ToList()) RemoveFighter(f);
    }

    /// <summary>Applies the roster's passive mode and aggression to every partner (each keeps its own seed).</summary>
    public void UpdatePartners()
    {
        if (_world is not null)
            foreach (var f in _world.Fighters)
                if (f.Brain is SparringBrain brain) brain.Settings = Roster.Settings with { Seed = brain.Settings.Seed };
        RosterChanged?.Invoke();
    }

    /// <summary>
    /// <c>--duel</c>: a partner of <paramref name="className"/> is spawned in front of Konoko once she stands on the floor;
    /// a scripted run then records a <see cref="DuelCheck"/>.
    /// </summary>
    public void StartDuel(string className) => _pendingDuel = className;

    public void Stop()
    {
        _pendingDuel = null;
        _duelPartner = null;
        Duel = null;
        foreach (var view in _views) view.Free();
        _views.Clear();
        foreach (var item in _items.Values) item.Free();
        _items.Clear();
        _particles?.Free();
        _particles = null;
        _assets.Clear();
        _level?.Free();
        _level = null;
        _world = null;
        _player = null;
        _setup = null;
        _script = null;
        Check = null;
        _camera.Current = false;
        _hud?.Hide();
    }

    /// <summary>F5: Konoko again at the player start (or the --spawn spot) with full health; the fight goes on.</summary>
    public void RespawnPlayer()
    {
        if (_world is null || _player is null) return;
        RemoveFighter(_player);
        SpawnPlayer();
        _camera.Reset(Target(_player.Position), _player.Facing);
    }

    public void SetLit(bool lit)
    {
        _lit = lit;
        foreach (var assets in _assets.Values) assets.SetLit(lit);
    }

    /// <summary>The player and every other fighter, with their character views.</summary>
    public IReadOnlyList<FighterView> Views => _views;

    /// <summary>Adds a fighter of <paramref name="combatClass"/> to the world with a view (sparring partners, duels).</summary>
    public Fighter AddFighter(CombatClass combatClass, System.Numerics.Vector3 position, float facing, IBrain brain, int team)
    {
        var fighter = _world!.Spawn(FighterSetup.From(combatClass), position, facing, brain, team, floorSearch: SpawnSearch);
        AddView(fighter, combatClass.Character);
        return fighter;
    }

    public void RemoveFighter(Fighter fighter)
    {
        _world?.Remove(fighter);
        var view = _views.FirstOrDefault(v => v.Fighter == fighter);
        if (view is null) return;
        view.Free();
        _views.Remove(view);
    }

    private void SpawnPlayer()
    {
        var setup = _setup!;
        var (position, facing) = _spawn is [var x, var y, var z, var degrees]
            ? (new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(degrees))
            : (setup.Placement.Position, setup.Facing);
        // Placed on the floor by the first physics ticks: the level's static body joins the space with the scene.
        var fighter = FighterSetup.From(setup.Class);
        if (FlipLift)
            fighter = new FighterSetup
            {
                Name = fighter.Name, Moves = fighter.Moves, Stats = fighter.Stats, Shape = fighter.Shape,
                Settings = fighter.Settings with { FlipLift = true },
            };
        _brain.Reset();
        _player = _world!.Spawn(fighter, position, facing, _brain, team: 0, health: setup.Health, floorSearch: null);
        Armory.Equip(_player, setup.Placement, player: true);
        AddView(_player, setup.Character);
        _spawnTicks = 0;
        _placed = false;
    }

    private void AddView(Fighter fighter, Character character)
    {
        if (!_assets.TryGetValue(character, out var assets))
        {
            _assets[character] = assets = CharacterBuilder.Prepare(character, _textures);
            assets.SetLit(_lit);
        }
        _views.Add(new FighterView(fighter, assets, _weaponAssets, this));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_world is null || _player is null || _level is null || Paused) return;
        if (!_placed)
        {
            _placed = _player.Controller.PlaceOnFloor(_level, SpawnSearch) || ++_spawnTicks >= SpawnTicks;
            if (!_placed) return;
        }
        if (_pendingDuel is { } duel)
        {
            _pendingDuel = null;
            // The duel check is hand to hand: its partner is unarmed whatever the class carries in the level.
            if (SpawnPartner(duel, SparringRoster.NoWeapon) is { } partner)
            {
                if (_script is not null)
                {
                    // The partner may stand to a side when something blocks the front: the scripted run looks at it.
                    var toPartner = partner.Ground - _player.Ground;
                    _camera.Reset(Target(_player.Position), MathF.Atan2(toPartner.X, toPartner.Y));
                    _duelPartner = partner;
                    Duel = new DuelCheck(_player, partner);
                }
            }
            else
            {
                DuelFailed?.Invoke(_classes.ContainsKey(duel)
                    ? $"no room for a '{duel}' partner in front of the player start"
                    : $"'{duel}' is not placed in this level (classes: {string.Join(", ", _classes.Keys)})");
            }
        }
        if (_duelPartner is { Alive: true } aim && _script is not null)
        {
            // There is no target lock: the scripted duel aims the camera at its partner every tick, as a player aims with
            // the mouse, so the combat stance faces it.
            var to = aim.Ground - _player.Ground;
            if (to.LengthSquared() > 1e-6f) _camera.Orbit(MathF.Atan2(to.X, to.Y) + MathF.PI, _camera.Pitch, _camera.Distance);
        }
        // The weapon aims where the camera's centre ray first meets the level or a character (R-AimPoint).
        var aimRay = _camera.CentreRay();
        if (_script is not null) _brain.Input = _script.Controls(_scriptTick, _camera.Yaw) with { Aim = aimRay };
        else
        {
            var held = PlayInput.Read(_camera.Yaw, aimRay, _fireClicked, _altFireClicked, _punchClicked, _kickClicked);
            _brain.Input = MouseFree ? held.WithoutAttacks() : held;   // the F10 panel frees the mouse: a click there never attacks
        }
        _fireClicked = _altFireClicked = _punchClicked = _kickClicked = false;
        _world.Step();
        foreach (var view in _views) view.AfterTick();
        Check?.Record(_player.Controller, _level);
        Duel?.Record(_world, _level);
        if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_player is null) return;
        if (ScriptedLook is { } look && !Paused) _camera.Look(look);
        Render(Paused ? 1 : (float)Engine.GetPhysicsInterpolationFraction(), delta);
    }

    /// <summary>
    /// Mouse look and zoom while playing interactively; a click takes back a mouse released by focus loss, otherwise
    /// the left, middle and right buttons fire, fire the secondary mode and kick, and F punches (latched, so a press
    /// shorter than a tick still counts); F5 respawns.
    /// </summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (_player is null || Paused || _script is not null || !_camera.Current) return;
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e is InputEventMouseMotion motion && captured) _camera.Look(motion.Relative);
        else if (e.IsActionPressed(PlayInput.ZoomIn)) _camera.Zoom(-1);
        else if (e.IsActionPressed(PlayInput.ZoomOut)) _camera.Zoom(1);
        else if (MouseFree && e is InputEventMouseButton) return;
        else if (e is InputEventMouseButton { Pressed: true } && !captured) Input.MouseMode = Input.MouseModeEnum.Captured;
        else if (e.IsActionPressed(PlayInput.Fire)) _fireClicked = true;
        else if (e.IsActionPressed(PlayInput.AltFire)) _altFireClicked = true;
        else if (e.IsActionPressed(PlayInput.Punch)) _punchClicked = true;
        else if (e.IsActionPressed(PlayInput.Kick)) _kickClicked = true;
        else if (e.IsActionPressed(PlayInput.Respawn)) RespawnPlayer();
        else if (!HandleSparringKey(e)) return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The sparring keys (G spawn, X clear, [ ] class, P passive, − = aggression); true when one was pressed.</summary>
    public bool HandleSparringKey(InputEvent e)
    {
        if (e.IsActionPressed(PlayInput.SparSpawn)) SpawnPartner();
        else if (e.IsActionPressed(PlayInput.SparClear)) ClearPartners();
        else if (e.IsActionPressed(PlayInput.SparPrevious)) Roster.Next(-1);
        else if (e.IsActionPressed(PlayInput.SparNext)) Roster.Next(1);
        else if (e.IsActionPressed(PlayInput.SparPassive)) Roster.SetPassive(!Roster.Settings.Passive);
        else if (e.IsActionPressed(PlayInput.SparCalmer)) Roster.SetAggression(Roster.Settings.Aggression - 0.25f);
        else if (e.IsActionPressed(PlayInput.SparFiercer)) Roster.SetAggression(Roster.Settings.Aggression + 0.25f);
        else return false;
        UpdatePartners();
        return true;
    }

    /// <summary>
    /// The overlay lines: movement, then combat (health, current attack, stance, last hit), the weapon (state, aim
    /// target, last shot taken), the particles, then sparring.
    /// </summary>
    public string Status
    {
        get
        {
            if (_player is not { } p) return "";
            var c = p.Controller;
            float speed = c.Velocity.Length() * OniSpace.Scale * InputScript.TicksPerSecond;
            string move = $"play: {c.Mode} · {c.Animation.ShortName} {c.PoseFrame + 1}/{c.Animation.FrameCount} · " +
                          $"{(c.OnFloor ? "on floor" : $"in air, {c.VerticalVelocity:0.00} u/tick")} · {speed:0.0} m/s" +
                          (c.Varient != Formats.Templates.AnimationVarient.None ? $" · {c.Varient}" : "") +
                          $" · feet {c.Position.X:0} {c.Position.Y:0.0} {c.Position.Z:0}" +
                          $" · arm {_camera.ArmLength:0.0}/{_camera.Distance:0.0} m{(Paused ? " · paused" : "")}";
            string attack = c.Animation.IsAttack ? c.Animation.ShortName : "-";
            string last = p.LastHit is { } h
                ? $"{h.Attack.ShortName} {h.Attacker.Name} → {h.Victim.Name}: {h.Outcome.ToString().ToLowerInvariant()}, {h.Damage} dmg" +
                  (h.Reaction is { } r ? $", {r}" : "")
                : "-";
            var partners = _world!.Fighters.Where(f => f != p).ToList();
            string sparring = $"sparring: {partners.Count(f => f.Alive)} up, {partners.Count(f => !f.Alive)} down · next {Roster.Selected ?? "-"} " +
                              $"({(Roster.Settings.Passive ? "passive" : $"aggression {Roster.Settings.Aggression:0.##}")}) · " +
                              "G spawn · [ ] class · P passive · −/= aggression · X clear · F10 panel";
            string aimed = _brain.AimTarget is { } target ? $"{target.Name}#{target.Id}" : "-";
            string shot = p.LastShot is { } s
                ? $"{s.ParticleClass} {s.Owner?.Name ?? "?"} → {s.Victim.Name}: {s.Damage} dmg{(s.Reaction is { } sr ? $", {sr}" : s.Overlay ? ", overlay" : "")}"
                : "-";
            string weapon = $"weapon: {p.WeaponState} · aim {aimed} · last shot {shot} · " +
                            "LMB fire · MMB fire2 · R reload · Q pick up/holster · E drop";
            var particles = _world.Particles;
            string shots = $"particles {particles.Particles.Count} (dropped {particles.Dropped}) · drawn {_particles?.Drawn ?? 0} " +
                           $"in {_particles?.DrawCalls ?? 0} draw calls";
            return $"{move}\nfight: health {p.Health}/{p.MaxHealth}{(p.Alive ? "" : " (dead: F5 respawns)")} · attack {attack} · " +
                   $"{(_brain.InStance ? "combat stance" : "free movement")} · last hit {last}\n{weapon}\n{shots}\n{sparring}";
        }
    }

    private void Render(float alpha, double delta)
    {
        var p = _player!;
        var camera = _camera.Current ? _camera.View : GetViewport().GetCamera3D();
        foreach (var view in _views)
            // A wall right behind her pulls the camera into her body: hide her rather than show her insides.
            view.Render(alpha, delta, camera, view.Fighter != p || _camera.ArmLength >= HideWithin);
        RenderItems(alpha);
        if (camera is not null) _particles?.Render(alpha, camera);
        _camera.Follow(Target(p.Controller.InterpolatedPosition(alpha)), delta);
        RenderHud();
    }

    /// <summary>
    /// The weapon HUD from the camera's centre ray as it is now (after the follow): the point it meets and whether that
    /// is a character; hidden while the free camera is the view.
    /// </summary>
    private void RenderHud()
    {
        if (_hud is null) return;
        if (!_camera.Current || _world is null || _player is null)
        {
            _hud.Hide();
            return;
        }
        var ray = _camera.CentreRay();
        var (point, character) = _world.Aim(ray, _player);
        var gun = _views.FirstOrDefault(v => v.Fighter == _player)?.Weapon.GunTransform;
        _hud.Render(_player, ray, point, character is not null, _weaponAssets, gun, _camera.View);
    }

    /// <summary>Items lying in the world: a view for each new one, the views of the gone ones freed.</summary>
    private void RenderItems(float alpha)
    {
        foreach (var gone in _items.Keys.Where(i => i.Gone).ToList())
        {
            _items[gone].Free();
            _items.Remove(gone);
        }
        foreach (var item in _world!.Items)
        {
            if (!_items.TryGetValue(item, out var view)) _items[item] = view = new ItemView(item, _weaponAssets, this);
            view.Render(alpha);
        }
    }

    private Vector3 Target(System.Numerics.Vector3 feet)
    {
        var e = OniSpace.ToEngine(feet);
        return new Vector3(e.X, e.Y + CameraTargetHeight * (_setup?.Character.BodyScale ?? 1), e.Z);
    }
}
