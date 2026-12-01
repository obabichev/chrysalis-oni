using System.Globalization;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A character the scripts know (scripted-characters.md §7.1): its fighter, the CHAR placement or AISA legacy setup it
/// was made from, its script id (0 for the player, the AISA id for legacy setups, none for placed AIs), the name scripts
/// use, its creation index (the player 0, then in creation order: what <c>chr_focus</c> and <c>give_powerup</c>'s
/// character number count) and its brain.
/// </summary>
public sealed class ScriptCharacter
{
    internal ScriptCharacter(Fighter fighter, string name, int index, CharacterPlacement? placement, LegacySetup? setup, int? scriptId)
    {
        Fighter = fighter;
        Name = name;
        Index = index;
        Placement = placement;
        Setup = setup;
        ScriptId = scriptId;
    }

    public Fighter Fighter { get; internal set; }
    public CharacterPlacement? Placement { get; }
    public LegacySetup? Setup { get; }
    public int? ScriptId { get; }
    public string Name { get; }
    public int Index { get; }

    /// <summary>The fighter's brain (the player's is the level's <see cref="PlayerBrain"/>).</summary>
    public IBrain Brain
    {
        get => Fighter.Brain;
        set => Fighter.Brain = value;
    }

    public override string ToString() => $"{Name} #{Index}";
}

/// <summary>The groups of player buttons <c>lock_keys</c> lets through (scripted-characters.md §9.1, R-Keys).</summary>
[Flags]
public enum KeyGroups : uint
{
    None = 0,
    Movement = 1,
    Jump = 2,
    Crouch = 4,
    Attack = 8,
    Pause = 16,
    Action = 32,
    Inventory = 64,
    Walk = 128,
    Hypo = 256,
    Reload = 512,
    All = 1023,
}

/// <summary>
/// R-Keys: what the scripts let through of the player's controls. <c>lock_keys</c> keeps a mask of allowed button
/// groups (all at level load); it applies to buttons only, so mouse look (<see cref="PlayerInput.CameraYaw"/>) and the
/// aim ray stay live; while movement is locked mouse look turns her (R-MouseTurn, <see cref="PlayerInput.MouseTurn"/>). <c>input 0</c> blocks everything, look included: the yaw stays where it was when input stopped.
/// </summary>
public sealed partial class InputLock
{
    private float _yaw;

    public KeyGroups Allowed { get; set; } = KeyGroups.All;

    public bool InputEnabled { get; set; } = true;

    /// <summary>The controls with every locked group released (movement includes sprint; attack: punch, kick, both triggers).</summary>
    public PlayerInput Filter(PlayerInput input)
    {
        if (!InputEnabled) return new PlayerInput(0, 0, _yaw);
        _yaw = input.CameraYaw;
        bool On(KeyGroups g) => (Allowed & g) != 0;
        // R-MouseTurn: with the movement keys locked, mouse look still turns her where she stands (Oni's mouse turned
        // Konoko; level 1's first lesson waits for that turn).
        if (!On(KeyGroups.Movement)) input = input with { Forward = 0, Right = 0, Sprint = false, MouseTurn = true };
        if (!On(KeyGroups.Jump)) input = input with { Jump = false };
        if (!On(KeyGroups.Crouch)) input = input with { Crouch = false };
        if (!On(KeyGroups.Attack)) input = input.WithoutAttacks();
        if (!On(KeyGroups.Action)) input = input with { Use = false };
        if (!On(KeyGroups.Inventory)) input = input with { Swap = false, DropWeapon = false };
        if (!On(KeyGroups.Walk)) input = input with { Walk = false };
        if (!On(KeyGroups.Hypo)) input = input with { Hypo = false };
        if (!On(KeyGroups.Reload)) input = input with { Reload = false };
        return input;
    }

