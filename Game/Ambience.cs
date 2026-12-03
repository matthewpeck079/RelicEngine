using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The life around you that isn't the level itself: in the jungle, leaves spinning down out of the
/// canopy, butterflies wandering over the plants, birds crossing the sky now and then, wisps of mist
/// drifting low over the ground and specks of pollen hanging in the air.
///
/// At sea ("ambience": "sea") it's just gulls, circling high over the boat on long glides.
///
/// Turned on per level with "ambience": "jungle" or "sea". It's all scenery: nothing collides or can be touched,
/// and it all lives in a bubble around the camera, so it costs the same however big the level is.
/// Everything is seeded, so the same frame looks the same every run (screenshots, tests).
/// </summary>
public sealed class Ambience
{
    sealed class FallingLeaf
    {
        public Vector3 Pos;
        public float Ground, Yaw, Tumble, Spin, Size, Phase, Rest;
        public Color Color;
    }

    sealed class Butterfly
    {
        public Vector3 Pos, Target, Vel;
        public float Ground, Phase, Wait;
        public Color Wing, Edge;
    }

    sealed class Bird
    {
        public Vector3 Offset;   // place in the flock
        public float Phase, Span;
    }

    sealed class Gull
    {
        public float Radius, Height, Speed, Angle, Phase, Span;   // Speed: radians a second, the sign is which way round
    }

    sealed class Wisp
    {
        public Vector3 Pos;
        public float Width, Height, Age, Life, Alpha;
    }

    sealed class Mote
    {
        public Vector3 Pos, Vel;
        public float Phase;
    }

    sealed class Firefly
    {
        public Vector3 Pos, Vel;
        public float Age, Life;
    }

    static readonly Color[] LeafColors =
    {
        new((byte)150, (byte)120, (byte)60, (byte)255),
        new((byte)122, (byte)104, (byte)52, (byte)255),
        new((byte)176, (byte)142, (byte)70, (byte)255),
        new((byte)112, (byte)124, (byte)56, (byte)255),
        new((byte)140, (byte)92, (byte)48, (byte)255),
        new((byte)96, (byte)118, (byte)50, (byte)255),
    };

    static readonly (Color Wing, Color Edge)[] ButterflyColors =
    {
        (new((byte)70, (byte)140, (byte)235, (byte)255), new((byte)24, (byte)30, (byte)40, (byte)255)),   // blue morpho
        (new((byte)236, (byte)140, (byte)36, (byte)255), new((byte)40, (byte)26, (byte)18, (byte)255)),   // orange
        (new((byte)240, (byte)212, (byte)80, (byte)255), new((byte)60, (byte)48, (byte)20, (byte)255)),   // yellow
        (new((byte)238, (byte)236, (byte)222, (byte)255), new((byte)70, (byte)70, (byte)66, (byte)255)),  // white
        (new((byte)70, (byte)210, (byte)160, (byte)255), new((byte)20, (byte)44, (byte)36, (byte)255)),   // teal
    };

    // Fireflies blink three times in a life: (time 0-1, glow 0-1), from the Roblox game's particle curve.
    static readonly (float T, float Glow)[] Blink =
        { (0f, 0f), (0.08f, 0.95f), (0.2f, 0.05f), (0.38f, 0f), (0.46f, 0.9f), (0.58f, 0.05f), (0.74f, 0f), (0.82f, 0.85f), (1f, 0f) };

    static float BlinkAt(float t)
    {
        for (int i = 1; i < Blink.Length; i++)
            if (t <= Blink[i].T) return MathUtil.Lerp(Blink[i - 1].Glow, Blink[i].Glow, (t - Blink[i - 1].T) / (Blink[i].T - Blink[i - 1].T));
        return 0f;
    }

    static readonly Vector3 Wind = Vector3.Normalize(new Vector3(0.8f, 0f, 0.35f));

