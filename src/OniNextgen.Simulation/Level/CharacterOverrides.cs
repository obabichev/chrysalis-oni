using System.Globalization;
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>What the scripts impose on one character: its <c>chr_animate</c> animation, its <c>chr_envanim</c> and its film.</summary>
public sealed partial class CharacterOverride
{
    internal CharacterOverride(ScriptCharacter character) => Character = character;

    public ScriptCharacter Character { get; }

    /// <summary>The last animation <c>chr_animate</c> played on it (its lock is the controller's <see cref="CharacterController.ScriptLockLeft"/>).</summary>
    public MoveAnimation? Animation { get; internal set; }

    /// <summary>The environment animation driving its body (null: none).</summary>
    public ObjectAnimationPlayer? EnvAnim { get; internal set; }

    /// <summary>
    /// <c>norotation</c>: the environment animation moves it without turning it: the body keeps the identity
    /// orientation (facing 0), not the character's own facing [L].
    /// </summary>
    public bool EnvAnimNoRotation { get; internal set; }

    /// <summary>
    /// The character's own facing when its environment animation began: the animation only turns the body, so the
    /// facing comes back when it ends or is stopped [L].
    /// </summary>
    public float EnvAnimFacing { get; internal set; }

    /// <summary>The film it plays (null: none; R-FILM-PLAY).</summary>
    public FilmPlayer? Film { get; internal set; }

    /// <summary>The private player brain the film's input goes through (R-FILM-INPUT).</summary>
    internal PlayerBrain FilmBrain { get; } = new() { DiagonalRun = false };   // a film plays the original's recorded keys as they were

    /// <summary>The driver its film goes through, while it has a film (<see cref="CharacterOverrides.FilmDriverOf"/>).</summary>
    internal IBrain? Driver { get; set; }
}

/// <summary>
/// Scripted animations, waits, environment animations, the camera's star and the takeover (scripted-characters.md
/// §7.3, §7.4, §9.4; cutscenes.md §1.2; R-Animate, R-WaitAnim, R-Focus; spec §7.6, §7.18):
/// <list type="bullet">
/// <item><c>chr_animate c anim [frames] [interp]</c> plays the TRAM by name: its class's, another class's or a lone one
/// of the level (R-Animate, the controller's <see cref="CharacterController.PlayScripted"/>), cutting to it unless a
/// positive <c>interp</c> asks for a blend (R-AnimateCut [L]); an unknown name is a script error and the task goes on.
/// <c>chr_animate_block</c> first waits while a lock of more than one tick runs.</item>
/// <item><c>chr_wait_animtype</c>, <c>chr_wait_animation</c>, <c>chr_wait_animstate</c>, <c>chr_wait_health</c> are
/// level checks re-made every tick (they stall); they also find the dead; a missing character, or no valid name, ends
/// the wait at once. Types are matched against the main animation and every running overlay.</item>
/// <item><c>chr_envanim c OBAN [norotation]</c> drives the body from frame 2, one frame per tick, in the Objects phase:
/// the feet go to the frame's point less the pelvis height and the body turns to the animation's whole turn (its Max frame
/// turned to Oni's; the controller holds its yaw, <see cref="BodyRotation"/> the tilt as well), or with <c>norotation</c> to facing 0 (the identity: the matrix's translation alone) [L]; it ends
/// on the last frame (which is not applied) or with <c>chr_envanim_stop</c>, and the character's own facing from before
/// the animation comes back. A character with <c>chr_nocollision</c> on stays where the animation left it, as gravity does
/// not pull it (R-NoCollision [L], <see cref="CharacterController.PassThrough"/>; AE level 9's elevator ride; the earlier
/// R-EnvAnimHold, which kept it driven, is folded into that rule).
/// <c>chr_envanim_block</c> first waits for a running one to reach its last frame. A driven character neither moves by
/// itself nor collides.</item>
/// <item><c>playback c film [fromhere | interp [N]]</c> (also <c>chr_playback</c>) plays a film on the character
/// (<see cref="FilmPlayer"/>): from the next tick it thinks through a private <see cref="PlayerBrain"/> fed by the film
/// (<see cref="Fighter.Driver"/>: the player's own input and an AI's brain are suspended) until the film's last frame;
/// a running environment animation stops. <c>playback_block</c> then sleeps the film's length. A missing film is a
/// missing object; it, or a refused <c>interp</c>, ends the path a scripted AI is walking [L]. A knock-down stops the
/// film of an AI on a path and sends it back to its job [L]; death stops any film.</item>
/// <item><c>chr_focus n</c> makes the camera follow the character of creation index n (<see cref="LevelWorld.CameraStar"/>;
/// 0 = the player); <c>ai2_takecontrol 1</c> ignores the player's input until <c>ai2_takecontrol 0</c>, which also ends
/// her <c>ai2_movetoflag</c> errand (<see cref="LevelWorld.PlayerErrand"/>).</item>
/// </list>
/// </summary>
public sealed partial class CharacterOverrides : ILevelSystem
{
    /// <summary>An environment animation starts at this frame [L].</summary>
    public const int EnvAnimFirstFrame = 2;