    /// <summary>The <c>lock_keys</c> group names (<c>keys_movement</c> …).</summary>
    public static KeyGroups? Group(string name) => name switch
    {
        "keys_movement" => KeyGroups.Movement,
        "keys_jump" => KeyGroups.Jump,
        "keys_crouch" => KeyGroups.Crouch,
        "keys_attack" => KeyGroups.Attack,
        "keys_pause" => KeyGroups.Pause,
        "keys_action" => KeyGroups.Action,
        "keys_inventory" => KeyGroups.Inventory,
        "keys_walk" => KeyGroups.Walk,
        "keys_hypo" => KeyGroups.Hypo,
        "keys_reload" => KeyGroups.Reload,
        "keys_all" => KeyGroups.All,
        _ => null,
    };
}

/// <summary>
/// The level's characters as the scripts see them (scripted-characters.md §7, §9.3, §13; R-Spawn, R-Class, R-SpawnState,
/// R-Name, R-Create, R-Delete, R-Keys, R-Active) and the character, inventory, item and input commands. The player is
/// character 0 (script id 0, her placement's name); with scripts the level start also creates every initially present
/// placement in object order (none in levels 1–2), whose spawn scripts run on the first tick. Everyone else comes from
/// <c>ai2_spawn</c> (CHAR placements by exact name, each once unless CanSpawnMultiple or <c>force</c>; the class as
/// placed, or drawn for RandomCostume and Hard's UpgradeDifficulty, R-Class) and <c>chr_create</c> (AISA setups by script id at their flag). A created character gets its class health +
/// the placement's extra (at least 1), its weapon and inventory, team, scripts and a brain from
/// <see cref="BrainFactory"/>; its spawn script starts at once, before the creating script continues.
/// </summary>
public sealed partial class ScriptCharacters : ILevelSystem
{
    /// <summary>The <c>give_powerup</c>/<c>powerup_spawn</c> names, in <see cref="PowerUpKind"/> order [L].</summary>
    public static readonly IReadOnlyList<string> PowerUpNames = new[] { "ammo", "cell", "hypo", "shield", "invis", "lsi" };

    private readonly LevelWorld _world;
    private readonly List<ScriptCharacter> _all = new();
    private readonly HashSet<CharacterPlacement> _created = new();
    private readonly List<ScriptCharacter> _startScripts = new();
    private int _nextIndex = 1;

    /// <summary>R-Class's draws (costumes and Hard's upgrades): their own stream, so no other roll moves when one is drawn.</summary>
    private readonly Random _classRolls;

    /// <summary>The seed of <see cref="_classRolls"/> is this mixed with the level number and the game's <see cref="LevelWorldOptions.CostumeSeed"/>.</summary>
    private const int ClassSeed = 0x0C057;

    /// <summary>An odd multiplier: distinct game seeds give distinct stream seeds per level; 0 gives the fixed seed of before.</summary>
    private const int GameSeedMix = 0x2545F491;

    public ScriptCharacters(LevelWorld world)
    {
        _world = world;
        _classRolls = new SimRandom(unchecked(world.Data.Number * 1_000_003 + ClassSeed + world.Options.CostumeSeed * GameSeedMix));
        world.Lifecycle.Recycled += body =>
        {
            if (Of(body) is { } c) Drop(c);
        };
    }

    /// <summary>Every character in the world the scripts know, in creation order (the player first once she exists).</summary>
    public IReadOnlyList<ScriptCharacter> All => _all;

    /// <summary>Konoko (character 0).</summary>
    /// <exception cref="InvalidOperationException">Before the level started.</exception>
    public ScriptCharacter Player => _all.FirstOrDefault(c => c.Index == 0) ?? throw new InvalidOperationException("no player yet");

    /// <summary>Makes the brain of every created AI (default: it stands still).</summary>
    public Func<ScriptCharacter, IBrain> BrainFactory { get; set; } = _ => IdleBrain.Instance;

    /// <summary>Raised when a character leaves the world without dying (deleted) or its body is recycled.</summary>
    public event Action<ScriptCharacter>? Removed;

    /// <summary>Raised when <c>chr_set_health</c> or <c>chr_full_health</c> brings a dead character back (R-Death: its AI restarts its job).</summary>
    public event Action<ScriptCharacter>? Revived;

