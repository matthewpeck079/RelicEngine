using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// The level's real physics: its props ("dynamic" boxes: crates, drums, tanks, boulders) and the characters'
/// ragdolls (Game/Ragdoll.cs), all in one rigid-body world (Core/RigidBodies.cs) stepped here at the fixed rate, so a
/// falling body tumbles over a crate and a crate lands on a body. Props fall, tumble, stack and settle, the player
/// shoves them by walking into them and bullets knock them about; the player stands on them (each has a collision box
/// that follows it) but is never shoved by them. The editor shows props as ordinary boxes where they start.
/// </summary>
public sealed class PhysicsProps : Entity
{
    readonly RigidWorld rigid;
    readonly Player? player;
    readonly List<RigidBody> props = new();      // the level's props (ragdoll parts share the world but aren't props)
    readonly List<Collider> looks = new();       // how each is drawn: its box at the origin (the body's turn moves it)
    Vector3[] prevPos = Array.Empty<Vector3>();
    Quaternion[] prevRot = Array.Empty<Quaternion>();

    /// <summary>The shared rigid-body world (ragdolls are made in it).</summary>
    public RigidWorld World => rigid;

    /// <summary>The characters' ragdolls in the world now.</summary>
    public readonly List<Ragdoll> Ragdolls = new();

    /// <summary>For scenarios: how high the first ragdoll's pelvis is (-1: none). Down on the ground it's about 0.15.</summary>
    public float RagdollHeight => Ragdolls.Count > 0 ? Ragdolls[0].Center.Y : -1f;

    public IReadOnlyList<RigidBody> Bodies => props;
    public int Contacts => rigid.ContactCount;
    readonly List<Vector3> starts = new();

    /// <summary>How far the most-moved one is from where it started (m): scenarios check pushes and knocks with it.</summary>
    public float FarthestMoved => props.Select((b, i) => Vector3.Distance(b.Position, starts[i])).DefaultIfEmpty(0f).Max();
    /// <summary>How many are still moving (not settled and asleep).</summary>
    public int AwakeCount => props.Count(b => !b.Asleep);

    /// <summary>A ragdoll for a character, in this world, from its rig's pose.</summary>
    public Ragdoll AddRagdoll(in RigPose pose, float scale, Vector3 velocity)
    {
        var r = new Ragdoll(rigid, pose, scale, velocity);
        Ragdolls.Add(r);
        EventLog.Add(Name, "ragdoll", FormattableString.Invariant($"at {r.Center.X:0.0} {r.Center.Y:0.0} {r.Center.Z:0.0}"));
        return r;
    }

    public void RemoveRagdoll(Ragdoll r)
    {
        r.Remove();
        Ragdolls.Remove(r);
    }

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
            props.Add(body);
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
        if (prevPos.Length != props.Count) { prevPos = new Vector3[props.Count]; prevRot = new Quaternion[props.Count]; }
        for (int i = 0; i < props.Count; i++) { prevPos[i] = props[i].Position; prevRot[i] = props[i].Rotation; }
        foreach (var r in Ragdolls) r.SavePrevious();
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
        foreach (var b in props)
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
        foreach (var b in props)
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
        for (int i = 0; i < props.Count; i++)
        {
            var b = props[i];
            Vector3 pos = b.Asleep ? b.Position : Vector3.Lerp(prevPos[i], b.Position, alpha);
            Quaternion rot = b.Asleep ? b.Rotation : Quaternion.Slerp(prevRot[i], b.Rotation, alpha);
            float reach = looks[i].Bounds.Size.Length() * 0.5f + (looks[i].Style == "tree" ? 7f : 0f);
            if (!Culling.InView(camera, pos, reach, maxDistance, looks[i].Style == "rock" ? 1.8f : 1.25f)) continue;   // (margins as LevelDrawing.DrawColliders)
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
        foreach (var b in props)
            h = F(F(F(F(F(F(F(h, b.Position.X), b.Position.Y), b.Position.Z), b.Rotation.X), b.Rotation.Y), b.Rotation.Z), b.Rotation.W);
        foreach (var r in Ragdolls) h = r.Hash(h);   // none: the same hash as before ragdolls existed
        return h;
    }
}