    /// <summary>R-WaitAnim: at most this many names are looked for [L].</summary>
    public const int MaxWaitNames = 16;

    /// <summary>The Max frame of an environment animation turned to the character's (+90° about X, before the animation) [L].</summary>
    private static readonly Matrix4x4 FromMax = Matrix4x4.CreateRotationX(MathF.PI / 2);

    private readonly LevelWorld _world;
    private readonly SortedDictionary<Fighter, CharacterOverride> _all = new(StateOrder.Fighters);
    private int _lessonTick = -1;

    public CharacterOverrides(LevelWorld world)
    {
        _world = world;
        world.Characters.Removed += c => Clear(c.Fighter);
    }

    /// <summary>The override record of a character the scripts know.</summary>
    /// <exception cref="ArgumentException">The scripts do not know <paramref name="fighter"/>.</exception>
    public CharacterOverride For(Fighter fighter)
    {
        if (_all.TryGetValue(fighter, out var o)) return o;
        var c = _world.Characters.Of(fighter) ?? throw new ArgumentException($"{fighter} is not a script character", nameof(fighter));
        return _all[fighter] = new CharacterOverride(c);
    }

    /// <summary>The override record of <paramref name="fighter"/> if it has one; creates none (the labels read it).</summary>
    public CharacterOverride? Find(Fighter fighter) => _all.GetValueOrDefault(fighter);

    /// <summary>
    /// R-Animate: plays <paramref name="animation"/>, a TRAM of its class, else of another class or one the level holds
    /// alone (<see cref="LevelData.ScriptAnimations"/>); false when there is none.
    /// </summary>
    public bool Animate(ScriptCharacter c, string animation, int frames, int interp)
    {
        string bare = animation.StartsWith("TRAM", StringComparison.OrdinalIgnoreCase) ? animation[4..] : animation;
        if ((c.Fighter.Moves.Find(animation) ?? _world.Data.ScriptAnimations.GetValueOrDefault(bare)) is not { } anim) return false;
        c.Fighter.Controller.PlayScripted(anim, frames, interp);
        For(c.Fighter).Animation = anim;
        if (c.Fighter == _world.Player) _world.Log.Note($"cutscene: chr_animate at tick {_world.Tick}: player plays {anim.ShortName} ({anim.Type}, {frames} frames)");
        return true;
    }

    /// <summary>What <c>chr_animate_block</c> waits for: a lock of more than one tick is running [L].</summary>
    public bool AnimationBusy(ScriptCharacter c) => c.Fighter.Controller.ScriptLockLeft > 1;

    /// <summary><c>chr_envanim</c>: <paramref name="animation"/> drives the character from frame 2 on.</summary>
    public void EnvAnimate(ScriptCharacter c, ObjectAnimation animation, bool noRotation)
    {
        var player = new ObjectAnimationPlayer(animation);
        player.Start(EnvAnimFirstFrame);
        var o = For(c.Fighter);
        if (o.EnvAnim is null) o.EnvAnimFacing = c.Fighter.Facing;   // a chained one keeps the facing before the first
        o.EnvAnim = player;
        o.EnvAnimNoRotation = noRotation;
        c.Fighter.Controller.Driven = true;
    }

