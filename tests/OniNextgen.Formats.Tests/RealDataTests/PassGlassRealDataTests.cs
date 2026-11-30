using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// R-PassGlass on the real data, both sets (level-objects.md §6): a character whose body a scripted motion carries
/// through an intact pane breaks it. Level 18's intro drops Konoko through the skylight of Griffin's office
/// (<c>chr_envanim 0 IntroKonBox01</c>, <c>KONOKOlev18_IntroFall01</c>; play-through 6: "the glass doesn't break").
/// </summary>
public class PassGlassRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_18s_intro_fall_breaks_the_skylight_as_she_goes_through_it()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 18, Armory.Load(data));
            // A flat floor at the office, and every pane solid as in the game (she stands on the roof's glass before the
            // fall; a broken pane lets her through).
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            foreach (var key in level.Level.Pieces.Glass)
            {
                var faces = level.Level.ShotCollision.Pieces[key].Faces.Select(f => f / OniSpace.Scale).ToArray();
                var min = faces.Aggregate(Vector3.Min) - new Vector3(0.25f);
                var max = faces.Aggregate(Vector3.Max) + new Vector3(0.25f);
                collision.AddPiece(key, new Box(min, max, "glass", SeeThrough: true));
            }
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = true });
            world.Start();
            var konoko = world.Player!;
            // The skylight pane right above the spot she lands on (HQ_DOUBLED_GLASS, y 817).
            var skylight = world.Pieces.Pieces.Glass.Single(g => world.Scenery.PaneCenter(g) is { } c
                && MathF.Abs(c.Y - 817) < 1 && MathF.Abs(c.X - 229.9f) < 1 && MathF.Abs(c.Z + 338.7f) < 1);
            float paneY = world.Scenery.PaneCenter(skylight)!.Value.Y;
            int broke = -1, crossed = -1, shards = 0;
            for (int t = 0; t < 2600 && crossed < 0; t++)
            {
                float before = konoko.Position.Y + PassGlass.BodyHeight;
                world.Step();
                float now = konoko.Position.Y + PassGlass.BodyHeight;
                if (broke < 0 && world.Scenery.IsBroken(skylight))
                {
                    broke = world.Tick;
                    shards = world.Combat.Particles.Particles.Count(p => p.Alive && p.Class.Name == Scenery.GlassShardClass);
                }
                if (before >= paneY && now < paneY && before - now < 30) crossed = world.Tick;
            }
            output.WriteLine($"{set}: she crossed the skylight on {crossed}, it broke on {broke} with {shards} shards; " +
                             $"{world.Pieces.Pieces.Glass.Count(world.Scenery.IsBroken)} panes broken");
            Assert.True(crossed > 0, $"{set}: she never crossed the skylight");
            Assert.Equal(crossed, broke);
            Assert.True(shards > 0);
            Assert.Equal(1, world.Pieces.Pieces.Glass.Count(world.Scenery.IsBroken));
            Assert.Equal(0, world.Log.Errors);
        }
    }
}
