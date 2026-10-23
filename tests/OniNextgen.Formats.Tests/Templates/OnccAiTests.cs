using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class OnccAiTests
{
    private static readonly OnccAi Sample = new(OnccAiFlags.NoStartleAnim | OnccAiFlags.ShootDodge | OnccAiFlags.NotUsed,
        1.5f, 15, 0.75f, 0.85f, 91, 241, 181, 41, 31, 42, 14, -1,
        new OnccVocalisations(new[] { 100, 90, 80, 70, 60, 0, 50, 40, 30, 20 },
            new[] { "taunt_a", "alert_b", "startle_c", "check_d", "pursue_e", "", "punch_f", "kick_g", "s3", "s4_with_31_characters_padded_xx" }),
        new OnccVision(250, 150, 0.766044438f, 0.57357645f, 0.258819f, 0.1736482f, -0.42261824f),
        181, 901, 3601, 3602, 18001, 36001, 1.25f);

    private static InstanceRef Instance(byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCguard", payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Reads_every_ai_field_at_its_offset()
    {
        var ai = Oncc.ReadAi(Instance(AiPayloads.OnccAi(Sample)));

        Assert.Equal((Sample.Flags, 1.5f, 15, 0.75f, 0.85f), (ai.Flags, ai.RotationSpeed, ai.DodgeReactFrames, ai.DodgeTimeScale, ai.DodgeWeightScale));
        Assert.Equal((91, 241, 181, 41, 31, 42), (ai.DeadMakeSureDelay, ai.InvestigateBodyDelay, ai.LostContactDelay,
            ai.DeadTauntChance, ai.GoForGunChance, ai.RunPickupChance));
        Assert.Equal((14, -1), (ai.DefaultCombatId, ai.DefaultMeleeId));
        Assert.Equal(Sample.Vision, ai.Vision);
        Assert.Equal((181, 901, 3601), (ai.ContactDefiniteTicks, ai.ContactStrongTicks, ai.ContactWeakTicks));
        Assert.Equal((3602, 18001, 36001), (ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks));
        Assert.Equal(1.25f, ai.EarshotRadius);
        Assert.Equal(Sample.Vocalisations.Chances, ai.Vocalisations.Chances);
        Assert.Equal(Sample.Vocalisations.Lines, ai.Vocalisations.Lines);
    }

    [Fact]
    public void Vocalisations_keep_their_order_and_empty_lines()
    {
        var v = Oncc.ReadAi(Instance(AiPayloads.OnccAi(Sample))).Vocalisations;

        Assert.Equal(10, v.Lines.Count);
        Assert.Equal(("startle_c", 80), (v.Line(AiVocalisation.Startle), v.Chance(AiVocalisation.Startle)));
        Assert.Equal(("pursue_e", 60), (v.Line(AiVocalisation.Pursue), v.Chance(AiVocalisation.Pursue)));
        Assert.Equal(("", 0), (v.Line(AiVocalisation.Cower), v.Chance(AiVocalisation.Cower)));
        Assert.Equal(("s4_with_31_characters_padded_xx", 20), (v.Line(AiVocalisation.Super4), v.Chance(AiVocalisation.Super4)));
        Assert.All(OnccVocalisations.None.Lines, l => Assert.Equal("", l));
        Assert.All(OnccVocalisations.None.Chances, c => Assert.Equal(0, c));
    }

    [Fact]
    public void Short_instance_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => Oncc.ReadAi(Instance(new byte[0x430])));

        Assert.Contains("expected at least 0xC98", ex.Message);
    }

    [Fact]
    public void Default_is_striker_easy_1_without_vocalisations()
    {
        var d = OnccAi.Default;

        Assert.Equal(new OnccVision(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f), d.Vision);
        Assert.Equal((180, 900, 3600, 3600, 18000, 36000, 1f), (d.ContactDefiniteTicks, d.ContactStrongTicks,
            d.ContactWeakTicks, d.AlertHighTicks, d.AlertMediumTicks, d.AlertLowTicks, d.EarshotRadius));
        Assert.Equal((0, 2, 240), (d.DefaultCombatId, d.DefaultMeleeId, d.InvestigateBodyDelay));
        Assert.Same(OnccVocalisations.None, d.Vocalisations);
    }
}
