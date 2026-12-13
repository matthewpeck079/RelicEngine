using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>Anything that can be shot.</summary>
public interface IDamageable
{
    void TakeDamage(float amount, Vector3 hitPoint);
}

/// <summary>
/// How one gun's shot looks (the Roblox game's Weapons/FX.lua profiles, studs turned into meters): the muzzle flash's
/// end-on star and side-on flame, the AK's brake venting up and right, the smoke puff, the tracer streak and the brass.
/// </summary>
public sealed record GunFx(
    float Star, float Plume, bool Vent, int Smoke,
    float CaseLength, float CaseWidth, Color CaseColor, float CaseSpeedMin, float CaseSpeedMax, float CaseForward,
    float TracerLength, float TracerWidth, float TracerSpeed,
    float LightIntensity = 3f, float LightRange = 6f)   // the flash's brief point light (times GameSettings.MuzzleLight)
{
    const float S = 0.357f;   // meters in a Roblox stud
    public static readonly GunFx Pistol = new(0.45f * S, 0.5f * S, false, 2,
        0.055f * S, 0.03f * S, new Color((byte)205, (byte)162, (byte)78, (byte)255), 6f * S, 9f * S, -0.15f,
        1.6f * S, 0.03f * S, 750f * S, LightIntensity: 2.2f, LightRange: 5f);
    public static readonly GunFx Rifle = new(0.8f * S, 1.0f * S, true, 3,
        0.15f * S, 0.05f * S, new Color((byte)112, (byte)104, (byte)78, (byte)255), 10f * S, 14f * S, 0.35f,
        3.2f * S, 0.04f * S, 900f * S);
}

/// <summary>
/// Everything a gunshot and a grenade leave in the air and on the walls, purely visual (Clock.Cosmetic dice only):
/// muzzle flashes, smoke that builds up as the barrel heats, tracer streaks flying to the hit, brass that bounces
/// on the ground, impacts by what was hit (Surfaces + the box's style: characters, soft ground, metal, wood, stone),
/// bullet holes that stay 25 s, and explosions. Port of the Roblox game's Weapons/FX.lua and Grenades.lua blast.
/// </summary>
public sealed class ShotEffects : Entity
{
    const float S = 0.357f;   // meters in a Roblox stud

    struct Tracer { public Vector3 From, Dir; public float Distance, Length, Width, Speed, Age; public Color Color; }
    struct Spark { public Vector3 Position, Velocity; public float Life, Size; public Color Color; }
    struct Flash { public Vector3 Position, Bore, Up, Right; public GunFx Fx; public float Life, MaxLife, Turn; }
    struct Puff { public Vector3 Position, Velocity; public float Age, Life, Size0, Size1, Drag, Lift; public Color Color; public byte Alpha; public bool Glow; public float Floor; }
    struct Bit { public Vector3 Position, Velocity, Spin; public Quaternion Turn; public float Age, Life, Length, Width; public Color Color; public bool Resting; }
    struct Hole { public Vector3 Position, Normal; public float Size, Age; public Color Ring; }
    struct Blast { public Vector3 Position; public float Age; }

    readonly List<Tracer> tracers = new();
    readonly List<Spark> sparks = new();
    readonly List<Flash> flashes = new();
    readonly List<Puff> puffs = new();
    readonly List<Bit> casings = new();
    readonly List<Bit> bits = new();      // chips, splinters and soil in the air
    readonly List<Hole> holes = new();
    readonly List<Blast> blasts = new();
    readonly Dictionary<GunFx, (float Heat, double At)> heat = new();
    static Texture2D soft;   // a round sprite, white fading to clear at the edge

    /// <summary>The level, for brass and chips to bounce on (PlayerShooting hands it over). Null: they fall through.</summary>
    public PhysicsWorld? World;

    /// <summary>For scenarios: grenades that have gone off.</summary>
    public int Explosions { get; private set; }
    /// <summary>For scenarios: muzzle lights still glowing (game.effects.MuzzleLights).</summary>
    public int MuzzleLights => LightEngine.FlashesLit;

    static float Rand(float a, float b) => a + Clock.Cosmetic.NextSingle() * (b - a);

