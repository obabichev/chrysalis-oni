using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Marker / R-AwarenessMark visibility against a real cutscene: hidden in a cutscene even without a letterbox.</summary>
public class HudVisibilityTests
{
    [Fact]
    public void Marks_hide_in_any_cutscene_the_dials_only_under_the_letterbox()
    {
        var (world, _) = CutsceneTests.World("sleep 5\nbegin_cutscene\nletterbox 0\nsleep 120\nend_cutscene");
        for (int i = 0; i < 3; i++) world.Step();
        Assert.True(HudVisibility.Marks(world.Cutscene, modalOpen: false));
        Assert.False(HudVisibility.Marks(world.Cutscene, modalOpen: true));
        Assert.True(HudVisibility.OutsideCutscene(world.Cutscene));
        for (int i = 0; i < 80; i++) world.Step();
        Assert.True(world.Cutscene.InCutscene);
        Assert.False(world.Cutscene.LetterboxOn);
        Assert.True(HudVisibility.Dials(world.Cutscene));
        Assert.False(HudVisibility.Marks(world.Cutscene, modalOpen: false));
        Assert.False(HudVisibility.OutsideCutscene(world.Cutscene));
        for (int i = 0; i < 120; i++) world.Step();
        Assert.False(world.Cutscene.InCutscene);
        Assert.True(HudVisibility.Marks(world.Cutscene, modalOpen: false));
        Assert.True(HudVisibility.OutsideCutscene(world.Cutscene));
    }
}