    /// <summary>
    /// The body's whole turn under an environment animation played with its rotation (no <c>norotation</c>): the frame
    /// last applied, turned from the Max frame [L: the base matrix is the animation's]; null otherwise (the body turns by
    /// <see cref="Fighter.Facing"/> alone). Its yaw is the facing the controller holds; the rest is the tilt (level 14's
    /// scan lays her back 60° on the chair, play-through 5).
    /// </summary>
    public Quaternion? BodyRotation(Fighter fighter)
    {
        if (!_all.TryGetValue(fighter, out var o) || o.EnvAnim is not { } player || o.EnvAnimNoRotation) return null;
        var m = FromMax * player.Animation.Pose(Math.Max(EnvAnimFirstFrame, player.Frame - 1));
        if (!Matrix4x4.Decompose(m, out _, out var rotation, out _)) return null;
        return Quaternion.Normalize(rotation);
    }

    /// <summary>What <c>chr_envanim_block</c> waits for: an environment animation not yet on its last frame.</summary>
    public bool EnvAnimBusy(ScriptCharacter c) =>
        _all.TryGetValue(c.Fighter, out var o) && o.EnvAnim is { } p && p.Frame + 1 < p.Animation.FrameCount;

    /// <summary><c>chr_envanim_stop</c> (and a new film): the character is its own again where it stands.</summary>
    public void StopEnvAnim(ScriptCharacter c) => StopEnvAnim(c.Fighter);

    /// <summary>
    /// R-WaitAnim: the main animation's type or a running overlay's is one of <paramref name="types"/>; R-WaitPickup
    /// (ours): or a pistol or rifle pickup of one of them started within <see cref="Fighter.PickupWaitGraceTicks"/> ticks.
    /// Not the object pickups: a wait for one (an ammo clip, a hypo) names no item, so an earlier, other object must not
    /// answer it.
    /// </summary>
    public bool Matches(Fighter fighter, IReadOnlyList<AnimationType> types)
    {
        var c = fighter.Controller;
        if (types.Contains(c.Animation.Type)) return true;
        if (fighter.LastPickupType is { } pickup and (AnimationType.PickupPistol or AnimationType.PickupPistolMid
                or AnimationType.PickupRifle or AnimationType.PickupRifleMid)
            && types.Contains(pickup) && fighter.LastPickupTick >= 0
            && _world.Tick - fighter.LastPickupTick <= Fighter.PickupWaitGraceTicks) return true;
        foreach (var slot in Enum.GetValues<OverlaySlot>())
            if (c.Overlay(slot).Animation is { } overlay && types.Contains(overlay.Type)) return true;
        return false;
    }

    /// <summary>
    /// R-FILM-PLAY: <paramref name="film"/> replaces the character's running film (and stops its environment
    /// animation); its input drives the character from the next tick. False (no film) when an <c>interp</c> start is too far.
    /// </summary>
    public bool Play(ScriptCharacter c, FilmRecord film, FilmMode mode, int interp)
    {
        StopEnvAnim(c);
        StopFilm(c.Fighter);
        var player = new FilmPlayer(film, mode, interp);
        if (!player.Start(c.Fighter)) return false;
        var o = For(c.Fighter);
        o.Film = player;
        o.FilmBrain.Reset();
        c.Fighter.Driver = FilmDriverOf(c.Fighter);
        return true;
    }

    /// <summary>A new driver for the film of <paramref name="fighter"/>, kept in its override so <see cref="IsFilmDriver"/> can know it.</summary>
    /// <exception cref="SnapshotException">It has no film: only a damaged snapshot asks that.</exception>
    internal IBrain FilmDriverOf(Fighter fighter)
    {
        if (Find(fighter) is not { Film: not null } o) throw new SnapshotException($"{fighter.Name} #{fighter.Id} is driven by a film it does not have");
        return o.Driver = new DelegateBrain((world, self) => ThinkFilm(o, world, self));
    }

    /// <summary>Whether <paramref name="driver"/> is the driver of the film of <paramref name="fighter"/>.</summary>
    internal bool IsFilmDriver(Fighter fighter, IBrain driver) => Find(fighter)?.Driver == driver;