    public ScriptCharacter? Of(Fighter fighter) => _all.FirstOrDefault(c => c.Fighter == fighter);

    /// <summary>
    /// R-Name: a script id (an int, or a string that reads as an unsigned 16-bit number: 0 is the player, AISA ids
    /// legacy characters) or an exact, case-sensitive name; living characters first, the dead too only with
    /// <paramref name="includeDead"/>. Null when there is none.
    /// </summary>
    public ScriptCharacter? Find(BslValue nameOrId, bool includeDead = false)
    {
        int? id = nameOrId.Type switch
        {
            BslType.Int or BslType.Bool => nameOrId.Int,
            BslType.Float => (int)nameOrId.Float,
            _ => ushort.TryParse(nameOrId.Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort n) ? n : null,
        };
        bool Match(ScriptCharacter c) => id is { } i ? i == 0 ? c.Index == 0 : c.ScriptId == i : c.Name == nameOrId.Text;
        return _all.FirstOrDefault(c => c.Fighter.Alive && Match(c)) ?? (includeDead ? _all.FirstOrDefault(Match) : null);
    }

    /// <summary>
    /// R-Spawn: <c>ai2_spawn name [force]</c>. The first placement with the exact name, unless one was already created
    /// this level and it is not CanSpawnMultiple (dead or alive) and <paramref name="force"/> is off: then nothing. A
    /// name with no placement (or with no class) is a missing object. Null when nobody was created.
    /// </summary>
    public ScriptCharacter? Spawn(string name, bool force = false)
    {
        var placement = _world.Data.Placements.FirstOrDefault(p => p.Name == name);
        if (placement is null)
        {
            _world.Log.Missing("character", name, new SourcePos("ai2_spawn", 0));
            return null;
        }
        if (_created.Contains(placement) && !placement.CanSpawnMultiple && !force) return null;
        var character = Create(placement);
        if (character is not null) _world.RunEvent(placement.Scripts.Spawn, character.Fighter, "spawn");
        return character;
    }

    /// <summary>
    /// A placement made at run time (the challenge director's enemies, challenge spec §2): created as <see cref="Spawn"/>
    /// creates a placed one (R-SpawnState: class, extra health, weapon and inventory, team, flags, brain), without a spawn
    /// script. Null when its class is missing (a missing object).
    /// </summary>
    public ScriptCharacter? SpawnPlacement(CharacterPlacement placement) => Create(placement);

    /// <summary>
    /// R-Create: <c>chr_create id</c> makes AISA setup <paramref name="scriptId"/> at its flag (position and facing) with
    /// its class's health, team, scripts and weapon; it is named by its script id. A missing setup, flag or class is a
    /// missing object. The spawn script starts at once.
    /// </summary>
    public ScriptCharacter? Create(int scriptId)
    {
        if (!_world.Data.Characters.LegacySetups.TryGetValue(scriptId, out var setup))
        {
            _world.Log.Missing("legacy setup", scriptId.ToString(CultureInfo.InvariantCulture), new SourcePos("chr_create", 0));
            return null;
        }
        if (!_world.Data.Objects.Flags.TryGetValue(setup.FlagId, out var flag))
        {
            _world.Log.Missing("flag", setup.FlagId.ToString(CultureInfo.InvariantCulture), new SourcePos("chr_create", 0));
            return null;
        }
        if (!_world.Data.Setups.TryGetValue(setup.ClassName, out var fighterSetup))
        {
            _world.Log.Missing("character class", setup.ClassName, new SourcePos("chr_create", 0));
            return null;
        }
        var fighter = _world.Combat.Spawn(fighterSetup, flag.Position, flag.Facing, IdleBrain.Instance, (int)setup.Team,
            EnemyHealth((int)setup.Team, fighterSetup.Stats.Health), LevelWorld.SpawnSearch);
        fighter.Inventory.Uncapped = true;
        if (setup.Weapon.Length > 0 && _world.Data.Armory.Find(setup.Weapon) is not null) fighter.Arm(_world.Data.Armory.Create(setup.Weapon));
        var character = Add(fighter, scriptId.ToString(CultureInfo.InvariantCulture), null, setup, scriptId, setup.Scripts);
        _world.RunEvent(setup.Scripts.Spawn, fighter, "spawn");
        return character;
    }

