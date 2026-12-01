using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>A challenge the menu lists: its level file's name (<c>game/challenges/ID.level</c>) and its title and line of detail.</summary>
public sealed record ChallengeEntry(string Id, string TitleKey, string DetailKey);

/// <summary>The challenge levels (challenge spec §4) as the menus show them, and the results' words. Pure C# (no Godot types).</summary>
public static class ChallengeCatalog
{
    public static readonly IReadOnlyList<ChallengeEntry> All = new[]
    {
        new ChallengeEntry("arena", "challenge.arena", "challenge.arena_detail"),
        new ChallengeEntry("range", "challenge.range", "challenge.range_detail"),
    };

    public static string TitleKey(string id) => All.FirstOrDefault(e => e.Id == id)?.TitleKey ?? All[0].TitleKey;

    /// <summary>The results' time: minutes and seconds of 60 Hz ticks ("3:07").</summary>
    public static string Time(int ticks)
    {
        int seconds = Math.Max(0, ticks) / 60;
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>The results' heading for how the challenge ended.</summary>
    public static string ResultKey(ChallengeEnd end) => end switch
    {
        ChallengeEnd.Victory => "challenge.results_victory",
        ChallengeEnd.OutOfBounds => "challenge.results_out",
        _ => "challenge.results_died",
    };
}
