using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using R = OniNextgen.Simulation.TeamRelation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Teams (scripted-characters.md §11): Oni's friend-or-foe table, melee between friends, shots, the stand-in brain's targets.</summary>
public class TeamTests
{
    /// <summary>The table, row = the team that looks, column = the target (Konoko, TCTF, Syndicate, Neutral, SecurityGuard, RogueKonoko, Switzerland, SyndicateAccessory).</summary>
    private static readonly R[,] Table =
    {
        { R.Friend, R.Friend, R.Hostile, R.Neutral, R.Neutral, R.Neutral, R.Friend, R.Neutral },     // Konoko
        { R.Friend, R.Friend, R.Hostile, R.Neutral, R.Neutral, R.Hostile, R.Friend, R.Neutral },     // TCTF
        { R.Hostile, R.Hostile, R.Friend, R.Hostile, R.Hostile, R.Hostile, R.Friend, R.Friend },     // Syndicate
        { R.Neutral, R.Neutral, R.Neutral, R.Friend, R.Neutral, R.Neutral, R.Friend, R.Neutral },    // Neutral
        { R.Neutral, R.Neutral, R.Hostile, R.Neutral, R.Friend, R.Hostile, R.Friend, R.Neutral },    // SecurityGuard
        { R.Neutral, R.Hostile, R.Hostile, R.Neutral, R.Neutral, R.Friend, R.Friend, R.Neutral },    // RogueKonoko
        { R.Friend, R.Friend, R.Friend, R.Friend, R.Friend, R.Friend, R.Friend, R.Friend },          // Switzerland
        { R.Neutral, R.Neutral, R.Friend, R.Neutral, R.Neutral, R.Neutral, R.Friend, R.Friend },     // SyndicateAccessory
    };

    [Fact]
    public void The_friend_or_foe_table_is_Onis_and_not_symmetric()
    {
        for (int team = 0; team < 8; team++)
        for (int target = 0; target < 8; target++)
            Assert.True(Table[team, target] == Teams.Of(team, target), $"{Teams.Name(team)} → {Teams.Name(target)}");
        Assert.True(Teams.Hostile(Teams.Syndicate, Teams.Neutral));
        Assert.Equal(R.Neutral, Teams.Of(Teams.Neutral, Teams.Syndicate));
        Assert.True(Teams.Friendly(Teams.Switzerland, Teams.Syndicate) && Teams.Friendly(Teams.Konoko, Teams.Switzerland));
        Assert.Equal(R.Neutral, Teams.Of(9, Teams.Konoko));   // a number outside Oni's eight
    }

    [Fact]
    public void Team_names_parse_case_insensitively()
    {
        Assert.Equal(new int?[] { 0, 1, 2, 3, 4, 5, 6, 7, null },
            new[] { "Konoko", "tctf", "Syndicate", "neutral", "SecurityGuard", "RogueKonoko", "Switzerland", "SyndicateAccessory", "Ninja" }
                .Select(Teams.Parse));
        Assert.Equal(("Syndicate", "12"), (Teams.Name(2), Teams.Name(12)));
    }

    [Fact]
    public void Konokos_punch_does_not_land_on_a_TCTF_friend_but_does_on_a_neutral_and_the_team_can_change()
    {
        var (d, konoko, cop) = CombatDriver.Duel(12);
        cop.Team = Teams.TCTF;
        d.Press(konoko, punch: true).Run(30);
        Assert.Empty(d.World.Hits);
        Assert.Equal(200, cop.Health);

        cop.Team = Teams.Neutral;   // chr_changeteam: at once
        d.Run(30).Press(konoko, punch: true).Run(30);
        Assert.Equal(196, cop.Health);
    }

    [Fact]
    public void Her_blow_lands_on_an_armed_Switzerland_character_but_an_AIs_does_not_and_nor_on_an_invincible_or_unarmed_one()
    {
        var (d, konoko, bomber) = CombatDriver.Duel(12);
        bomber.Team = Teams.Switzerland;
        bomber.Arm(new Weapon(WeaponClasses.Pistol(), 3));
        d.Press(konoko, punch: true).Run(30);
        Assert.Empty(d.World.Hits);   // not the player: the friend rule

        konoko.Brain = new PlayerBrain();
        bomber.Invincible = true;
        konoko.Controller.TryStart(OniNextgen.Formats.Templates.AnimationType.Punch, OniNextgen.Formats.Templates.AnimationState.Standing, force: true);
        d.Run(40);
        Assert.Empty(d.World.Hits);   // a protected one: the friend rule

        bomber.Invincible = false;
        konoko.Controller.TryStart(OniNextgen.Formats.Templates.AnimationType.Punch, OniNextgen.Formats.Templates.AnimationState.Standing, force: true);
        d.Run(40);
        Assert.Equal(196, bomber.Health);

        bomber.Team = Teams.Konoko;
        konoko.Controller.TryStart(OniNextgen.Formats.Templates.AnimationType.Punch, OniNextgen.Formats.Templates.AnimationState.Standing, force: true);
        d.Run(40);
        Assert.Equal(196, bomber.Health);   // a real friend's still does not land

        var unarmed = CombatDriver.Duel(12);
        unarmed.Item2.Brain = new PlayerBrain();
        unarmed.Item3.Team = Teams.Switzerland;
        unarmed.Item2.Controller.TryStart(OniNextgen.Formats.Templates.AnimationType.Punch, OniNextgen.Formats.Templates.AnimationState.Standing, force: true);
        unarmed.Item1.Run(40);
        Assert.Empty(unarmed.Item1.World.Hits);   // a story person: the friend rule
    }

    [Fact]
    public void A_shot_hits_a_friend()
    {
        var bolt = New("bolt").Life(30).Flags(ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner)
            .On(E.Update, A.MoveLine)
            .On(E.HitCharacter, A.DamageChar, F(9), F(0), F(0), I((int)ParticleDamageType.Normal), I(1))
            .On(E.HitCharacter, A.Chop)
            .Build();
        var d = new CombatDriver(null, null, Library(bolt));
        var konoko = d.Add(Vector3.Zero, 0);
        var cop = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.TCTF, health: 100);
        d.World.Spawn("bolt", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 15), owner: konoko);
        d.RunUntil(() => cop.LastShot is not null, 30);
        Assert.Equal(91, cop.Health);
    }

    [Fact]
    public void The_stand_in_brain_fights_the_nearest_hostile_never_a_friend_or_a_neutral()
    {
        var d = new CombatDriver();
        var thug = d.World.Spawn(CombatDriver.Konoko, Vector3.Zero, 0, new SparringBrain(new SparringSettings { Passive = true }), Teams.Syndicate);
        d.Add(new Vector3(0, 0, 20), MathF.PI, team: Teams.Syndicate);          // a friend, nearest
        d.Add(new Vector3(0, 0, -30), 0, team: Teams.SyndicateAccessory);     // a friend
        var civilian = d.Add(new Vector3(40, 0, 0), 0, team: Teams.Neutral);  // Syndicate → Neutral is hostile
        var konoko = d.Add(new Vector3(0, 0, 60), MathF.PI);
        d.Run(1);
        Assert.Same(civilian, thug.Target);

        civilian.Team = Teams.Switzerland;
        d.Run(1);
        Assert.Same(konoko, thug.Target);

        // A neutral's brain fights nobody: Neutral → Syndicate is neutral.
        var bystander = d.World.Spawn(CombatDriver.Konoko, new Vector3(-40, 0, 0), 0, new SparringBrain(), Teams.Neutral);
        d.Run(5);
        Assert.Null(bystander.Target);
    }
}