    /// <summary>
    /// R-Delete: the character leaves the world at once (no scripts, no drops, no body): the fight, the corpse ring and
    /// the trigger volumes forget it. The player is never deleted.
    /// </summary>
    public void Delete(ScriptCharacter character)
    {
        if (character.Index == 0) return;
        Delete(character.Fighter);
    }

    /// <summary>Takes any fighter out of the world as <see cref="Delete(ScriptCharacter)"/> does (also fighters the scripts never knew).</summary>
    internal void Delete(Fighter fighter)
    {
        if (fighter == _world.Player) return;
        _world.Combat.Remove(fighter);
        _world.Lifecycle.Ring.Forget(fighter);
        _world.System<TriggerVolumes>().Forget(fighter);
        if (Of(fighter) is { } c) Drop(c);
        _world.Unregister(fighter);
    }

    /// <summary>Konoko joins (level start, F5) as character 0, replacing her previous body.</summary>
    internal void AdoptPlayer(Fighter player, CharacterPlacement placement)
    {
        _all.RemoveAll(c => c.Index == 0);
        _all.Insert(0, new ScriptCharacter(player, placement.Name, 0, placement, null, 0));
        _created.Add(placement);
    }

    /// <summary>R-Spawn at the level start (scripts on): every initially present placement but the player, in object order.</summary>
    internal void CreateInitial()
    {
        foreach (var placement in _world.Data.Placements.Where(p => p.InitiallyPresent && !p.IsPlayer))
            if (Create(placement) is { } c) _startScripts.Add(c);
        _startScripts.Insert(0, Player);
    }

