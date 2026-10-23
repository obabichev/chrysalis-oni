namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// When the HUD's parts show (hud.md R-HudSides, R-Marker, R-EnemyBar): the dials hide while the cutscene letterbox is
/// up (the original's HUD rule) and during a skip; the marker and the enemy bars hide during any cutscene
/// (<c>begin_cutscene</c> … <c>end_cutscene</c>, with or without a letterbox), a skip or a modal screen, and the enemy
/// bars take no engagement from what happens inside a cutscene (a scripted blow leaves no bar behind).
/// </summary>
public static class HudVisibility
{
    public static bool Dials(Cutscene cutscene) => !cutscene.HudHidden && !cutscene.Skipping;

    public static bool Marks(Cutscene cutscene, bool modalOpen) => Dials(cutscene) && !cutscene.InCutscene && !modalOpen;

    public static bool TrackEngagement(Cutscene cutscene) => !cutscene.InCutscene && !cutscene.Skipping;
}
