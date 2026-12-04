using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Editor;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class MapToolTests
{
    // A 1 m box whose edge falls between two squares' middles: a player can stand on its rim (the body is held up
    // while any of it is over the top), so the square just past the edge must get a place to stand at the top.
    [Fact]
    public void The_map_counts_standing_on_the_rim_of_a_box()
    {
        var world = new PhysicsWorld();
        world.Add(new Collider { Bounds = new Aabb(new Vector3(-10, -1, -10), new Vector3(10, 0, 10)) });            // ground
        world.Add(new Collider { Bounds = new Aabb(new Vector3(0, 0, 0), new Vector3(2.1f, 1f, 2f)) });             // rim at x 2.1
        var g = MapTool.Surfaces(new LevelData(), world, (-5f, -5f, 5f, 5f), 0.5f);

        // the square centred at x 2.25, z 1.25: its middle is 0.15 m past the edge, within a body's width
        Assert.NotNull(g.NodeAt(new Vector3(2.25f, 1f, 1.25f)));
        // ...but not 0.65 m past it (x 2.75): too far out to be held up
        Assert.Null(g.NodeAt(new Vector3(2.75f, 1f, 1.25f), below: 0.1f, above: 0.1f));
        // the ground right against the box isn't (the body would be inside the box); a square further out is
        Assert.Null(g.NodeAt(new Vector3(2.25f, 0f, 1.25f), below: 0.1f, above: 0.1f));
        Assert.NotNull(g.NodeAt(new Vector3(2.75f, 0f, 1.25f), below: 0.1f, above: 0.1f));
    }

    [Fact]
    public void A_rim_with_no_room_for_the_body_is_not_a_place_to_stand()
    {
        var world = new PhysicsWorld();
        world.Add(new Collider { Bounds = new Aabb(new Vector3(-10, -1, -10), new Vector3(10, 0, 10)) });
        world.Add(new Collider { Bounds = new Aabb(new Vector3(0, 0, 0), new Vector3(2.1f, 1f, 2f)) });
        world.Add(new Collider { Bounds = new Aabb(new Vector3(2.15f, 0, 0), new Vector3(3f, 4f, 2f)) });         // a wall right against the rim
        var g = MapTool.Surfaces(new LevelData(), world, (-5f, -5f, 5f, 5f), 0.5f);
        Assert.Null(g.NodeAt(new Vector3(2.25f, 1f, 1.25f), below: 0.1f, above: 0.1f));
    }

    // A 6 m block nobody can jump or grab onto: only the ladder up its face (a drawn-only box) gets you on top.
    // And a 2.5 m block with no climbable edge of its own but a climbable hold flush with its top (the Roblox port's
    // "shiny ledge"): hang from the hold, pull up onto the top.
    static bool Reached(LevelData level, Vector3 at)
    {
        var world = new PhysicsWorld();
        LevelLoader.BuildPhysics(level, world);
        var g = MapTool.Analyse(level, world, (-12f, -12f, 12f, 12f), out _);
        var n = g.NodeAt(at, below: 0.1f, above: 0.1f);
        return n is int i && g.Reach[i] is not (MapTool.How.None or MapTool.How.High);
    }

    static LevelData Yard(params BoxData[] extra)
    {
        var level = new LevelData { PlayerSpawn = new[] { 0f, 0f, 6f } };
        level.Boxes.Add(new BoxData { Position = new[] { 0f, -0.5f, 0f }, Size = new[] { 24f, 1f, 24f } });
        level.Boxes.AddRange(extra);
        return level;
    }

    [Fact]
    public void A_ladder_takes_the_map_to_the_top_of_what_it_climbs()
    {
        var block = new BoxData { Position = new[] { 0f, 3f, -4f }, Size = new[] { 4f, 6f, 4f } };
        var ladder = new BoxData { Position = new[] { 0f, 3f, -1.94f }, Size = new[] { 0.6f, 6f, 0.12f }, Style = "ladder", Solid = false };
        Assert.False(Reached(Yard(block), new Vector3(0f, 6f, -4f)));
        Assert.True(Reached(Yard(block, ladder), new Vector3(0f, 6f, -4f)));
    }

    [Fact]
    public void A_hold_flush_with_a_top_makes_that_top_grabbable()
    {
        var block = new BoxData { Position = new[] { 0f, 1.25f, -4f }, Size = new[] { 4f, 2.5f, 4f } };
        var hold = new BoxData { Position = new[] { 0f, 2.41f, -1.93f }, Size = new[] { 4f, 0.18f, 0.14f }, Climbable = true, Hidden = true };
        Assert.False(Reached(Yard(block), new Vector3(0f, 2.5f, -4f)));
        Assert.True(Reached(Yard(block, hold), new Vector3(0f, 2.5f, -4f)));
    }

    // A 6 m wall with broken stones up its face (the Prologue's stones, 1.1 m apart, the last flush with the top): the
    // chain takes the map from the foot to the top; with a stone missing (a 2.2 m gap, past a leap up) it doesn't.
    [Fact]
    public void A_chain_of_holds_takes_the_map_to_the_top()
    {
        var block = new BoxData { Position = new[] { 0f, 3f, -4f }, Size = new[] { 4f, 6f, 4f } };
        BoxData Stone(float top) => new() { Position = new[] { 0f, top - 0.09f, -1.835f }, Size = new[] { 0.62f, 0.18f, 0.33f }, Climbable = true };
        float[] tops = { 2.2f, 3.3f, 4.4f, 5.0f, 6.0f };
        var all = tops.Select(Stone).Prepend(block).ToArray();
        var gap = tops.Where(t => t != 3.3f && t != 4.4f).Select(Stone).Prepend(block).ToArray();
        Assert.True(Reached(Yard(all), new Vector3(0f, 6f, -4f)));
        Assert.False(Reached(Yard(gap), new Vector3(0f, 6f, -4f)));
    }
}