    public void Register(CommandRegistry commands)
    {
        const string Who = "[ai_name:string | script_id:int]";
        commands.Register("ai2_spawn", "ai_name:string [force_spawn:string{\"force\"} | ]", c =>
        {
            Spawn(c.Str(0), c.Has(1));
            return CommandResult.Done();
        });
        commands.Register("chr_create", "script_id:int [start_create:string{\"start\"} | ]", c =>
        {
            Create(c.Int(0));
            return CommandResult.Done();
        });
        commands.Register("chr_delete", Who, c => With(c, Delete));
        commands.Register("chr_teleport", $"{Who} flag_id:int", c => With(c, ch =>
        {
            if (_world.Data.Objects.Flags.TryGetValue(c.Int(1), out var flag)) ch.Fighter.Controller.Teleport(flag.Position);
            else c.Missing("flag", c.Int(1).ToString(CultureInfo.InvariantCulture));
        }));
        commands.Register("chr_set_health", $"{Who} hit_points:int", c => With(c, ch => SetHealth(ch, c.Int(1)), dead: true));
        commands.Register("chr_full_health", Who, c => With(c, ch => SetHealth(ch, ch.Fighter.MaxHealth), dead: true));
        commands.Register("chr_giveweapon", $"{Who} weapon_name:string", c => With(c, ch =>
        {
            if (_world.Data.Armory.Find(c.Str(1)) is null) c.Missing("weapon", c.Str(1));
            else ch.Fighter.Arm(_world.Data.Armory.Create(c.Str(1)));
        }));
        commands.Register("give_powerup", "powerup_name:string [amount:int | ] [character:int | ]", c =>
        {
            if (PowerUp(c, c.Str(0)) is not { } kind) return CommandResult.Done();
            int amount = c.Has(1) ? c.Int(1) : 1, index = c.Has(2) ? c.Int(2) : 0;
            foreach (var ch in _all.Where(ch => ch.Fighter.Alive && (index < 0 || ch.Index == index)).ToList())
                ch.Fighter.Inventory.Give(kind, amount);
            return CommandResult.Done();
        });
        commands.Register("chr_givepowerup", $"{Who} powerup:string [amount:int | ]", c => With(c, ch =>
        {
            if (PowerUp(c, c.Str(1)) is { } kind) ch.Fighter.Inventory.Give(kind, c.Has(2) ? c.Int(2) : 1);
        }));
        commands.Register("chr_inv_reset", Who, c => With(c, ch =>
        {
            ch.Fighter.Inventory.Clear();
            ch.Fighter.ReleaseWeapon();
        }));
        commands.Register("chr_forceholster", $"{Who} holster:int{{0 | 1}} [force_draw:int{{0 | 1}} | ]",
            c => With(c, ch => ch.Fighter.ForceHolster(c.Int(1) != 0, c.Has(2) && c.Int(2) != 0)));
        commands.Register("chr_changeteam", $"{Who} team_name:string", c => With(c, ch =>
        {
            int team = Teams.Names.ToList().FindIndex(n => string.Equals(n, c.Str(1), StringComparison.OrdinalIgnoreCase));
            if (team < 0) c.Warn($"unknown team {c.Str(1)}");
            else ch.Fighter.Team = team;
        }));
        commands.Register("chr_invincible", $"{Who} [on_off:int{{0 | 1}}]", c => With(c, ch => ch.Fighter.Invincible = !c.Has(1) || c.Int(1) != 0));
        commands.Register("chr_unkillable", $"{Who} [on_off:int{{0 | 1}}]", c => With(c, ch => ch.Fighter.Unkillable = !c.Has(1) || c.Int(1) != 0));
        commands.Register("chr_shadow", $"{Who} [on_off:int{{0 | 1}}]", c => With(c, ch => ch.Fighter.ShadowOff = c.Has(1) && c.Int(1) == 0));
        commands.Register("chr_nocollision", $"{Who} on_off:int{{0 | 1}}", c => With(c, ch => ch.Fighter.NoCollision = c.Int(1) != 0));
        commands.Register("chr_unstoppable", $"{Who} [on_off:int{{0 | 1}}]", c => With(c, ch => ch.Fighter.Unstoppable = !c.Has(1) || c.Int(1) != 0));
        commands.Register("chr_boss_shield", $"{Who} [on_off:int{{0 | 1}}]", c => With(c, ch => ch.Fighter.BossShield = !c.Has(1) || c.Int(1) != 0));
        commands.Register("chr_super", $"{Who} [amount:float | ]", c => With(c, ch => ch.Fighter.ScriptedSuper = c.Has(1) ? c.Float(1) : 1));
        commands.Register("chr_weapon_immune", Who, c => With(c, ch => ch.Fighter.WeaponImmune = true));
        commands.Register("chr_poison", $"{Who} damage:int interval:int [initial_interval:int | ]",
            c => With(c, ch => ch.Fighter.Poison(c.Int(1), c.Int(2), c.Has(3) ? c.Int(3) : c.Int(2))));
        commands.Register("chr_facetoflag", $"{Who} flag_id:int", c => With(c, ch =>
        {
            // Level 12 teleports a character to a flag and then calls this with the same flag: it takes the flag's facing.
            if (_world.Data.Objects.Flags.TryGetValue(c.Int(1), out var flag)) ch.Fighter.Controller.SetFacing(flag.Facing);
            else c.Missing("flag", c.Int(1).ToString(CultureInfo.InvariantCulture));
        }));
        commands.Register("chr_death_lock", $"{Who} on_off:int{{0 | 1}}", c => With(c, ch => ch.Fighter.DeathLocked = c.Int(1) != 0, dead: true));
        foreach (var name in new[] { "chr_lock_active", "chr_unlock_active", "ai2_active", "ai2_inactive" })
            commands.Register(name, Who, _ => CommandResult.Done());   // R-Active: everyone is simulated every tick
        commands.Register("chr_has_lsi", Who, c => Query(c, ch => ch.Fighter.Inventory.Lsi), BslType.Bool);
        commands.Register("chr_has_empty_weapon", Who, c => Query(c, ch => ch.Fighter.Weapon is { } w && w.Magazine == 0
            && !ch.Fighter.Reloading && ch.Fighter.Inventory.Spares(w.Class.UsesCells) == 0), BslType.Bool);
        commands.Register("chr_is_player", Who, c => Query(c, ch => ch.Index == 0), BslType.Bool);
        commands.Register("weapon_spawn", "weapontype:string flag:int", c =>
        {
            if (!_world.Data.Objects.Flags.TryGetValue(c.Int(1), out var flag)) c.Missing("flag", c.Int(1).ToString(CultureInfo.InvariantCulture));
            else if (_world.Data.Armory.Find(c.Str(0)) is null) c.Missing("weapon", c.Str(0));
            else _world.Combat.AddItem(_world.Data.Armory.Create(c.Str(0)), flag.Position, placed: true).Facing = flag.Facing;
            return CommandResult.Done();
        });
        commands.Register("powerup_spawn", "poweruptype:string flag:int", c =>
        {
            if (!_world.Data.Objects.Flags.TryGetValue(c.Int(1), out var flag)) c.Missing("flag", c.Int(1).ToString(CultureInfo.InvariantCulture));
            else if (PowerUp(c, c.Str(0)) is { } kind) _world.Combat.AddItem(kind, flag.Position).Facing = flag.Facing;
            return CommandResult.Done();
        });
        commands.Register("input", "on_off:int{0 | 1}", c =>
        {
            _world.InputLock.InputEnabled = c.Int(0) != 0;
            return CommandResult.Done();
        });
        commands.Register("lock_keys", "*", c =>
        {
            if (!c.Has(0)) _world.InputLock.Allowed = KeyGroups.None;
            for (int i = 0; i < c.Args.Count; i++)
            {
                if (InputLock.Group(c.Str(i)) is { } group) _world.InputLock.Allowed |= group;
                else c.Warn($"unknown key group {c.Str(i)}");
            }
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Scripts || _startScripts.Count == 0) return;
        var start = _startScripts.ToList();
        _startScripts.Clear();
        foreach (var c in start)
            if (c.Placement is { } p) _world.RunEvent(p.Scripts.Spawn, c.Fighter, "spawn");
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var c in _all)
        {
            hasher.Add(c.Index);
            hasher.Add(c.Fighter.Id);
            hasher.Add(c.Name);
        }
        hasher.Add((int)_world.InputLock.Allowed | (_world.InputLock.InputEnabled ? 1 << 16 : 0));
    }

