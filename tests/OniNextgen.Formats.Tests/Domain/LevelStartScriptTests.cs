using System.Text;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelStartScriptTests
{
    [Fact]
    public void Literal_env_show_statements_in_main_are_applied_in_order()
    {
        var script = LevelStartScript.Parse("""
            var int my_save_point;

            func void main(void)
            {
            	env_show 2010 0
            	gl_fog_blue=.15
            	env_show 7 0;  env_show 8 0
            	env_show 8 1
            	level_start
            }
            """);
        Assert.Equal(new[] { new EnvShow(2010, false), new EnvShow(7, false), new EnvShow(8, false), new EnvShow(8, true) },
            script.Statements);
        Assert.Equal(new[] { 7, 2010 }, script.HiddenGroups.Order());
    }

    [Fact]
    public void Nested_blocks_comments_and_other_functions_are_ignored()
    {
        var script = LevelStartScript.Parse("""
            func void intro(void)
            {
            	env_show 1 0
            }
            # env_show 2 0
            func void
            main(
            	void)
            {
            	env_show 3 0   # hide the truck
            	if (my_save_point eq 0) { env_show 4 0 }
            	if (my_save_point eq 1)
            	{
            		env_show 5 0
            	}
            	env_show 6 0
            }
            """);
        Assert.Equal(new[] { 3, 6 }, script.HiddenGroups.Order());
    }

    [Fact]
    public void Statements_after_the_first_top_level_sleep_are_ignored()
    {
        var script = LevelStartScript.Parse("func void main(void)\r\n{\r\n\tenv_show 1 0\r\n\tsleep 60\r\n\tenv_show 2 0\r\n}\r\n");
        Assert.Equal(new[] { 1 }, script.HiddenGroups);
    }

    [Fact]
    public void Only_literal_integers_and_0_or_1_count()
    {
        var script = LevelStartScript.Parse("func void main(void)\n{\n\tenv_show group_id 0\n\tenv_show 4 2\n\tenv_show(9, 0)\n}\n");
        Assert.Equal(new[] { new EnvShow(9, false) }, script.Statements);
    }

    [Fact]
    public void Without_main_nothing_is_hidden()
    {
        Assert.Empty(LevelStartScript.Parse("func void intro(void)\n{\n\tenv_show 1 0\n}\n").HiddenGroups);
        Assert.Empty(LevelStartScript.None.HiddenGroups);
        Assert.Null(LevelStartScript.None.SourcePath);
    }

    [Fact]
    public void Find_looks_in_the_IGMD_folder_named_after_the_level_for_the_file_with_main()
    {
        using var dir = new TempDir();
        dir.Write("IGMD/envwarehouse/a_cutscene.bsl", Encoding.ASCII.GetBytes("func void cut(void)\n{\n\tenv_show 1 0\n}\n"));
        var main = dir.Write("IGMD/envwarehouse/b_main.bsl", Encoding.ASCII.GetBytes("func void main(void)\n{\n\tenv_show 2010 0\n}\n"));

        var script = LevelStartScript.Find(dir.Path, "EnvWarehouse");

        Assert.Equal(main, script.SourcePath);
        Assert.Equal(new[] { 2010 }, script.HiddenGroups);
        Assert.Same(LevelStartScript.None, LevelStartScript.Find(dir.Path, "compound"));
        Assert.Same(LevelStartScript.None, LevelStartScript.Find(Path.Combine(dir.Path, "missing"), "EnvWarehouse"));
    }
}
