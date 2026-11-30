using System.Numerics;
using RelicEngine.Editor;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>Every row of the pickup table (Game/PointKinds.cs) is wired in: a list on the level, an editor Kind,
/// and the editor can add, find, move, copy and delete one.</summary>
public class PointKindsTests
{
    public static IEnumerable<object[]> Kinds() => PointKinds.All.Select(k => new object[] { k.Id });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_pickup_kind_works_in_the_editor(string id)
    {
        var k = PointKinds.Find(id)!;
        Assert.True(Enum.TryParse<Kind>(k.Id, out var kind), $"Editor's Kind enum has no {k.Id}");
        var l = new LevelData();
        k.List(l).Add(new[] { 1f, 2f, 3f });
        var s = new Sel(kind, 0);

        Assert.Contains(s, LevelItems.All(l));
        Assert.True(LevelItems.Exists(l, s));
        Assert.StartsWith(k.Label, LevelItems.Name(l, s));
        LevelItems.Move(l, s, new Vector3(1, 0, 0));
        Assert.Equal(2f, k.List(l)[0][0]);
        Assert.Equal(new Sel(kind, 1), LevelItems.Duplicate(l, s, Vector3.Zero));
        LevelItems.Delete(l, s);
        Assert.Single(k.List(l));
    }
}
