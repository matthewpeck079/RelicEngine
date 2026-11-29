using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;

// The game keeps some state in statics (input, the clock, the recorder), so tests run one at a time.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace RelicEngine.Tests;

/// <summary>A player in a tiny world, stepped exactly like the engine steps it, with no window.</summary>
sealed class TestWorld
{
    public readonly PhysicsWorld World = new();
    public readonly ThirdPersonCamera Camera = new(60f);   // yaw 0: "forward" is -Z
    public Player Player = null!;
    public static float Step => GameSettings.FixedTimestep;

    public TestWorld Floor(float y = 0f, float size = 400f)
    {
        World.Add(new Collider { Bounds = new Aabb(new Vector3(-size / 2, y - 1f, -size / 2), new Vector3(size / 2, y, size / 2)) });
        return this;
    }

    public TestWorld Box(Vector3 min, Vector3 max, bool climbable = false)
    {
        World.Add(new Collider { Bounds = new Aabb(min, max), Climbable = climbable });
        return this;
    }

    public TestWorld Spawn(Vector3 feet)
    {
        Input.Headless = true;
        Input.FakeDown.Clear();
        Input.BeginFrame();
        Player = new Player(World, Camera, feet, 0f);
        return this;
    }

    /// <summary>One 1/60 s frame: input, Update, then two physics steps, like EngineApp.</summary>
    public void Frame()
    {
        Input.BeginFrame();
        Player.Update(Step * 2);
        Player.FixedUpdate(Step);
        Player.FixedUpdate(Step);
    }

    public void Frames(int n) { for (int i = 0; i < n; i++) Frame(); }

    /// <summary>Run frames until the player is in this state (or give up after `max`).</summary>
    public int Until(PlayerState state, int max = 600)
    {
        for (int i = 0; i < max; i++) { if (Player.State == state) return i; Frame(); }
        return -1;
    }

    public void Hold(params string[] actions) { Input.FakeDown.Clear(); foreach (var a in actions) Input.FakeDown.Add(a); }
    public static void Press(string action) => Input.FakePress(action);
}
