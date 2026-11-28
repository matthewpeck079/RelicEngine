using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Draws a level's boxes the way they look in the game (models, rocks, trees, ruins, plain boxes).
/// Shared by the game and the level editor, so the editor shows exactly what you'll play.
/// </summary>
public static class LevelDrawing
{
    static readonly Color LedgeRim = new((byte)235, (byte)200, (byte)70, (byte)255);

    /// <summary>Every visible level box that's in front of the camera and not lost in the fog.</summary>
    public static void DrawColliders(IEnumerable<Collider> colliders, Camera3D camera, WorldLighting? lighting, float drawDistance)
    {
        foreach (var c in colliders)
        {
            if (c.Owner != null || !c.Visible) continue; // entities with colliders draw themselves
            float radius = c.Bounds.Size.Length() * 0.5f + (c.Style == "tree" ? 7f : 0f); // canopies spread past the trunk
            if (Culling.InView(camera, c.Bounds.Center, radius, drawDistance)) DrawCollider(c, lighting);
        }
    }

    /// <summary>
    /// raylib's DrawCube is unlit, so fake simple lighting: three slightly different-sized
    /// cubes so the top, X sides and Z sides each show a different shade.
    /// Climbable boxes get a painted rim on their top edge, Uncharted-style.
    /// </summary>
    public static void DrawCollider(Collider c, WorldLighting? lighting)
    {
        Surface surface = Surfaces.Parse(c.SurfaceName, c.Style);
        int seed = NatureRenderer.SeedFrom(c.Bounds.Center);

        // A Blender model named in the level (pillar, carved block, crate...) fills the box.
        int turn = c.ModelTurn ?? ((seed & 1) == 1 ? 2 : 0);
        if (c.Model.Length > 0 && ModelLibrary.DrawFitted(c.Model, c.Bounds, turn, surface: surface))
            return;

        switch (c.Style)
        {
            case "rock":
            {
                // Blender rock model stretched to the collision box; the old shapes if it's missing.
                if (!ModelLibrary.DrawFitted(ModelSets.RockFor(c.Bounds.Size, seed), c.Bounds, turn, surface: surface))
                {
                    lighting?.SetSurface(surface);
                    NatureRenderer.DrawRock(c.Bounds, c.Color, c.Climbable, seed);
                }
                break;
            }
            case "tree":
            {
                // Blender tree standing on the trunk box, as tall as the box (bark textured, leaves not).
                string model = ModelSets.Trees[(seed & 0x7fffffff) % ModelSets.Trees.Length];
                var basePos = new Vector3(c.Bounds.Center.X, c.Bounds.Min.Y, c.Bounds.Center.Z);
                if (!ModelLibrary.DrawToHeight(model, basePos, c.Bounds.Size.Y, c.ModelTurn is int t ? t * 90 : seed % 360, doubleSided: true, surface: surface))
                {
                    lighting?.SetSurface(Surface.None); // the old shape tree is mostly leaves
                    NatureRenderer.DrawTree(c.Bounds, c.Color, seed);
                }
                break;
            }
            case LedgeLips.Style:
                lighting?.SetSurface(surface);
                LedgeLips.Draw(c, seed);
                break;
            case "ruin":
                lighting?.SetSurface(surface);
                NatureRenderer.DrawRuin(c.Bounds, c.Color, c.Climbable, seed);
                break;
            default:
                lighting?.SetSurface(surface);
                DrawShadedBox(c);
                break;
        }
    }

    static void DrawShadedBox(Collider c)
    {
        Vector3 center = c.Bounds.Center;
        Vector3 s = c.Bounds.Size;
        NatureRenderer.ShadedBox(c.Bounds, c.Color);

        if (c.Climbable)
        {
            var rimCenter = new Vector3(center.X, c.Bounds.Max.Y - 0.04f, center.Z);
            DrawCube(rimCenter, s.X + 0.02f, 0.08f, s.Z + 0.02f, LedgeRim);
        }
    }

}
