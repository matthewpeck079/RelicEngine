using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Old posters and spray-painted tags on walls (decor shapes "poster" and "graffiti"; shown with the decals, F3
/// Lighting "Decals: soot, chips, cracks", GameSettings.DecalLook). Every design is drawn here from nothing at first
/// use: made-up notices and flyers in a Cyrillic-looking script that says nothing, faded and stained, and loose
/// tags with drips. No real brands, logos or people.
///   poster    size (thinnest axis = the wall it's on), seed picks the design; lit like the wall
///   graffiti  size likewise, seed picks the tag, "color" = the paint; multiplied into the wall (after the solids)
/// </summary>
public static class Posters
{
    const int PW = 192, PH = 256, Designs = 4;
    const int GW = 384, GH = 160, Tags = 3;
    static Texture2D[] posters = Array.Empty<Texture2D>(), tags = Array.Empty<Texture2D>();

    public static bool IsGraffiti(DecorData d) => d.Shape.Equals("graffiti", StringComparison.OrdinalIgnoreCase);

    /// <summary>A poster pasted on its wall, lit by the world shader that's active (solid pass).</summary>
    public static void DrawPoster(DecorData d)
    {
        if (!Decals.On) return;
        if (posters.Length == 0) posters = Enumerable.Range(0, Designs).Select(i => Upload(PosterImage(i), PW, PH)).ToArray();
        int seed = d.Seed ?? NatureRenderer.SeedFrom(LevelLoader.ToVector3(d.Position));
        Quad(d, posters[(seed & 0x7fffffff) % Designs], new Color((byte)255, (byte)255, (byte)255, (byte)255), seed);
    }

    /// <summary>A tag sprayed on the wall: multiplied into what's drawn (call with the world shader off).</summary>
    public static void DrawGraffiti(DecorData d)
    {
        if (!Decals.On) return;
        if (tags.Length == 0) tags = Enumerable.Range(0, Tags).Select(i => Upload(TagImage(i), GW, GH)).ToArray();
        int seed = d.Seed ?? NatureRenderer.SeedFrom(LevelLoader.ToVector3(d.Position));
        Color paint = MathUtil.ParseHexColor(d.Color, new Color((byte)40, (byte)40, (byte)44, (byte)255));
        float k = Math.Clamp(GameSettings.DecalLook, 0f, 1f) * 0.8f;   // faded: sun and years on it
        byte Ch(byte v) => (byte)(255 - (255 - v) * k);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        BeginBlendMode(BlendMode.Multiplied);
        Quad(d, tags[(seed & 0x7fffffff) % Tags], new Color(Ch(paint.R), Ch(paint.G), Ch(paint.B), (byte)255), seed);
        EndBlendMode();
        Rlgl.EnableDepthMask();
    }

    static void Quad(DecorData d, Texture2D tex, Color col, int seed)
    {
        Vector3 c = LevelLoader.ToVector3(d.Position), s = LevelLoader.ToVector3(d.Size);
        int axis = s.X <= s.Y && s.X <= s.Z ? 0 : s.Y <= s.Z ? 1 : 2;
        Vector3 n = axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 a = axis == 0 ? Vector3.UnitZ : Vector3.UnitX, b = axis == 1 ? Vector3.UnitZ : Vector3.UnitY;
        float wa = Vector3.Dot(s, a) * 0.5f, wb = Vector3.Dot(s, b) * 0.5f, half = Vector3.Dot(s, n) * 0.5f;
        float tilt = ((seed >> 4) % 7 - 3) * 0.006f;   // pasted up by hand: never quite square
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();   // (both faces drawn, one winding: whichever faces the camera shows)
        Rlgl.SetTexture(tex.Id);
        Rlgl.Begin(DrawMode.Quads);
        Rlgl.Color4ub(col.R, col.G, col.B, col.A);
        foreach (float side in stackalloc float[] { -1f, 1f })   // both faces: the one against the wall is hidden by it
        {
            Vector3 o = c + n * ((half + 0.002f) * side);
            for (int i = 0; i < 4; i++)
            {
                float u = i is 0 or 3 ? -1f : 1f, v = i < 2 ? -1f : 1f;
                // seen from the side it faces, u runs left to right (flip it on the face looking the other way)
                float uu = side * (axis == 0 ? -1f : axis == 2 ? 1f : 1f) * u;
                Rlgl.TexCoord2f(uu * 0.5f + 0.5f, 0.5f - v * 0.5f);
                Vector3 p = o + a * (u * wa + v * wb * tilt) + b * (v * wb - u * wa * tilt);
                Rlgl.Vertex3f(p.X, p.Y, p.Z);
            }
        }
        Rlgl.End();
        Rlgl.SetTexture(0);
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    static Texture2D Upload(Color[] px, int w, int h)
    {
        var img = GenImageColor(w, h, new Color((byte)0, (byte)0, (byte)0, (byte)0));
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) ImageDrawPixel(ref img, x, y, px[y * w + x]);
        var t = LoadTextureFromImage(img);
        UnloadImage(img);
        GenTextureMipmaps(ref t);
        SetTextureFilter(t, TextureFilter.Trilinear);
        SetTextureWrap(t, TextureWrap.Clamp);
        return t;
    }

    public static void Unload()
    {
        foreach (var t in posters) UnloadTexture(t);
        foreach (var t in tags) UnloadTexture(t);
        posters = tags = Array.Empty<Texture2D>();
    }

    // ---------------------------------------------------------------- painting them (once, at first use)

    sealed class Canvas
    {
        public readonly int W, H;
        public readonly Vector3[] C;
        public readonly float[] A;
        public Canvas(int w, int h, Vector3 fill, float alpha) { W = w; H = h; C = new Vector3[w * h]; A = new float[w * h]; Array.Fill(C, fill); Array.Fill(A, alpha); }
        public void Put(int x, int y, Vector3 col, float k = 1f)
        {
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            int i = y * W + x;
            C[i] = Vector3.Lerp(C[i], col, k);
            A[i] = MathF.Max(A[i], k);
        }
        public void Rect(float x0, float y0, float x1, float y1, Vector3 col)
        {
            for (int y = (int)y0; y < (int)y1; y++) for (int x = (int)x0; x < (int)x1; x++) Put(x, y, col);
        }
        public void Disc(float cx, float cy, float r, Vector3 col, float soft = 0.8f)
        {
            for (int y = (int)(cy - r - 1); y <= cy + r + 1; y++)
                for (int x = (int)(cx - r - 1); x <= cx + r + 1; x++)
                {
                    float d = MathF.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float k = Math.Clamp((r - d) / soft + 0.5f, 0f, 1f);
                    if (k > 0f) Put(x, y, col, k);
                }
        }
        public void Line(float x0, float y0, float x1, float y1, float r, Vector3 col)
        {
            int n = (int)(MathF.Max(MathF.Abs(x1 - x0), MathF.Abs(y1 - y0)) / MathF.Max(r * 0.5f, 0.5f)) + 1;
            for (int i = 0; i <= n; i++) Disc(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, r, col);
        }
        public Color[] Pixels(bool alpha)
        {
            var o = new Color[W * H];
            for (int i = 0; i < o.Length; i++)
            {
                Vector3 c = Vector3.Clamp(C[i], Vector3.Zero, Vector3.One) * 255f;
                byte a = (byte)(Math.Clamp(A[i], 0f, 1f) * 255f);
                // the tags are premultiplied masks (rgb = alpha) for the multiply blend, as Decals': dst * lerp(1, paint, a)
                o[i] = alpha ? new Color(a, a, a, a) : new Color((byte)c.X, (byte)c.Y, (byte)c.Z, (byte)255);
            }
            return o;
        }
    }

    static Vector3 Hex(uint rgb) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

    // A made-up letter: two to four strokes between the points of a 3x4 grid (Cyrillic-looking, meaning nothing).
    static readonly (int, int, int, int)[][] Letters = MakeLetters();
    static (int, int, int, int)[][] MakeLetters()
    {
        var r = new Random(4021);
        var all = new (int, int, int, int)[28][];
        for (int i = 0; i < all.Length; i++)
        {
            var strokes = new List<(int, int, int, int)> { (0, 0, 0, 3) };   // most start with an upright
            if (r.Next(4) == 0) strokes[0] = (2, 0, 2, 3);
            int more = 1 + r.Next(3);
            for (int j = 0; j < more; j++)
            {
                int x0 = r.Next(3), y0 = r.Next(4), x1 = r.Next(3), y1 = r.Next(4);
                if (x0 == x1 && y0 == y1) x1 = 2 - x0;
                strokes.Add((x0, y0, x1, y1));
            }
            all[i] = strokes.ToArray();
        }
        return all;
    }

    static void Text(Canvas cv, Random r, float x, float y, float h, float width, Vector3 col, float weight)
    {
        float w = h * 0.62f, gap = h * 0.22f, px = x;
        while (px + w <= x + width)
        {
            if (r.Next(7) == 0) { px += w * 0.8f; continue; }   // a space between words
            foreach (var (a, b, c, d) in Letters[r.Next(Letters.Length)])
                cv.Line(px + a * w / 2f, y + b * h / 3f, px + c * w / 2f, y + d * h / 3f, weight, col);
            px += w + gap;
        }
    }

    static float Noise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        static float H(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }
        float a = H(ix, iy), b = H(ix + 1, iy), c = H(ix, iy + 1), d = H(ix + 1, iy + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    static Color[] PosterImage(int design)
    {
        var r = new Random(97 + design * 31);
        Vector3 paper = Hex(0xE8DEC4), ink = Hex(0x2A2622), red = Hex(0xA8342A), cream = Hex(0xF0E2B8), blue = Hex(0x2F4E6E), ochre = Hex(0xD9A23A);
        Canvas cv;
        switch (design)
        {
            case 0:   // a public notice in the old style: red field, a sun with rays, a big headline
                cv = new Canvas(PW, PH, red, 1f);
                for (int i = 0; i < 16; i++) { float a = i * MathF.Tau / 16f; cv.Line(96, 92, 96 + MathF.Cos(a) * 70, 92 + MathF.Sin(a) * 70, 3f, Hex(0xC24A36)); }
                cv.Disc(96, 92, 34, cream);
                cv.Disc(96, 92, 24, ochre);
                cv.Rect(0, 176, PW, 256, cream);
                Text(cv, r, 14, 186, 22, 168, red, 3.2f);
                Text(cv, r, 18, 220, 9, 160, ink, 1.2f);
                Text(cv, r, 18, 236, 9, 120, ink, 1.2f);
                break;
            case 1:   // a concert flyer: a dark photo panel with a figure, a title over it, the date below
                cv = new Canvas(PW, PH, paper, 1f);
                cv.Rect(12, 46, 180, 196, Hex(0x3A3530));
                cv.Disc(96, 104, 18, Hex(0x1C1A18));                     // the singer's head
                cv.Line(96, 120, 96, 196, 22, Hex(0x1C1A18));             // and shoulders, into the dark
                cv.Line(80, 130, 60, 170, 7, Hex(0x1C1A18));              // an arm up to a microphone
                cv.Disc(150, 70, 26, Hex(0x6A5A44), 12f);                 // a stage light
                Text(cv, r, 14, 12, 24, 170, ink, 3.4f);
                Text(cv, r, 20, 206, 14, 150, red, 2f);
                Text(cv, r, 20, 230, 9, 150, ink, 1.1f);
                break;
            case 2:   // a typed notice with tear-off phone tabs along the bottom
                cv = new Canvas(PW, PH, Hex(0xF2EEE4), 1f);
                Text(cv, r, 16, 14, 16, 160, ink, 2.2f);
                for (int row = 0; row < 9; row++) Text(cv, r, 16, 46 + row * 15, 8, row == 8 ? 90 : 160, Hex(0x4A4640), 1f);
                for (int t = 0; t < 8; t++)
                {
                    float x0 = 8 + t * 22;
                    cv.Line(x0, 186, x0, 254, 0.6f, Hex(0x9A9488));        // the cuts between the tabs
                    if (r.Next(3) == 0) cv.Rect(x0 + 1, 190, x0 + 21, 256, Hex(0x8A8478));   // one torn off: the wall shows
                    else for (int k = 0; k < 6; k++) cv.Line(x0 + 11, 194 + k * 9, x0 + 11, 199 + k * 9, 1.1f, ink);   // its number, written up it
                }
                break;
            default:  // a faded blue poster: a slanting band, a star, yellow lettering
                cv = new Canvas(PW, PH, blue, 1f);
                for (int y = 0; y < PH; y++) cv.Line(0, y, PW, y - 90, 0.5f, y > 120 && y < 175 ? ochre : blue);
                for (int i = 0; i < 5; i++)
                {
                    float a0 = -MathF.PI / 2 + i * MathF.Tau * 2 / 5, a1 = a0 + MathF.Tau * 2 / 5;
                    cv.Line(96 + MathF.Cos(a0) * 34, 70 + MathF.Sin(a0) * 34, 96 + MathF.Cos(a1) * 34, 70 + MathF.Sin(a1) * 34, 4f, cream);
                }
                Text(cv, r, 16, 188, 20, 164, ochre, 3f);
                Text(cv, r, 16, 222, 10, 150, cream, 1.3f);
                break;
        }
        // Weathering: sun-faded toward the paper's colour from the top, water stains, a grimy edge, creases.
        for (int y = 0; y < PH; y++)
            for (int x = 0; x < PW; x++)
            {
                int i = y * PW + x;
                float fade = 0.25f + 0.3f * Noise(x / 40f + design * 9, y / 40f) + 0.15f * (1f - y / (float)PH);
                Vector3 c = Vector3.Lerp(cv.C[i], Hex(0xD8CDB0), fade);
                float stain = MathF.Max(0f, Noise(x / 18f + 50, y / 18f + design * 3) - 0.62f) * 1.6f;
                c *= 1f - stain * 0.35f;
                float edge = MathF.Min(MathF.Min(x, PW - 1 - x), MathF.Min(y, PH - 1 - y));
                c *= 0.82f + 0.18f * Math.Clamp(edge / 6f, 0f, 1f);
                float crease = MathF.Abs(x - PW / 2 + (y - PH / 2) * 0.05f) < 1f || MathF.Abs(y - PH * 0.48f) < 0.8f ? 0.9f : 1f;
                c *= crease * (0.94f + 0.06f * Noise(x / 2f, y / 2f));
                cv.C[i] = c;
            }
        return cv.Pixels(false);
    }

    static Color[] TagImage(int tag)
    {
        var r = new Random(311 + tag * 17);
        var cv = new Canvas(GW, GH, Vector3.Zero, 0f);   // paint = how dark: 0 where there's none
        // a few fat looping letters with a sprayed (soft, speckled) edge, an underline swoosh, drips
        int letters = 3 + tag;
        float x = 30, w = (GW - 60f) / letters;
        var dark = Vector3.Zero;
        for (int l = 0; l < letters; l++)
        {
            float cx = x + w * 0.5f, top = 30 + r.Next(16), bottom = GH - 40 - r.Next(14);
            // one looping hand-written squiggle per "letter" (a lean, a bulge, a hook): reads as a tag, spells nothing
            float lean = (r.NextSingle() - 0.5f) * w * 0.5f, bulge = (0.35f + 0.3f * r.NextSingle()) * w;
            int turns = 1 + r.Next(2);
            Vector2 prev = new(cx - w * 0.35f, bottom);
            for (int k = 1; k <= 48; k++)
            {
                float t = k / 48f;
                float yy = bottom + (top - bottom) * MathF.Sin(t * MathF.PI * (turns + 0.5f)) * (0.6f + 0.4f * t);
                float xx = cx - w * 0.35f + t * w * 0.7f + lean * (bottom - yy) / (bottom - top) + MathF.Sin(t * MathF.Tau * turns) * bulge * 0.4f;
                var p = new Vector2(xx, MathF.Max(top, MathF.Min(bottom + 8, yy)));
                cv.Line(prev.X, prev.Y, p.X, p.Y, 8f, dark);   // (a fat can: thin lines vanish from across the street)
                prev = p;
            }
            if (r.Next(2) == 0)   // a drip running down from the bottom of a stroke
            {
                float dx = cx + (r.NextSingle() - 0.5f) * w * 0.5f, len = 10 + r.Next(26);
                cv.Line(dx, bottom, dx, bottom + len, 2.6f, dark);
                cv.Disc(dx, bottom + len, 2.6f, dark);
            }
            x += w;
        }
        cv.Line(26, GH - 22, GW - 40, GH - 30 - tag * 6, 5f, dark);   // the swoosh under it
        // overspray speckle round the strokes, and the paint thinned where it's worn
        for (int i = 0; i < cv.A.Length; i++)
        {
            int px = i % GW, py = i / GW;
            float worn = 0.65f + 0.35f * Noise(px / 14f + tag * 5, py / 14f);
            cv.A[i] *= worn;
        }
        for (int s = 0; s < 1400; s++)
        {
            int px = r.Next(GW), py = r.Next(GH);
            if (cv.A[py * GW + Math.Min(GW - 1, px + 3)] > 0.3f || cv.A[py * GW + Math.Max(0, px - 3)] > 0.3f) cv.Put(px, py, dark, 0.5f);
        }
        return cv.Pixels(true);
    }
}