    /// <summary>Whether a film still has frames to give the fighter.</summary>
    public bool FilmPlaying(Fighter fighter) => _all.TryGetValue(fighter, out var o) && o.Film is { Finished: false };

    /// <summary>The fighter's film stops where it is; its own brain (or the player's input) thinks again.</summary>
    public void StopFilm(Fighter fighter)
    {
        if (!_all.TryGetValue(fighter, out var o) || o.Film is null) return;
        o.Film = null;
        o.Driver = null;
        fighter.Driver = null;
    }

    /// <summary>The character left the world: its environment animation and film stop and its record goes.</summary>
    public void Clear(Fighter fighter)
    {
        StopEnvAnim(fighter);
        StopFilm(fighter);
        _all.Remove(fighter);
    }

    public void Register(CommandRegistry commands)
    {
        const string Who = "[ai_name:string | script_id:int]";
        const string Animate = $"{Who} anim_name:string [num_frames:int | ] [interp_frames:int | ]";
        commands.Register("chr_animate", Animate, c => AnimateCommand(c, block: false));
        commands.Register("chr_animate_block", Animate, c => AnimateCommand(c, block: true));
        commands.Register("chr_wait_animtype", "*", c => Wait(c, (ch, names) =>
        {
            var types = Names(c, names, AnimationTypeNames.Type, "animation type");
            return types.Count == 0 || Matches(ch.Fighter, types);
        }));
        commands.Register("chr_wait_animation", "*", c => Wait(c, (ch, names) =>
        {
            var controller = ch.Fighter.Controller;
            bool Playing(MoveAnimation? a) => a is not null && names.Any(n => SameAnimation(a.Name, n));
            return Playing(controller.Animation) || Enum.GetValues<OverlaySlot>().Any(s => Playing(controller.Overlay(s).Animation));
        }));
        commands.Register("chr_wait_animstate", "*", c => Wait(c, (ch, names) =>
        {
            var states = Names(c, names, AnimationTypeNames.State, "animation state");
            return states.Count == 0 || states.Contains(ch.Fighter.Controller.State);
        }));
        commands.Register("chr_wait_health", $"{Who} hit_points:int", c =>
        {
            if (_world.Characters.Find(c.Arg(0), includeDead: true) is not { } ch)
            {
                c.Missing("character", c.Str(0));
                return CommandResult.Done();
            }
            return ch.Fighter.Health <= c.Int(1) ? CommandResult.Done() : CommandResult.Stall;
        });
        const string Env = $"{Who} anim:string [norotation:string{{\"norotation\"}} | ]";
        commands.Register("chr_envanim", Env, c => EnvAnimCommand(c, block: false));
        commands.Register("chr_envanim_block", Env, c => EnvAnimCommand(c, block: true));
        commands.Register("chr_envanim_stop", Who, c =>
        {
            if (_world.Characters.Find(c.Arg(0), includeDead: true) is { } ch) StopEnvAnim(ch);
            else c.Missing("character", c.Str(0));
            return CommandResult.Done();
        });
        const string Playback = $"{Who} film_name:string [mode:string | ] [interp_frames:int | ]";
        commands.Register("chr_playback", Playback, c => PlaybackCommand(c, block: false));
        commands.Register("chr_playback_block", Playback, c => PlaybackCommand(c, block: true));
        commands.Register("chr_focus", "chr_index:int", c =>
        {
            int index = c.Int(0);
            if (_world.Characters.All.FirstOrDefault(ch => ch.Index == index) is { } star) _world.CameraStar = star.Fighter;
            else c.Missing("character", index.ToString(CultureInfo.InvariantCulture));
            return CommandResult.Done();
        });
        commands.Register("ai2_takecontrol", "on_off:int{0 | 1}", c =>
        {
            _world.TakeControl = c.Int(0) != 0;
            if (!_world.TakeControl) _world.DropPlayerErrand();   // her ai2_movetoflag errand ends with the takeover
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Objects) return;
        foreach (var o in _all.Values.ToList())
        {
            if (o.Film is { } film)
            {
                // R-FILM-PLAY: the glide moves after the film's first frame; a film ends after its last frame or with a death.
                film.Glide(o.Character.Fighter);
                if (film.Finished || !o.Character.Fighter.Alive) StopFilm(o.Character.Fighter);
            }
            if (o.EnvAnim is not { } player) continue;
            var fighter = o.Character.Fighter;
            if (player.Frame >= player.Animation.FrameCount - 1 || !player.Playing)
            {
                StopEnvAnim(fighter);
                continue;
            }
            var m = FromMax * player.Animation.Pose(player.Frame);
            var forward = Vector3.TransformNormal(Vector3.UnitZ, m);
            // [L] The body's base is the OBAN matrix: with rotation turned from the Max frame (we keep its yaw), with
            // norotation its translation alone, so the body faces the identity direction (facing 0) whatever the
            // character's own facing; that facing is restored when the animation ends (StopEnvAnim).
            float? facing = o.EnvAnimNoRotation ? 0
                : forward.X * forward.X + forward.Z * forward.Z < 1e-6f ? null
                : MathF.Atan2(forward.X, forward.Z);
            fighter.Controller.Place(m.Translation - new Vector3(0, fighter.Controller.PelvisHeight, 0), facing);
            fighter.Moved();
            player.Step();
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_world.TakeControl ? 1 : 0);
        hasher.Add(_world.PlayerErrand?.Index ?? -1);
        _world.PlayerErrand?.Nav?.Hash(hasher);
        hasher.Add(PlayerLesson ? 1 : 0);
        hasher.Add(_world.CameraStar?.Id ?? -1);
        foreach (var c in _world.Characters.All)
        {
            hasher.Add(c.Fighter.Controller.ScriptLockLeft);
            if (!_all.TryGetValue(c.Fighter, out var o)) continue;
            hasher.Add(o.EnvAnim?.Animation.Name);
            hasher.Add(o.EnvAnim?.Frame ?? -1);
            hasher.Add(o.EnvAnim is null ? 0 : o.EnvAnimFacing);
            hasher.Add(o.Film?.Film.Name);
            hasher.Add(o.Film?.Frame ?? -1);
            hasher.Add(o.Film?.Yaw ?? 0);
        }
    }

    private CommandResult AnimateCommand(CommandContext call, bool block)
    {
        if (_world.Characters.Find(call.Arg(0)) is not { } ch)
        {
            call.Missing("character", call.Str(0));
            return CommandResult.Done();
        }
        if (block && AnimationBusy(ch)) return CommandResult.Stall;
        // R-AnimateCut [L]: no interpolation argument (or 0) is a cut; only a positive count blends.
        int frames = call.Has(2) ? call.Int(2) : 0, interp = call.Has(3) ? Math.Max(0, call.Int(3)) : 0;
        if (!Animate(ch, call.Str(1), frames, interp)) call.Error($"no animation '{call.Str(1)}' for {ch.Fighter.Setup.Name}");
        return CommandResult.Done();
    }

    private CommandResult EnvAnimCommand(CommandContext call, bool block)
    {
        if (_world.Characters.Find(call.Arg(0)) is not { } ch)
        {
            call.Missing("character", call.Str(0));
            return CommandResult.Done();
        }
        if (block && EnvAnimBusy(ch)) return CommandResult.Stall;
        if (_world.Data.Objects.Animations.TryGetValue(call.Str(1), out var animation)) EnvAnimate(ch, animation, call.Has(2));
        else call.Missing("object animation", call.Str(1));
        return CommandResult.Done();
    }

    /// <summary>
    /// R-FILM-PLAY: <c>playback c film [fromhere | interp [N]]</c>; the block form then sleeps the film's length (not
    /// when nothing plays). Any third word but <c>fromhere</c> and <c>interp</c> teleports [L].
    /// </summary>
    private CommandResult PlaybackCommand(CommandContext call, bool block)
    {
        if (_world.Characters.Find(call.Arg(0)) is not { } ch)
        {
            call.Missing("character", call.Str(0));
            return CommandResult.Done();
        }
        StopEnvAnim(ch);
        var mode = !call.Has(2) ? FilmMode.Snap : call.Str(2) switch
        {
            "fromhere" => FilmMode.FromHere,
            "interp" => FilmMode.Interp,
            _ => FilmMode.Snap,
        };
        int interp = mode == FilmMode.Interp && call.Has(3) ? call.Int(3) : FilmPlayer.DefaultInterpTicks;
        bool played = false;
        if (!_world.Data.Objects.Films.TryGetValue(call.Str(1), out var film)) call.Missing("film", call.Str(1));
        else played = Play(ch, film, mode, interp);
        if (played && ch.Fighter == _world.Player)
            _world.Log.Note($"cutscene: playback at tick {_world.Tick}: player plays film {call.Str(1)} ({mode}), from {ch.Fighter.Controller.Animation.ShortName}");
        if (!played)
        {
            // [L] a scripted AI on a path that cannot play its film falls off the path.
            if (ch.Brain is ScriptedBrain { Current: not null } brain) brain.EndPath();
            return CommandResult.Done();
        }
        return block ? CommandResult.Delay(film!.FrameCount) : CommandResult.Done();
    }

    /// <summary>
    /// R-FILM-INPUT: the film's next frame through the character's private player brain. A knocked-down AI on a path
    /// stops its film and goes back to its job [L].
    /// </summary>
    private CombatIntent ThinkFilm(CharacterOverride o, CombatWorld world, Fighter self)
    {
        if (o.Film is not { Finished: false } film) return self.Brain.Think(world, self);
        if (self.Brain is ScriptedBrain { Current: not null } brain && Reactions.StanceOf(self.Controller) == Stance.Fallen)
        {
            StopFilm(self);
            brain.ReturnToJob();
            return brain.Think(world, self);
        }
        o.FilmBrain.Input = film.Next(self);
        return o.FilmBrain.Think(world, self);
    }

    /// <summary>
    /// R-WaitAnim: a waiting command (<c>c name…</c>): done when <paramref name="met"/> holds for the character with
    /// the names (at most 16), or at once when the character (also a dead one) is missing; else it stalls and is asked
    /// again next tick.
    /// </summary>
    private CommandResult Wait(CommandContext call, Func<ScriptCharacter, IReadOnlyList<string>, bool> met)
    {
        if (call.Args.Count < 2) return CommandResult.Done();
        if (_world.Characters.Find(call.Arg(0), includeDead: true) is not { } ch)
        {
            call.Missing("character", call.Str(0));
            return CommandResult.Done();
        }
        var names = call.Args.Skip(1).Where(a => a.Type == BslType.String).Select(a => a.Text).ToList();
        if (met(ch, names)) return CommandResult.Done();
        if (ch.Index == 0) _lessonTick = _world.Tick;
        return CommandResult.Stall;
    }

    /// <summary>
    /// R-LessonControls: a script waited (in the last tick's script phase) for one of the player's animations, types or
    /// states, as level 1's training lessons do: the next tick's controls are Oni's (she faces the camera heading).
    /// </summary>
    public bool PlayerLesson => _lessonTick >= 0 && _lessonTick >= _world.Tick - 1;

    /// <summary>The names that resolve (at most 16), each unknown one a warning (once per name).</summary>
    private static List<T> Names<T>(CommandContext call, IReadOnlyList<string> names, Func<string, T?> resolve, string kind) where T : struct
    {
        var found = new List<T>();
        foreach (var name in names)
        {
            if (resolve(name) is { } value) found.Add(value);
            else call.Warn($"unknown {kind} '{name}'");
            if (found.Count >= MaxWaitNames) break;
        }
        return found;
    }

    /// <summary>A TRAM's name against a script's (without the TRAM tag, case ignored) [L].</summary>
    private static bool SameAnimation(string tramName, string name) =>
        string.Equals(tramName.StartsWith("TRAM", StringComparison.Ordinal) ? tramName[4..] : tramName, name, StringComparison.OrdinalIgnoreCase);

    private void StopEnvAnim(Fighter fighter)
    {
        if (!_all.TryGetValue(fighter, out var o) || o.EnvAnim is null) return;
        o.EnvAnim = null;
        fighter.Controller.Driven = false;
        fighter.Controller.SetFacing(o.EnvAnimFacing);
    }
}
