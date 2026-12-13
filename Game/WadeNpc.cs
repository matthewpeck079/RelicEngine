using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Wade, Rook's older partner, in the prologue (the Roblox game's PrologueWade). He plays the mocap idle and walk on the
/// full skeleton (his own model, "wade_full", when there is one; until then the explorer's) and walks straight lines at
/// an unhurried pace between the level's markers:
///   * waits by the truck (Pro_WadeTruck) while the intro plays;
///   * when you reach the gate (Pro_WadeGate) he walks up to the chained front door (Pro_WadeDoor);
///   * when you reach the crates by the shed (Pro_WadeBelow) he goes round below the east window;
///   * back to the truck whenever you're at the chapter's start again.
/// Nothing collides with him. The story director adds him to a level that has the Pro_WadeTruck marker.
/// </summary>
public sealed class WadeNpc : Entity
{
    const float Stud = 0.36f;   // the level converter's scale (port-levels: relic = (studs - origin) * 0.36)
    const float WalkSpeed = 3.4f * Stud;   // an unhurried older man

    readonly Dictionary<string, MarkerData> markers;
    readonly Player player;
    readonly PhysicsWorld world;
    readonly Func<bool> busy;   // a cutscene is placing the hero: he doesn't react to that
    FullBody? body;
    bool bodyTried;

    Vector3 feet, prevFeet;
    float yaw, speed, animDt;
    readonly Queue<string> path = new();
    int stage;

    public static WadeNpc? For(LevelData level, Player player, PhysicsWorld world, Func<bool> busy)
        => level.Markers.Any(m => m.Name == "Pro_WadeTruck") ? new WadeNpc(level, player, world, busy) : null;

    WadeNpc(LevelData level, Player player, PhysicsWorld world, Func<bool> busy)
    {
        markers = level.Markers.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.First());
        this.player = player;
        this.world = world;
        this.busy = busy;
        Reset();
    }

    /// <summary>Scenarios: which stage he's at (0 truck, 1 front door, 2 below the window) and where he is.</summary>
    public int Stage => stage;
    public Vector3 Position => feet;

    Vector3 Ground(string name)
    {
        var at = LevelLoader.ToVector3(markers[name].Position);
        if (world.Raycast(at + new Vector3(0f, 0.5f, 0f), -Vector3.UnitY, 3f, out float d, out _, c => c.Solid)) at.Y += 0.5f - d;
        return at;
    }

    void StandAt(string name)
    {
        feet = prevFeet = Ground(name);
        var look = LevelLoader.ToVector3(markers[name].Look);
        if (look.X * look.X + look.Z * look.Z > 1e-6f) yaw = MathF.Atan2(look.X, look.Z);
    }

    void Reset()
    {
        path.Clear();
        stage = 0;
        StandAt("Pro_WadeTruck");
    }

    void WalkTo(params string[] names)
    {
        path.Clear();
        foreach (var n in names) if (markers.ContainsKey(n)) path.Enqueue(n);
        EventLog.Add("Wade", "walks to", string.Join(", ", names));
    }

    bool PlayerNear(string name, float radiusStuds)
    {
        if (!markers.ContainsKey(name) || busy() || player.IsDead) return false;
        var at = LevelLoader.ToVector3(markers[name].Position);
        var d = player.Position - at;
        return new Vector2(d.X, d.Z).Length() < radiusStuds * Stud && MathF.Abs(d.Y) < 30f * Stud;
    }

    public override void FixedUpdate(float dt)
    {
        animDt += dt;
        if (stage > 0 && PlayerNear("Pro_Start", 6f)) { Reset(); EventLog.Add("Wade", "back at the truck"); }
        else if (stage == 0 && PlayerNear("Pro_WadeGate", 9f)) { stage = 1; WalkTo("Pro_WadeGate", "Pro_WadeDoor"); }
        else if (stage <= 1 && PlayerNear("Pro_WadeBelow", 16f)) { stage = 2; WalkTo("Pro_WadeBelow"); }

        prevFeet = feet;
        speed = 0f;
        if (path.Count == 0) return;
        var target = Ground(path.Peek());
        var to = new Vector3(target.X - feet.X, 0f, target.Z - feet.Z);
        float left = to.Length();
        if (left < 0.3f * Stud)
        {
            string reached = path.Dequeue();
            if (path.Count == 0) StandAt(reached);   // the last one: stand on it, facing its look
            return;
        }
        float step = MathF.Min(left, WalkSpeed * dt);
        feet += to / left * step;
        feet.Y = target.Y;
        yaw = MathF.Atan2(to.X, to.Z);
        speed = WalkSpeed;
    }

    public override void Draw3D(float alpha)
    {
        if (!bodyTried) { bodyTried = true; body = FullBody.For("wade_full") ?? FullBody.For("explorer_full"); }
        if (body == null) return;
        body.DrawClip(Vector3.Lerp(prevFeet, feet, alpha), yaw, null, FullBody.PlayerGait, speed, animDt, Color.White, GameSettings.CharacterRim);
        animDt = 0f;
    }

    /// <summary>The near shadow map: the same pose, time not moved on.</summary>
    public void DrawShadow(float alpha)
    {
        if (body == null) return;
        body.DrawClip(Vector3.Lerp(prevFeet, feet, alpha), yaw, null, FullBody.PlayerGait, speed, 0f, Color.White, GameSettings.CharacterRim);
    }
}
