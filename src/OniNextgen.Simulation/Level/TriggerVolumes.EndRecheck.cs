namespace OniNextgen.Simulation;

/// <summary>
/// R-EndRecheck (ours, modern; level-completion.md §5.7). In the original a level whose end volume is turned on by a check
/// (a volume's function that turns its own volume off, counts or tests something and turns the end volume on) and later
/// turned off again by another script can no longer end: nothing runs the check again. Level 11 is the case: <c>check_outro</c>
/// (volume <c>tv_check_outro</c>) turns <c>Cut_outro</c> on once nobody of the ninjas' team is on the roof, and <c>FaceSet</c>
/// (volume <c>FaceNinjaSet</c>, the ninjas' ambush) turns it off; reached in that order (the window ninja gone before the
/// ambush), the end stays off. Our rule: when a script turns off a volume that is enabled and whose functions lead to
/// <c>win</c>, and every function of the scripts that turns that volume on is the entry or inside function of a volume that is
/// now off (its check ran and turned itself off), and the script turning it off is not one of them, those check volumes are
/// turned on again, so the check runs again (while the player is inside) and turns the end on when its condition holds.
/// It changes nothing where the end volume is off already, where the check could still run, or where something else (main,
/// a timer, a console) turns the end on. Off with <see cref="LevelWorldOptions.EndRecheck"/> false (the original).
/// </summary>
public sealed partial class TriggerVolumes
{
    // The level's script map and its chain toward win, made at the first use per level's data (not world state: the same
    // for every world of the level, so it lives outside the system).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LevelData, EndMap> EndMaps = new();

    private sealed record EndMap(ScriptGraph Graph, IReadOnlySet<string> Chain);

    /// <summary>The check volumes R-EndRecheck turned on again in this world (a count for the logs and tests; play never reads it).</summary>
    public int EndRechecks { get; private set; }

    private void RecheckEnd(TriggerVolumeState end, string? disabler)
    {
        if (!_world.Options.EndRecheck || disabler is null || !_world.Options.Scripts) return;
        if (_world.Data.Scripts is not { } scripts) return;
        var map = EndMaps.GetValue(_world.Data, _ =>
        {
            var graph = ScriptGraph.Of(scripts.Files);
            return new EndMap(graph, graph.Reaching("win", named: true));
        });
        if (!new[] { end.Entry, end.Inside, end.Exit }.Any(f => f.Length > 0 && map.Chain.Contains(f))) return;
        var enablers = map.Graph.Using("trigvolume_enable", end.Name);
        if (enablers.Count == 0 || map.Graph.Callers(disabler).Overlaps(enablers)) return;
        var checks = new List<TriggerVolumeState>();
        foreach (string e in enablers)
        {
            var of = _all.Where(t => t != end && (t.Entry == e || t.Inside == e)).ToList();
            if (of.Count == 0) return;   // turned on from elsewhere (main, a timer, a console): not a check volume's
            checks.AddRange(of);
        }
        if (checks.Any(t => t.Enabled)) return;   // a check can still run
        foreach (var t in checks.Distinct())
        {
            Enable(t, true, "all");
            EndRechecks++;
            _world.Log.Output?.Invoke($"R-EndRecheck: {disabler} turned off {end.Name}; {t.Name} is on again so its check runs again");
        }
    }
}
