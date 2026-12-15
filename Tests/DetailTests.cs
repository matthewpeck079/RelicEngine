using Raylib_cs;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>The city kit's photo-scan colour detail (Game/Bumps.cs, Content/Textures/detail): every map is there and
/// neutral on average, and the ones made from the bump map's own scan are laid at the bump's scale.</summary>
public class DetailTests
{
    [Fact]
    public void Every_material_has_a_detail_map_that_averages_grey()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Textures", "detail");
        foreach (string name in Bumps.Names)
        {
            string path = Path.Combine(dir, name + ".jpg");
            Assert.True(File.Exists(path), $"no detail map {name}.jpg");
            Image im = Raylib.LoadImage(path);
            try
            {
                Assert.Equal(1024, im.Width);
                Assert.Equal(1024, im.Height);
                double r = 0, g = 0, b = 0;
                unsafe
                {
                    Color* px = Raylib.LoadImageColors(im);
                    int n = im.Width * im.Height;
                    for (int i = 0; i < n; i++) { r += px[i].R; g += px[i].G; b += px[i].B; }
                    Raylib.UnloadImageColors(px);
                    r /= n; g /= n; b /= n;
                }
                // The colour is multiplied by detail * 2: anything but 128 would brighten or tint the whole material.
                Assert.True(Math.Abs(r - 128) < 3 && Math.Abs(g - 128) < 3 && Math.Abs(b - 128) < 3, $"{name}: mean {r:0.0} {g:0.0} {b:0.0}");
            }
            finally { Raylib.UnloadImage(im); }
        }
    }

    [Fact]
    public void Detail_made_from_the_bump_scan_lines_up_with_it_and_bricks_are_real_size()
    {
        Assert.Equal(10, Bumps.Scale.Length);
        Assert.Equal(10, Bumps.DetailScale.Length);
        for (int id = 1; id <= 9; id++)
            if (Bumps.DetailSharesBump[id]) Assert.Equal(Bumps.Scale[id], Bumps.DetailScale[id]);
        // brick_wall_02 has 20 courses a picture: a 65 mm brick and a 10 mm joint is 75 mm a course.
        Assert.Equal(0.075f, Bumps.Scale[1] / 20f, 3);
        Assert.Contains("const float detailScale[10] = float[10](1.0, 1.5, ", Bumps.Glsl);
        Assert.Contains("const float bumpScale[10] = float[10](1.0, 1.5, 1.8, 2.0, 0.9, 1.2, 0.45, 1.4, 3.0, 1.0);", Bumps.Glsl);
    }
}
