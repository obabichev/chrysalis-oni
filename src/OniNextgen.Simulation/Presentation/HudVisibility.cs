namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// When the HUD's parts show (hud.md R-HudSides, R-Marker, R-AwarenessMark): the dials hide while the cutscene letterbox
/// is up (the original's HUD rule) and during a skip; the marks hide during any cutscene (<c>begin_cutscene</c> …
/// <c>end_cutscene</c>, with or without a letterbox), a skip or a modal screen, and an awareness mark takes nothing from
/// what happens inside a cutscene.
/// </summary>
public static class HudVisibility
{
    public static bool Dials(Cutscene cutscene) => !cutscene.HudHidden && !cutscene.Skipping;

    public static bool Marks(Cutscene cutscene, bool modalOpen) => Dials(cutscene) && !cutscene.InCutscene && !modalOpen;

    public static bool OutsideCutscene(Cutscene cutscene) => !cutscene.InCutscene && !cutscene.Skipping;
}
