using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// The level's real physics objects ("dynamic" boxes: crates, drums, tanks, boulders): rigid bodies (Core/RigidBodies.cs)
/// that fall, tumble, stack and settle, that the player shoves by walking into them and bullets knock about. The
/// player stands on them (each has a collision box that follows it) but is never shoved by them. Made by GameScene only
/// when a level has some; the editor shows them as ordinary boxes where they start.
/// </summary>
public sealed class PhysicsProps : Entity
{
    readonly RigidWorld rigid;
    readonly Player? player;
    readonly List<Collider> looks = new();       // how each is drawn: its box at the origin (the body's turn moves it)
    Vector3[] prevPos = Array.Empty<Vector3>();
    Quaternion[] prevRot = Array.Empty<Quaternion>();

    public IReadOnlyList<RigidBody> Bodies => rigid.Bodies;
    public int Contacts => rigid.ContactCount;
    readonly List<Vector3> starts = new();

    /// <summary>How far the most-moved one is from where it started (m): scenarios check pushes and knocks with it.</summary>
    public float FarthestMoved => rigid.Bodies.Select((b, i) => Vector3.Distance(b.Position, starts[i])).DefaultIfEmpty(0f).Max();
    /// <summary>How many are still moving (not settled and asleep).</summary>
    public int AwakeCount => rigid.Bodies.Count(b => !b.Asleep);