    /// <summary>A random direction within `degrees` of dir.</summary>
    static Vector3 Cone(Vector3 dir, float degrees)
    {
        Vector3 helper = MathF.Abs(dir.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 u = Vector3.Normalize(Vector3.Cross(dir, helper)), v = Vector3.Cross(dir, u);
        float a = Rand(0f, MathF.Tau), r = MathF.Tan(degrees * MathF.PI / 180f) * MathF.Sqrt(Clock.Cosmetic.NextSingle());
        return Vector3.Normalize(dir + (u * MathF.Cos(a) + v * MathF.Sin(a)) * r);
    }

    static Vector3 RandomUnit()
    {
        float z = Rand(-1f, 1f), a = Rand(0f, MathF.Tau), r = MathF.Sqrt(1f - z * z);
        return new Vector3(r * MathF.Cos(a), z, r * MathF.Sin(a));
    }

    static Color Lerp(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)255);

    static Color Rgb(int r, int g, int b) => new((byte)r, (byte)g, (byte)b, (byte)255);

    /// <summary>The outward face of a box that a point on (or near) its surface lies on.</summary>
    public static Vector3 FaceNormal(Aabb b, Vector3 p)
    {
        float best = float.MaxValue;
        Vector3 n = Vector3.UnitY;
        void Try(float d, Vector3 normal) { if (d < best) { best = d; n = normal; } }
        Try(MathF.Abs(p.X - b.Min.X), -Vector3.UnitX); Try(MathF.Abs(b.Max.X - p.X), Vector3.UnitX);
        Try(MathF.Abs(p.Y - b.Min.Y), -Vector3.UnitY); Try(MathF.Abs(b.Max.Y - p.Y), Vector3.UnitY);
        Try(MathF.Abs(p.Z - b.Min.Z), -Vector3.UnitZ); Try(MathF.Abs(b.Max.Z - p.Z), Vector3.UnitZ);
        return n;
    }

    /// <summary>
    /// Move a small ball (radius r) one step and bounce it off the level's solid boxes: restitution e across the face,
    /// friction along it. Returns the face normal it touched (zero if none). Brass, chips and grenades use it.
    /// </summary>
    public static Vector3 Bounce(PhysicsWorld? world, ref Vector3 position, ref Vector3 velocity, float dt, float r, float e, float keep)
    {
        Vector3 step = velocity * dt;
        float length = step.Length();
        if (world == null || length < 1e-6f) { position += step; return Vector3.Zero; }
        Vector3 dir = step / length;
        if (!world.Raycast(position, dir, length + r, out float d, out Collider? hit, static c => c.Solid && c.Owner is not IDamageable) || hit == null)
        {
            position += step;
            return Vector3.Zero;
        }
        Vector3 n = FaceNormal(hit.Bounds, position + dir * d);
        position += dir * MathF.Max(0f, d - r);
        float into = Vector3.Dot(velocity, n);
        if (into < 0f)
        {
            Vector3 along = velocity - n * into;
            velocity = along * keep - n * into * e;
        }
        return n;
    }

