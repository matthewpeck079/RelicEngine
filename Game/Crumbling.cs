using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Scripted climbing moments, Uncharted-style: things that crumble and collapse while you climb.
///
///  * Crumble "after": the ledge or block holds you, creaking, and gives way just after you leave it
///    (jump off, hop up, climb past). Chains of these make the "it's falling right behind me" climb.
///  * Crumble "hold": it starts shaking the moment you're on it and falls after CrumbleDelay seconds,
///    taking you with it if you're still hanging there (you drop and can catch a ledge below).
///  * Collapse groups: everything with the same Group falls together, top piece first, when something
///    with Collapse = that group is touched (an event zone, or a ledge you grab). A building giving way.
///
/// A falling piece leaves the physics world (so the player falls or lets go), tumbles down with dust
/// and rubble, breaks up where it lands and leaves a little rubble behind. Everything is in the level
/// data (ThingData's Crumble, CrumbleDelay, Group, Collapse), so the editor sets it all up.
/// </summary>
public sealed partial class Crumbling : Entity, IStoryDebug
{
    enum Phase { Still, Creaking, Shaking, Moving, Moved, Falling, Landed, Gone }   // Moving / Moved: a scripted event carries it somewhere and it stays solid there

    sealed class Piece
    {
        public required ThingData Thing;
        public required List<Collider> Parts;     // the box and its stone lips
        public required bool[] Solid;             // which parts are in the physics world (the rest are draw-only)
        public required bool[] WasVisible;
        public Aabb Bounds;
        public Phase Phase;
        public float Timer, ShakeFor;
        public bool Touched;
        public bool Keep, Settled, Shown;         // Shown: hidden until an event shows it (drawn here from then on)                // a scripted event's debris: it stays where it lands (on whatever it hits)
        public Vector3 Offset, Velocity, Axis = Vector3.UnitX;
        public float Angle, Spin, LandY, Scale = 1f;
        public int Seed;
        public Vector3? Push;                     // a scripted event's throw when it falls (else: away from the player)
        public Vector3 MoveFrom, MoveBy, Moved;   // a scripted move: from where, the whole way, and where it is now (all from where it was built)
        public float MoveTime;
        public bool LateSolid;                    // what an event leaves that you can stand on (a debris slope's terraces): out of the world till it shows, never drawn
        public float Burnt;                       // thrown by a blast and scorched: 0..1, its model drawn that much darker
        public Func<float, float> MoveEase = t => t * t;
    }

    sealed class Bit
    {
        public Vector3 Pos, Vel;
        public float Size, Life, Age;
        public Color Color;
        public bool Dust, Resting;
        public bool Glow;                         // fire and embers: drawn bright (additive)
        public bool Ambient;                      // the wreck's lingering smoke and embers (Smoulder): never dust in the air, never haze
        public float Lift = -0.4f;                // a puff's rise (smoke: up; dust: settles)
        public byte Alpha = 110;
        // Rubble (Rubble.cs): what it is, which of its variants, and its tumble; rolled from Clock.Cosmetic the first
        // time it moves (never the shared rng: that sets falls and pushes, which play depends on).
        public RubblePool.Kind? Kind;                 // null: picked then (mostly chunks, some bricks, flakes, splinters)
        public int Variant = -1;
        public Vector3 Axis;
        public float Angle, Spin;
    }

    readonly List<Piece> pieces = new();
    readonly List<Bit> bits = new();
    readonly List<Bit> haze = new();   // dust and smoke left hanging after a puff (Haze.On only; cosmetic, Clock.Cosmetic)
    readonly LevelData level;
    readonly PhysicsWorld world;
    readonly List<Collider> drawOnly;
    readonly Player player;
    readonly Func<WorldLighting?> lighting;
    readonly Dictionary<string, float> groupTimers = new();   // collapse groups going: time since set off
    readonly Random rng = new(7);
    readonly Dictionary<Collider, Piece> partOf = new();

    public Crumbling(LevelData level, PhysicsWorld world, List<Collider> drawOnly, Player player, Func<WorldLighting?> lighting)
    {
        this.level = level;
        this.world = world;
        this.drawOnly = drawOnly;
        this.player = player;
        this.lighting = lighting;
        // (Boxes only: scenery is drawn by DecorRenderer, which can't let one piece go.)
        foreach (ThingData thing in level.Boxes)
        {
            if (!thing.Crumbles) continue;
            var parts = world.Colliders.Where(c => c.Data == thing).Concat(drawOnly.Where(c => c.Data == thing)).ToList();
            if (parts.Count == 0) continue;
            var main = parts[0].Bounds;
            Vector3 mn = main.Min, mx = main.Max;
            foreach (var c in parts) { mn = Vector3.Min(mn, c.Bounds.Min); mx = Vector3.Max(mx, c.Bounds.Max); }
            pieces.Add(new Piece
            {
                Thing = thing,
                Parts = parts,
                Solid = parts.Select(c => c.InWorld).ToArray(),
                WasVisible = parts.Select(c => c.Visible).ToArray(),
                Bounds = new Aabb(mn, mx),
                Seed = pieces.Count * 7919 + 13,
            });
            foreach (var c in parts) partOf[c] = pieces[^1];
            if (thing.Group?.EndsWith(".After") == true && pieces[^1].Solid.Any(s => s)) { pieces[^1].LateSolid = true; Unsolid(pieces[^1]); }
        }
        DressHeaps();   // (Crumbling.Rubble.cs)
    }

