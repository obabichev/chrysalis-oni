using System.Runtime.CompilerServices;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The info screen's list of moves (hud.md §3.5): its text is ours, its keys are the player's bindings.</summary>
public class MoveListTests
{
    private static string Label(InputBinding b) => b.IsPad ? $"pad{b.Code}" : b.Kind == BindingKind.MouseButton ? $"mouse{b.Code}" : b.Code < 128 ? ((char)b.Code).ToString() : $"key{b.Code}";

    private static string Word(string w) => "<" + w + ">";

    private static MoveEntry Entry(string id) => MoveList.All.Single(e => e.Id == id);

    [Fact]
    public void Keys_read_the_default_bindings()
    {
        var bindings = InputBindings.Defaults();
        Assert.Equal("F, F, mouse2", MoveList.Keys(Entry("punch_punch_kick"), bindings, pad: false, Label, Word));
        Assert.Equal("S, W + mouse2", MoveList.Keys(Entry("back_forward_kick"), bindings, pad: false, Label, Word));
        Assert.Equal($"key{ActionCatalog.KeyShift}, <release>, F", MoveList.Keys(Entry("rising_punch"), bindings, pad: false, Label, Word));
    }

    [Fact]
    public void Keys_follow_a_rebinding_and_the_pad_and_say_when_an_action_has_no_input()
    {
        var bindings = InputBindings.Defaults();
        Assert.True(bindings.Bind("punch", BindingColumn.Primary, InputBinding.OfKey('J')).Accepted);
        Assert.Equal("J, J, mouse2", MoveList.Keys(Entry("punch_punch_kick"), bindings, pad: false, Label, Word));
        Assert.Equal($"pad{ActionCatalog.PadX}, pad{ActionCatalog.PadX}, pad{ActionCatalog.PadY}", MoveList.Keys(Entry("punch_punch_kick"), bindings, pad: true, Label, Word));
        bindings.Clear("punch", BindingColumn.Primary);
        Assert.Equal("<unbound>, <unbound>, mouse2", MoveList.Keys(Entry("punch_punch_kick"), bindings, pad: false, Label, Word));
        // Only the second slot left: that one is shown.
        bindings.Clear("crouch", BindingColumn.Primary);
        Assert.Equal("C, <release>, <unbound>", MoveList.Keys(Entry("rising_punch"), bindings, pad: false, Label, Word));
    }

    [Fact]
    public void Every_token_is_an_action_or_a_word_of_the_table_and_every_move_has_its_text()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        Assert.Equal(MoveList.All.Count, MoveList.All.Select(e => e.Id).Distinct().Count());
        foreach (var entry in MoveList.All)
        {
            Assert.True(table.Has(MoveList.NameKey(entry)), MoveList.NameKey(entry));
            Assert.True(table.Has(MoveList.NoteKey(entry)), MoveList.NoteKey(entry));
            Assert.True(table.Has(MoveList.SectionKey(entry.Section)), MoveList.SectionKey(entry.Section));
            foreach (string token in MoveList.Tokens(entry.Keys))
                Assert.True(ActionCatalog.Find(token) is not null || table.Has(MoveList.WordKey(token)), $"{entry.Id}: {token}");
        }
        Assert.True(table.Has(MoveList.WordKey(MoveList.Unbound)));
    }

    [Fact]
    public void The_list_keeps_its_sections_together_in_order()
    {
        var sections = MoveList.All.Select(e => e.Section).ToList();
        Assert.Equal(sections.Order(), sections);
        Assert.Equal(MoveSection.Combos, sections[0]);
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