    /// <summary>A burst of sparks flying out (an enemy going down).</summary>
    public void Burst(Vector3 at, Vector3 direction, int count, Color color)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 random = new(Clock.Cosmetic.NextSingle() * 2f - 1f, Clock.Cosmetic.NextSingle() * 1.5f, Clock.Cosmetic.NextSingle() * 2f - 1f);
            sparks.Add(new Spark
            {
                Position = at,
                Velocity = (direction * 2.5f + random * 3f) * (0.6f + Clock.Cosmetic.NextSingle()),
                Life = 0.3f + Clock.Cosmetic.NextSingle() * 0.3f,
                Size = 0.035f,
                Color = color,
            });
        }
    }

    /// <summary>Every shot fired (from, to, hit something): the foliage listens so bushes rustle when shots go through.</summary>
    public Action<Vector3, Vector3, bool>? OnShot;

    /// <summary>An enemy's shot (no brass). With `struck` (what it landed on, e.g. the player's cover) the impact and its
    /// sound are by that material; without, a stone puff and no sound, as before.</summary>
    public void Shot(Vector3 muzzle, Vector3 end, Color tracerColor, bool hitSomething, Vector3 surfaceFacing, bool hitTarget, Collider? struck = null)
    {
        OnShot?.Invoke(muzzle, end, hitSomething);
        Vector3 bore = end - muzzle;
        if (bore.LengthSquared() > 1e-6f) bore = Vector3.Normalize(bore); else bore = -surfaceFacing;
        AddFlash(GunFx.Rifle, muzzle, bore);
        AddTracer(GunFx.Rifle, muzzle, end, tracerColor);
        if (!hitSomething) return;
        Material m = hitTarget ? Material.Character : struck != null ? MaterialOf(struck) : Material.Stone;
        Impact(end, struck != null ? FaceNormal(struck.Bounds, end) : surfaceFacing, m, struck);
        if (struck != null && m != Material.Character) OnSound?.Invoke("impact_" + m.ToString().ToLowerInvariant(), end);
    }

    /// <summary>
    /// The player's shot: flash and smoke at the muzzle, a tracer to the hit, a case out of the ejection port (flicked to
    /// `right`), and an impact by what `hit` is made of, with a bullet hole that stays.
    /// </summary>
    public void Fire(GunFx fx, Vector3 muzzle, Vector3 bore, Vector3 end, Color tracerColor, Collider? hit, Vector3 port, Vector3 right, bool headshot = false)
    {
        OnShot?.Invoke(muzzle, end, hit != null);
        AddFlash(fx, muzzle, bore);
        AddTracer(fx, muzzle + bore * 0.4f * S, end, tracerColor);
        AddCasing(fx, port, bore, right);
        if (hit != null) Impact(end, FaceNormal(hit.Bounds, end), MaterialOf(hit), hit, headshot ? 6 : 0);
        if (hit != null && MaterialOf(hit) is var m && m != Material.Character) OnSound?.Invoke("impact_" + m.ToString().ToLowerInvariant(), end);
    }

    /// <summary>What made a noise and where (GameAudio listens): bullet impacts by material, brass and grenades bouncing.</summary>
    public Action<string, Vector3>? OnSound;

    void AddFlash(GunFx fx, Vector3 at, Vector3 bore)
    {
        Vector3 up = Vector3.UnitY - bore * Vector3.Dot(bore, Vector3.UnitY);
        up = up.LengthSquared() > 1e-4f ? Vector3.Normalize(up) : Vector3.UnitZ;
        Vector3 right = Vector3.Cross(bore, up);
        float life = Rand(0.035f, 0.05f);
        flashes.Add(new Flash { Position = at, Bore = bore, Up = up, Right = right, Fx = fx, Life = life, MaxLife = life, Turn = Rand(0f, MathF.Tau) });
        if (GameSettings.MuzzleLight > 0f)   // the flash lights the room for a moment: walls, guards, his face
            LightEngine.AddFlash(at + bore * 0.1f, new Vector3(1f, 0.72f, 0.4f), fx.LightIntensity * GameSettings.MuzzleLight, fx.LightRange, GameSettings.MuzzleLightTime);

        // A quick puff at the crown, plus slower wisps that grow with sustained fire (the barrel heating).
        double now = Clock.Now;
        var (h, at0) = heat.TryGetValue(fx, out var was) ? was : (0f, now);
        h = MathF.Max(0f, h - (float)(now - at0) * 2.5f) + 1f;
        heat[fx] = (h, now);
        for (int i = 0; i < fx.Smoke; i++)
            AddPuff(at, Cone(bore, 18f) * Rand(2f, 4f) * S, Rand(0.35f, 0.7f), 0.15f * S, 0.8f * fx.Star, Rgb(205, 200, 192), 128, drag: 4f, lift: 1.5f * S);
        if (h > 2.5f)
            for (int i = 0, n = Math.Min(3, (int)(h / 2.5f)); i < n; i++)
                AddPuff(at, Cone(up, 30f) * Rand(0.2f, 0.6f) * S, Rand(1f, 1.6f), 0.2f * S, 1.1f * S, Rgb(190, 186, 180), 71, drag: 1f, lift: 1.2f * S);
    }

    void AddTracer(GunFx fx, Vector3 from, Vector3 to, Color color)
    {
        Vector3 d = to - from;
        float distance = d.Length();
        if (distance < 1f * S) return;
        tracers.Add(new Tracer { From = from, Dir = d / distance, Distance = distance, Length = MathF.Min(fx.TracerLength, distance), Width = fx.TracerWidth, Speed = fx.TracerSpeed, Color = color });
    }

    void AddCasing(GunFx fx, Vector3 port, Vector3 bore, Vector3 right)
    {
        Vector3 up = Vector3.Cross(right, bore);
        Vector3 v = right * Rand(fx.CaseSpeedMin, fx.CaseSpeedMax) + up * Rand(4f, 7f) * S + bore * (fx.CaseForward * fx.CaseSpeedMin + Rand(-1f, 1f) * S);
        casings.Add(new Bit
        {
            Position = port, Velocity = v, Spin = new Vector3(Rand(-30f, 30f), Rand(-30f, 30f), Rand(-30f, 30f)),
            Turn = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, right, up)),   // lying across the gun, like in the port
            Life = 3f, Length = fx.CaseLength, Width = fx.CaseWidth, Color = fx.CaseColor,
        });
        AddPuff(port, right * Rand(1f, 2f) * S, Rand(0.3f, 0.5f), 0.08f * S, 0.35f * S, Rgb(200, 196, 190), 102, drag: 2f, lift: 1f * S);
    }

    void AddPuff(Vector3 at, Vector3 velocity, float life, float size0, float size1, Color color, byte alpha, float drag = 3f, float lift = 0f, bool glow = false, float floor = float.MinValue)
    {
        if (puffs.Count > 400) puffs.RemoveAt(0);
        puffs.Add(new Puff { Position = at, Velocity = velocity, Life = life, Size0 = size0, Size1 = size1, Color = color, Alpha = alpha, Drag = drag, Lift = lift, Glow = glow, Floor = floor });
    }

    /// <summary>Something hit the building (Story's "boom"): plaster dust and flakes shaken down off the ceiling over a patch of floor.</summary>
    public void CeilingDust(Vector3 centre, float halfX, float halfZ, float ceilingY, float floorY, int n)
    {
        for (int i = 0; i < n; i++)
        {
            var at = new Vector3(centre.X + Rand(-halfX, halfX), ceilingY - 0.05f, centre.Z + Rand(-halfZ, halfZ));
            AddPuff(at, new Vector3(Rand(-0.15f, 0.15f), Rand(-1.2f, -0.3f), Rand(-0.15f, 0.15f)), Rand(1.8f, 3f), Rand(0.04f, 0.1f), Rand(0.3f, 0.65f),
                    Rgb(200, 190, 172), 110, drag: 1.2f, lift: -0.5f, floor: floorY);
            if (i % 4 == 0) AddBits(at, -Vector3.UnitY, 1, 0.05f, 0.035f, Rgb(214, 206, 192), 2.5f, 0.6f);   // flakes of plaster
        }
    }

    void AddBits(Vector3 at, Vector3 normal, int n, float length, float width, Color color, float life, float speed)
    {
        for (int i = 0; i < n; i++)
        {
            if (bits.Count > 60) bits.RemoveAt(0);
            Vector3 out_ = Vector3.Normalize(normal + new Vector3(Rand(-0.6f, 0.6f), Rand(0f, 0.8f), Rand(-0.6f, 0.6f)));
            float k = Rand(0.7f, 1.3f);
            bits.Add(new Bit
            {
                Position = at + normal * 0.08f * S, Velocity = out_ * Rand(speed * 0.6f, speed),
                Spin = new Vector3(Rand(-25f, 25f), Rand(-25f, 25f), Rand(-25f, 25f)),
                Turn = Quaternion.CreateFromYawPitchRoll(Rand(0f, 6.3f), Rand(0f, 6.3f), Rand(0f, 6.3f)),
                Life = life, Length = length * k, Width = width * k, Color = color,
            });
        }
    }

    void AddSparks(Vector3 at, Vector3 normal, int n, float speed)
    {
        for (int i = 0; i < n; i++)
            sparks.Add(new Spark
            {
                Position = at + normal * 0.02f, Velocity = Cone(normal, 55f) * Rand(speed * 0.5f, speed),
                Life = Rand(0.08f, 0.25f), Size = 0.06f * S, Color = Rgb(255, 205, 130),
            });
    }

    public enum Material { Character, Soft, Metal, Wood, Stone }

    static readonly string[] MetalWords = { "barrel", "drum", "tank", "pipe", "metal", "ladder", "rail", "steel", "iron" };
    static readonly string[] WoodWords = { "crate", "log", "wood", "plank", "tree", "bark" };

    /// <summary>What a box is made of, as far as a bullet is concerned: its surface, else its style, model and tag.</summary>
    public static Material MaterialOf(Collider c)
    {
        if (c.Owner is IDamageable) return Material.Character;
        var surface = Surfaces.Parse(c.SurfaceName, c.Style);
        string look = $"{c.Style} {c.Model} {c.Tag}".ToLowerInvariant();
        if (surface == Surface.Ground || look.Contains("ground") || look.Contains("terrain") || look.Contains("grass")) return Material.Soft;
        if (surface == Surface.Bark || WoodWords.Any(look.Contains)) return Material.Wood;
        if (c.Style == "bar" || MetalWords.Any(look.Contains)) return Material.Metal;
        return Material.Stone;   // rock, ruin, concrete, plain boxes: Roblox's "everything else"
    }

    /// <summary>What a round does where it lands, each surface its own way; characters get a dark puff.</summary>
    void Impact(Vector3 pos, Vector3 normal, Material material, Collider? hit, int extraBlood = 0)
    {
        Vector3 at = pos + normal * 0.05f * S;
        Color baseColor = hit?.Color ?? Rgb(150, 140, 126);
        void Dust(Color c, int n, float size, float speed, float up = -4f)
        {
            for (int i = 0; i < n; i++)
                AddPuff(at, Cone(normal, 25f) * Rand(speed * 0.5f, speed) * S, Rand(0.5f, 1.1f), size * 0.2f * S, size * S, c, 166, drag: 3f, lift: up * S);
        }

        switch (material)
        {
            case Material.Character:
                Dust(Rgb(150, 140, 130), 2, 0.8f, 3f);
                for (int i = 0; i < 3; i++)
                    AddPuff(at, Cone(normal, 30f) * Rand(1.5f, 3f) * S, Rand(0.2f, 0.35f), 0.15f * S, 0.6f * S, Rgb(96, 22, 20), 166, drag: 5f);
                if (GameSettings.BloodSpray) Blood(at, normal, Clock.Cosmetic.Next(5, 8) + extraBlood);
                return;
            case Material.Soft:
                // A spurt of soil thrown up out of the hole, then a low cloud; no hole in loose ground.
                Color soil = Lerp(baseColor, Rgb(196, 180, 150), 0.4f);   // kicked-up dry soil, lighter than the ground
                for (int i = 0; i < 7; i++)
                    AddPuff(at, Cone(normal, 14f) * Rand(9f, 16f) * S, Rand(0.4f, 0.75f), 0.25f * S, 0.5f * S, soil, 230, drag: 0f, lift: -55f * S);
                Dust(soil, 4, 1.4f, 3f, -1f);
                AddBits(pos, normal, 3, 0.05f * S, 0.05f * S, soil, 1.2f, 12f * S);
                return;
            case Material.Metal:
                AddSparks(at, normal, Clock.Cosmetic.Next(10, 17), 26f * S);
                Dust(Lerp(baseColor, Rgb(200, 196, 188), 0.6f), 2, 0.6f, 3f);
                AddHole(pos, normal, hit, Rand(0.07f, 0.1f) * S, baseColor);
                return;
            case Material.Wood:
                Dust(Lerp(baseColor, Rgb(150, 120, 90), 0.5f), 4, 1f, 4f);
                AddBits(pos, normal, Clock.Cosmetic.Next(3, 6), 0.14f * S, 0.02f * S, Lerp(baseColor, Rgb(196, 160, 110), 0.5f), 1.6f, 14f * S);
                AddHole(pos, normal, hit, Rand(0.1f, 0.14f) * S, baseColor);
                return;
            default:
                // Stone, concrete, brick, plaster: a dust cloud the surface's colour, chips knocked out, a few sparks.
                Color col = Lerp(baseColor, Rgb(200, 196, 188), 0.5f);
                Dust(col, 5, 1.1f, 5f);
                AddBits(pos, normal, Clock.Cosmetic.Next(3, 5), 0.06f * S, 0.045f * S, baseColor, 1.5f, 13f * S);
                AddSparks(at, normal, Clock.Cosmetic.Next(2, 5), 18f * S);
                AddHole(pos, normal, hit, Rand(0.1f, 0.15f) * S, col);
                return;
        }
    }

    /// <summary>For scenarios: red droplets thrown off people shot so far (GameSettings.BloodSpray).</summary>
    public int BloodDrops { get; private set; }

    /// <summary>A shot person: small dark-red droplets thrown out of the hit along its face, falling and gone in a blink.</summary>
    void Blood(Vector3 at, Vector3 normal, int n)
    {
        BloodDrops += n;
        for (int i = 0; i < n; i++)
            sparks.Add(new Spark
            {
                Position = at, Velocity = Cone(normal, 35f) * Rand(4f, 9f) * S + new Vector3(0f, Rand(0.5f, 1.5f), 0f),
                Life = Rand(0.2f, 0.4f), Size = Rand(0.04f, 0.07f) * S, Color = Rgb(Clock.Cosmetic.Next(110, 150), 12, 14),
            });
    }

    void AddHole(Vector3 pos, Vector3 normal, Collider? hit, float size, Color surface)
    {
        // Only on the level's own boxes: a prop that moves would leave its holes hanging in the air.
        if (hit == null || !hit.Visible || hit.Owner != null) return;
        holes.Add(new Hole { Position = pos, Normal = normal, Size = size, Ring = Lerp(surface, Rgb(26, 24, 22), 0.55f) });
        if (holes.Count > 120) holes.RemoveAt(0);
    }

    /// <summary>A grenade going off (Grenades.lua's blast): a bright ball swelling and fading, a big dark cloud, fire.</summary>
    public void Explosion(Vector3 at)
    {
        Explosions++;
        blasts.Add(new Blast { Position = at });
        // Thrown up and out, not into the ground (the sprites would be cut off flat where they meet it).
        static Vector3 Up(Vector3 d) => d with { Y = MathF.Abs(d.Y) };
        Vector3 c = at + new Vector3(0f, 0.4f, 0f);
        for (int i = 0; i < 36; i++)
            AddPuff(c, Up(RandomUnit()) * Rand(12f, 26f) * S, Rand(1.8f, 3.2f), 5f * S, 22f * S, Rgb(48, 44, 40), 217, drag: 2.2f, lift: 0.6f, floor: at.Y);
        for (int i = 0; i < 28; i++)
            AddPuff(c, Up(RandomUnit()) * Rand(6f, 16f) * S, Rand(0.25f, 0.5f), 3f * S, 0.4f * S, Rgb(255, 190, 90), 255, drag: 1f, glow: true);
    }

    public override void Update(float dt)
    {
        for (int i = tracers.Count - 1; i >= 0; i--)
        {
            var t = tracers[i];
            t.Age += dt;
            if (t.Age > MathF.Max(0.03f, (t.Distance - t.Length) / t.Speed) + 0.02f) tracers.RemoveAt(i);
            else tracers[i] = t;
        }

        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            var f = flashes[i];
            f.Life -= dt;
            if (f.Life <= 0f) flashes.RemoveAt(i);
            else flashes[i] = f;
        }

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            s.Life -= dt;
            s.Velocity.Y += GameSettings.Gravity * 0.5f * dt;
            s.Position += s.Velocity * dt;
            if (s.Life <= 0f) sparks.RemoveAt(i);
            else sparks[i] = s;
        }

        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var p = puffs[i];
            p.Age += dt;
            p.Velocity *= MathF.Exp(-p.Drag * dt);
            p.Velocity.Y += p.Lift * dt;
            p.Position += p.Velocity * dt;
            if (p.Age >= p.Life) puffs.RemoveAt(i);
            else puffs[i] = p;
        }

        StepBits(casings, dt, 0.35f, "casing");
        StepBits(bits, dt, 0.25f, null);

        for (int i = holes.Count - 1; i >= 0; i--)
        {
            var h = holes[i];
            h.Age += dt;
            if (h.Age >= 25f) holes.RemoveAt(i);
            else holes[i] = h;
        }

        for (int i = blasts.Count - 1; i >= 0; i--)
        {
            var b = blasts[i];
            b.Age += dt;
            if (b.Age >= 1.2f) blasts.RemoveAt(i);
            else blasts[i] = b;
        }
    }

    /// <summary>Brass and chips: fall, bounce on the ground with a clink's worth of energy lost, settle, vanish.</summary>
    void StepBits(List<Bit> list, float dt, float restitution, string? sound)
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var b = list[i];
            b.Age += dt;
            if (b.Age >= b.Life) { list.RemoveAt(i); continue; }
            if (!b.Resting)
            {
                b.Velocity.Y += GameSettings.Gravity * dt;
                float fall = -b.Velocity.Y;
                Vector3 n = Bounce(World, ref b.Position, ref b.Velocity, dt, b.Width * 0.5f, restitution, 0.6f);
                if (sound != null && n.Y > 0.7f && fall > 1f) OnSound?.Invoke(sound, b.Position);   // a clink each real bounce
                if (n != Vector3.Zero) b.Spin *= 0.5f;
                if (n.Y > 0.7f && b.Velocity.LengthSquared() < 0.2f * 0.2f)
                {
                    // Settled: lying on its side, flat on the ground.
                    b.Resting = true;
                    b.Velocity = Vector3.Zero;
                    Vector3 axis = Vector3.Transform(Vector3.UnitZ, b.Turn) with { Y = 0f };
                    b.Turn = axis.LengthSquared() > 1e-4f ? Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(axis), Vector3.UnitY)) : Quaternion.Identity;
                    b.Position.Y += b.Width * 0.5f;
                }
                else if (b.Spin.LengthSquared() > 1e-6f)
                    b.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(b.Spin), b.Spin.Length() * dt) * b.Turn);
            }
            list[i] = b;
        }
    }

    public override void Draw3D(float alpha)
    {
        // Solid things first: brass, chips, the holes on the walls.
        foreach (var b in casings) DrawBit(b);
        foreach (var b in bits) DrawBit(b);
        foreach (var h in holes)
        {
            float fade = MathF.Min(1f, (25f - h.Age) / 2f);   // the last two seconds they fade out
            Vector3 p = h.Position;
            DrawCylinderEx(p + h.Normal * 0.002f, p + h.Normal * 0.003f, h.Size * 1.1f, h.Size * 1.1f, 12, h.Ring with { A = (byte)(110 * fade) });
            DrawCylinderEx(p + h.Normal * 0.003f, p + h.Normal * 0.0045f, h.Size * 0.5f, h.Size * 0.5f, 10, new Color((byte)26, (byte)24, (byte)22, (byte)(255 * fade)));
        }
        foreach (var s in sparks) DrawSphere(s.Position, s.Size, s.Color);

        // Then the see-through things: soft round sprites facing the camera (smoke, dust, fire, the blast's glow),
        // without writing depth so they don't cut holes in each other.
        if (Scene == null) return;
        Camera3D cam = Scene.Camera;
        if (soft.Id == 0)
        {
            Image img = GenImageGradientRadial(64, 64, 0f, Color.White, new Color((byte)255, (byte)255, (byte)255, (byte)0));
            soft = LoadTextureFromImage(img);
            UnloadImage(img);
            SetTextureFilter(soft, TextureFilter.Bilinear);
        }
        const float Spread = 1.6f;   // the sprite fades to nothing at its edge: drawn wider than the puff it stands for
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        foreach (var p in puffs)
        {
            if (p.Glow) continue;
            float k = p.Age / p.Life;
            float size = (p.Size0 + (p.Size1 - p.Size0) * k) * Spread;
            // A big cloud on the ground sits on it rather than being cut off flat where the sprite meets it.
            Vector3 at = p.Position with { Y = MathF.Max(p.Position.Y, p.Floor + size * 0.42f) };
            DrawBillboard(cam, soft, at, size, p.Color with { A = (byte)(p.Alpha * (1f - k)) });
        }
        Rlgl.DrawRenderBatchActive();
        BeginBlendMode(BlendMode.Additive);
        foreach (var b in blasts)
        {
            // Grenades.lua: a 4-stud ball, 16 studs and see-through by 0.35 s, gone at 1.2 s.
            float grow = MathF.Min(1f, b.Age / 0.35f);
            float size = (4f + 12f * (1f - (1f - grow) * (1f - grow))) * S;
            float a = b.Age < 0.35f ? 1f - 0.55f * grow : 0.45f * (1f - (b.Age - 0.35f) / 0.85f);
            Vector3 middle = b.Position + new Vector3(0f, size * 0.6f, 0f);   // sitting on the ground, not half in it
            DrawBillboard(cam, soft, middle, size * Spread, new Color((byte)255, (byte)168, (byte)78, (byte)(255 * a)));
            DrawBillboard(cam, soft, middle, size * 0.7f, new Color((byte)255, (byte)230, (byte)170, (byte)(255 * a)));
        }
        foreach (var p in puffs)
        {
            if (!p.Glow) continue;
            float k = p.Age / p.Life;
            DrawBillboard(cam, soft, p.Position, (p.Size0 + (p.Size1 - p.Size0) * k) * Spread, p.Color with { A = (byte)(p.Alpha * (1f - k)) });
        }
        foreach (var t in tracers)
        {
            float travel = MathF.Max(0.03f, (t.Distance - t.Length) / t.Speed);
            float head = t.Length + (t.Distance - t.Length) * MathF.Min(1f, t.Age / travel);
            DrawCylinderEx(t.From + t.Dir * (head - t.Length), t.From + t.Dir * head, t.Width * 0.5f, t.Width * 0.5f, 5, t.Color with { A = 217 });
        }
        foreach (var f in flashes) DrawFlash(f);
        Rlgl.DrawRenderBatchActive();
        EndBlendMode();
        Rlgl.EnableDepthMask();
    }

    static void DrawBit(in Bit b)
    {
        Vector3 axis = Vector3.Transform(Vector3.UnitZ, b.Turn) * (b.Length * 0.5f);
        DrawCylinderEx(b.Position - axis, b.Position + axis, b.Width * 0.5f, b.Width * 0.5f, 6, b.Color);
    }

    /// <summary>The flash: an end-on star round the crown, a flame tongue along the bore, the AK's vent up and right.</summary>
    static void DrawFlash(in Flash f)
    {
        float k = f.Life / f.MaxLife;                      // 1 when fresh
        float star = f.Fx.Star * (0.7f + 0.3f * k) * 0.5f;    // its radius, shrinking to 70%
        var hot = new Color((byte)255, (byte)236, (byte)170, (byte)(255 * (0.4f + 0.6f * k)));
        var flame = new Color((byte)255, (byte)170, (byte)80, (byte)(230 * k));
        DrawSphereEx(f.Position, star * 0.35f, 6, 8, hot);
        for (int i = 0; i < 6; i++)
        {
            float a = f.Turn + i * MathF.Tau / 6f;
            float len = star * (i % 2 == 0 ? 1f : 0.65f);
            Vector3 tip = f.Position + (f.Up * MathF.Cos(a) + f.Right * MathF.Sin(a)) * len + f.Bore * len * 0.2f;
            DrawCylinderEx(f.Position, tip, star * 0.14f, 0f, 4, flame);
        }
        float plume = f.Fx.Plume;
        DrawCylinderEx(f.Position, f.Position + f.Bore * plume, plume * 0.275f, 0f, 8, flame);
        DrawCylinderEx(f.Position, f.Position + f.Bore * plume * 0.6f, plume * 0.14f, 0f, 6, hot);
        if (f.Fx.Vent)
        {
            Vector3 vent = Vector3.Normalize(f.Bore * 0.25f + f.Up * 0.85f + f.Right * 0.45f);
            DrawCylinderEx(f.Position, f.Position + vent * plume * 0.45f, plume * 0.15f, 0f, 6, flame);
        }
    }
}
