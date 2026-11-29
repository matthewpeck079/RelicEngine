using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>Every level file in Content/Levels: it loads, it's consistent, and a save keeps everything.</summary>
public class LevelTests
{
    public static IEnumerable<object[]> Levels()
        => Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Content", "Levels"), "*.json").Select(f => new object[] { Path.GetFileName(f) });

    [Theory, MemberData(nameof(Levels))]
    public void It_loads_and_has_something_to_stand_on_at_the_start(string file)
    {
        var level = LevelLoader.Load(file);
        var world = new PhysicsWorld();
        LevelLoader.BuildPhysics(level, world);
        Assert.NotEmpty(world.Colliders);
        Vector3 spawn = LevelLoader.ToVector3(level.PlayerSpawn);
        Assert.True(world.Raycast(spawn + new Vector3(0, 1f, 0), -Vector3.UnitY, 6f, out _, out _, c => c.Solid), "nothing under the start");
        Assert.True(world.IsBoxFree(spawn + new Vector3(0, 0.05f, 0), GameSettings.PlayerRadius * 0.9f, GameSettings.PlayerHeight), "the start is inside something");
    }

    [Theory, MemberData(nameof(Levels))]
    public void Everything_it_points_at_exists(string file)
    {
        var level = LevelLoader.Load(file);
        string models = Path.Combine(AppContext.BaseDirectory, "Content", "Models");
        string levels = Path.Combine(AppContext.BaseDirectory, "Content", "Levels");
        foreach (var b in level.Boxes)
        {
            if (!string.IsNullOrEmpty(b.Model)) Assert.True(File.Exists(Path.Combine(models, b.Model + ".glb")), $"missing model {b.Model}");
            if (!string.IsNullOrWhiteSpace(b.GoToLevel)) Assert.True(File.Exists(Path.Combine(levels, b.GoToLevel)), $"missing level {b.GoToLevel}");
        }
        foreach (var d in level.Decor)
            if (d.Shape == "model" && !string.IsNullOrEmpty(d.Model)) Assert.True(File.Exists(Path.Combine(models, d.Model + ".glb")), $"missing model {d.Model}");
        if (level.RpgAmbush is { } rpg) Assert.True(File.Exists(Path.Combine(levels, rpg.NextLevel)), $"missing level {rpg.NextLevel}");
    }

    /// <summary>Recordings carry the level as text: an editor-dragged position must come back to the exact bit.</summary>
    [Fact]
    public void A_level_carried_in_a_recording_comes_back_exactly()
    {
        var level = new LevelData();
        level.Boxes.Add(new BoxData { Position = new[] { 1.2345678f, -0.1f / 3f, 1e-7f }, Size = new[] { 0.3333333f, 2.7182817f, 9.999999f } });
        level.PlayerSpawn = new[] { 3.1415927f, 0.05f, -46.001236f };
        var back = LevelLoader.FromJson(LevelLoader.RecordingJson(level));
        Assert.Equal(level.Boxes[0].Position, back.Boxes[0].Position);
        Assert.Equal(level.Boxes[0].Size, back.Boxes[0].Size);
        Assert.Equal(level.PlayerSpawn, back.PlayerSpawn);
    }

    [Theory, MemberData(nameof(Levels))]
    public void Saving_and_loading_keeps_everything(string file)
    {
        var level = LevelLoader.Load(file);
        string once = LevelLoader.ToJson(level);
        string twice = LevelLoader.ToJson(LevelLoader.FromJson(once));
        Assert.Equal(once, twice);
    }
}
