using System.Numerics;
using System.Runtime.CompilerServices;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;
using S = OniNextgen.Formats.Templates.AnimationState;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The info screen lists only moves that work (hud.md §3.5): every row of <see cref="MoveList"/> is played here through
/// the player's own input, on a flat floor in both sets, on level 1's classes (so no <c>FirstLevel</c> unlock is applied),
/// with the fight movement of movement.md §11 on. The rows' pictures name diary pages of both sets; no page text is kept.
/// </summary>
public class MoveListRealDataTests
{
    private const float North = MathF.PI;

    private sealed record Classes(CombatClass Konoko, CombatClass Striker, Armory Armory);

    private static readonly Lazy<Dictionary<string, Classes>> Sets = new(() => RealData.DataSets().ToDictionary(s => s.Folder, s =>
    {
        using var data = GameData.Open(s.Folder);
        var classes = CombatClassLoader.LoadPlaced(data, 1);
        return new Classes(classes.First(c => c.Name == "konoko_generic"), classes.First(c => c.Name == "striker_easy_1"), Armory.Load(data));
    }));

    private sealed class Player
    {
        public readonly CombatWorld World;
        public readonly PlayerBrain Brain = new();
        public readonly Fighter Fighter;
        public readonly Classes Set;
        public Fighter? Striker;

        public Player(Classes set, Vector3? strikerAt = null, float strikerFacing = North, string? strikerGun = null)
        {
            Set = set;
            World = new CombatWorld(BoxCollisionWorld.Flat(), null, set.Armory.Particles);
            Fighter = World.Spawn(FighterSetup.From(set.Konoko), Vector3.Zero, 0, Brain, team: 0);
            if (strikerAt is { } at)
            {
                Striker = World.Spawn(FighterSetup.From(set.Striker), at, strikerFacing, IdleBrain.Instance, team: Teams.Syndicate);
                if (strikerGun is not null) Striker.Arm(set.Armory.Create(strikerGun));
            }
            Idle();
        }

        public Player Tick(PlayerInput input, int ticks = 1)
        {
            for (int i = 0; i < ticks; i++)
            {
                Fighter.EnterCombat();
                Brain.Input = input;
                World.Step();
            }
            return this;
        }

        public Player Idle(int ticks = 10) => Tick(new PlayerInput(0, 0, North), ticks);
    }

    private static PlayerInput Hold(float forward = 0, float right = 0, bool sprint = false, bool punch = false, bool kick = false, bool crouch = false, bool jump = false) =>
        new(forward, right, North, Sprint: sprint, Punch: punch, Kick: kick, Crouch: crouch, Jump: jump);

    /// <summary>The move a press brings out within 12 ticks: an attack, throw, escape or flip; "none" when it is dropped.</summary>
    private static string Press(Player p, PlayerInput press)
    {
        var before = p.Fighter.Controller.Transitions;
        p.Tick(press);
        var rest = press with { Punch = false, Kick = false, Jump = false };
        for (int i = 0; i < 12; i++)
        {
            var a = p.Fighter.Controller.Animation;
            if (p.Fighter.Controller.Transitions != before
                && (a.Attacks.Count > 0 || a.Throw is not null || a.Type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Flip))
                return a.ShortName;
            p.Tick(rest);
        }
        return "none";
    }

    /// <summary>The attack that follows presses a <paramref name="gap"/> ticks apart, each a held input for one tick; the last one's name.</summary>
    private static string Chain(Player p, int gap, params PlayerInput[] presses)
    {
        var seen = new List<string>();
        void Watch()
        {
            var a = p.Fighter.Controller.Animation;
            if (a.Attacks.Count > 0 && (seen.Count == 0 || seen[^1] != a.ShortName)) seen.Add(a.ShortName);
        }
        foreach (var press in presses)
        {
            p.Tick(press);
            Watch();
            for (int i = 0; i < gap; i++)
            {
                p.Idle(1);
                Watch();
            }
        }
        for (int i = 0; i < 100; i++)
        {
            p.Idle(1);
            Watch();
        }
        return seen.Count == 0 ? "none" : seen[^1];
    }