    /// <summary>How many crumbling or collapsing pieces the level has.</summary>
    public int Count => pieces.Count;

    /// <summary>How many have fallen (or are falling) so far.</summary>
    public int Fallen => pieces.Count(p => p.Phase is Phase.Falling or Phase.Landed or Phase.Gone);

    /// <summary>Has the piece made from this level thing fallen (or started falling)?</summary>
    public bool HasFallen(ThingData thing) => pieces.Any(p => p.Thing == thing && p.Phase is Phase.Falling or Phase.Landed or Phase.Gone);

    public bool IsShaking(ThingData thing) => pieces.Any(p => p.Thing == thing && p.Phase is Phase.Shaking or Phase.Creaking);

    /// <summary>The same, by the thing's name tag (for tests and the dev menu).</summary>
    public bool HasFallen(string tag) => pieces.Any(p => p.Thing.Tag == tag && p.Phase is Phase.Falling or Phase.Landed or Phase.Gone);
    public bool IsShaking(string tag) => pieces.Any(p => p.Thing.Tag == tag && p.Phase is Phase.Shaking or Phase.Creaking);
    public int FallenInGroup(string group) => pieces.Count(p => p.Thing.Group == group && p.Phase is Phase.Falling or Phase.Landed or Phase.Gone);

    /// <summary>Sets a collapse group off: it rumbles, then falls apart piece by piece from the top.</summary>
    public void Collapse(string group)
    {
        if (string.IsNullOrWhiteSpace(group) || groupTimers.ContainsKey(group)) return;
        var members = pieces.Where(p => p.Thing.Group == group && p.Phase < Phase.Falling).ToList();
        if (members.Count == 0) return;
        groupTimers[group] = 0f;
        StoryLog.Add($"Collapse: {group} ({members.Count} pieces)");
        Juice.Shake(0.25f);
        // Top first, then down: each piece shakes until its turn comes.
        int i = 0;
        foreach (var p in members.OrderByDescending(p => p.Bounds.Max.Y).ThenBy(p => Vector3.Distance(p.Bounds.Center, player.Position)))
        {
            p.Phase = Phase.Shaking;
            p.Timer = 0f;
            p.ShakeFor = GameSettings.CollapseWarning + i++ * GameSettings.CollapseStagger;
            Hide(p);
        }
    }

    // ---------------------------------------------------------------- per frame

    public override void FixedUpdate(float dt)
    {
        UpdateHeli(dt);
        foreach (var p in pieces)
        {
            switch (p.Phase)
            {
                case Phase.Still:
                case Phase.Creaking:
                {
                    if (p.Thing.Crumble is not ("after" or "hold")) break;
                    bool on = PlayerIsOn(p);
                    if (p.Thing.Crumble == "hold" && on)
                    {
                        p.Phase = Phase.Shaking;
                        p.Timer = 0f;
                        p.ShakeFor = p.Thing.CrumbleDelay ?? GameSettings.CrumbleHoldDelay;
                        Hide(p);
                        Dust(p, 6);
                        StoryLog.Add($"Crumbling: {PieceName(p)} is giving way");
                        break;
                    }
                    if (on && !p.Touched)
                    {
                        // It holds, but creaks: a little shake and dust so the player knows it won't last.
                        p.Touched = true;
                        p.Phase = Phase.Creaking;
                        p.Timer = 0f;
                        Hide(p);
                        Dust(p, 4);
                    }
                    if (p.Touched && !on)
                    {
                        p.Phase = Phase.Shaking;
                        p.Timer = 0f;
                        p.ShakeFor = p.Thing.CrumbleDelay ?? GameSettings.CrumbleAfterDelay;
                    }
                    if (p.Phase == Phase.Creaking) p.Timer += dt;
                    break;
                }
                case Phase.Shaking:
                    p.Timer += dt;
                    if (rng.NextDouble() < dt * 10) Dust(p, 1);
                    if (p.Timer >= p.ShakeFor) Fall(p);
                    break;
                case Phase.Moving:
                    p.Timer += dt;
                    MoveTo(p, p.MoveFrom + p.MoveBy * p.MoveEase(Math.Clamp(p.Timer / MathF.Max(p.MoveTime, 0.01f), 0f, 1f)));
                    if (p.Timer >= p.MoveTime) p.Phase = Phase.Moved;
                    break;
                case Phase.Falling:
                {
                    p.Velocity.Y += GameSettings.CrumbleGravity * dt;
                    Vector3 step = p.Velocity * dt;
                    if (p.Keep && p.Velocity.Y < 0f)
                    {
                        // Thrown debris lands on whatever is under it now (not under where it started)
                        var from = new Vector3(p.Bounds.Center.X + p.Offset.X, p.Bounds.Min.Y + p.Offset.Y + 0.05f, p.Bounds.Center.Z + p.Offset.Z);
                        if (world.Raycast(from, -Vector3.UnitY, -step.Y + 0.05f, out float d, out _,
                                c => c.Solid && c.Style != LedgeLips.Style && !(partOf.TryGetValue(c, out var q) && q.Phase != Phase.Still)))
                        {   // (not on a piece that is going too)
                            p.Offset += step with { Y = 0f };
                            p.LandY = from.Y - d;
                            p.Offset.Y = p.LandY - p.Bounds.Min.Y;
                            Land(p);
                            break;
                        }
                    }
                    p.Offset += step;
                    p.Angle += p.Spin * dt;
                    if (rng.NextDouble() < dt * (p.Keep ? 3 : 14)) Dust(p, 1, falling: true);
                    if (!p.Keep && p.Bounds.Min.Y + p.Offset.Y <= p.LandY) Land(p);
                    else if (p.Bounds.Max.Y + p.Offset.Y < GameSettings.KillPlaneY) p.Phase = Phase.Gone;
                    break;
                }
                case Phase.Landed:
                    if (p.Keep) { if (!p.Settled) Settle(p); break; }
                    // Breaks up where it hit: it sinks into its own rubble and is gone.
                    p.Timer += dt;
                    p.Scale = MathF.Max(0f, 1f - p.Timer / 0.45f);
                    p.Offset.Y -= dt * 0.8f;
                    if (p.Scale <= 0f) p.Phase = Phase.Gone;
                    break;
            }
        }
        foreach (var g in groupTimers.Keys.ToList()) groupTimers[g] += dt;
        using (Profiler.Measure("physics: Crumbling knocks")) StepKnock(dt);
        using (Profiler.Measure("physics: Crumbling events")) RunEvents(dt);
        Collapse(dt);
        Smoulder(dt);
        using (Profiler.Measure("physics: Crumbling bits")) UpdateBits(dt);
    }

