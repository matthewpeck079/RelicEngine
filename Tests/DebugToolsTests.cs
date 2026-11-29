using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class DebugToolsTests
{
    [Fact]
    public void The_event_log_records_the_players_state_changes_and_damage()
    {
        long from = EventLog.Total;
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 1, 0));
        t.Until(PlayerState.Grounded);
        TestWorld.Press(GameActions.Jump);
        t.Frame();
        t.Until(PlayerState.Grounded, 300);
        t.Player.TakeDamage(10f);
        var events = EventLog.Since(from).Where(e => e.Source == t.Player.Name).ToList();
        Assert.Contains(events, e => e.Kind == "respawned");
        Assert.Contains(events, e => e.Kind == "state" && e.Detail.StartsWith("Airborne -> Grounded"));
        Assert.Contains(events, e => e.Kind == "state" && e.Detail.StartsWith("Grounded -> Airborne"));
        Assert.Contains(events, e => e.Kind == "hurt" && e.Detail.Contains("health 90"));
    }

    [Fact]
    public void Since_returns_only_newer_events()
    {
        EventLog.Add("a", "one");
        long mark = EventLog.Total;
        EventLog.Add("b", "two");
        EventLog.Add("c", "three");
        Assert.Equal(new[] { "two", "three" }, EventLog.Since(mark).Select(e => e.Kind));
    }

    [Fact]
    public void Debug_drawing_does_nothing_while_off()
    {
        DebugDraw.On = false;
        // No window here: anything that tried to draw would fail. Off, these must just return.
        DebugDraw.Line(Vector3.Zero, Vector3.One, DebugDraw.Good);
        DebugDraw.Ray(Vector3.Zero, Vector3.UnitX, 5f, true, 2f);
        DebugDraw.Box(new Aabb(Vector3.Zero, Vector3.One), DebugDraw.Bad);
        DebugDraw.Text(Vector3.Zero, "hello", DebugDraw.Info);
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 0.05f, 0));
        t.Frames(30);   // the player's own debug drawing is skipped too
    }
}