    readonly PhysicsWorld world;
    readonly Random rng = new(4242);
    readonly FallingLeaf[] leaves;
    readonly Butterfly[] butterflies;
    readonly Wisp[] wisps;
    readonly Mote[] motes;
    readonly Firefly[] fireflies;
    readonly List<float[]> off;
    float flyGround, flyGroundTimer;
    readonly Gull[] gulls;
    readonly List<Bird> flock = new();
    readonly Color mistColor, horizon;
    readonly bool sea;
    readonly Vector3 gullCenter;
    Texture2D soft;
    Vector3 flockPos, flockDir, center;
    float flockTimer, time;
    bool started, unloaded;

    /// <summary>The ambience a level asks for, or null.</summary>
    public static Ambience? For(LevelData level, PhysicsWorld world, Color horizon) => level.Ambience?.ToLowerInvariant() switch
    {
        "jungle" => new Ambience(world, level, horizon, sea: false),
        "sea" => new Ambience(world, level, horizon, sea: true),
        _ => null,
    };

    Ambience(PhysicsWorld world, LevelData level, Color horizon, bool sea)
    {
        this.world = world;
        this.horizon = horizon;
        this.sea = sea;
        leaves = new FallingLeaf[sea ? 0 : GameSettings.AmbienceLeaves];
        butterflies = new Butterfly[sea ? 0 : GameSettings.AmbienceButterflies];
        wisps = new Wisp[sea ? 0 : GameSettings.AmbienceWisps];
        motes = new Mote[sea ? 0 : GameSettings.AmbienceMotes];
        fireflies = new Firefly[sea ? 0 : GameSettings.AmbienceFireflies];
        off = level.AmbienceOff;
        gulls = new Gull[sea ? GameSettings.AmbienceGulls : 0];
        gullCenter = LevelLoader.ToVector3(level.PlayerSpawn);   // over the boat
        for (int i = 0; i < gulls.Length; i++)
            gulls[i] = new Gull
            {
                Radius = R(6f, 17f), Height = R(8f, 15f), Speed = R(0.16f, 0.3f) * (i % 3 == 0 ? -1f : 1f),
                Angle = R(0f, MathF.Tau), Phase = R(0f, MathF.Tau), Span = R(0.9f, 1.15f),
            };
        mistColor = MathUtil.ParseHexColor(level.Lighting?.MistColor, new Color((byte)214, (byte)221, (byte)200, (byte)255));
        Image img = GenImageGradientRadial(64, 64, 0f, Color.White, new Color((byte)255, (byte)255, (byte)255, (byte)0));
        soft = LoadTextureFromImage(img);
        UnloadImage(img);
        SetTextureFilter(soft, TextureFilter.Bilinear);
        flockTimer = GameSettings.AmbienceFirstFlock;
    }

    // For the self-test.
    public int LeavesFalling => started ? leaves.Count(l => l.Rest <= 0f) : 0;
    public int Butterflies => started ? butterflies.Length : 0;
    public int BirdsInSky => flock.Count;
    public int Wisps => started ? wisps.Count(w => w.Alpha > 0.01f) : 0;
    public int Gulls => gulls.Length;

    /// <summary>Send a flock over right now (the self-test and screenshots use it).</summary>
    public void SendFlock() => flockTimer = 0f;

    public void Unload()
    {
        if (unloaded) return;
        unloaded = true;
        UnloadTexture(soft);
    }