    /// <summary>She is thrown by the striker and lies on the floor, then the press.</summary>
    private static string Down(Classes set, PlayerInput press)
    {
        var p = new Player(set, new Vector3(0, 0, 10));
        var striker = p.Striker!;
        striker.Brain = new DelegateBrain((w, _) => new CombatIntent(new MovementIntent(new Vector2(0, -1)), Punch: w.Tick % 2 == 0));
        bool Lying() => p.Fighter.Controller.Animation.FromState is S.FallenBack or S.FallenFront;
        for (int i = 0; i < 400 && !Lying(); i++)
        {
            p.Tick(Hold());
            if (p.Fighter.ThrownBy is not null) striker.Brain = IdleBrain.Instance;
        }
        Assert.True(Lying(), p.Fighter.Controller.Animation.ShortName);
        return Press(p, press);
    }

    private static string Airborne(Classes set, float forward, PlayerInput press)
    {
        var p = new Player(set).Tick(Hold(1), 60).Tick(Hold(1, jump: true)).Tick(Hold(1), 15);
        return Press(p, press with { Forward = forward });
    }

    /// <summary>Every row's id → what the listed input must bring out (one per form of the row), run in <paramref name="set"/>.</summary>
    private static Dictionary<string, (string Got, string[] Wanted)[]> Plays(Classes set)
    {
        Player New() => new(set);
        Player Near(string? gun = null) => new(set, new Vector3(0, 0, gun is null ? 9 : 12), North, gun);
        Player Behind() => new(set, new Vector3(0, 0, 9), 0);
        Player RunUp(float facing = North) => new Player(set, new Vector3(0, 0, 34), facing).Tick(Hold(1), 40);
        Player Ran(float f, float r) => New().Tick(Hold(f, r), 60);
        var P = Hold(punch: true);
        var K = Hold(kick: true);
        (string, string[]) One(string got, params string[] wanted) => (got, wanted);
        (string, string[])[] Row(params (string, string[])[] forms) => forms;
        return new()
        {
            ["punch_punch_punch"] = Row(One(Chain(New(), 8, P, P, P), "KONCOMcomb_p_p_p")),
            ["punch_punch_kick"] = Row(One(Chain(New(), 8, P, P, K), "KONCOMcomb_p_p_k")),
            ["kick_kick_kick"] = Row(One(Chain(New(), 20, K, K, K), "KONCOMcomb_k_k_k")),
            ["kick_kick_forward_kick"] = Row(One(Chain(New(), 20, K, K, Hold(1, kick: true)), "KONCOMcomb_k_k_kfw")),
            ["back_forward_kick"] = Row(One(Press(New().Tick(Hold(-1), 3), Hold(1, kick: true)), "KONCOMbk_fw_kick")),
            ["side_forward_kick"] = Row(One(Press(New().Tick(Hold(0, -1), 3), Hold(1, kick: true)), "KONCOMlt_fw_kick"),
                One(Press(New().Tick(Hold(0, 1), 3), Hold(1, kick: true)), "KONCOMrt_fw_kick")),
            ["rising_kick"] = Row(One(Press(New().Tick(Hold(crouch: true), 20).Tick(Hold(), 2), K), "KONCOMkick_heavy")),
            ["rising_punch"] = Row(One(Press(New().Tick(Hold(crouch: true), 20).Tick(Hold(), 2), P), "KONCOMpunch_heavy")),
            ["punch"] = Row(One(Press(New(), P), "KONCOMcomb_p")),
            ["kick"] = Row(One(Press(New(), K), "KONCOMcomb_k")),
            ["forward_punch"] = Row(One(Press(New(), Hold(1, punch: true)), "KONCOMpunch_fw")),
            ["forward_kick"] = Row(One(Press(New(), Hold(1, kick: true)), "KONCOMkick_fw")),
            ["back_punch"] = Row(One(Press(New(), Hold(-1, punch: true)), "KONCOMpunch_bk")),
            ["back_kick"] = Row(One(Press(New(), Hold(-1, kick: true)), "KONCOMkick_bk")),
            ["side_punch"] = Row(One(Press(New(), Hold(0, -1, punch: true)), "KONCOMpunch_lt"), One(Press(New(), Hold(0, 1, punch: true)), "KONCOMpunch_rt")),
            ["side_kick"] = Row(One(Press(New(), Hold(0, -1, kick: true)), "KONCOMkick_lt"), One(Press(New(), Hold(0, 1, kick: true)), "KONCOMkick_rt")),
            ["low_punch"] = Row(One(Press(New(), Hold(crouch: true, punch: true)), "KONCOMpunch_lowa")),
            ["low_kick"] = Row(One(Press(New(), Hold(crouch: true, kick: true)), "KONCOMkick_low1")),
            ["crouched_punch"] = Row(One(Press(New().Tick(Hold(crouch: true), 20), Hold(crouch: true, punch: true)), "KONCOMcrouch_punch1")),
            ["crouched_kick"] = Row(One(Press(New().Tick(Hold(crouch: true), 20), Hold(crouch: true, kick: true)), "KONCOMcrouch_kick1")),
            ["crouched_forward_punch"] = Row(One(Press(New().Tick(Hold(crouch: true), 20), Hold(1, crouch: true, punch: true)), "KONCOMcrouch_punch_fw")),
            ["crouched_forward_kick"] = Row(One(Press(New().Tick(Hold(crouch: true), 20), Hold(1, crouch: true, kick: true)), "KONCOMcrouch_kick_fw")),
            ["run_punch"] = Row(One(Press(Ran(1, 0), Hold(1, punch: true)), "KONOKOrun_punch")),
            ["run_kick"] = Row(One(Press(Ran(1, 0), Hold(1, kick: true)), "KONOKOrun_kick")),
            ["run_back_punch"] = Row(One(Press(Ran(-1, 0), Hold(-1, punch: true)), "KONOKOrun_bk_punch")),
            ["run_back_kick"] = Row(One(Press(Ran(-1, 0), Hold(-1, kick: true)), "KONOKOrun_bk_kick")),
            ["run_side_punch"] = Row(One(Press(Ran(0, -1), Hold(0, -1, punch: true)), "KONOKOss_lt_punch"), One(Press(Ran(0, 1), Hold(0, 1, punch: true)), "KONOKOss_rt_punch")),
            ["run_side_kick"] = Row(One(Press(Ran(0, -1), Hold(0, -1, kick: true)), "KONOKOss_lt_kick"), One(Press(Ran(0, 1), Hold(0, 1, kick: true)), "KONOKOss_rt_kick")),
            ["air_punch"] = Row(One(Airborne(set, 1, Hold(1, punch: true)), "KONOKOjump_fw_punch")),
            ["air_kick"] = Row(One(Airborne(set, 1, Hold(1, kick: true)), "KONOKOjump_fw_kick")),
            ["air_back_punch"] = Row(One(Airborne(set, -1, Hold(-1, punch: true)), "KONOKOjump_bk_punch")),
            ["air_back_kick"] = Row(One(Airborne(set, -1, Hold(-1, kick: true)), "KONOKOjump_bk_kick")),
            ["flip"] = Row(One(Airborne(set, 1, Hold(1, crouch: true)), "KONOKOjump_fw_crouch")),
            ["getup_punch"] = Row(One(Down(set, P), "KONCOMgetup_kick_fw2", "KONCOMgetupfront_p_fw")),
            ["getup_kick"] = Row(One(Down(set, K), "KONCOMgetup_kick_fw", "KONCOMgetupfront_k_fw")),
            ["getup_back_kick"] = Row(One(Down(set, Hold(-1, kick: true)), "KONCOMgetup_kick_bk", "KONCOMgetupfront_k_bk")),
            ["throw_punch"] = Row(One(Press(Near(), Hold(1, punch: true)), "KONCOMthrow_fw_p")),
            ["throw_kick"] = Row(One(Press(Near(), Hold(1, kick: true)), "KONCOMthrow_fw_k")),
            ["throw_behind_punch"] = Row(One(Press(Behind(), Hold(1, punch: true)), "KONCOMthrow_bk")),
            ["throw_behind_kick"] = Row(One(Press(Behind(), Hold(1, kick: true)), "KONCOMthrow_bk_k")),
            ["run_throw_kick"] = Row(One(Press(RunUp(), Hold(1, kick: true)), "KONCOMrun_thw_fw_k")),
            ["run_throw_punch"] = Row(One(Press(RunUp(), Hold(1, punch: true)), "KONCOMrun_throw_fw")),
            ["disarm_punch"] = Row(One(Press(Near("w1_tap"), Hold(1, punch: true)), "KONPISthrow_fw_p")),
            ["disarm_kick"] = Row(One(Press(Near("w1_tap"), Hold(1, kick: true)), "KONPISthrow_fw_k")),
            ["roll"] = Row(One(Press(New(), Hold(1, crouch: true)), "KONCOMcrouch_fw")),
            ["cartwheel"] = Row(One(Press(New(), Hold(-1, crouch: true)), "KONCOMcrouch_bk")),
            ["side_escape"] = Row(One(Press(New(), Hold(0, -1, crouch: true)), "KONCOMcrouch_lt"), One(Press(New(), Hold(0, 1, crouch: true)), "KONCOMcrouch_rt")),
            ["slide"] = Row(One(Press(New().Tick(Hold(1), 3).Tick(Hold(), 3).Tick(Hold(1), 60), Hold(1, crouch: true)), "KONOKOrun_slide")),
            ["block"] = Row(One(Blocked(set, T.Punch, S.Standing, crouched: false), nameof(HitOutcome.Blocked))),
            ["block_low"] = Row(One(Blocked(set, T.KickLow, S.Crouch, crouched: true), nameof(HitOutcome.Blocked))),
        };
    }

