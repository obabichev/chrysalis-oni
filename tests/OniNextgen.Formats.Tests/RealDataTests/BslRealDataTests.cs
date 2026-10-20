using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Every level script of both data sets parses (docs/formats/bsl.md §1, §14). Counts only, never script text.</summary>
public class BslRealDataTests
{
    /// <summary>Per folder (bsl.md §1): files / tokens / functions / globals.</summary>
    private static readonly Dictionary<string, (int Files, int Tokens, int Functions, int Globals)> Vanilla = new()
    {
        ["EnvWarehouse"] = (7, 8293, 175, 34),
        ["manplant"] = (5, 3821, 90, 9),
        ["lab"] = (4, 2884, 81, 5),
        ["Airport"] = (3, 2167, 70, 3),
        ["Airport_III"] = (3, 3124, 113, 6),
        ["tctf"] = (6, 4525, 141, 7),
        ["power"] = (5, 3399, 87, 10),
        ["power_II"] = (4, 3436, 96, 7),
        ["state"] = (3, 2341, 64, 4),
        ["roof"] = (4, 4306, 123, 11),
        ["dream_lab"] = (4, 3136, 103, 8),
        ["neuro"] = (4, 5037, 107, 7),
        ["tctf_ii"] = (3, 5486, 130, 17),
        ["compound"] = (4, 5738, 115, 18),
    };

    private static readonly Dictionary<string, (int Files, int Tokens, int Functions, int Globals)> Ae = new(Vanilla)
    {
        ["manplant"] = (5, 3852, 90, 9),
        ["roof"] = (3, 2289, 51, 2),
        ["neuro"] = (4, 4401, 120, 9),
        ["tctf_ii"] = (3, 5490, 130, 17),
        ["compound"] = (4, 5741, 115, 18),
    };

    private sealed record Folder(string Name, IReadOnlyList<(string File, ParseResult Result)> Files);

    private static IEnumerable<(string Set, Folder Folder)> Folders()
    {
        foreach (var (set, data) in RealData.DataSets())
        {
            foreach (var dir in Directory.GetDirectories(Path.Combine(data, "IGMD")).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var files = Directory.GetFiles(dir)
                    .Where(f => f.EndsWith(".bsl", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => (Path.GetFileName(f), BslParser.Parse(File.ReadAllText(f, System.Text.Encoding.Latin1), Path.GetRelativePath(data, f))))
                    .ToArray();
                yield return (set, new Folder(Path.GetFileName(dir), files));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_script_of_both_sets_parses_with_the_counts_of_the_survey()
    {
        var totals = new Dictionary<string, (int Files, int Tokens, int Functions, int Globals)>();
        var warnings = new List<string>();
        foreach (var (set, folder) in Folders())
        {
            foreach (var (file, result) in folder.Files)
            {
                Assert.True(result.File is not null, $"{set} {folder.Name}/{file}: {string.Join("; ", result.Diagnostics)}");
                warnings.AddRange(result.Diagnostics.Select(d => $"{set} {d.Pos} {d.Severity} {d.Message}"));
            }
            var parsed = folder.Files.Select(f => f.Result.File!).ToArray();
            var actual = (parsed.Length, parsed.Sum(f => f.TokenCount), parsed.Sum(f => f.Functions.Count), parsed.Sum(f => f.Globals.Count));
            Assert.Equal((set == "ae" ? Ae : Vanilla)[folder.Name], actual);
            var t = totals.GetValueOrDefault(set);
            totals[set] = (t.Files + actual.Item1, t.Tokens + actual.Item2, t.Functions + actual.Item3, t.Globals + actual.Item4);
        }
        Assert.Equal((59, 57693, 1495, 146), totals["vanilla"]);
        Assert.Equal(58, totals["ae"].Files);
        Assert.Equal(new[] { $"ae {Path.Combine("IGMD", "roof", "spasm.bsl")}:221 Warning unterminated string" }, warnings);
    }

    /// <summary>Statement and call counts of one folder, walked over the syntax trees.</summary>
    private sealed class Census
    {
        public int Sleeps, Forks, Ifs, Elses, Locals, Assignments, Calls, OldStyleCalls, BareCalls;

        public static Census Of(IEnumerable<ScriptFile> files)
        {
            var c = new Census();
            foreach (var f in files)
            {
                foreach (var g in f.Globals)
                    if (g.Init is { } init) c.Visit(init);
                foreach (var fn in f.Functions) c.Visit(fn.Body);
            }
            return c;
        }

        private void Visit(Stmt stmt)
        {
            switch (stmt)
            {
                case BlockStmt b:
                    foreach (var s in b.Body) Visit(s);
                    break;
                case VarDecl v:
                    Locals++;
                    if (v.Init is not null) Visit(v.Init);
                    break;
                case ExprStmt e:
                    Visit(e.Expr);
                    break;
                case SleepStmt s:
                    Sleeps++;
                    Visit(s.Ticks);
                    break;
                case ForkStmt f:
                    Forks++;
                    Visit(f.Call);
                    break;
                case IfStmt i:
                    Ifs++;
                    Visit(i.Condition);
                    Visit(i.Then);
                    if (i.Else is not null)
                    {
                        Elses++;
                        Visit(i.Else);
                    }
                    break;
            }
        }

        private void Visit(Expr expr)
        {
            switch (expr)
            {
                case Call call:
                    Calls++;
                    if (call.OldStyle) OldStyleCalls++;
                    if (call.OldStyle && call.Args.Count == 0) BareCalls++;
                    foreach (var a in call.Args) Visit(a);
                    break;
                case Assign a:
                    Assignments++;
                    Visit(a.Value);
                    break;
                case Binary b:
                    Visit(b.Left);
                    Visit(b.Right);
                    break;
                case Unary u:
                    Visit(u.Operand);
                    break;
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Levels_1_and_2_have_the_statements_of_the_survey()
    {
        foreach (var (set, folder) in Folders())
        {
            if (folder.Name == "EnvWarehouse")
            {
                Assert.Equal(new[] { 33, 2207, 2655, 1991, 1143, 176, 88 },
                    new[] { "main", "level_scripts", "training_scripts", "train2", "cutscene", "particles", "anim_scripts" }
                        .Select(suffix => folder.Files.Single(f => f.File.EndsWith(suffix + ".bsl", StringComparison.OrdinalIgnoreCase)).Result.File!.TokenCount));
                var c = Census.Of(folder.Files.Select(f => f.Result.File!));
                Assert.Equal((302, 12, 182, 0, 4, 102), (c.Sleeps, c.Forks, c.Ifs, c.Elses, c.Locals, c.Assignments));
                // 1,429 command calls + 54 script-function calls + 5 lone names (bsl.md §10); 1,400 + 5 old style.
                Assert.Equal((1488, 1405, 100), (c.Calls, c.OldStyleCalls, c.BareCalls));
            }
            else if (folder.Name == "manplant")
            {
                var c = Census.Of(folder.Files.Select(f => f.Result.File!));
                // Vanilla: 791 command calls + 29 script-function calls + 1 lone name; AE adds a camera orbit (bsl.md §1, §11).
                Assert.Equal(set == "ae" ? (112, 1, 20, 829, 756) : (111, 1, 20, 821, 748),
                    (c.Sleeps, c.Forks, c.Ifs, c.Calls, c.OldStyleCalls));
            }
        }
    }
}