    /// <summary>
    /// R-SpawnState for a CHAR placement: its class (<see cref="SetupFor"/>) + extra health (≥ 1), weapon, inventory, team,
    /// flags, scripts, brain.
    /// </summary>
    private ScriptCharacter? Create(CharacterPlacement placement)
    {
        if (!_world.Data.Setups.TryGetValue(placement.ClassName, out var setup))
        {
            _world.Log.Missing("character class", placement.ClassName, new SourcePos("ai2_spawn", 0));
            return null;
        }
        if (_world.Data.Setups.TryGetValue(SetupFor(placement), out var drawn)) setup = drawn;
        _created.Add(placement);
        var fighter = _world.Combat.Spawn(setup, placement.Position, placement.FacingDegrees * MathF.PI / 180f, IdleBrain.Instance,
            (int)placement.Team, EnemyHealth((int)placement.Team, Math.Max(1, setup.Stats.Health + placement.AdditionalHealth)), LevelWorld.SpawnSearch);
        _world.Data.Armory.Equip(fighter, placement, player: false);
        fighter.Unkillable = placement.Unkillable && !NothingEndsIt(placement);
        return Add(fighter, placement.Name, placement, null, null, placement.Scripts);
    }

    /// <summary>
    /// R-NoEndlessFight (ours; scripted-characters.md §10.4): an Unkillable placement she fights must have an end. With no
    /// defeated function, hostile to her either way, and with no script deleting it, nothing ever would: it is an ordinary
    /// mortal. Friends and neutrals keep the flag, as do the scripted scenes' characters, which their scripts delete.
    /// </summary>
    private bool NothingEndsIt(CharacterPlacement placement)
    {
        if (!placement.Unkillable || placement.Scripts.Defeated.Length > 0 || _world.Data.Scripts is not { } scripts) return false;
        int team = (int)placement.Team, her = _world.Player?.Team ?? Teams.Konoko;
        if (!Teams.Hostile(team, her) && !Teams.Hostile(her, team)) return false;
        return ScriptGraph.Of(scripts.Files).Using("chr_delete", placement.Name).Count == 0;
    }

