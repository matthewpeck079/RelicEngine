using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Smoke and dust that hang in the air (F3 Lighting "Hanging smoke and dust", GameSettings.SmokeLook):
/// the soft, billowy puff sprite events' dust and smoke are drawn with (Crumbling: instead of the old see-through
/// spheres), and dust specks drifting in the air round the camera indoors (AirMotes). All cosmetic: updated from
/// Clock.Cosmetic, never read by play. Background runs keep the old look unless PostInTests is set.
/// </summary>
public static class Haze
{
    public static bool On => DevTools.Smoke && GameSettings.SmokeLook > 0f && GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests);

    static Texture2D puff;

    /// <summary>A billowy puff: soft round edge, lumpy inside (a few octaves of value noise), white, alpha only.</summary>
    public static Texture2D Puff
    {
        get
        {
            if (puff.Id != 0) return puff;
            const int N = 128;
            var img = GenImageColor(N, N, new Color((byte)255, (byte)255, (byte)255, (byte)0));
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = MathF.Sqrt(u * u + v * v);
                    float n = 0f, amp = 0.5f, f = 3f;
                    for (int o = 0; o < 4; o++, amp *= 0.5f, f *= 2.1f) n += amp * ValueNoise(u * f + o * 7.3f, v * f - o * 3.1f);
                    float edge = 1f - Smooth(0.35f + 0.35f * n, 1f, r);   // the lumps push the edge in and out
                    float a = edge * (0.45f + 0.55f * n);
                    ImageDrawPixel(ref img, x, y, new Color((byte)255, (byte)255, (byte)255, (byte)Math.Clamp(a * 255f, 0f, 255f)));
                }
            puff = LoadTextureFromImage(img);
            UnloadImage(img);
            GenTextureMipmaps(ref puff);
            SetTextureFilter(puff, TextureFilter.Trilinear);
            return puff;
        }
    }

    static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }

    static float Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }

    static float ValueNoise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>One puff facing the camera, turned by angle (degrees), size across in meters.</summary>
    public static void Draw(Camera3D cam, Vector3 at, float size, float angle, Color color)
    {
        Texture2D t = Puff;
        DrawBillboardPro(cam, t, new Rectangle(0, 0, t.Width, t.Height), at, cam.Up, new Vector2(size, size), new Vector2(size * 0.5f, size * 0.5f), angle, color);
    }

    public static void Unload()
    {
        if (puff.Id != 0) UnloadTexture(puff);
        puff = default;
    }
}

/// <summary>Dust specks hanging in the still air indoors, round the camera: tiny, slow, catching the light as they
/// turn. Only under a roof (a ray up from the camera hits something within 8 m), fading in and out.</summary>
public sealed class AirMotes
{
    struct Mote { public Vector3 Pos; public float Phase, Size; }

    readonly PhysicsWorld world;
    Mote[] motes = Array.Empty<Mote>();
    float inside, checkIn, time;
    bool under;
    const float Radius = 4f;

    public AirMotes(PhysicsWorld world) => this.world = world;

    /// <summary>0..1: specks outdoors as well (GameScene: the rocket's dust haze). The same fixed pool, recycled round the camera.</summary>
    public static float Outdoors;

    public void Update(float dt, Vector3 cam)
    {
        if (!Haze.On || dt <= 0f) return;
        var r = Clock.Cosmetic;
        if (motes.Length != GameSettings.AirMotes)
        {
            motes = new Mote[Math.Max(0, GameSettings.AirMotes)];
            for (int i = 0; i < motes.Length; i++) motes[i] = Spawn(cam, r);
        }
        if ((checkIn -= dt) <= 0f)
        {
            checkIn = 0.5f;
            under = world.Raycast(cam, Vector3.UnitY, 8f, out _, out _, c => c.Solid);
        }
        float want = under ? 1f : Math.Clamp(Outdoors, 0f, 1f);   // (outdoors too once the rocket's dust hangs over everything)
        inside = Math.Clamp(inside + Math.Clamp(want - inside, -dt / 1.5f, dt / 1.5f), 0f, 1f);
        time += dt;
        Vector3 wind = under ? Vector3.Zero : new Vector3(0.35f, 0.04f, 0.12f) * Outdoors;   // outdoors it rolls past on the breeze
        for (int i = 0; i < motes.Length; i++)
        {
            ref Mote m = ref motes[i];
            float p = m.Phase;
            // the air barely moving: a slow swirl and a slower sink
            m.Pos += new Vector3(MathF.Sin(time * 0.31f + p * 5f) * 0.05f, -0.012f + MathF.Sin(time * 0.23f + p * 3f) * 0.02f, MathF.Cos(time * 0.27f + p * 7f) * 0.05f) * dt + wind * dt;
            if (Vector3.DistanceSquared(m.Pos, cam) > Radius * Radius * 1.2f) m = Spawn(cam, r);
        }
    }

    static Mote Spawn(Vector3 cam, Random r)
    {
        Vector3 d = new((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f);
        return new Mote { Pos = cam + d * Radius, Phase = (float)r.NextDouble() * 10f, Size = 0.006f + (float)r.NextDouble() * 0.008f };
    }

    public void Draw(Camera3D cam)
    {
        if (!Haze.On || inside <= 0.01f || motes.Length == 0) return;
        Vector3 fwd = Vector3.Normalize(cam.Target - cam.Position);
        Texture2D t = Haze.Puff;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        BeginBlendMode(BlendMode.Additive);
        foreach (var m in motes)
        {
            Vector3 to = m.Pos - cam.Position;
            float d = to.Length();
            if (d < 0.3f || Vector3.Dot(to, fwd) < 0f) continue;
            // a glint as it turns, gone close to the eye (a blur) and far off (too small to see)
            float glint = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(time * 1.7f + m.Phase * 9f), 6f);
            float a = glint * inside * GameSettings.SmokeLook * Math.Clamp((d - 0.8f) / 1.2f, 0f, 1f) * Math.Clamp((Radius - d) / 1.5f, 0f, 1f);
            DrawBillboard(cam, t, m.Pos, m.Size * 2.5f, new Color((byte)(255 - 50 * Outdoors), (byte)(236 - 40 * Outdoors), (byte)(200 - 20 * Outdoors), (byte)(230 * a)));
        }
        EndBlendMode();
        Rlgl.EnableDepthMask();
    }
}