    public PhysicsProps(PhysicsWorld world, IEnumerable<BoxData> boxes, Player? player)
    {
        this.player = player;
        rigid = new RigidWorld(world);
        foreach (var box in boxes)
        {
            Vector3 size = LevelLoader.ToVector3(box.Size);
            bool sphere = string.Equals(box.PhysicsShape, "sphere", StringComparison.OrdinalIgnoreCase);
            float mass = box.Mass ?? MathF.Max(5f, size.X * size.Y * size.Z * GameSettings.PropDensity);
            var body = sphere ? new RigidBody(BodyShape.Sphere, new Vector3(MathF.Min(size.X, MathF.Min(size.Y, size.Z)) * 0.5f), mass)
                              : new RigidBody(BodyShape.Box, size * 0.5f, mass);
            body.Position = LevelLoader.ToVector3(box.Position);
            body.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (box.Turn ?? 0) * MathF.PI / 2f);
            body.Friction = GameSettings.PropFriction;
            body.Restitution = GameSettings.PropBounce;
            body.Data = box;
            body.Tag = box.Tag;
            body.Proxy.Tag = box.Tag;
            body.Proxy.Data = box;
            body.Proxy.SurfaceName = box.Surface ?? "";
            rigid.Add(body);
            starts.Add(body.Position);
            looks.Add(new Collider
            {
                Bounds = Aabb.FromCenter(Vector3.Zero, size),
                Color = MathUtil.ParseHexColor(box.Color, Color.Gray),
                Style = (box.Style ?? "box").ToLowerInvariant(),
                Model = box.Model ?? "",
                SurfaceName = box.Surface ?? "",
                ModelTurn = 0,                      // the body's rotation turns it
                Data = box,
            });
        }
        SavePrevious();
    }

    void SavePrevious()
    {
        if (prevPos.Length != rigid.Bodies.Count) { prevPos = new Vector3[rigid.Bodies.Count]; prevRot = new Quaternion[rigid.Bodies.Count]; }
        for (int i = 0; i < rigid.Bodies.Count; i++) { prevPos[i] = rigid.Bodies[i].Position; prevRot[i] = rigid.Bodies[i].Rotation; }
    }

    public override void FixedUpdate(float dt)
    {
        SavePrevious();
        rigid.Gravity = new Vector3(0f, GameSettings.Gravity, 0f);
        rigid.Obstacles.Clear();
        if (player != null && !player.IsDead)
        {
            var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
            rigid.Obstacles.Add((body, player.Velocity));   // things land on the player and stop; the player is never shoved
            Push(body, dt);
        }
        rigid.Step(dt);
        foreach (var b in rigid.Bodies)
            if (b.Position.Y < GameSettings.KillPlaneY && !b.Asleep)
            {
                b.Velocity = Vector3.Zero; b.AngularVelocity = Vector3.Zero; b.Asleep = true;   // fell out of the world: stays put, unseen
                EventLog.Add(Name, "fell out", b.Tag);
            }
    }

    /// <summary>Walking into one shoves it the way you're walking: a limited force, so a light crate slides along,
    /// a heavy one barely budges, and a tall one pushed high up tips over.</summary>
    void Push(Aabb playerBox, float dt)
    {
        if (player!.State != PlayerState.Grounded) return;
        Vector3 wish = player.Wish with { Y = 0f };
        float amount = wish.Length();
        if (amount < 0.2f) return;
        Vector3 dir = wish / amount;
        Vector3 ahead = dir * 0.12f;
        var reach = new Aabb(playerBox.Min + Vector3.Min(ahead, Vector3.Zero) + new Vector3(0f, 0.15f, 0f),
                             playerBox.Max + Vector3.Max(ahead, Vector3.Zero));
        foreach (var b in rigid.Bodies)
        {
            Aabb box = b.Proxy.Bounds;
            if (!box.Intersects(reach) || box.Max.Y <= player.Position.Y + 0.25f) continue;   // not what you're standing on
            float along = Vector3.Dot(b.Velocity, dir);
            float want = GameSettings.PushSpeed * amount - along;
            if (want <= 0f) continue;
            float impulse = MathF.Min(want * b.Mass, GameSettings.PushForce * dt);
            // Where your hands meet it: on its near side, at chest height (or its top, if it's lower than that).
            float y = Math.Clamp(player.Position.Y + 1.1f, box.Min.Y + 0.05f, box.Max.Y - 0.05f);
            Vector3 at = new(Math.Clamp(player.Position.X, box.Min.X, box.Max.X), y, Math.Clamp(player.Position.Z, box.Min.Z, box.Max.Z));
            bool wasResting = b.Asleep;
            b.ApplyImpulse(dir * impulse, at);
            if (wasResting) EventLog.Add(Name, "pushed", b.Tag);
        }
    }

    /// <summary>A bullet hit one: a knock at the hit point (spins it if off-centre).</summary>
    public static void Shot(RigidBody b, Vector3 direction, Vector3 at)
    {
        b.ApplyImpulse(direction * GameSettings.ShotImpulse, at);
    }

    public override void Draw3D(float alpha)
    {
        // (Drawn from DrawWorld3D with the level, and from the shadow pass; see Draw.)
    }

    /// <summary>Every body, where it is between the last two steps, with its full rotation.</summary>
    public void Draw(float alpha, WorldLighting? lighting, Camera3D camera, float maxDistance)
    {
        for (int i = 0; i < rigid.Bodies.Count; i++)
        {
            var b = rigid.Bodies[i];
            Vector3 pos = b.Asleep ? b.Position : Vector3.Lerp(prevPos[i], b.Position, alpha);
            Quaternion rot = b.Asleep ? b.Rotation : Quaternion.Slerp(prevRot[i], b.Rotation, alpha);
            float reach = looks[i].Bounds.Size.Length() * 0.5f + (looks[i].Style == "tree" ? 7f : 0f);
            if (!Culling.InView(camera, pos, reach, maxDistance)) continue;
            Rlgl.DrawRenderBatchActive();
            Rlgl.PushMatrix();
            Rlgl.Translatef(pos.X, pos.Y, pos.Z);
            float angle = 2f * MathF.Acos(Math.Clamp(rot.W, -1f, 1f));
            float s = MathF.Sqrt(MathF.Max(1f - rot.W * rot.W, 0f));
            if (s > 1e-4f) Rlgl.Rotatef(angle * 180f / MathF.PI, rot.X / s, rot.Y / s, rot.Z / s);
            LevelDrawing.DrawCollider(looks[i], lighting);
            Rlgl.DrawRenderBatchActive();
            Rlgl.PopMatrix();
        }
    }

    /// <summary>For the recordings' state checks: where every body is and how it's turned.</summary>
    public uint Hash(uint h)
    {
        static uint F(uint h, float v) => (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 16777619u;
        foreach (var b in rigid.Bodies)
            h = F(F(F(F(F(F(F(h, b.Position.X), b.Position.Y), b.Position.Z), b.Rotation.X), b.Rotation.Y), b.Rotation.Z), b.Rotation.W);
        return h;
    }
}
