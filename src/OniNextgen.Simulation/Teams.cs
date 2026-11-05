namespace OniNextgen.Simulation;

/// <summary>How a character of one team regards a character of another (scripted-characters.md §11).</summary>
public enum TeamRelation { Friend, Neutral, Hostile }

/// <summary>
/// R-Teams: Oni's team numbers (CHAR 0x… team, <c>chr_changeteam</c>) and its friend-or-foe table [L]. Same team or
/// either Switzerland → friend. Otherwise Konoko: TCTF friend, Syndicate hostile; TCTF: Konoko friend, Syndicate and
/// RogueKonoko hostile; Syndicate: SyndicateAccessory friend, everyone else hostile; SyndicateAccessory: Syndicate
/// friend; SecurityGuard: Syndicate and RogueKonoko hostile; RogueKonoko: Syndicate and TCTF hostile; Neutral and every
/// pair not named: neutral. The table is not symmetric (Syndicate → Neutral is hostile, Neutral → Syndicate neutral).
/// Melee lands only on non-friends (throw targets excepted; hers also on an armed Switzerland, R-NoEndlessFight), shots and blasts
/// hit everyone, the stand-in brain fights the nearest hostile.
/// </summary>
public static class Teams
{
    public const int Konoko = 0, TCTF = 1, Syndicate = 2, Neutral = 3, SecurityGuard = 4, RogueKonoko = 5, Switzerland = 6,
        SyndicateAccessory = 7;

    /// <summary>The names scripts use (<c>chr_changeteam</c>), in team-number order.</summary>
    public static readonly IReadOnlyList<string> Names =
        new[] { "Konoko", "TCTF", "Syndicate", "Neutral", "SecurityGuard", "RogueKonoko", "Switzerland", "SyndicateAccessory" };

    /// <summary>How a character of <paramref name="team"/> regards one of <paramref name="target"/>.</summary>
    public static TeamRelation Of(int team, int target)
    {
        if (team == target || team == Switzerland || target == Switzerland) return TeamRelation.Friend;
        return team switch
        {
            Konoko => target == TCTF ? TeamRelation.Friend : target == Syndicate ? TeamRelation.Hostile : TeamRelation.Neutral,
            TCTF => target == Konoko ? TeamRelation.Friend
                : target is Syndicate or RogueKonoko ? TeamRelation.Hostile : TeamRelation.Neutral,
            Syndicate => target == SyndicateAccessory ? TeamRelation.Friend : TeamRelation.Hostile,
            SyndicateAccessory => target == Syndicate ? TeamRelation.Friend : TeamRelation.Neutral,
            SecurityGuard or RogueKonoko when target is Syndicate => TeamRelation.Hostile,
            SecurityGuard when target is RogueKonoko => TeamRelation.Hostile,
            RogueKonoko when target is TCTF => TeamRelation.Hostile,
            _ => TeamRelation.Neutral,
        };
    }

    public static bool Hostile(int team, int target) => Of(team, target) == TeamRelation.Hostile;

    public static bool Friendly(int team, int target) => Of(team, target) == TeamRelation.Friend;

    /// <summary>A team's number by its script name (case-insensitive), or null.</summary>
    public static int? Parse(string name)
    {
        for (int i = 0; i < Names.Count; i++)
            if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
        return null;
    }

    /// <summary>The script name of a team number (the number itself when it is not one of Oni's eight).</summary>
    public static string Name(int team) => (uint)team < (uint)Names.Count ? Names[team] : team.ToString();
}