    /// <summary>Hanging from it (or one of its lips), climbing up it, or standing on top of it.</summary>
    bool PlayerIsOn(Piece p)
    {
        if (player.IsDead) return false;
        if (player.Ledge is Collider l && p.Parts.Contains(l) && player.State is PlayerState.Hanging or PlayerState.ClimbingUp) return true;
        if (player.OnFeature is { } f && p.Parts.Contains(f.Collider)) return true;   // on a pipe, ladder, bar or rope
        if (player.State != PlayerState.Grounded) return false;
        var feet = Aabb.FromFeet(player.Position - new Vector3(0f, 0.08f, 0f), GameSettings.PlayerRadius * 0.9f, 0.12f);
        for (int i = 0; i < p.Parts.Count; i++)
            if (p.Solid[i] && p.Parts[i].Bounds.Intersects(feet) && p.Parts[i].Bounds.Max.Y <= player.Position.Y + 0.1f) return true;
        return false;
    }

    /// <summary>The level draws it no more: this system does (so it can shake and fall).</summary>
    static void Hide(Piece p)
    {
        foreach (var c in p.Parts) c.Visible = false;
    }

    void Fall(Piece p)
    {
        // Out of the physics world: whoever stands on it falls, whoever hangs from it lets go.
        for (int i = 0; i < p.Parts.Count; i++)
        {
            if (p.Solid[i]) world.Remove(p.Parts[i]);
            else drawOnly.Remove(p.Parts[i]);
        }
        Hide(p);
        foreach (var c in p.Parts) c.Fallen = true;
        p.Phase = Phase.Falling;
        p.Timer = 0f;
        // A small push away from the player and a slow tumble.
        Vector3 away = p.Bounds.Center - player.Position;
        away.Y = 0f;
        away = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Vector3.UnitX;
        p.Velocity = p.Push ?? away * (0.6f + (float)rng.NextDouble() * 0.8f) + new Vector3(0f, 0.6f, 0f);
        if (p.Push is Vector3 push && push.LengthSquared() > 1e-4f) away = Vector3.Normalize(new Vector3(push.X, 0f, push.Z) + new Vector3(1e-3f, 0f, 0f));
        p.Axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, away) + new Vector3(0f, 0.15f, 0f));
        p.Spin = (25f + (float)rng.NextDouble() * 45f) * (rng.Next(2) == 0 ? 1 : -1);
        // Where it will hit: the highest solid thing under it.
        p.LandY = GameSettings.KillPlaneY - 50f;
        foreach (var off in new[] { Vector3.Zero, new Vector3(0.4f, 0, 0.4f), new Vector3(-0.4f, 0, -0.4f) })
        {
            var from = new Vector3(p.Bounds.Center.X + off.X * p.Bounds.Size.X, p.Bounds.Min.Y - 0.05f, p.Bounds.Center.Z + off.Z * p.Bounds.Size.Z);
            if (world.Raycast(from, -Vector3.UnitY, 200f, out float d, out _, c => c.Solid && c.Style != LedgeLips.Style))
                p.LandY = MathF.Max(p.LandY, from.Y - d);
        }
        Dust(p, p.Keep ? 1 : 10);
        Rubble(p, p.Keep ? 1 : 6, p.Bounds.Center, burst: 2f);
        float near = Vector3.Distance(player.Position, p.Bounds.Center);
        if (near < 14f && !p.Keep) Juice.Shake(Math.Clamp(0.32f - near * 0.02f, 0.06f, 0.3f));
        StoryLog.Add($"Crumbling: {PieceName(p)} fell");
    }

    void Land(Piece p)
    {
        p.Phase = Phase.Landed;
        p.Timer = 0f;
        Vector3 at = new(p.Bounds.Center.X + p.Offset.X, p.LandY + 0.2f, p.Bounds.Center.Z + p.Offset.Z);
        Rubble(p, p.Keep ? 2 : 12, at, burst: 4f);
        for (int i = 0; i < (p.Keep ? 2 : 8); i++) Dust(p, 1, at: at);
        float near = Vector3.Distance(player.Position, at);
        if (near < 18f && !p.Keep) Juice.Shake(Math.Clamp(0.4f - near * 0.02f, 0.05f, 0.35f));
    }

    /// <summary>Debris come to rest: turned to the nearest quarter (it lies on a face), its lowest point on the ground.</summary>
    static void Settle(Piece p)
    {
        p.Angle = MathF.Round(p.Angle / 90f) * 90f;
        var m = Matrix4x4.CreateFromAxisAngle(p.Axis, p.Angle * MathF.PI / 180f);
        var h = p.Bounds.Size / 2f;
        float hy = MathF.Abs(m.M12) * h.X + MathF.Abs(m.M22) * h.Y + MathF.Abs(m.M32) * h.Z;
        p.Offset.Y = p.LandY + hy - p.Bounds.Center.Y;
        p.Settled = true;
    }

    /// <summary>Hidden pieces appear where they were built (what an event leaves behind: scorch, rebar, rubble), the ones you
    /// can stand on (a debris slope) solid from then.</summary>
    void Show(List<Piece> list)
    {
        foreach (var p in list)
        {
            p.Shown = !p.LateSolid; p.Phase = Phase.Moved;   // (a solid one is only its collision: the heaps over it are what's seen)
            if (p.LateSolid) for (int i = 0; i < p.Parts.Count; i++) if (p.Solid[i] && !p.Parts[i].InWorld) world.Add(p.Parts[i]);
        }
    }

    void Unsolid(Piece p)
    {
        for (int i = 0; i < p.Parts.Count; i++) if (p.Solid[i] && p.Parts[i].InWorld) world.Remove(p.Parts[i]);
    }

    /// <summary>A puff of smoke, fire or dust (glow: drawn bright; lift: how fast it rises).</summary>
    void Puff(Vector3 at, Vector3 vel, float size, float life, Color color, float lift, byte alpha = 150, bool glow = false) =>
        bits.Add(new Bit { Pos = at, Vel = vel, Size = size, Life = life, Color = color, Dust = true, Lift = lift, Alpha = alpha, Glow = glow });

    // ---------------------------------------------------------------- dust and rubble

    Color StoneColor(Piece p) => p.Parts[0].Color.A == 0 ? new Color((byte)120, (byte)112, (byte)96, (byte)255) : p.Parts[0].Color;

    void Dust(Piece p, int n, bool falling = false, Vector3? at = null)
    {
        for (int i = 0; i < n; i++)
        {
            var b = p.Bounds;
            Vector3 pos = at ?? new Vector3(
                b.Min.X + (float)rng.NextDouble() * b.Size.X,
                falling ? b.Min.Y : b.Min.Y + (float)rng.NextDouble() * 0.3f,
                b.Min.Z + (float)rng.NextDouble() * b.Size.Z) + (at == null ? p.Offset : Vector3.Zero);
            bits.Add(new Bit
            {
                Pos = pos,
                Vel = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() * 0.6f - 0.3f, (float)rng.NextDouble() - 0.5f) * 1.2f,
                Size = 0.25f + (float)rng.NextDouble() * 0.35f,
                Life = 1.2f + (float)rng.NextDouble() * 0.8f,
                Color = new Color((byte)196, (byte)184, (byte)160, (byte)255),
                Dust = true,
            });
        }
    }

    void Rubble(Piece p, int n, Vector3 at, float burst)
    {
        Color baseColor = StoneColor(p);
        for (int i = 0; i < n; i++)
        {
            float k = 0.8f + (float)rng.NextDouble() * 0.35f;
            bits.Add(new Bit
            {
                Pos = at + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() * 0.4f, (float)rng.NextDouble() - 0.5f) * MathF.Min(2f, p.Bounds.Size.X),
                Vel = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() * 0.8f, (float)rng.NextDouble() - 0.5f) * burst,
                Size = 0.08f + (float)rng.NextDouble() * 0.22f,
                Life = 30f,
                Color = Sooted(new Color((byte)Math.Clamp(baseColor.R * k, 0, 255), (byte)Math.Clamp(baseColor.G * k, 0, 255), (byte)Math.Clamp(baseColor.B * k, 0, 255), (byte)255), at + new Vector3(i * 0.37f, 0f, i * 0.53f)),
            });
        }
        // Old rubble makes way for new.
        int rubble = bits.Count(b => !b.Dust);
        if (rubble > GameSettings.MaxDebris) bits.RemoveAll(b => !b.Dust && b.Resting && rubble-- > GameSettings.MaxDebris);
    }

    /// <summary>A new bit of rubble: its kind (if not set), variant and tumble, from the cosmetic dice. A broken wall here
    /// is plaster over brick and concrete, so most bits are chunks of its own colour, with bricks, flakes and splinters.</summary>
    static void Roll(Bit b)
    {
        var r = Clock.Cosmetic;
        if (b.Kind == null)
        {
            double k = r.NextDouble();
            b.Kind = k < 0.58 ? RubblePool.Kind.Chunk : k < 0.78 ? RubblePool.Kind.Brick : k < 0.93 ? RubblePool.Kind.Flake : RubblePool.Kind.Splinter;
            if (b.Kind == RubblePool.Kind.Brick) b.Color = Shade(RubblePool.BrickColor, 0.85f + (float)r.NextDouble() * 0.3f);
            else if (b.Kind == RubblePool.Kind.Splinter) { b.Color = Shade(RubblePool.WoodColor, 0.8f + (float)r.NextDouble() * 0.3f); b.Size *= 1.6f; }
        }
        if (b.Kind == RubblePool.Kind.Flake) b.Size *= 1.4f;   // (thin: as much plaster as a cube bit, spread wider)
        b.Variant = r.Next(64);
        b.Axis = Vector3.Normalize(new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f) + new Vector3(1e-3f, 0f, 0f));
        b.Angle = (float)r.NextDouble() * 360f;
        b.Spin = (200f + (float)r.NextDouble() * 500f) * (r.Next(2) == 0 ? 1 : -1);
    }

    static Color Shade(Color c, float k) => new((byte)Math.Clamp(c.R * k, 0, 255), (byte)Math.Clamp(c.G * k, 0, 255), (byte)Math.Clamp(c.B * k, 0, 255), (byte)255);

    void UpdateBits(float dt)
    {
        foreach (var b in bits)
        {
            b.Age += dt;
            if (b.Dust)
            {
                b.Pos += b.Vel * dt;
                b.Vel *= MathF.Exp(-1.5f * dt);
                b.Vel.Y += b.Lift * dt;
                continue;
            }
            if (b.Resting) continue;
            if (b.Variant < 0) Roll(b);
            b.Angle += b.Spin * dt;
            b.Vel.Y += GameSettings.CrumbleGravity * dt;
            Vector3 next = b.Pos + b.Vel * dt;
            if (b.Vel.Y < 0f && world.Raycast(b.Pos, -Vector3.UnitY, MathF.Max(0.05f, -b.Vel.Y * dt + b.Size), out float d, out _, c => c.Solid))
            {
                float rest = RubblePool.RestHeight(b.Kind ?? RubblePool.Kind.Chunk) * b.Size;
                b.Pos.Y -= d - rest;
                if (MathF.Abs(b.Vel.Y) > 3f) { b.Vel = new Vector3(b.Vel.X * 0.4f, -b.Vel.Y * 0.25f, b.Vel.Z * 0.4f); b.Spin *= 0.5f; }   // one small bounce
                else
                {
                    b.Resting = true;
                    b.Axis = Vector3.UnitY;   // lies on its flattest side (the pool's pieces are built lying down), turned any way
                }
                continue;
            }
            b.Pos = next;
            if (b.Pos.Y < GameSettings.KillPlaneY) b.Life = 0f;
        }
        if (Haze.On) Linger(dt);
        bits.RemoveAll(b => b.Age > b.Life);
    }

    /// <summary>Some of each puff of dust or smoke stays in the air when it's done: a faint, wide, slow cloud that
    /// hangs for a quarter of a minute, drifting and spreading (smoke still rising a little, dust settling).</summary>
    void Linger(float dt)
    {
        var r = Clock.Cosmetic;
        foreach (var b in bits)
            if (b.Dust && !b.Glow && !b.Ambient && b.Age > b.Life && r.NextDouble() < GameSettings.SmokeLinger)
                haze.Add(new Bit
                {
                    Pos = b.Pos, Vel = b.Vel * 0.3f + new Vector3((float)r.NextDouble() - 0.5f, 0f, (float)r.NextDouble() - 0.5f) * 0.15f,
                    Size = b.Size * 3.5f, Life = 10f + (float)r.NextDouble() * 10f, Color = b.Color, Dust = true,
                    Lift = b.Lift > 0f ? 0.03f : -0.01f, Alpha = (byte)(b.Alpha * 0.24f), Angle = (float)r.NextDouble() * 360f,
                });
        foreach (var h in haze)
        {
            h.Age += dt;
            h.Pos += h.Vel * dt;
            h.Vel *= MathF.Exp(-0.3f * dt);
            h.Vel.Y += h.Lift * dt;
        }
        haze.RemoveAll(h => h.Age > h.Life);
        if (haze.Count > 200) haze.RemoveRange(0, haze.Count - 200);
    }

    /// <summary>Dust, smoke and fire as soft billowy sprites (Haze.On): the puffs, then what hangs after them, then the glows.</summary>
    void DrawPuffs(Camera3D cam)
    {
        const float Spread = 2.6f;   // the sprite thins to nothing well inside its square: drawn wider than the old sphere
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        foreach (var h in haze)
        {
            float k = h.Age / h.Life;
            float a = h.Alpha * MathF.Min(1f, h.Age * 0.8f) * (1f - k) * GameSettings.SmokeLook;   // (fades in where its puff fades out)
            Haze.Draw(cam, h.Pos, h.Size * (1f + k * 1.5f) * Spread, h.Angle + h.Age * 2f, new Color(h.Color.R, h.Color.G, h.Color.B, (byte)Math.Clamp(a, 0f, 255f)));
        }
        foreach (var b in bits)
        {
            if (!b.Dust || b.Glow) continue;
            float k = b.Age / b.Life;
            float size = b.Size * (1f + k * 2.5f) * Spread;
            float a = b.Alpha * (1f - k) * MathF.Min(1f, b.Age * 6f) * 1.4f;
            Haze.Draw(cam, b.Pos, size, b.Size * 997f % 360f + b.Age * 12f, new Color(b.Color.R, b.Color.G, b.Color.B, (byte)Math.Clamp(a, 0f, 255f)));
        }
        Rlgl.DrawRenderBatchActive();
        BeginBlendMode(BlendMode.Additive);
        foreach (var b in bits)
        {
            if (!b.Glow) continue;
            float k = b.Age / b.Life;
            Haze.Draw(cam, b.Pos, b.Size * (1f - k * 0.6f) * Spread, b.Size * 613f % 360f, new Color(b.Color.R, b.Color.G, b.Color.B, (byte)(b.Alpha * (1f - k))));
        }
        EndBlendMode();
        Rlgl.EnableDepthMask();
    }

    // ---------------------------------------------------------------- drawing

    public override void Draw3D(float alpha)
    {
        var light = lighting();
        DrawPieces(light);
        if (light != null && Scene != null && Decals.On)
        {   // the marks it left, multiplied into the lit surfaces just drawn (unlit themselves: the world shader off)
            light.End();
            Decals.Flush();
            light.Begin(Scene.Camera);
        }
        light?.SetSurface(Surface.None);
        DrawRocket();
        DrawHeli();
        DrawBits();
    }

    /// <summary>0..1: how much of an event's dust hangs in the air now (light shafts through it: PostProcess.Dust).</summary>
    public float DustInAir
    {
        get
        {
            float sum = 0f;
            foreach (var b in bits) if (b.Dust && !b.Glow && !b.Ambient) sum += 1f - b.Age / b.Life;
            foreach (var h in haze) sum += 0.3f * (1f - h.Age / h.Life);
            return Math.Clamp(sum / 40f, 0f, 1f);
        }
    }

    double? hazeFrom;   // when the north rocket hit (NegativeInfinity: it had already, before the level was shown)

    /// <summary>0..1: the dust the rocket kicked up that hangs over the whole level for good after it (PostProcess.Haze:
    /// a fog in the picture, no particles). Thickens over HazeRise seconds as the cloud spreads.</summary>
    public float DustHaze => hazeFrom is double t ? MathUtil.SmoothStep(Math.Clamp((float)(Clock.Now - t) / GameSettings.HazeRise, 0f, 1f)) : 0f;

    /// <summary>The near shadow map's casters: the pieces as they move, and the helicopter (no glows, no rotor blur).</summary>
    public void DrawShadow()
    {
        DrawPieces(null, movingOnly: true);
        foreach (var b in bits)   // the loose bits too: lying in the light they cast their own small shadows
            if (!b.Dust && b.Variant >= 0) RubblePool.Draw(b.Kind ?? RubblePool.Kind.Chunk, b.Variant, b.Pos, b.Size, Raymath.MatrixRotate(b.Axis, b.Angle * (MathF.PI / 180f)), b.Color);
        RubblePool.Flush();
        DrawHeliShadow();
    }

    void DrawPieces(WorldLighting? light, bool movingOnly = false)
    {
        foreach (var p in pieces)
        {
            if (p.Phase is Phase.Still or Phase.Gone) continue;
            if (p.Phase == Phase.Moved && p.Offset == Vector3.Zero && p.Scale >= 1f)
            {   // still, where its colliders are (what an event left showing: hundreds of soot and rubble boxes): no matrix, one batch
                bool decals = !movingOnly && light != null && Decals.On;
                for (int i = 0; i < p.Parts.Count; i++)
                    if (!movingOnly && (p.WasVisible[i] || p.Shown))
                    {
                        if (decals && Decals.Of(p.Parts[i]) is Decals.Kind k) Decals.Queue(p.Parts[i], k);   // soot, a chip, a crack: a decal
                        else if ((p.Thing as BoxData)?.Tilt is { Length: 3 } tl) DrawTilted(p.Parts[i], tl, light);   // a slab hanging off a broken edge
                        else { LevelDrawing.DrawCollider(p.Parts[i], light); DrawHeapDressing(p.Parts[i], decals); }   // (the wide map's static casters have these)
                    }
                continue;
            }
            Vector3 c = p.Bounds.Center;
            Vector3 jitter = Vector3.Zero;
            float tilt = 0f;
            double t = Clock.Now;
            if (p.Phase == Phase.Shaking)
            {
                // Shakes harder as it gets closer to going.
                float k = 0.4f + 0.6f * Math.Clamp(p.Timer / MathF.Max(p.ShakeFor, 0.01f), 0f, 1f);
                float s = GameSettings.CrumbleShake * k;
                jitter = new Vector3(MathF.Sin((float)t * 61f + p.Seed) * s, MathF.Sin((float)t * 47f + p.Seed * 2) * s * 0.4f, MathF.Sin((float)t * 53f + p.Seed * 3) * s);
                tilt = MathF.Sin((float)t * 33f + p.Seed) * 1.2f * k;
            }
            else if (p.Phase == Phase.Creaking && p.Timer < 0.35f)
            {
                float s = GameSettings.CrumbleShake * 0.5f * (1f - p.Timer / 0.35f);
                jitter = new Vector3(MathF.Sin((float)t * 70f) * s, -p.Timer * 0.04f, MathF.Sin((float)t * 57f) * s);
            }
            else if (p.Phase == Phase.Creaking) jitter = new Vector3(0f, -0.014f, 0f);   // it has sagged a little

            Rlgl.DrawRenderBatchActive();
            Rlgl.PushMatrix();
            Rlgl.Translatef(c.X + p.Offset.X + jitter.X, c.Y + p.Offset.Y + jitter.Y, c.Z + p.Offset.Z + jitter.Z);
            if (p.Phase is Phase.Falling or Phase.Landed || p.Angle != 0f) Rlgl.Rotatef(p.Angle, p.Axis.X, p.Axis.Y, p.Axis.Z);   // (or tipping over: Collapse)
            else if (tilt != 0f) Rlgl.Rotatef(tilt, 1f, 0f, 0.6f);
            if (p.Scale < 1f) Rlgl.Scalef(p.Scale, p.Scale, p.Scale);
            Rlgl.Translatef(-c.X, -c.Y, -c.Z);
            // Broken off and going (or come down): a jagged piece the size of the block, not the block (RubblePool.cs).
            RubblePool.Pushed = true;
            if (p.Burnt > 0f) ModelLibrary.Tint = Mix(new Color((byte)255, (byte)255, (byte)255, (byte)255), SootTint, p.Burnt);
            // (one only collision till it broke off, a plug's: a jagged piece while it shakes loose too, or a hole shows)
            bool unseen = !p.Shown && Array.TrueForAll(p.WasVisible, v => !v);
            if (!((p.Phase is Phase.Falling or Phase.Landed || unseen) && string.IsNullOrEmpty((p.Thing as BoxData)?.Model) && DrawBroken(p)))
                for (int i = 0; i < p.Parts.Count; i++)
                    if (p.WasVisible[i] || p.Shown) LevelDrawing.DrawCollider(p.Parts[i], light);
            RubblePool.Pushed = false;
            ModelLibrary.Tint = null;
            Rlgl.DrawRenderBatchActive();
            Rlgl.PopMatrix();
        }
    }

    void DrawBits()
    {
        foreach (var b in bits)
        {
            if (b.Dust || b.Variant < 0) continue;
            if (!RubblePool.Draw(b.Kind ?? RubblePool.Kind.Chunk, b.Variant, b.Pos, b.Size, Raymath.MatrixRotate(b.Axis, b.Angle * (MathF.PI / 180f)), b.Color))
                DrawCube(b.Pos, b.Size, b.Size * 0.8f, b.Size, b.Color);
        }
        RubblePool.Flush();   // the pieces' and bits' rubble, a call per variant
        if (Haze.On && Scene != null) { DrawPuffs(Scene.Camera); return; }
        // Dust: soft see-through puffs that grow and fade.
        foreach (var b in bits)
        {
            if (!b.Dust || b.Glow) continue;
            float k = b.Age / b.Life;
            float size = b.Size * (1f + k * 2.5f);
            byte a = (byte)(b.Alpha * (1f - k) * MathF.Min(1f, b.Age * 6f));
            DrawSphereEx(b.Pos, size, 5, 6, new Color(b.Color.R, b.Color.G, b.Color.B, a));
        }
        // Fire and embers: bright, shrinking as they burn out.
        BeginBlendMode(BlendMode.Additive);
        foreach (var b in bits)
        {
            if (!b.Glow) continue;
            float k = b.Age / b.Life;
            DrawSphereEx(b.Pos, b.Size * (1f - k * 0.6f), 5, 6, new Color(b.Color.R, b.Color.G, b.Color.B, (byte)(b.Alpha * (1f - k))));
        }
        EndBlendMode();
    }

    /// <summary>A falling block as rubble: a thin, long one (a rail, a bar) as bent steel, the rest as a jagged chunk
    /// (squashed to a slab's shape where the block was a slab); fitted to the block and tinted its colour.</summary>
    bool DrawBroken(Piece p)
    {
        if (p.Thing.Group is { } g && (g.EndsWith(".Hurl") || g.EndsWith(".Room"))) return false;   // things thrown (a fridge, a cupboard), not masonry
        Vector3 s = p.Bounds.Size;
        float thin = MathF.Min(s.X, MathF.Min(s.Y, s.Z)), longest = MathF.Max(s.X, MathF.Max(s.Y, s.Z));
        var kind = thin < 0.08f && longest > 6f * thin ? RubblePool.Kind.Rebar : RubblePool.Kind.Chunk;
        return RubblePool.DrawFitted(kind, p.Seed, p.Bounds, (p.Seed >> 4) & 3, kind == RubblePool.Kind.Rebar ? StoneColor(p) : Sooted(StoneColor(p), p.Bounds.Center));
    }

    // ---------------------------------------------------------------- F3 dev menu (Story tab)

    public string DebugTitle => "Crumbling and collapses";

    public string DebugStatus
    {
        get
        {
            if (pieces.Count == 0) return "Nothing in this level crumbles.";
            var groups = pieces.Where(p => !string.IsNullOrWhiteSpace(p.Thing.Group)).GroupBy(p => p.Thing.Group!).ToList();
            string g = groups.Count == 0 ? "" : "\n" + string.Join("\n", groups.Select(gr =>
                $"Group \"{gr.Key}\": {(groupTimers.ContainsKey(gr.Key) ? $"collapsing, {gr.Count(p => p.Phase >= Phase.Falling)} of {gr.Count()} down" : $"standing ({gr.Count()} pieces)")} [{string.Join(" ", gr.GroupBy(p => p.Phase).Select(x => $"{x.Key}:{x.Count()}"))}]"));
            return $"{pieces.Count} crumbling pieces, {Fallen} fallen.{g}";
        }
    }

    public IEnumerable<(string Label, Action Run)> DebugActions
    {
        get
        {
            foreach (var g in pieces.Select(p => p.Thing.Group).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct())
                yield return ($"Collapse \"{g}\" now", () => Collapse(g!));
            yield return ("Make the nearest crumbling piece fall", () =>
            {
                var p = pieces.Where(p => p.Phase < Phase.Falling).OrderBy(p => Vector3.Distance(p.Bounds.Center, player.Position)).FirstOrDefault();
                if (p != null) Fall(p);
            });
            if (pieces.Any(p => p.Thing.Group == "FlatBoom.After"))
                yield return ("Wreck the flat (as after the boom)", () => Already("FlatBoom"));
            if (pieces.Any(p => p.Thing.Group == "NorthFlatRocket.Floor") && BeatOf("NorthFlatRocket") == "none")
            {
                yield return ("The RPG helicopter fires now (the north flat's rocket)", () => StartEvent("NorthFlatRocket", default));
                yield return ("The north flat as the rocket left it (as after a restart)", () => Already("NorthFlatRocket"));
            }
            yield return ("Put everything back (try the climb again)", Reset);
        }
    }

    /// <summary>Everything back where it was, as at the start of the level.</summary>
    public void Reset()
    {
        foreach (var p in pieces)
        {
            for (int i = 0; i < p.Parts.Count; i++)
            {
                var c = p.Parts[i];
                c.Visible = p.WasVisible[i];
                c.Fallen = false;
                if (p.Solid[i] && !c.InWorld) world.Add(c);
                if (!p.Solid[i] && !drawOnly.Contains(c)) drawOnly.Add(c);
            }
            MoveTo(p, Vector3.Zero);
            p.Push = null;
            p.Phase = Phase.Still;
            p.Timer = 0f;
            p.Touched = false;
            p.Keep = p.Settled = p.Shown = false;
            p.Offset = Vector3.Zero;
            p.Velocity = Vector3.Zero;
            p.Angle = 0f;
            p.Scale = 1f;
        }
        foreach (var p in pieces) { if (p.LateSolid) Unsolid(p); p.Burnt = 0f; }
        groupTimers.Clear();
        heli = HeliPhase.None; huntCalled = huntDone = spotted = huntOnRestart = false; heliT = 0f;
        ResetEvents();
        bits.Clear();
        StoryLog.Add("Crumbling: everything put back");
    }

    static string PieceName(Piece p) => p.Thing.Tag.Length > 0 ? p.Thing.Tag : p.Thing.Group is { Length: > 0 } g ? $"a piece of {g}" : "a ledge";
}