    /// <summary>She stands (or crouches) in her fight stance, facing a striker who attacks: how the blow ends.</summary>
    private static string Blocked(Classes set, T type, S from, bool crouched)
    {
        var p = new Player(set, new Vector3(0, 0, 12));
        var hold = Hold(crouch: crouched);
        p.Tick(hold, 30);
        p.Striker!.Controller.TryStart(type, from, force: true);
        for (int i = 0; i < 80; i++)
        {
            p.Tick(hold);
            if (p.World.Hits.Count > 0) return p.World.Hits[0].Outcome.ToString();
        }
        return "no hit";
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_row_comes_out_of_its_listed_input()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            var plays = Plays(Sets.Value[folder]);
            Assert.Equal(MoveList.All.Select(e => e.Id).Order(StringComparer.Ordinal), plays.Keys.Order(StringComparer.Ordinal));
            var wrong = plays.SelectMany(kv => kv.Value.Where(f => !f.Wanted.Contains(f.Got)).Select(f => $"{kv.Key}: got {f.Got}, wanted {string.Join(" or ", f.Wanted)}")).ToList();
            Assert.True(wrong.Count == 0, $"{folder}\n{string.Join("\n", wrong)}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_move_page_of_the_diary_is_used_and_every_row_finds_its_page_at_any_level()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var book = PauseBook.Load(data, TextEncodings.Windows1252);
            foreach (var entry in MoveList.All.Where(e => e.Picture is not null))
            {
                var page = book.MovePage(entry.Picture!);
                Assert.True(page is not null, entry.Picture);
                Assert.NotNull(page!.Picture);
            }
            var pictured = book.DiaryUpTo(99).Select(d => d.Content.Page.Picture).Where(p => !string.IsNullOrEmpty(p)).ToHashSet();
            Assert.Equal(pictured.Order(StringComparer.Ordinal), MoveList.All.Select(e => e.Picture).OfType<string>().Distinct().Order(StringComparer.Ordinal));
            Assert.Null(book.MovePage("no such picture"));
        }
    }

    /// <summary>Our row names are our own words: none is a title of the data's pages, the plain words for a move aside.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Our_names_are_not_the_datas_titles()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        var plainWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "flip", "slide", "throw", "block", "disarm", "сальто", "подкат", "бросок", "блок", "разоружение" };
        var names = MoveList.All.SelectMany(e => new[] { table.Get(MoveList.NameKey(e), Language.En), table.Get(MoveList.NameKey(e), Language.Ru) }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, folder) in RealData.DataSets())
            foreach (var encoding in new[] { TextEncodings.Windows1252, TextEncodings.Windows1251 })
            {
                using var data = GameData.Open(folder);
                var book = PauseBook.Load(data, encoding);
                var titles = book.DiaryUpTo(99).Where(d => !string.IsNullOrEmpty(d.Content.Page.Picture))
                    .Select(d => d.Content.Page.Text.Select(t => t.Text.Trim()).FirstOrDefault(t => t.Length > 0)).OfType<string>().Where(t => !plainWords.Contains(t));
                Assert.DoesNotContain(titles, names.Contains);
            }
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
