using System.Globalization;
using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Real bumps and real colour detail on painted surfaces: nine CC0 normal maps (Poly Haven, Content/Textures/bump,
/// credited in CREDITS.md) and nine photo-scan detail maps (Content/Textures/detail, made by
/// Art/hq/tex_detail_from_scans.py, sources in Art/hq/detail_sources.txt), each set packed 3 x 3 into one picture,
/// which ModelShading lays over the city kit triplanar by material. The kit carries no UVs or material names, so
/// Art/build_city.py writes each face's material into its vertex alpha (255 - id, read back in the shader). The ids,
/// in atlas order: 1 brick, 2 plaster, 3 concrete, 4 wood, 5 tile, 6 fabric, 7 metal, 8 asphalt, 9 carpet.
/// A detail map averages 128 (grey): the surface's colour is multiplied by detail * 2, so on average nothing changes.
/// </summary>
public static class Bumps
{
    public static readonly string[] Names = { "brick", "plaster", "concrete", "wood", "tile", "fabric", "metal", "asphalt", "carpet" };
    public const int AtlasUnit = 11;      // past the surfaces (1-8), the shadow map (9) and the model's own normal map (10)
    public const int ModelNormalUnit = 10;
    public const int DetailUnit = 14;     // past the near shadow map (12) and last frame's picture (13)
    const int Cell = 512;
    const int DetailCell = 1024;          // colour reads at arm's length on a wall: keep the maps' own resolution

    /// <summary>Metres one picture of each material's normal map covers, by material id (index 0 unused). Brick 1.5:
    /// brick_wall_02 has 20 courses a picture, so a course is 75 mm (a 65 mm brick and a 10 mm bed joint).</summary>
    public static readonly float[] Scale = { 1f, 1.5f, 1.8f, 2.0f, 0.9f, 1.2f, 0.45f, 1.4f, 3.0f, 1.0f };

    /// <summary>The same for the detail maps. Where a detail map is the bump map's own scan (brick, concrete, wood,
    /// metal, asphalt, carpet: <see cref="DetailSharesBump"/>) it is laid at the bump's scale, so colour and relief line up.</summary>
    public static readonly float[] DetailScale = { 1f, 1.5f, 3.0f, 2.0f, 0.9f, 2.0f, 1.0f, 1.4f, 3.0f, 1.0f };
    public static readonly bool[] DetailSharesBump = { false, true, false, true, true, false, false, true, true, true };

    /// <summary>The scales as GLSL constants (ModelShading's fragment shader).</summary>
    public static string Glsl =>
        "const float bumpScale[10] = float[10](" + Floats(Scale) + ");\n" +
        "const float detailScale[10] = float[10](" + Floats(DetailScale) + ");\n";

    static string Floats(float[] v) => string.Join(", ", v.Select(f => f.ToString("0.0###", CultureInfo.InvariantCulture)));

    static Texture2D atlas, detail;
    static bool tried, triedDetail;

    /// <summary>How many of the nine detail maps the detail atlas found (scenarios: game.DetailMaps).</summary>
    public static int DetailMaps { get; private set; }

    public static Texture2D Atlas
    {
        get
        {
            if (!tried) { tried = true; atlas = Build("bump", Cell, new Color((byte)128, (byte)128, (byte)255, (byte)255), false, out _); }
            return atlas;
        }
    }

    public static Texture2D DetailAtlas
    {
        get
        {
            if (!triedDetail) { triedDetail = true; detail = Build("detail", DetailCell, new Color((byte)128, (byte)128, (byte)128, (byte)255), true, out int n); DetailMaps = n; }
            return detail;
        }
    }

    /// <summary>The nine maps of Content/Textures/&lt;folder&gt; in a 3 x 3 sheet; a missing one is the neutral colour
    /// (flat for normals, grey 128 = no change for detail).</summary>
    static Texture2D Build(string folder, int cell, Color neutral, bool anisotropic, out int found)
    {
        found = 0;
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Textures", folder);
        Image sheet = GenImageColor(cell * 3, cell * 3, neutral);
        for (int i = 0; i < Names.Length; i++)
        {
            string path = Path.Combine(dir, Names[i] + ".jpg");
            if (!File.Exists(path)) continue;
            found++;
            Image im = LoadImage(path);
            ImageResize(ref im, cell, cell);
            ImageDraw(ref sheet, im, new Rectangle(0, 0, cell, cell), new Rectangle(i % 3 * cell, i / 3 * cell, cell, cell), Color.White);
            UnloadImage(im);
        }
        Texture2D tex = LoadTextureFromImage(sheet);
        UnloadImage(sheet);
        GenTextureMipmaps(ref tex);
        SetTextureFilter(tex, TextureFilter.Trilinear);
        // Floors and walls seen at a slant: anisotropic filtering keeps the detail there instead of blurring or
        // shimmering it (raylib only sets the anisotropy for this one; trilinear above stays).
        if (anisotropic) SetTextureFilter(tex, TextureFilter.Anisotropic16X);
        return tex;
    }

    /// <summary>Once a frame, before models draw: the normal atlas on its unit.</summary>
    public static void Bind()
    {
        Texture2D t = Atlas;
        if (t.Id == 0) return;
        Rlgl.ActiveTextureSlot(AtlasUnit);
        Rlgl.EnableTexture(t.Id);
        Rlgl.ActiveTextureSlot(0);
    }

    /// <summary>Once a frame, before models draw, while the detail is on: the detail atlas on its unit.</summary>
    public static void BindDetail()
    {
        Texture2D t = DetailAtlas;
        if (t.Id == 0) return;
        Rlgl.ActiveTextureSlot(DetailUnit);
        Rlgl.EnableTexture(t.Id);
        Rlgl.ActiveTextureSlot(0);
    }

    public static void Unload()
    {
        if (atlas.Id != 0) UnloadTexture(atlas);
        if (detail.Id != 0) UnloadTexture(detail);
        atlas = default; tried = false;
        detail = default; triedDetail = false; DetailMaps = 0;
    }
}
