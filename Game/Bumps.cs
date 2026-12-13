using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Real bumps on painted surfaces: nine CC0 normal maps (Poly Haven, Content/Textures/bump, credited in CREDITS.md)
/// packed 3 x 3 into one picture, which ModelShading lays over the city kit triplanar by material. The kit carries no
/// UVs or material names, so Art/build_city.py writes each face's material into its vertex alpha (255 - id, read back
/// in the shader). The ids, in atlas order: 1 brick, 2 plaster, 3 concrete, 4 wood, 5 tile, 6 fabric, 7 metal,
/// 8 asphalt, 9 carpet.
/// </summary>
public static class Bumps
{
    public static readonly string[] Names = { "brick", "plaster", "concrete", "wood", "tile", "fabric", "metal", "asphalt", "carpet" };
    public const int AtlasUnit = 11;      // past the surfaces (1-8), the shadow map (9) and the model's own normal map (10)
    public const int ModelNormalUnit = 10;
    const int Cell = 512;

    static Texture2D atlas;
    static bool tried;

    public static Texture2D Atlas
    {
        get
        {
            if (!tried) { tried = true; atlas = Build(); }
            return atlas;
        }
    }

    static Texture2D Build()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Textures", "bump");
        Image sheet = GenImageColor(Cell * 3, Cell * 3, new Color((byte)128, (byte)128, (byte)255, (byte)255));   // flat where a map is missing
        for (int i = 0; i < Names.Length; i++)
        {
            string path = Path.Combine(dir, Names[i] + ".jpg");
            if (!File.Exists(path)) continue;
            Image im = LoadImage(path);
            ImageResize(ref im, Cell, Cell);
            ImageDraw(ref sheet, im, new Rectangle(0, 0, Cell, Cell), new Rectangle(i % 3 * Cell, i / 3 * Cell, Cell, Cell), Color.White);
            UnloadImage(im);
        }
        Texture2D tex = LoadTextureFromImage(sheet);
        UnloadImage(sheet);
        GenTextureMipmaps(ref tex);
        SetTextureFilter(tex, TextureFilter.Trilinear);
        return tex;
    }

    /// <summary>Once a frame, before models draw: the atlas on its unit.</summary>
    public static void Bind()
    {
        Texture2D t = Atlas;
        if (t.Id == 0) return;
        Rlgl.ActiveTextureSlot(AtlasUnit);
        Rlgl.EnableTexture(t.Id);
        Rlgl.ActiveTextureSlot(0);
    }

    public static void Unload()
    {
        if (atlas.Id != 0) UnloadTexture(atlas);
        atlas = default; tried = false;
    }
}