    float R(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    /// <summary>Height of whatever solid is under (x, z), or 0 if nothing is.</summary>
    float GroundAt(float x, float z, float from = 60f)
    {
        if (world.Raycast(new Vector3(x, from, z), -Vector3.UnitY, from + 40f, out float d, out _, c => c.Solid && !c.Fallen))
            return from - d;
        return 0f;
    }

    Vector3 Around(float minR, float maxR)
    {
        float a = R(0f, MathF.Tau), r = MathF.Sqrt(R(minR * minR, maxR * maxR));
        return new Vector3(center.X + MathF.Cos(a) * r, 0f, center.Z + MathF.Sin(a) * r);
    }

    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    // ---------------------------------------------------------------- update

    public void Update(float dt, Vector3 cameraPos)
    {
        if (!DevTools.Ambience) return;
        center = cameraPos;
        if (!started)
        {
            started = true;
            for (int i = 0; i < leaves.Length; i++) { leaves[i] = new FallingLeaf(); SpawnLeaf(leaves[i], anyHeight: true); }
            for (int i = 0; i < butterflies.Length; i++) { butterflies[i] = new Butterfly(); SpawnButterfly(butterflies[i]); }
            for (int i = 0; i < wisps.Length; i++) { wisps[i] = new Wisp(); SpawnWisp(wisps[i], R(0f, 1f)); }
            for (int i = 0; i < motes.Length; i++) { motes[i] = new Mote(); SpawnMote(motes[i]); }
            flyGround = GroundAt(center.X, center.Z, center.Y + 2f);
            for (int i = 0; i < fireflies.Length; i++) { fireflies[i] = new Firefly(); SpawnFirefly(fireflies[i], R(0f, 1f)); }
        }
        // Indoors (the level's ambienceOff boxes) it all stops and nothing is drawn; things drifted out of range respawn after.
        Off = InsideAny(off, cameraPos);
        if (dt <= 0f || Off) return;
        time += dt;

        UpdateLeaves(dt);
        UpdateButterflies(dt);
        if (!sea) UpdateBirds(dt);
        foreach (var g in gulls) g.Angle += g.Speed * dt;
        UpdateWisps(dt);
        UpdateMotes(dt);
        UpdateFireflies(dt);
    }

    /// <summary>Is p inside any of these boxes [x0, y0, z0, x1, y1, z1] (corners either way round)?</summary>
    public static bool InsideAny(IEnumerable<float[]> boxes, Vector3 p) => boxes.Any(b => b.Length >= 6
        && p.X > MathF.Min(b[0], b[3]) && p.X < MathF.Max(b[0], b[3])
        && p.Y > MathF.Min(b[1], b[4]) && p.Y < MathF.Max(b[1], b[4])
        && p.Z > MathF.Min(b[2], b[5]) && p.Z < MathF.Max(b[2], b[5]));

    /// <summary>The camera is in one of the level's ambienceOff boxes (indoors): no ambience.</summary>
    public bool Off { get; private set; }
    public int FirefliesGlowing => started ? fireflies.Count(f => BlinkAt(f.Age / f.Life) > 0.3f) : 0;

    void SpawnFirefly(Firefly f, float age01)
    {
        // A box 14 x 1.7 x 14 m round the camera, low over the ground under it.
        f.Pos = center + new Vector3(R(-7f, 7f), 0f, R(-7f, 7f));
        f.Pos.Y = flyGround + GameSettings.AmbienceFireflyHeight + R(-0.85f, 0.85f);
        float a = R(0f, MathF.Tau);
        f.Vel = new Vector3(MathF.Cos(a), R(-0.3f, 0.3f), MathF.Sin(a)) * R(0.08f, 0.25f);
        f.Life = R(4f, 7f);
        f.Age = f.Life * age01;
    }

    void UpdateFireflies(float dt)
    {
        flyGroundTimer -= dt;
        if (flyGroundTimer <= 0f) { flyGroundTimer = 0.4f; flyGround = GroundAt(center.X, center.Z, center.Y + 2f); }
        foreach (var f in fireflies)
        {
            f.Age += dt;
            f.Vel *= MathF.Exp(-0.8f * dt);                      // drag
            f.Vel.Y += 0.022f * dt;                              // a slow rise
            f.Pos += f.Vel * dt;
            if (f.Age >= f.Life || Flat(f.Pos, center) > 10f) SpawnFirefly(f, 0f);
        }
    }

    void SpawnLeaf(FallingLeaf l, bool anyHeight)
    {
        l.Pos = Around(2f, GameSettings.AmbienceRadius);
        l.Ground = GroundAt(l.Pos.X, l.Pos.Z);
        l.Pos.Y = l.Ground + (anyHeight ? R(0.5f, 15f) : R(9f, 16f));
        l.Yaw = R(0f, MathF.Tau);
        l.Tumble = R(0f, MathF.Tau);
        l.Spin = R(1.5f, 4f) * (rng.Next(2) == 0 ? -1f : 1f);
        l.Size = R(0.06f, 0.1f);
        l.Phase = R(0f, MathF.Tau);
        l.Rest = 0f;
        l.Color = LeafColors[rng.Next(LeafColors.Length)];
    }

    void UpdateLeaves(float dt)
    {
        foreach (var l in leaves)
        {
            if (l.Rest > 0f)
            {
                // Lying on the ground for a while, then it's gone and a new one starts falling.
                l.Rest -= dt;
                if (l.Rest <= 0f || Flat(l.Pos, center) > GameSettings.AmbienceRadius + 4f) SpawnLeaf(l, anyHeight: false);
                continue;
            }
            // Falling: swinging side to side like a real leaf, carried a little by the breeze.
            float swing = MathF.Sin(time * 1.6f + l.Phase);
            l.Pos += (Wind * 0.35f + new Vector3(MathF.Cos(l.Yaw) * swing * 0.7f, 0f, MathF.Sin(l.Yaw) * swing * 0.7f)) * dt;
            l.Pos.Y -= (0.55f + 0.25f * MathF.Abs(MathF.Cos(time * 1.6f + l.Phase))) * dt;
            l.Tumble += l.Spin * dt;
            l.Yaw += 0.4f * dt;
            if (l.Pos.Y <= l.Ground + 0.015f)
            {
                l.Pos.Y = l.Ground + 0.012f;
                l.Tumble = 0f;
                l.Rest = R(4f, 9f);
            }
            else if (Flat(l.Pos, center) > GameSettings.AmbienceRadius + 4f) SpawnLeaf(l, anyHeight: true);
        }
    }

    void SpawnButterfly(Butterfly b)
    {
        b.Pos = Around(3f, 14f);
        b.Ground = GroundAt(b.Pos.X, b.Pos.Z, center.Y + 8f);
        b.Pos.Y = b.Ground + R(0.5f, 1.8f);
        b.Target = b.Pos;
        b.Vel = Vector3.Zero;
        b.Phase = R(0f, MathF.Tau);
        b.Wait = 0f;
        (b.Wing, b.Edge) = ButterflyColors[rng.Next(ButterflyColors.Length)];
    }

    void UpdateButterflies(float dt)
    {
        foreach (var b in butterflies)
        {
            if (Flat(b.Pos, center) > 20f) { SpawnButterfly(b); continue; }
            if (Vector3.Distance(b.Pos, b.Target) < 0.3f)
            {
                // Pick somewhere new nearby: low over the plants, sometimes up a bit.
                Vector3 t = b.Pos + new Vector3(R(-3.5f, 3.5f), 0f, R(-3.5f, 3.5f));
                float g = GroundAt(t.X, t.Z, b.Pos.Y + 3f);
                t.Y = g + R(0.4f, 2f);
                b.Ground = g;
                b.Target = t;
            }
            Vector3 to = b.Target - b.Pos;
            float d = to.Length();
            Vector3 want = d > 1e-3f ? to / d * 1.3f : Vector3.Zero;
            // Erratic: a zig-zag on top of where it's going, and little bobs with every wing beat.
            want += new Vector3(MathF.Sin(time * 3.1f + b.Phase), MathF.Sin(time * 9f + b.Phase) * 0.8f, MathF.Cos(time * 2.7f + b.Phase)) * 0.7f;
            b.Vel = Vector3.Lerp(b.Vel, want, 1f - MathF.Exp(-4f * dt));
            b.Pos += b.Vel * dt;
            if (b.Pos.Y < b.Ground + 0.25f) b.Pos.Y = b.Ground + 0.25f;
        }
    }

    void UpdateBirds(float dt)
    {
        if (flock.Count == 0)
        {
            flockTimer -= dt;
            if (flockTimer > 0f) return;
            flockTimer = R(GameSettings.AmbienceFlockGapMin, GameSettings.AmbienceFlockGapMax);
            // Cross the sky somewhere in front of or beside the camera, high over the canopy.
            float a = R(0f, MathF.Tau);
            flockDir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            Vector3 side = new(-flockDir.Z, 0f, flockDir.X);
            flockPos = center - flockDir * 70f + side * R(-28f, 28f);
            flockPos.Y = MathF.Max(center.Y, 0f) + R(22f, 30f);
            int n = rng.Next(3, 8);
            for (int i = 0; i < n; i++)
            {
                // A loose V.
                float row = (i + 1) / 2;
                float s = i == 0 ? 0f : (i % 2 == 0 ? 1f : -1f);
                flock.Add(new Bird
                {
                    Offset = -flockDir * (row * 1.8f + R(-0.4f, 0.4f)) + side * (s * row * 1.6f + R(-0.3f, 0.3f)) + new Vector3(0f, R(-0.6f, 0.6f), 0f),
                    Phase = R(0f, MathF.Tau),
                    Span = R(0.8f, 1.1f),
                });
            }
            return;
        }
        flockPos += flockDir * GameSettings.AmbienceBirdSpeed * dt;
        flockPos.Y += MathF.Sin(time * 0.4f) * 0.3f * dt;
        if (Vector3.Dot(flockPos - center, flockDir) > 80f) flock.Clear();
    }

    void SpawnWisp(Wisp w, float age01)
    {
        w.Pos = Around(4f, GameSettings.AmbienceRadius + 6f);
        float g = GroundAt(w.Pos.X, w.Pos.Z, center.Y + 6f);
        w.Width = R(4f, 8f);
        w.Height = R(0.9f, 1.6f);
        w.Pos.Y = g + w.Height * 0.5f + R(0.05f, 0.35f);
        w.Life = R(18f, 34f);
        w.Age = w.Life * age01;
    }

    void UpdateWisps(float dt)
    {
        foreach (var w in wisps)
        {
            w.Age += dt;
            w.Pos += Wind * (0.22f * dt);
            float k = w.Age / w.Life;
            w.Alpha = MathF.Sin(MathF.PI * Math.Clamp(k, 0f, 1f));
            if (k >= 1f || Flat(w.Pos, center) > GameSettings.AmbienceRadius + 10f) SpawnWisp(w, 0f);
        }
    }

    void SpawnMote(Mote m)
    {
        m.Pos = center + new Vector3(R(-9f, 9f), R(-1.5f, 4f), R(-9f, 9f));
        m.Vel = new Vector3(R(-0.08f, 0.08f), R(-0.04f, 0.05f), R(-0.08f, 0.08f));
        m.Phase = R(0f, MathF.Tau);
    }

    void UpdateMotes(float dt)
    {
        foreach (var m in motes)
        {
            m.Pos += (m.Vel + Wind * 0.06f + new Vector3(0f, MathF.Sin(time * 0.8f + m.Phase) * 0.05f, 0f)) * dt;
            if (Vector3.Distance(m.Pos, center) > 11f) SpawnMote(m);
        }
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>A bird seen from below: two wings (lifted by "lift" of the span) and a body, flying along f.</summary>
    static void DrawBird(Vector3 p, Vector3 f, Vector3 up, float s, float lift, Color body, Color wings)
    {
        Vector3 r = Vector3.Cross(f, up);
        DrawTriangle3D(p + f * 0.25f * s, p - f * 0.2f * s, p - r * 0.75f * s + up * lift * s - f * 0.12f * s, wings);
        DrawTriangle3D(p + f * 0.25f * s, p - f * 0.2f * s, p + r * 0.75f * s + up * lift * s - f * 0.12f * s, wings);
        DrawTriangle3D(p + f * 0.35f * s, p - f * 0.45f * s, p - f * 0.2f * s + up * 0.04f, body);
    }

    /// <summary>Solid things (leaves, butterflies): drawn with the level's light and fog.</summary>
    public void Draw(Camera3D camera)
    {
        if (!DevTools.Ambience || !started || Off) return;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();

        foreach (var l in leaves)
        {
            if (!Culling.InView(camera, l.Pos, 0.3f, GameSettings.AmbienceRadius + 6f)) continue;
            Vector3 along = new(MathF.Cos(l.Yaw), 0f, MathF.Sin(l.Yaw));
            Vector3 across = Vector3.Cross(Vector3.UnitY, along);
            // Tumbling: the leaf turns over around its own length as it falls.
            Vector3 w = across * MathF.Cos(l.Tumble) + Vector3.UnitY * MathF.Sin(l.Tumble);
            Vector3 a = along * l.Size, b = w * (l.Size * 0.5f);
            Vector3 p = l.Pos;
            // Once down it darkens into the litter and shrinks away over its last second.
            Color c = l.Rest > 0f ? MathUtil.Shade(l.Color, 0.75f) : l.Color;
            if (l.Rest > 0f) { float k = Math.Clamp(l.Rest, 0f, 1f); a *= k; b *= k; }
            DrawTriangle3D(p - a, p + b, p + a, c);
            DrawTriangle3D(p - a, p + a, p - b, MathUtil.Shade(c, 0.85f));
        }

        foreach (var bf in butterflies)
        {
            if (!Culling.InView(camera, bf.Pos, 0.3f, 22f)) continue;
            Vector3 f = bf.Vel.LengthSquared() > 1e-4f ? Vector3.Normalize(new Vector3(bf.Vel.X, 0f, bf.Vel.Z)) : Vector3.UnitX;
            Vector3 right = Vector3.Cross(f, Vector3.UnitY);
            float flap = 0.25f + 1.05f * MathF.Abs(MathF.Sin(time * 9f * MathF.PI + bf.Phase)); // wings beat up from flat to nearly closed, 9 a second
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 wing = right * (side * MathF.Cos(flap)) + Vector3.UnitY * MathF.Sin(flap);
                Vector3 root = bf.Pos;
                // Fore wing and hind wing, each with a dark edge.
                Vector3 foreTip = root + f * 0.045f + wing * 0.085f, foreBack = root - f * 0.005f + wing * 0.09f;
                Vector3 hindTip = root - f * 0.05f + wing * 0.06f;
                DrawTriangle3D(root + f * 0.02f, foreTip, foreBack, bf.Wing);
                DrawTriangle3D(foreTip, foreTip + wing * 0.018f, foreBack + wing * 0.02f, bf.Edge);
                DrawTriangle3D(root, foreBack, hindTip, MathUtil.Shade(bf.Wing, 0.82f));
            }
            DrawCylinderEx(bf.Pos - f * 0.03f, bf.Pos + f * 0.03f, 0.006f, 0.004f, 4, bf.Edge);
        }

        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>See-through things (mist wisps, pollen) and the birds against the sky. Call after the solid pass.</summary>
    public void DrawTransparent(Camera3D camera)
    {
        if (!DevTools.Ambience || !started || Off) return;

        // Birds: dark shapes against the sky, paling with distance like everything else.
        Rlgl.DisableBackfaceCulling();
        foreach (var bird in flock)
        {
            Vector3 p = flockPos + bird.Offset;
            float dist = Vector3.Distance(p, camera.Position);
            Color c = MathUtil.LerpColor(new Color((byte)34, (byte)36, (byte)30, (byte)255), horizon, Math.Clamp(dist / 140f, 0f, 0.7f));
            bool gliding = MathF.Sin(time * 0.9f + bird.Phase) > 0.3f; // now and then they glide
            float lift = gliding ? 0.08f : MathF.Sin(time * 7f + bird.Phase) * 0.38f;
            DrawBird(p, flockDir, Vector3.UnitY, bird.Span, lift, c, c);
        }
        // Gulls: pale, long-winged, mostly gliding round in wide circles, banking into the turn, a few slow beats now and then.
        foreach (var g in gulls)
        {
            Vector3 p = gullCenter + new Vector3(MathF.Cos(g.Angle) * g.Radius, g.Height + MathF.Sin(time * 0.35f + g.Phase) * 1.2f, MathF.Sin(g.Angle) * g.Radius);
            Vector3 f = new Vector3(-MathF.Sin(g.Angle), 0f, MathF.Cos(g.Angle)) * MathF.Sign(g.Speed);
            Vector3 inward = Vector3.Normalize(new Vector3(gullCenter.X - p.X, 0f, gullCenter.Z - p.Z));
            Vector3 up = Vector3.Normalize(Vector3.UnitY + inward * 0.35f);
            bool flapping = MathF.Sin(time * 0.5f + g.Phase) > 0.75f;
            float lift = flapping ? MathF.Sin(time * 5f + g.Phase) * 0.3f : 0.05f;
            float fade = Math.Clamp(Vector3.Distance(p, camera.Position) / 160f, 0f, 0.6f);
            DrawBird(p, f, up, g.Span * 1.6f, lift,
                     MathUtil.LerpColor(new Color((byte)236, (byte)236, (byte)230, (byte)255), horizon, fade),
                     MathUtil.LerpColor(new Color((byte)150, (byte)156, (byte)162, (byte)255), horizon, fade));
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();

        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        // Mist: wide, low wisps that drift with the breeze and fade in and out.
        var src = new Rectangle(0, 0, soft.Width, soft.Height);
        foreach (var w in wisps)
        {
            if (w.Alpha <= 0.01f || !Culling.InView(camera, w.Pos, w.Width, GameSettings.AmbienceRadius + 12f)) continue;
            float near = Math.Clamp((Vector3.Distance(w.Pos, camera.Position) - 2.5f) / 6f, 0f, 1f); // no wall of mist in your face
            byte a = (byte)(GameSettings.AmbienceWispAlpha * 255f * w.Alpha * near);
            if (a == 0) continue;
            var size = new Vector2(w.Width, w.Height);
            DrawBillboardPro(camera, soft, src, w.Pos, Vector3.UnitY, size, size * 0.5f, 0f,
                             new Color(mistColor.R, mistColor.G, mistColor.B, a));
        }

        // Pollen: specks hanging in the air, twinkling as they turn in the light.
        BeginBlendMode(BlendMode.Additive);
        foreach (var m in motes)
        {
            float tw = 0.3f + 0.7f * MathF.Max(0f, MathF.Sin(time * 2.3f + m.Phase * 3f));
            DrawSphereEx(m.Pos, 0.014f, 3, 4, new Color((byte)255, (byte)245, (byte)210, (byte)(120 * tw)));
        }
        // Fireflies: yellow-green glows low over the floor, each blinking three times before it's gone.
        foreach (var f in fireflies)
        {
            float glow = BlinkAt(f.Age / f.Life);
            if (glow < 0.02f || !Culling.InView(camera, f.Pos, 0.1f, 12f)) continue;
            var c = new Color((byte)206, (byte)255, (byte)110, (byte)(255 * glow));
            DrawBillboard(camera, soft, f.Pos, GameSettings.AmbienceFireflySize * 2.5f, c);   // the soft halo
            DrawSphereEx(f.Pos, GameSettings.AmbienceFireflySize * 0.25f, 3, 4, c);          // the bright core
        }
        EndBlendMode();
        Rlgl.EnableDepthMask();
    }
}
