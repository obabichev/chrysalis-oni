using System.Text;
using OniNextgen.Formats;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class ImpactTableTests
{
    /// <summary>An EINO block (particles.md §1.6) holding <paramref name="effects"/>; sounds are numbered in order of use.</summary>
    private static byte[] Eino(string[] impacts, string[] materials, params ImpactEffect[] effects)
    {
        var particles = effects.SelectMany(e => e.Particles).ToList();
        var sounds = effects.Where(e => e.Sound is not null).Select(e => e.Sound!).ToList();
        var w = new PayloadWriter().At(8).FixedString("EINO", 4).Int32(0).Int32(2)
            .Int32(impacts.Length).Int32(materials.Length).Int32(particles.Count).Int32(sounds.Count).Int32(effects.Length).Int32(0);
        foreach (var name in impacts.Concat(materials)) w.FixedString(name, 128).Int32(0);
        foreach (var _ in impacts) w.Int16(0).Int16(0).Int32(0);
        foreach (var p in particles)
        {
            w.FixedString(p.ClassName, 64).Int32(0).Int32(p.Orientation).Int32(p.Location);
            if (p.Location == 1) w.Single(p.Offset).Int32(0);
            else if (p.Location == 4) w.Byte(p.Decal1 ? (byte)1 : (byte)0).Byte(p.Decal2 ? (byte)1 : (byte)0).Int16(0).Int32(0);
            else w.Int32(0).Int32(0);
        }
        foreach (var s in sounds) w.FixedString(s, 32).Int32(0).Int32(0).Int16(1).Int16(2).Single(100);
        int first = 0, sound = 0;
        foreach (var e in effects)
        {
            w.Int16((short)e.Impact).Int16((short)e.Material).Int16((short)e.Component).Int16((short)e.Modifier)
                .Int16((short)e.Particles.Count).Int16(0).Int32(e.Sound is null ? -1 : sound++).Int32(first);
            first += e.Particles.Count;
        }
        return w.ToArray();
    }

    private static ImpactEffectParticle P(string name, int location = 0) =>
        new(name, 3, location, location == 1 ? 0.5f : 0, location == 4, false);

    private static ImpactData Data(string[] impacts, string[] materials, ImpactEffect[] effects,
        Dictionary<string, string?> impactParents, Dictionary<string, string?> materialParents) =>
        new(Onie.Read(Eino(impacts, materials, effects), "t.raw"), impactParents, materialParents, new Dictionary<string, string>());

    [Fact]
    public void Reads_every_table_of_EINO()
    {
        var effects = new[]
        {
            new ImpactEffect(1, 0, ImpactComponent.Impact, ImpactModifier.Light, "kon_r_concrete", new[] { P("w1_tap_x01", 1), P("d__BULLETHOLE", 4) }),
            new ImpactEffect(0, 1, ImpactComponent.Damage, ImpactModifier.Any, null, Array.Empty<ImpactEffectParticle>()),
            new ImpactEffect(1, 1, ImpactComponent.Projectile, ImpactModifier.Heavy, "md_r_con", new[] { P("hitfle_e01", 5) }),
        };

        var table = Onie.Read(Eino(new[] { "Default", "w1_tap" }, new[] { "Default", "Metal" }, effects), "t.raw");

        Assert.Equal(new[] { "Default", "w1_tap" }, table.Impacts);
        Assert.Equal(new[] { "Default", "Metal" }, table.Materials);
        Assert.Equal(3, table.Effects.Count);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(effects[i] with { Particles = table.Effects[i].Particles }, table.Effects[i]);
            Assert.Equal(effects[i].Particles, table.Effects[i].Particles);
        }
        Assert.Equal(0.5f, table.Effects[0].Particles[0].Offset);
        Assert.True(table.Effects[0].Particles[1].Decal1);

        var wrongTag = Eino(new[] { "Default" }, new[] { "Default" });
        Encoding.ASCII.GetBytes("DBMT").CopyTo(wrongTag, 0);
        Assert.Throws<OniFormatException>(() => Onie.Read(wrongTag, "t.raw"));
    }

    [Fact]
    public void Material_chain_is_walked_before_the_impact_chain()
    {
        // gun → Bullet; Metal → Hard → Default. Bullet has an exact Metal entry, gun only one on Hard.
        var data = Data(new[] { "gun", "Bullet" }, new[] { "Metal", "Hard", "Default" },
            new[]
            {
                new ImpactEffect(1, 0, ImpactComponent.Impact, ImpactModifier.Any, null, new[] { P("bullet_on_metal") }),
                new ImpactEffect(0, 1, ImpactComponent.Impact, ImpactModifier.Any, null, new[] { P("gun_on_hard") }),
                new ImpactEffect(1, 2, ImpactComponent.Damage, ImpactModifier.Any, null, new[] { P("bullet_hole") }),
                new ImpactEffect(0, 0, ImpactComponent.Projectile, ImpactModifier.Any, "sound_only", Array.Empty<ImpactEffectParticle>()),
                new ImpactEffect(1, 0, ImpactComponent.Projectile, ImpactModifier.Any, null, new[] { P("hidden_by_sound") }),
            },
            new Dictionary<string, string?> { ["gun"] = "Bullet", ["Bullet"] = null },
            new Dictionary<string, string?> { ["Metal"] = "Hard", ["Hard"] = "Default", ["Default"] = null });

        var classes = data.Particles("gun", "Metal", ImpactModifier.Light).Select(p => p.ClassName);

        // Impact: gun's own Hard entry beats Bullet's exact Metal one; Damage: only Bullet has one (on Default);
        // Projectile: gun/Metal's sound-only entry ends the walk.
        Assert.Equal(new[] { "gun_on_hard", "bullet_hole" }, classes);
        Assert.Empty(data.Particles("unknown", "Metal", ImpactModifier.Light));
    }

    [Fact]
    public void Modifier_Any_always_matches_and_others_match_exactly()
    {
        var data = Data(new[] { "gun" }, new[] { "Default" },
            new[]
            {
                new ImpactEffect(0, 0, ImpactComponent.Impact, ImpactModifier.Any, null, new[] { P("any") }),
                new ImpactEffect(0, 0, ImpactComponent.Impact, ImpactModifier.Light, null, new[] { P("light") }),
                new ImpactEffect(0, 0, ImpactComponent.Impact, ImpactModifier.Heavy, null, new[] { P("heavy") }),
                new ImpactEffect(0, 0, ImpactComponent.Damage, ImpactModifier.Medium, null, new[] { P("medium_damage") }),
            },
            new Dictionary<string, string?>(), new Dictionary<string, string?>());

        Assert.Equal(new[] { "any", "light" }, data.Particles("gun", "Default", ImpactModifier.Light).Select(p => p.ClassName));
        Assert.Equal(new[] { "any", "heavy" }, data.Particles("gun", "Default", ImpactModifier.Heavy).Select(p => p.ClassName));
        Assert.Equal(new[] { "any", "medium_damage" }, data.Particles("gun", "Default", ImpactModifier.Medium).Select(p => p.ClassName));
        Assert.Equal(new[] { "any" }, data.Particles("gun", "Default", ImpactModifier.Any).Select(p => p.ClassName));
    }

    [Fact]
    public void Unlisted_texture_is_Default()
    {
        var w = new PayloadWriter().At(8).FixedString("DBMT", 4).Int32(0).Int32(1).Int32(2)
            .FixedString("Metal", 32).FixedString("HQ_BELT", 32).FixedString("Soft", 32).FixedString("COVCRATE_4", 32);
        var table = Tmbd.Read(w.ToArray(), "t.raw");
        var data = new ImpactData(ImpactData.Empty.Table, ImpactData.Empty.ImpactParents, ImpactData.Empty.MaterialParents, table);

        Assert.Equal(2, table.Count);
        Assert.Equal("Metal", data.MaterialOf("HQ_BELT"));
        Assert.Equal("Soft", data.MaterialOf("COVCRATE_4"));
        Assert.Equal("Default", data.MaterialOf("covcrate_4"));
        Assert.Equal("Default", data.MaterialOf("NO_SUCH_TEXTURE"));
        Assert.Equal("Default", data.MaterialOf(null));
        Assert.Equal("Default", ImpactData.Empty.MaterialOf("HQ_BELT"));
    }
}