    /// <summary>
    /// R-Class (scripted-characters.md §16, ai.md §1.3): the setup a placement is created with, drawn again at every creation.
    /// On Hard an UpgradeDifficulty placement becomes a class of its variant's upgrade and a RandomCostume placement a class
    /// of its own variant, whole. On Easy and Normal a RandomCostume placement takes only the drawn class's looks (ours,
    /// <see cref="LevelData.CostumeKey"/>): its body, animations, hit spheres and effects, keeping the placed class's
    /// health and every combat and AI number. Draws are even among the level's classes of the variant, in
    /// <see cref="ClassVariants.ClassesOf"/> order, from their own seeded stream; a variant of one class draws nothing.
    /// Anything else keeps the placed class.
    /// </summary>
    private string SetupFor(CharacterPlacement placement)
    {
        bool hard = _world.Options.Difficulty == Difficulty.Hard;
        if (_world.Data.Variants.DrawFrom(placement, hard) is not { } variant) return placement.ClassName;
        var classes = _world.Data.Variants.ClassesOf(variant).Where(_world.Data.Setups.ContainsKey).ToList();
        string drawn = classes.Count switch
        {
            0 => placement.ClassName,
            1 => classes[0],
            _ => classes[_classRolls.Next(classes.Count)],
        };
        return hard || drawn == placement.ClassName ? drawn : LevelData.CostumeKey(placement.ClassName, drawn);
    }

    /// <summary>R-Difficulty: a character hostile to the player is created with the enemy health factor.</summary>
    private int EnemyHealth(int team, int health) =>
        DifficultyRules.IsEnemy(team, _world.Player?.Team ?? Teams.Konoko) ? DifficultyRules.ScaleHealth(health, _world.Difficulty.EnemyHealth) : health;

    private ScriptCharacter Add(Fighter fighter, string name, CharacterPlacement? placement, LegacySetup? setup, int? scriptId,
        CharacterScripts scripts)
    {
        var character = new ScriptCharacter(fighter, name, _nextIndex++, placement, setup, scriptId);
        _all.Add(character);
        _world.Register(fighter, name, scripts);
        character.Brain = BrainFactory(character);
        return character;
    }

    /// <summary>R-Death: health set, a dead character revived (<see cref="Revived"/>), or 0 kills.</summary>
    private void SetHealth(ScriptCharacter character, int health)
    {
        bool dead = !character.Fighter.Alive;
        character.Fighter.SetHealth(health);
        if (dead && character.Fighter.Alive) Revived?.Invoke(character);
    }

    private void Drop(ScriptCharacter character)
    {
        if (!_all.Remove(character)) return;
        Removed?.Invoke(character);
    }

    /// <summary>R-Name: the command's character (argument 0) or a missing-object warning; the action runs on it.</summary>
    private CommandResult With(CommandContext call, Action<ScriptCharacter> action, bool dead = false)
    {
        if (Find(call.Arg(0), dead) is { } c) action(c);
        else call.Missing("character", call.Str(0));
        return CommandResult.Done();
    }

    /// <summary>A bool command on the command's character (false when it is missing).</summary>
    private CommandResult Query(CommandContext call, Func<ScriptCharacter, bool> query)
    {
        bool value = false;
        if (Find(call.Arg(0)) is { } c) value = query(c);
        else call.Missing("character", call.Str(0));
        return CommandResult.Done(BslValue.Of(value));
    }

    private static PowerUpKind? PowerUp(CommandContext call, string name)
    {
        int i = PowerUpNames.ToList().IndexOf(name);
        if (i >= 0) return (PowerUpKind)i;
        call.Warn($"unknown power-up {name}");
        return null;
    }
}
